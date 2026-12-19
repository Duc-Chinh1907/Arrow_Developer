using Arrow.Common.Events;

namespace Arrow.Cli.Protocol;

/// <summary>
/// Progress of <c>--protocol jsonl</c>: every <see cref="ArrowEvent"/> as <c>{"t":"event", "at", "type", "cut_fqn", "index",
/// "total", "level", "message", "data"}</c>, the same fields as <c>events.jsonl</c> (P07 §10). Nothing is dropped or filtered: the
/// extension decides what to show.
/// </summary>
internal sealed class ProtocolEventSink(ProtocolChannel channel) : IProgress<ArrowEvent>
{
    public void Report(ArrowEvent value)
    {
        try
        {
            channel.Send("event", value);
        }
        catch (IOException)
        {
            // A closed pipe must not break the run.
        }
    }
}
