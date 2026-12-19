using Arrow.Cli.Rendering;
using Arrow.Common.Errors;
using Spectre.Console;

namespace Arrow.Cli.Protocol;

/// <summary>
/// <see cref="IRenderer"/> of <c>--protocol jsonl</c>: every line becomes <c>{"t":"log","level":…,"text":…}</c>, a table
/// <c>{"t":"table",…}</c>, the result object <c>{"t":"result","value":…}</c>, an error <c>{"t":"log","level":"error","error":…}</c>.
/// Commands treat it like JSON mode (<see cref="RenderModes.IsStructured"/>): they send their result object.
/// </summary>
internal sealed class ProtocolRenderer(ProtocolChannel channel) : IRenderer
{
    public RenderMode Mode => RenderMode.Protocol;

    public IAnsiConsole? Ansi => null;

    public void Line(string text) => Log("line", text);

    public void Ok(string text) => Log("ok", text);

    public void Warn(string text) => Log("warn", text);

    public void Step(string text) => Log("step", text);

    public void Fail(string text, string? hint) => channel.Send("log", new { level = "fail", text, hint });

    public void Error(ErrorInfo error) => channel.Send("log", new { level = "error", text = $"{error.Code} · {error.Message}", hint = error.Hint, error });

    public void Table(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) => channel.Send("table", new { headers, rows });

    public void Json(object value) => channel.Send("result", new { value });

    private void Log(string level, string text) => channel.Send("log", new { level, text });
}
