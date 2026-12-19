using System.CommandLine;
using System.Globalization;
using Arrow.Business;
using Arrow.Business.UseCases;
using Arrow.Cli.Prompts;
using Arrow.Cli.Protocol;
using Arrow.Cli.Rendering;
using Arrow.Common;
using Arrow.Common.Errors;

namespace Arrow.Cli.Commands;

/// <summary>
/// <c>arrow gen &lt;class…&gt; [--package &lt;pkg&gt;]</c> (P08 §2.2): blocks 1–4 for each class, at most <c>--jobs</c> at once,
/// then the question to write the files; <c>--resume</c> continues an interrupted run (P07 §5).
/// </summary>
internal static class GenCommand
{
    public static Command Build(CliApp app)
    {
        var classes = new Argument<string[]>("class") { Description = "Tên ngắn, FQN hoặc đường dẫn file .java", Arity = ArgumentArity.ZeroOrMore };
        var project = new Option<string?>("--project") { Description = "Thư mục project (mặc định: thư mục hiện tại)" };
        var repo = new Option<string?>("--repo") { Description = "URL https của repo GitHub" };
        var gitRef = new Option<string?>("--ref") { Description = "Nhánh, tag hoặc SHA đầy đủ của repo" };
        var model = new Option<string?>("--model") { Description = "Tên model trong llm.models (mặc định: llm.default_model)" };
        var rounds = new Option<int?>("--rounds") { Description = "Số vòng sửa tối đa, 1–12 (mặc định: repair.rounds)" };
        var noRepair = new Option<bool>("--no-repair") { Description = "Chỉ sinh và xác minh c0" };
        var noMetrics = new Option<bool>("--no-metrics") { Description = "Bỏ khối 4 (đo chất lượng)" };
        var freshBaseline = new Option<bool>("--fresh-baseline") { Description = "Đo baseline lại, không dùng kết quả đã lưu của lần chạy trước" };
        var noConfirmRegression = new Option<bool>("--no-confirm-regression") { Description = "Không xác nhận regression: test sẵn có fail ở bước 5 là regression ngay, không chạy riêng lại để loại test chập chờn" };
        var noPit = new Option<bool>("--no-pit") { Description = "Không đo mutation bằng PIT (bước đo lâu nhất); vẫn đo JaCoCo và tsDetect" };
        var dryRun = new Option<bool>("--dry-run") { Description = "Chạy đủ nhưng không ghi vào project" };
        var maxTokens = new Option<long?>("--max-tokens") { Description = "Ngân sách token của cả run" };
        var package = new Option<string?>("--package") { Description = "Mọi class cụ thể trong package này" };
        var jobs = new Option<int?>("--jobs") { Description = "Số class chạy song song, 1–8 (mặc định: run.jobs)" };
        var c0 = new Option<string?>("--c0") { Description = "Dùng bộ test có sẵn trong file .java này làm c0 thay vì gọi model sinh, rồi xác minh và sửa nó; chỉ với một class" };
        var c0Model = new Option<string?>("--c0-model") { Description = "Model đã viết bộ test của --c0 (nhãn tự do, ghi vào kết quả để so sánh)" };
        var c0State = new Option<string?>("--c0-state") { Description = "Trạng thái trước đây của bộ test --c0 (COMPILE, ASSERTION, …), chỉ để ghi lại" };
        var coverage = new Option<string?>("--coverage") { Description = "Tiêu chí phủ mà prompt yêu cầu model nhắm tới, cách nhau bằng dấu phẩy: statement, branch, condition, multiple, mcdc, path, loop, ep, bva, hoặc all (mặc định: không yêu cầu)" };
        var resume = new Option<string?>("--resume") { Description = "Chạy tiếp một run bị ngắt (id hoặc tiền tố của id)" };
        var command = new Command("gen", "Sinh unit test cho một hoặc nhiều class, xác minh trên build thật, sửa tự động, đo chất lượng, rồi hỏi ghi file")
        {
            classes, project, repo, gitRef, package, model, rounds, noRepair, noMetrics, noPit, freshBaseline, noConfirmRegression, dryRun, jobs, maxTokens, resume, c0, c0Model, c0State, coverage,
        };
        command.SetAction((parse, ct) => app.Execute(parse, ct, (context, token) =>
        {
            var options = new GenerateOptions(parse.GetValue(model), parse.GetValue(rounds), parse.GetValue(noRepair), parse.GetValue(noMetrics),
                context.Globals.Yes, parse.GetValue(dryRun), parse.GetValue(maxTokens), parse.GetValue(jobs), parse.GetValue(resume), parse.GetValue(noPit), parse.GetValue(freshBaseline), parse.GetValue(noConfirmRegression),
                parse.GetValue(c0) is { } c0Path ? Path.GetFullPath(c0Path, context.Console.CurrentDirectory) : null, parse.GetValue(c0Model), parse.GetValue(c0State), parse.GetValue(coverage));
            // A pasted list may carry spaces or a "\r" at the end of a name (GĐ7).
            var names = (parse.GetValue(classes) ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).ToArray();
            return RunAsync(context, names, parse.GetValue(package), parse.GetValue(project), parse.GetValue(repo), parse.GetValue(gitRef), options,
                parse.Tokens.Select(t => t.Value).ToList(), token);
        }));
        return command;
    }

    private static async Task<int> RunAsync(
        CommandContext context, string[] classes, string? package, string? project, string? repo, string? gitRef, GenerateOptions options, IReadOnlyList<string> tokens, CancellationToken ct)
    {
        static void Usage(string detail) =>
            throw new ArrowException(ErrorCodes.CliArgs, detail, new Dictionary<string, string> { ["help_command"] = "arrow gen --help" });
        if (repo is not null && project is not null)
        {
            Usage("--repo và --project không dùng cùng nhau.");
        }

        if (gitRef is not null && repo is null)
        {
            Usage("--ref chỉ dùng cùng --repo.");
        }

        if (classes.Length == 0 && package is null && options.ResumeRunId is null)
        {
            Usage("Cần ít nhất một class, hoặc --package.");
        }

        if (await SetupCommand.OfferFirstRunAsync(context, ct).ConfigureAwait(false) is { } setup && setup != ExitCodes.Ok)
        {
            return setup;
        }

        var request = repo is not null
            ? new GenerateRequest(ProjectSourceKind.GitRepository, repo, gitRef, classes, package, options)
            : new GenerateRequest(ProjectSourceKind.LocalDirectory, Path.GetFullPath(project ?? ".", context.Console.CurrentDirectory), null, classes, package, options);
        var command = new List<string> { "gen" };
        command.AddRange(tokens.Where(t => t != "gen"));

        GenerateResult result;
        if (context.Globals.Protocol)
        {
            // The extension gets every event and answers the questions itself (P12 §3).
            result = await context.Get<IGenerateTestsUseCase>().RunAsync(
                request,
                command,
                repo is null ? request.Location : context.ProjectRoot,
                new ProtocolEventSink(context.Get<ProtocolChannel>()),
                context.Get<IConfirmation>(),
                ct).ConfigureAwait(false);
        }
        else
        {
            await using var printer = new GenEventPrinter(context.Renderer, context.Globals.Verbose);
            result = await context.Get<IGenerateTestsUseCase>().RunAsync(
                request,
                command,
                repo is null ? request.Location : context.ProjectRoot,
                printer,
                new SettlingConfirmation(context.Get<IConfirmation>(), printer),
                ct).ConfigureAwait(false);
        }

        context.Renderer.Json(new { run_id = result.RunId, run_dir = result.RunDir, status = result.Status, exit_code = result.ExitCode, targets = result.Targets, totals = result.Totals, warnings = result.Warnings });
        if (!context.Renderer.IsStructured())
        {
            Print(context.Renderer, result);
        }
        else
        {
            foreach (var error in result.Targets.Select(t => t.Error).OfType<ErrorInfo>())
            {
                context.Renderer.Fail($"{error.Code} · {error.Message}", error.Hint);
            }
        }

        return result.ExitCode;
    }

    /// <summary>The "Ghi file" column of the summary table.</summary>
    internal static string DecisionText(ApplyDecision decision) => decision switch
    {
        ApplyDecision.Written => "đã ghi",
        ApplyDecision.Declined => "không ghi (đã chọn)",
        ApplyDecision.NotValid => "-",
        ApplyDecision.RemoteProject => "chỉ trong runs/",
        ApplyDecision.DryRun => "dry-run",
        ApplyDecision.SkippedNonInteractive => "chưa ghi (cần --yes)",
        ApplyDecision.Blocked => "bị chặn",
        _ => decision.ToString(),
    };

    private static string Percent(double? ratio) => ratio is { } r ? (r * 100).ToString("0", CultureInfo.InvariantCulture) + "%" : "-";

    private static void Print(IRenderer renderer, GenerateResult result)
    {
        foreach (var warning in result.Warnings.Distinct(StringComparer.Ordinal))
        {
            renderer.Warn(warning);
        }

        foreach (var target in result.Targets)
        {
            if (target.Error is { } error)
            {
                var log = error.Log is null ? null : Path.Combine(result.RunDir, "targets", target.CutFqn, error.Log.Replace('/', Path.DirectorySeparatorChar));
                renderer.Error(error with { Log = log });
            }

            var rounds = target.RoundsRun == 0 ? "" : $" · {target.RoundsRun} vòng sửa";
            var line = $"{target.CutFqn}: {target.Result.ToString().ToUpperInvariant()}{rounds}"
                       + (target.StopReason is { } stop ? $" (dừng: {stop.ToString().ToLowerInvariant()})" : "");
            if (target.Result == TargetOutcome.Valid)
            {
                renderer.Ok(line);
            }
            else
            {
                renderer.Fail(line, target.Result is TargetOutcome.Compile or TargetOutcome.Unknown or TargetOutcome.Discovery or TargetOutcome.Runtime or TargetOutcome.Assertion or TargetOutcome.Regression
                    ? $"Thử tăng --rounds, đổi model, hoặc xem các vòng trong {Path.Combine(result.RunDir, "targets", target.CutFqn, "block3")}"
                    : null);
            }

            if (target.Metrics is { } q)
            {
                renderer.Line($"Chất lượng: line {Percent(q.Line)} · branch {Percent(q.Branch)} · method {Percent(q.Method)} · mutation {Percent(q.Mutation)}"
                    + $" · test strength {Percent(q.TestStrength)} · smell {(q.SmellDensity is { } d ? d.ToString("0.00", CultureInfo.InvariantCulture) : "-")}");
            }

            switch (target.Apply?.Decision)
            {
                case ApplyDecision.Written:
                    renderer.Ok($"Đã ghi {target.Apply.Path}. Gợi ý: git add {target.Apply.Path}");
                    break;
                case ApplyDecision.DryRun:
                    renderer.Line($"--dry-run: không ghi {target.Apply.Path}; bản test ở {Path.Combine(result.RunDir, "targets", target.CutFqn, "block3", "final.java")}");
                    break;
                case ApplyDecision.RemoteProject:
                case ApplyDecision.Declined:
                case ApplyDecision.SkippedNonInteractive:
                    renderer.Line($"Không ghi vào project; bản test ở {Path.Combine(result.RunDir, "targets", target.CutFqn, "block3", "final.java")}");
                    break;
            }
        }

        if (result.Targets.Count > 1)
        {
            renderer.Table(
                ["Class", "Kết quả", "Vòng", "Line", "Branch", "Mutation", "Smell", "Ghi file"],
                result.Targets.Select(t => (IReadOnlyList<string>)
                [
                    t.CutFqn[(t.CutFqn.LastIndexOf('.') + 1)..],
                    t.Result.ToString().ToUpperInvariant(),
                    t.RoundsRun.ToString(CultureInfo.InvariantCulture),
                    Percent(t.Metrics?.Line),
                    Percent(t.Metrics?.Branch),
                    Percent(t.Metrics?.Mutation),
                    t.Metrics?.SmellDensity is { } density ? density.ToString("0.00", CultureInfo.InvariantCulture) : "-",
                    t.Apply?.Decision is { } decision ? DecisionText(decision) : "-",
                ]).ToList());
            renderer.Line($"{result.Targets.Count(t => t.Result == TargetOutcome.Valid)}/{result.Targets.Count} class VALID");
        }

        var totals = result.Totals;
        var cost = totals.CostUsd is { } usd ? " · " + usd.ToString("0.####", CultureInfo.InvariantCulture) + " USD" : "";
        var seconds = result.Targets.Sum(t => t.Seconds.Total);
        renderer.Line($"Tổng: {seconds.ToString("0.0", CultureInfo.InvariantCulture)} s · {totals.LlmCalls} lượt gọi model · {(totals.TokensIn + totals.TokensOut) / 1000.0:0.0}k token{cost}");
        renderer.Line("Kết quả lưu ở " + result.RunDir);
    }
}
