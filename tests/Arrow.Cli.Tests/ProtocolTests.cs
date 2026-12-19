using System.Collections.Concurrent;
using System.Text.Json;
using Arrow.Business;
using Arrow.Business.UseCases;
using Arrow.Common;
using Arrow.Common.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Arrow.Cli.Tests;

/// <summary><c>--protocol jsonl</c> (P12 §3): JSON Lines on stdout, answers and cancel on stdin, with a fake <c>gen</c> use case.</summary>
public class ProtocolTests
{
    /// <summary>A stdin whose lines are written by the test while the command runs; <see cref="End"/> closes it.</summary>
    private sealed class LiveInput : TextReader
    {
        private readonly BlockingCollection<string> _lines = [];

        public void Write(string line) => _lines.Add(line);

        public void End() => _lines.CompleteAdding();

        public override string? ReadLine()
        {
            try
            {
                return _lines.Take();
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }

    /// <summary>Reports one event, asks to write (one class), then returns VALID with the decision; or waits for Ctrl+C.</summary>
    private sealed class FakeGen(bool waitForCancel = false) : IGenerateTestsUseCase
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool? Answer { get; private set; }

        public async Task<GenerateResult> RunAsync(
            GenerateRequest request, IReadOnlyList<string> command, string? projectRoot, IProgress<ArrowEvent>? progress, IConfirmation confirm, CancellationToken ct)
        {
            progress!.Report(new ArrowEvent(DateTimeOffset.UtcNow, ArrowEventTypes.RunStarted, null, null, null, EventLevel.Info, "arrow gen",
                new Dictionary<string, object?> { ["run_id"] = "r1", ["run_dir"] = "/runs/r1" }));
            progress.Report(new ArrowEvent(DateTimeOffset.UtcNow, ArrowEventTypes.ApplyPlanned, "com.acme.Price", null, null, EventLevel.Info, "Sẽ ghi X",
                new Dictionary<string, object?> { ["path"] = "src/test/java/com/acme/Price_ArrowTest.java", ["final"] = "/runs/r1/final.java" }));
            Started.SetResult();
            if (waitForCancel)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            Answer = await confirm.ConfirmAsync("Ghi src/test/java/com/acme/Price_ArrowTest.java (3 test)?", true, ct);
            return new GenerateResult("r1", "/runs/r1", RunStatus.Completed, 0, [], RunTotals.Zero, []);
        }
    }

    private static CliRunner Cli(FakeGen gen)
    {
        var cli = new CliRunner();
        // A user config.json, so gen does not offer the first-run setup.
        File.WriteAllText(Path.Combine(cli.Home, "config.json"), "{}");
        cli.Services = services => services.AddSingleton<IGenerateTestsUseCase>(gen);
        return cli;
    }

    /// <summary>Every stdout line parses as a JSON object with a kind <c>t</c>.</summary>
    private static List<JsonElement> Lines(CliRun run)
    {
        var lines = run.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
        Assert.All(lines, l => Assert.Equal(JsonValueKind.String, l.GetProperty("t").ValueKind));
        return lines;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GenSendsEventsAsksAndReadsTheAnswer(bool answer)
    {
        var gen = new FakeGen();
        using var cli = Cli(gen);

        var run = await cli.RunWithInputAsync($$"""{"t":"answer","id":1,"value":{{(answer ? "true" : "false")}}}""" + "\n", "gen", "Price", "--protocol", "jsonl");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(answer, gen.Answer);
        var lines = Lines(run);
        Assert.Equal("hello", lines[0].GetProperty("t").GetString());
        Assert.Equal("1.0", lines[0].GetProperty("protocol").GetString());

        var started = lines.Single(l => l.GetProperty("t").GetString() == "event" && l.GetProperty("type").GetString() == "RUN.Started");
        Assert.Equal("/runs/r1", started.GetProperty("data").GetProperty("run_dir").GetString());
        var planned = lines.FindIndex(l => l.GetProperty("t").GetString() == "event" && l.GetProperty("type").GetString() == "APPLY.Planned");
        var ask = lines.FindIndex(l => l.GetProperty("t").GetString() == "ask");
        Assert.True(planned >= 0 && planned < ask, run.Out);
        Assert.Equal(("confirm", 1, true), (lines[ask].GetProperty("kind").GetString(), lines[ask].GetProperty("id").GetInt32(), lines[ask].GetProperty("default").GetBoolean()));
        Assert.Equal("com.acme.Price", lines[planned].GetProperty("cut_fqn").GetString());

        var result = lines.Single(l => l.GetProperty("t").GetString() == "result").GetProperty("value");
        Assert.Equal("r1", result.GetProperty("run_id").GetString());
        Assert.Equal("", run.Error);
    }

    [Fact]
    public async Task AMissingAnswerTakesTheDefault()
    {
        var gen = new FakeGen();
        using var cli = Cli(gen);

        var run = await cli.RunWithInputAsync("", "gen", "Price", "--protocol", "jsonl");

        Assert.Equal(0, run.ExitCode);
        Assert.True(gen.Answer);
    }

    [Fact]
    public async Task YesAnswersWithoutAsking()
    {
        var gen = new FakeGen();
        using var cli = Cli(gen);

        var run = await cli.RunWithInputAsync("", "gen", "Price", "--protocol", "jsonl", "--yes");

        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain(Lines(run), l => l.GetProperty("t").GetString() == "ask");
    }

    [Fact]
    public async Task CancelOnStdinStopsTheRunLikeCtrlC()
    {
        var gen = new FakeGen(waitForCancel: true);
        using var cli = Cli(gen);
        var input = new LiveInput();
        using var output = new StringWriter();

        var running = cli.RunWithStreamsAsync(input, TextWriter.Synchronized(output), "gen", "Price", "--protocol", "jsonl");
        await gen.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        input.Write("""{"t":"cancel"}""");
        // The synchronized wrapper does not give the text back; the inner writer does.
        var run = await running.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken) with { Out = output.ToString() };
        input.End();

        Assert.Equal(ExitCodes.Cancelled, run.ExitCode);
        Assert.Contains(Lines(run), l => l.GetProperty("t").GetString() == "log" && l.GetProperty("level").GetString() == "warn" && l.GetProperty("text").GetString() == "Đã huỷ.");
        Assert.Null(gen.Answer);
    }

    [Fact]
    public async Task BadInputLinesAreSkippedWithoutEchoingThem()
    {
        var gen = new FakeGen();
        using var cli = Cli(gen);

        var run = await cli.RunWithInputAsync("sk-test-SECRET-123\n{\"t\":\"answer\",\"id\":1,\"value\":false}\n", "gen", "Price", "--protocol", "jsonl");

        Assert.Equal(0, run.ExitCode);
        Assert.False(gen.Answer);
        Assert.DoesNotContain("SECRET", run.All, StringComparison.Ordinal);
        Assert.Contains(Lines(run), l => l.GetProperty("t").GetString() == "log" && l.GetProperty("level").GetString() == "warn");
    }

    [Fact]
    public async Task SecretsSetAsksForAMaskedKey()
    {
        using var cli = new CliRunner();

        var run = await cli.RunWithInputAsync("""{"t":"answer","id":1,"value":"sk-test-SECRET-123"}""" + "\n", "secrets", "set", "teamo", "--protocol", "jsonl");

        Assert.Equal(0, run.ExitCode);
        var lines = Lines(run);
        var ask = lines.Single(l => l.GetProperty("t").GetString() == "ask");
        Assert.Equal("secret", ask.GetProperty("kind").GetString());
        Assert.DoesNotContain("SECRET", run.All, StringComparison.Ordinal);
        // The key is stored only in the secret store (a mode-600 file on Linux and macOS, DPAPI on Windows; P09 §4), never in a log.
        var secretsDir = Path.Combine(cli.Home, "secrets") + Path.DirectorySeparatorChar;
        Assert.DoesNotContain(cli.Files(), f => !f.Path.StartsWith(secretsDir, StringComparison.Ordinal) && f.Text.Contains("sk-test-SECRET-123", StringComparison.Ordinal));
        Assert.Equal("...-123", lines.Single(l => l.GetProperty("t").GetString() == "result").GetProperty("value").GetProperty("hint").GetString());
    }

    [Fact]
    public async Task ReadCommandsSendTheirResultObject()
    {
        using var cli = new CliRunner();

        var run = await cli.RunAsync("config", "path", "--protocol", "jsonl");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains(Lines(run), l => l.GetProperty("t").GetString() == "result");
    }

    [Fact]
    public async Task AParseErrorIsAProtocolLine()
    {
        using var cli = new CliRunner();

        var run = await cli.RunAsync("gen", "--rounds", "abc", "--protocol", "jsonl");

        Assert.Equal(ExitCodes.Usage, run.ExitCode);
        var error = Lines(run).Single(l => l.GetProperty("t").GetString() == "log");
        Assert.Equal("CLI_ARGS", error.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task OnlyJsonlIsAccepted()
    {
        using var cli = new CliRunner();

        var run = await cli.RunAsync("history", "--protocol", "xml");

        Assert.Equal(ExitCodes.Usage, run.ExitCode);
    }

    [Fact]
    public async Task TheOptionIsHiddenFromHelp()
    {
        using var cli = new CliRunner();

        var run = await cli.RunAsync("gen", "--help");

        Assert.DoesNotContain("--protocol", run.Out, StringComparison.Ordinal);
    }
}
