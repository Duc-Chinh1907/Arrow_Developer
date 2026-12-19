using System.Text.Json;
using Arrow.Business;
using Arrow.Cli.Prompts;
using Arrow.Common.Secrets;

namespace Arrow.Cli.Protocol;

/// <summary>
/// <see cref="IConfirmation"/> over the protocol (P12 §3.3): <c>confirm</c> answers a boolean (null = the default), <c>one</c> an
/// index (null = gave up), <c>many</c> an array of indexes (null = gave up).
/// </summary>
internal sealed class ProtocolConfirmation(ProtocolChannel channel) : IConfirmation
{
    public bool CanAsk => true;

    public async Task<bool> ConfirmAsync(string question, bool defaultAnswer, CancellationToken ct)
    {
        var answer = await channel.AskAsync("confirm", new { question, @default = defaultAnswer }, ct).ConfigureAwait(false);
        return answer is { ValueKind: JsonValueKind.True or JsonValueKind.False } b ? b.GetBoolean() : defaultAnswer;
    }

    public async Task<int?> ChooseOneAsync(string question, IReadOnlyList<string> options, CancellationToken ct)
    {
        var answer = await channel.AskAsync("one", new { question, options }, ct).ConfigureAwait(false);
        return Index(answer, options.Count);
    }

    public async Task<IReadOnlyList<int>?> ChooseManyAsync(string question, IReadOnlyList<string> options, IReadOnlyList<bool> preselected, CancellationToken ct)
    {
        var answer = await channel.AskAsync("many", new { question, options, preselected }, ct).ConfigureAwait(false);
        if (answer is not { ValueKind: JsonValueKind.Array } array)
        {
            return null;
        }

        return array.EnumerateArray().Select(e => Index(e, options.Count)).OfType<int>().Distinct().Order().ToList();
    }

    /// <summary>An index inside the options, or null.</summary>
    internal static int? Index(JsonElement? answer, int count) =>
        answer is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var i) && i >= 0 && i < count ? i : null;
}

/// <summary>
/// <see cref="IWizardPrompter"/> over the protocol, for <c>arrow setup</c> and <c>arrow models add</c> in the extension: <c>text</c>
/// (string; empty = the default; null = back), <c>secret</c> (string; empty = skip; null = back), <c>select</c> (index; null = back),
/// <c>confirm</c>.
/// </summary>
internal sealed class ProtocolWizardPrompter(ProtocolChannel channel) : IWizardPrompter
{
    public string? Ask(string question, string? defaultValue = null)
    {
        var answer = channel.Ask("text", new { question, @default = defaultValue });
        if (answer is not { ValueKind: JsonValueKind.String } s)
        {
            return null;
        }

        var text = s.GetString()!.Trim();
        return text.Length == 0 && defaultValue is not null ? defaultValue : text;
    }

    public AskedSecret AskSecret(string question)
    {
        var answer = channel.Ask("secret", new { question });
        if (answer is not { ValueKind: JsonValueKind.String } s)
        {
            return AskedSecret.Back;
        }

        var key = s.GetString()!.Trim();
        return key.Length == 0 ? AskedSecret.Empty : new AskedSecret(new SecretValue(key), false);
    }

    public int Select(string question, IReadOnlyList<string> options, bool canGoBack)
    {
        var answer = channel.Ask("select", new { question, options, can_go_back = canGoBack });
        // Without "back" a missing answer takes the first option, as Enter would in the terminal.
        return ProtocolConfirmation.Index(answer, options.Count) ?? (canGoBack ? -1 : 0);
    }

    public bool Confirm(string question, bool defaultValue)
    {
        var answer = channel.Ask("confirm", new { question, @default = defaultValue });
        return answer is { ValueKind: JsonValueKind.True or JsonValueKind.False } b ? b.GetBoolean() : defaultValue;
    }
}
