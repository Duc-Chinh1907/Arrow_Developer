using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Arrow.Common.Json;

namespace Arrow.Cli.Protocol;

/// <summary>
/// The JSON Lines protocol of <c>--protocol jsonl</c> (P12 §3), used by the VS Code extension. stdout carries one JSON object per
/// line, each with a kind <c>t</c>: <c>event</c>, <c>log</c>, <c>table</c>, <c>result</c>, <c>ask</c>. stdin carries
/// <c>{"t":"answer","id":n,"value":…}</c> and <c>{"t":"cancel"}</c>.
/// </summary>
/// <remarks>
/// stdin is read on its own background thread, since the redirected console reader blocks even in its async methods. An answer
/// may arrive before its question (a script that writes every answer at once); it waits for it. After the end of stdin every
/// question is answered null. Input lines are never logged: a <c>secret</c> answer holds an API key.
/// </remarks>
public sealed class ProtocolChannel
{
    /// <summary>The value of <c>--protocol</c>.</summary>
    public const string Format = "jsonl";

    /// <summary>Version of the protocol, in the <c>hello</c> line; the extension refuses another major.</summary>
    public const string Version = "1.0";

    private readonly TextWriter _out;
    private readonly object _write = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement?>> _waiting = new();
    private readonly ConcurrentDictionary<int, JsonElement?> _early = new();
    private readonly object _answers = new();
    private int _nextId;
    private volatile bool _ended;
    private Action? _cancel;
    private bool _cancelled;

    public ProtocolChannel(TextReader input, TextWriter output)
    {
        _out = output;
        var thread = new Thread(() => ReadAll(input)) { IsBackground = true, Name = "arrow-protocol-stdin" };
        thread.Start();
    }

    /// <summary>
    /// What <c>{"t":"cancel"}</c> does: cancel the running command. A cancel that came before the command started runs at once.
    /// </summary>
    public void OnCancel(Action cancel)
    {
        bool now;
        lock (_answers)
        {
            _cancel = cancel;
            now = _cancelled;
        }

        if (now)
        {
            cancel();
        }
    }

    /// <summary>Writes one line: <paramref name="kind"/> as <c>t</c>, then the properties of <paramref name="body"/>.</summary>
    public void Send(string kind, object? body = null)
    {
        var line = new JsonObject { ["t"] = kind };
        if (body is not null && JsonSerializer.SerializeToNode(body, ArrowJson.Compact) is JsonObject fields)
        {
            foreach (var (key, value) in fields.ToList())
            {
                fields.Remove(key);
                line[key] = value;
            }
        }

        var text = line.ToJsonString(ArrowJson.Compact);
        lock (_write)
        {
            _out.Write(text + "\n");
            _out.Flush();
        }
    }

    /// <summary>Sends <c>ask</c> with a new id and waits for its answer; null when stdin has ended or the answer is null.</summary>
    public async Task<JsonElement?> AskAsync(string kind, object question, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _nextId);
        var waiting = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_answers)
        {
            if (_early.TryRemove(id, out var early))
            {
                waiting.SetResult(early);
            }
            else if (_ended)
            {
                waiting.SetResult(null);
            }
            else
            {
                _waiting[id] = waiting;
            }
        }

        var fields = JsonSerializer.SerializeToNode(question, ArrowJson.Compact) as JsonObject ?? [];
        fields.Insert(0, "kind", kind);
        fields.Insert(0, "id", id);
        Send("ask", fields);
        using (ct.Register(() => waiting.TrySetCanceled(ct)))
        {
            try
            {
                return await waiting.Task.ConfigureAwait(false);
            }
            finally
            {
                _waiting.TryRemove(id, out _);
            }
        }
    }

    /// <summary>The synchronous form, for the wizard prompts.</summary>
    public JsonElement? Ask(string kind, object question) => AskAsync(kind, question, CancellationToken.None).GetAwaiter().GetResult();

    private void ReadAll(TextReader input)
    {
        try
        {
            while (input.ReadLine() is { } line)
            {
                Handle(line);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // A closed pipe is the end of the input.
        }

        lock (_answers)
        {
            _ended = true;
            foreach (var waiting in _waiting.Values)
            {
                waiting.TrySetResult(null);
            }
        }
    }

    private void Handle(string line)
    {
        if (line.Trim().Length == 0)
        {
            return;
        }

        JsonElement message;
        try
        {
            message = JsonDocument.Parse(line).RootElement.Clone();
        }
        catch (JsonException)
        {
            // Never echo the line: it may be a key.
            Send("log", new { level = "warn", text = "Bỏ qua một dòng stdin không phải JSON." });
            return;
        }

        var kind = message.ValueKind == JsonValueKind.Object && message.TryGetProperty("t", out var t) ? t.GetString() : null;
        switch (kind)
        {
            case "cancel":
                Action? cancel;
                lock (_answers)
                {
                    _cancelled = true;
                    cancel = _cancel;
                }

                cancel?.Invoke();
                break;
            case "answer" when message.TryGetProperty("id", out var idElement) && idElement.TryGetInt32(out var id):
                JsonElement? value = message.TryGetProperty("value", out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
                lock (_answers)
                {
                    if (_waiting.TryRemove(id, out var waiting))
                    {
                        waiting.TrySetResult(value);
                    }
                    else
                    {
                        _early[id] = value;
                    }
                }

                break;
            default:
                Send("log", new { level = "warn", text = "Bỏ qua một dòng stdin không có loại t hợp lệ." });
                break;
        }
    }
}
