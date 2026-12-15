namespace Arrow.Cli.Tests;

/// <summary><c>arrow prompts list|show|export|set|reset</c> (P02 §3.6, Chính 15/12/2026) on a temporary <c>ARROW_HOME</c>.</summary>
public sealed class PromptsCommandTests : IDisposable
{
    private readonly CliRunner _cli = new();

    public void Dispose() => _cli.Dispose();

    private string Write(string name, string text)
    {
        var file = Path.Combine(_cli.Home, "mine", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private string Managed(string path) => Path.Combine(_cli.Home, "prompts", path.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task ListShowsThePromptsOfArrowAndTheRequiredPlaceholders()
    {
        var list = await _cli.RunAsync("prompts", "list", "--plain");
        Assert.True(list.ExitCode == 0, list.All);
        Assert.Contains("generation.user.project_aware", list.Out, StringComparison.Ordinal);
        Assert.Contains("cut_source*", list.Out, StringComparison.Ordinal);
        Assert.Contains("coverage.mcdc", list.Out, StringComparison.Ordinal);
        Assert.Contains("Đang dùng toàn bộ prompt của ARROW", list.Out, StringComparison.Ordinal);

        var show = await _cli.RunAsync("prompts", "show", "repair.user.level1", "--plain");
        Assert.Contains("# repair.user.level1 (ARROW, v2-draft1)", show.Out, StringComparison.Ordinal);
        Assert.Contains("{{error_block}}", show.Out, StringComparison.Ordinal);

        var unknown = await _cli.RunAsync("prompts", "show", "repair.level9", "--plain");
        Assert.NotEqual(0, unknown.ExitCode);
        Assert.Contains("Không có prompt repair.level9", unknown.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportCopiesEveryPromptAndKeepsExistingFiles()
    {
        var folder = Path.Combine(_cli.Home, "exported");
        var first = await _cli.RunAsync("prompts", "export", folder, "--plain");
        Assert.True(first.ExitCode == 0, first.All);
        Assert.Contains("Đã chép 21 prompt", first.Out, StringComparison.Ordinal);
        Assert.StartsWith("---\nid: coverage.bva\n", File.ReadAllText(Path.Combine(folder, "coverage", "bva.md")), StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(folder, "repair", "system.md"), "mine");
        var second = await _cli.RunAsync("prompts", "export", folder, "--plain");
        Assert.Contains("Giữ 21 file đã có", second.Out, StringComparison.Ordinal);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(folder, "repair", "system.md")));
    }

    // A prompt without a required placeholder is refused and nothing changes.
    [Fact]
    public async Task SetRefusesAPromptWithoutARequiredPlaceholder()
    {
        var file = Write("gen.md", "Write tests for {{cut_fqn}}.\n");
        var set = await _cli.RunAsync("prompts", "set", "generation.user.project_aware", file, "--plain");
        Assert.NotEqual(0, set.ExitCode);
        Assert.Contains("B2_TEMPLATE_INVALID", set.All, StringComparison.Ordinal);
        Assert.Contains("thiếu placeholder bắt buộc {{cut_source}} = mã nguồn class cần test", set.All, StringComparison.Ordinal);
        Assert.False(File.Exists(Managed("generation/user/project_aware.md")));
        Assert.DoesNotContain("override_dir", File.Exists(Path.Combine(_cli.Home, "config.json")) ? File.ReadAllText(Path.Combine(_cli.Home, "config.json")) : "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetUsesAPromptThenResetGoesBackToArrow()
    {
        var file = Write("gen.md", "Write JUnit tests for this class:\n{{cut_source}}\n");
        var set = await _cli.RunAsync("prompts", "set", "generation.user.project_aware", file, "--plain");
        Assert.True(set.ExitCode == 0, set.All);
        Assert.Contains("generation.user.project_aware: dùng prompt riêng", set.Out, StringComparison.Ordinal);
        Assert.Contains("Đã đặt prompts.override_dir = " + Path.Combine(_cli.Home, "prompts"), set.Out, StringComparison.Ordinal);
        Assert.Contains("không dùng {{repository_configuration}}", set.Out, StringComparison.Ordinal);
        Assert.StartsWith("---\nid: generation.user.project_aware\nversion: user\nrole: user\nplaceholders: cut_source\n---\n",
            File.ReadAllText(Managed("generation/user/project_aware.md")), StringComparison.Ordinal);

        var list = await _cli.RunAsync("prompts", "list", "--plain");
        Assert.Matches(@"generation\.user\.project_aware\s+riêng\s+user", list.Out);
        var show = await _cli.RunAsync("prompts", "show", "generation/user/project_aware.md", "--plain");
        Assert.Contains("Write JUnit tests for this class:", show.Out, StringComparison.Ordinal);

        // A second prompt goes into the same folder.
        Assert.Equal(0, (await _cli.RunAsync("prompts", "set", "repair.system", Write("repair.md", "Fix the test.\n"), "--plain")).ExitCode);

        var one = await _cli.RunAsync("prompts", "reset", "repair.system", "--plain");
        Assert.Contains("repair.system: dùng lại prompt của ARROW.", one.Out, StringComparison.Ordinal);
        Assert.False(File.Exists(Managed("repair/system.md")));
        Assert.True(File.Exists(Managed("generation/user/project_aware.md")));

        var all = await _cli.RunAsync("prompts", "reset", "--plain");
        Assert.Contains("Dùng lại toàn bộ prompt của ARROW.", all.Out, StringComparison.Ordinal);
        Assert.False(File.Exists(Managed("generation/user/project_aware.md")));
        Assert.DoesNotContain("override_dir", File.ReadAllText(Path.Combine(_cli.Home, "config.json")), StringComparison.Ordinal);
        Assert.Contains("Đang dùng toàn bộ prompt của ARROW", (await _cli.RunAsync("prompts", "list", "--plain")).Out, StringComparison.Ordinal);
    }

    // Another broken file of the folder does not undo the prompt just set; it is named, since it would stop the next gen.
    [Fact]
    public async Task SetWarnsAboutAnotherBrokenPrompt()
    {
        Assert.Equal(0, (await _cli.RunAsync("prompts", "set", "repair.system", Write("repair.md", "Fix the test.\n"), "--plain")).ExitCode);
        File.WriteAllText(Managed("repair/system.md"), "{{nope}}\n");

        var set = await _cli.RunAsync("prompts", "set", "generation.user.default", Write("gen.md", "{{cut_source}}\n"), "--plain");
        Assert.True(set.ExitCode == 0, set.All);
        Assert.True(File.Exists(Managed("generation/user/default.md")));
        Assert.Contains("còn một prompt khác bị lỗi", set.Out, StringComparison.Ordinal);
        Assert.Contains("repair/system.md (ghi đè): placeholder lạ {{nope}}", set.Out, StringComparison.Ordinal);
    }

    // A folder of the user set by hand: ARROW writes into it with set, but reset never deletes its files.
    [Fact]
    public async Task ResetKeepsAFolderOfTheUser()
    {
        var own = Path.Combine(_cli.Home, "own");
        var file = Path.Combine(own, "repair", "system.md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "My repair prompt.\n");
        Assert.Equal(0, (await _cli.RunAsync("config", "set", "prompts.override_dir", own)).ExitCode);

        var one = await _cli.RunAsync("prompts", "reset", "repair.system", "--plain");
        Assert.NotEqual(0, one.ExitCode);
        Assert.Contains("ARROW không xoá file ở đó", one.All, StringComparison.Ordinal);

        var all = await _cli.RunAsync("prompts", "reset", "--plain");
        Assert.Contains($"Thư mục {own} được giữ nguyên.", all.Out, StringComparison.Ordinal);
        Assert.True(File.Exists(file));
        Assert.DoesNotContain("override_dir", File.ReadAllText(Path.Combine(_cli.Home, "config.json")), StringComparison.Ordinal);
    }
}
