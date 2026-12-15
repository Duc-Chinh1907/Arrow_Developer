using System.CommandLine;
using Arrow.Business.UseCases;
using Arrow.Cli.Rendering;

namespace Arrow.Cli.Commands;

/// <summary><c>arrow prompts list|show|export|set|reset</c>: replace the prompts of ARROW with the user's own (P02 §3.6).</summary>
internal static class PromptsCommand
{
    public static Command Build(CliApp app)
    {
        var command = new Command("prompts", "Xem prompt ARROW gửi cho model, và thay bằng prompt riêng");

        var list = new Command("list", "Liệt kê các prompt, nguồn (ARROW hay riêng) và placeholder");
        list.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(List(context))));

        var showName = new Argument<string>("tên") { Description = "Id của prompt, ví dụ generation.user.project_aware" };
        var show = new Command("show", "In nội dung prompt đang dùng") { showName };
        show.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(Show(context, parse.GetValue(showName)!))));

        var folder = new Argument<string>("thư mục") { Description = "Thư mục nhận các file prompt" };
        var force = new Option<bool>("--force") { Description = "Ghi đè file đã có trong thư mục" };
        var export = new Command("export", "Chép mọi prompt của ARROW ra một thư mục để sửa") { folder, force };
        export.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(Export(context, parse.GetValue(folder)!, parse.GetValue(force)))));

        var setName = new Argument<string>("tên") { Description = "Id của prompt cần thay, ví dụ generation.system.zero_shot_project_aware" };
        var file = new Argument<string>("file") { Description = "File .md chứa prompt mới (phần đầu --- … --- có thể bỏ)" };
        var set = new Command("set", "Thay một prompt của ARROW bằng file riêng, sau khi kiểm tra placeholder") { setName, file };
        set.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(Set(context, parse.GetValue(setName)!, parse.GetValue(file)!))));

        var resetName = new Argument<string?>("tên") { Description = "Id của prompt (mặc định: mọi prompt)", Arity = ArgumentArity.ZeroOrOne };
        var reset = new Command("reset", "Dùng lại prompt của ARROW") { resetName };
        reset.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(Reset(context, parse.GetValue(resetName)))));

        command.Subcommands.Add(list);
        command.Subcommands.Add(show);
        command.Subcommands.Add(export);
        command.Subcommands.Add(set);
        command.Subcommands.Add(reset);
        command.SetAction((parse, ct) => app.Execute(parse, ct, (context, _) => Task.FromResult(List(context))));
        return command;
    }

    private static int List(CommandContext context)
    {
        var listing = context.Get<PromptsUseCase>().List(context.ProjectRoot);
        context.Renderer.Json(new { override_dir = listing.OverrideDir, origin = listing.Origin, prompts = listing.Prompts, warnings = listing.Warnings });
        if (context.Renderer.Mode == RenderMode.Json)
        {
            return ExitCodes.Ok;
        }

        context.Renderer.Table(
            ["Prompt", "Nguồn", "Phiên bản", "Placeholder (* bắt buộc khi thay)"],
            listing.Prompts.Select(p => (IReadOnlyList<string>)[
                p.Id, p.Custom ? "riêng" : "ARROW", p.Version,
                p.Placeholders.Count == 0 ? "-" : string.Join(", ", p.Placeholders.Select(x => p.Required.Contains(x) ? x + "*" : x))]).ToList());
        context.Renderer.Line(listing.OverrideDir is null
            ? "Đang dùng toàn bộ prompt của ARROW. Thay một prompt: arrow prompts set <tên> <file.md>"
            : $"prompts.override_dir = {listing.OverrideDir} ({listing.Origin.ToString().ToLowerInvariant()})");
        foreach (var warning in listing.Warnings)
        {
            context.Renderer.Warn(warning);
        }

        return ExitCodes.Ok;
    }

    private static int Show(CommandContext context, string name)
    {
        var (info, text) = context.Get<PromptsUseCase>().Show(name, context.ProjectRoot);
        context.Renderer.Json(new { prompt = info, text });
        if (context.Renderer.Mode != RenderMode.Json)
        {
            context.Renderer.Line($"# {info.Id} ({(info.Custom ? "riêng" : "ARROW")}, {info.Version})");
            context.Renderer.Line(text.TrimEnd('\n'));
        }

        return ExitCodes.Ok;
    }

    private static int Export(CommandContext context, string folder, bool force)
    {
        var full = Path.GetFullPath(folder, context.Console.CurrentDirectory);
        var result = context.Get<PromptsUseCase>().Export(full, force);
        context.Renderer.Json(new { folder = full, written = result.Written, skipped = result.Skipped });
        context.Renderer.Ok($"Đã chép {result.Written.Count} prompt vào {full}");
        if (result.Skipped.Count > 0)
        {
            context.Renderer.Warn($"Giữ {result.Skipped.Count} file đã có (dùng --force để ghi đè): {string.Join(", ", result.Skipped)}");
        }

        context.Renderer.Line("Sửa file cần thay rồi chạy: arrow prompts set <tên> <file.md>, hoặc arrow config set prompts.override_dir " + full);
        return ExitCodes.Ok;
    }

    private static int Set(CommandContext context, string name, string file)
    {
        var result = context.Get<PromptsUseCase>().Set(name, Path.GetFullPath(file, context.Console.CurrentDirectory), context.ProjectRoot);
        context.Renderer.Json(new { id = result.Id, file = result.File, override_dir_set = result.OverrideDirSet, warnings = result.Warnings });
        context.Renderer.Ok($"{result.Id}: dùng prompt riêng {result.File}");
        if (result.OverrideDirSet)
        {
            context.Renderer.Line($"Đã đặt prompts.override_dir = {result.OverrideDir}");
        }

        foreach (var warning in result.Warnings)
        {
            context.Renderer.Warn(warning);
        }

        return ExitCodes.Ok;
    }

    private static int Reset(CommandContext context, string? name)
    {
        var result = context.Get<PromptsUseCase>().Reset(name, context.ProjectRoot);
        context.Renderer.Json(new { deleted = result.Deleted, unset = result.Unset, kept_folder = result.KeptFolder });
        if (result.Deleted.Count == 0 && !result.Unset)
        {
            context.Renderer.Line(name is null ? "Đang dùng prompt của ARROW, không có gì để đặt lại." : $"{name}: đang dùng prompt của ARROW.");
            return ExitCodes.Ok;
        }

        context.Renderer.Ok(name is null ? "Dùng lại toàn bộ prompt của ARROW." : $"{name}: dùng lại prompt của ARROW.");
        if (result.KeptFolder is { } kept)
        {
            context.Renderer.Line($"Thư mục {kept} được giữ nguyên.");
        }

        return ExitCodes.Ok;
    }
}
