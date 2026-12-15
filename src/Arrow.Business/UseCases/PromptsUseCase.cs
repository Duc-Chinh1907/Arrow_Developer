using Arrow.Business.Generation;
using Arrow.Common.Config;
using Arrow.Common.Errors;
using Arrow.DataAccess.Config;
using Arrow.DataAccess.Storage;

namespace Arrow.Business.UseCases;

/// <summary>One prompt of <c>arrow prompts list</c>.</summary>
/// <param name="Id">Id, the name used by the other commands, e.g. <c>repair.user.level1</c>.</param>
/// <param name="Path">Path below <c>Prompts/</c>.</param>
/// <param name="Version">Version of the file in use.</param>
/// <param name="Custom">The file comes from <c>prompts.override_dir</c>.</param>
/// <param name="Placeholders">Placeholders of the file in use.</param>
/// <param name="Required">Placeholders an override must keep.</param>
public sealed record PromptInfo(string Id, string Path, string Version, bool Custom, IReadOnlyList<string> Placeholders, IReadOnlyList<string> Required);

/// <summary>The prompts in use.</summary>
/// <param name="OverrideDir"><c>prompts.override_dir</c>; null when not set.</param>
/// <param name="Origin">Where <paramref name="OverrideDir"/> is set.</param>
/// <param name="Prompts">Every prompt, in the order of <see cref="PromptTemplateStore.Required"/>.</param>
/// <param name="Warnings">Placeholders the custom prompts leave out.</param>
public sealed record PromptListing(string? OverrideDir, ConfigOrigin Origin, IReadOnlyList<PromptInfo> Prompts, IReadOnlyList<string> Warnings);

/// <summary>What <c>arrow prompts set</c> did.</summary>
/// <param name="Id">The prompt.</param>
/// <param name="File">The file written.</param>
/// <param name="OverrideDirSet">True when <c>prompts.override_dir</c> was not set and now points to <c>ARROW_HOME/prompts</c>.</param>
/// <param name="Warnings">Placeholders the new prompt leaves out.</param>
/// <param name="OverrideDir">The folder of custom prompts that now holds the file.</param>
public sealed record PromptSetResult(string Id, string File, bool OverrideDirSet, IReadOnlyList<string> Warnings, string OverrideDir);

/// <summary>What <c>arrow prompts export</c> did.</summary>
/// <param name="Written">Files written, relative to the folder.</param>
/// <param name="Skipped">Files that existed and were kept (without <c>--force</c>).</param>
public sealed record PromptExportResult(IReadOnlyList<string> Written, IReadOnlyList<string> Skipped);

/// <summary>What <c>arrow prompts reset</c> did.</summary>
/// <param name="Deleted">Files deleted from <c>ARROW_HOME/prompts</c>.</param>
/// <param name="Unset">True when <c>prompts.override_dir</c> was removed from the configuration.</param>
/// <param name="KeptFolder">A folder of the user that ARROW stopped using but did not touch; null otherwise.</param>
public sealed record PromptResetResult(IReadOnlyList<string> Deleted, bool Unset, string? KeptFolder);

/// <summary>
/// <c>arrow prompts list|show|export|set|reset</c> (P02 §3.6, Chính 15/12/2026): lets the user replace the prompts of ARROW with their own,
/// through <c>prompts.override_dir</c>. <c>set</c> writes into <c>ARROW_HOME/prompts</c> unless <c>prompts.override_dir</c> already
/// points to a folder. ARROW deletes files only in <c>ARROW_HOME/prompts</c>; a folder of the user is never changed by <c>reset</c>.
/// </summary>
public sealed class PromptsUseCase(IConfigStore config, ArrowHome home)
{
    private const string Key = "prompts.override_dir";

    private static readonly Dictionary<string, string?> NoOverrides = [];

    /// <summary>The folder that <c>set</c> fills when no <c>prompts.override_dir</c> is set.</summary>
    public string ManagedDir => Path.Combine(home.Root, "prompts");

    /// <summary>Every prompt in use; a broken custom prompt is <c>B2_TEMPLATE_INVALID</c>.</summary>
    public PromptListing List(string? projectRoot)
    {
        var (dir, origin) = OverrideDir(projectRoot);
        var store = new PromptTemplateStore(dir);
        var prompts = store.All().Select(t => new PromptInfo(
            t.Id, t.Path, t.Version, t.Overridden, t.Placeholders.Order().ToList(),
            PromptTemplateStore.RequiredPlaceholders.GetValueOrDefault(t.Path)?.Order().ToList() ?? [])).ToList();
        return new PromptListing(dir, origin, prompts, store.OverrideWarnings);
    }

    /// <summary>The file in use for <paramref name="name"/>, front matter included.</summary>
    public (PromptInfo Info, string Text) Show(string name, string? projectRoot)
    {
        var path = PathOf(name);
        var info = List(projectRoot).Prompts.First(p => p.Path == path);
        var (dir, _) = OverrideDir(projectRoot);
        var file = dir is null ? null : Path.Combine(dir, path.Replace('/', Path.DirectorySeparatorChar));
        return (info, info.Custom && file is not null ? File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal) : PromptTemplateStore.EmbeddedText(path));
    }

    /// <summary>Copies every prompt of ARROW into <paramref name="folder"/>, with the layout of <c>Prompts/</c>, as a start for custom prompts.</summary>
    public PromptExportResult Export(string folder, bool force)
    {
        var written = new List<string>();
        var skipped = new List<string>();
        foreach (var path in PromptTemplateStore.Required.Keys)
        {
            var target = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target) && !force)
            {
                skipped.Add(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, PromptTemplateStore.EmbeddedText(path));
            written.Add(path);
        }

        return new PromptExportResult(written, skipped);
    }

    /// <summary>
    /// Replaces the prompt <paramref name="name"/> with <paramref name="file"/> after checking it (<see cref="PromptTemplateStore.ParseOverride"/>);
    /// a file that fails is <c>B2_TEMPLATE_INVALID</c> and nothing changes. The file is written, with a front matter added when it has
    /// none, into <c>prompts.override_dir</c>, or into <see cref="ManagedDir"/>, which then becomes <c>prompts.override_dir</c> of the user.
    /// </summary>
    public PromptSetResult Set(string name, string file, string? projectRoot)
    {
        var path = PathOf(name);
        if (!File.Exists(file))
        {
            throw new ArrowException(ErrorCodes.CliArgs, $"Không thấy file {Path.GetFullPath(file)}.");
        }

        var embedded = new PromptTemplateStore().Get(path);
        var text = File.ReadAllText(file);
        var parsed = PromptTemplateStore.ParseOverride(path, text, embedded, out var warnings);
        var (dir, _) = OverrideDir(projectRoot);
        var setDir = dir is null;
        dir ??= ManagedDir;

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimStart('\uFEFF');
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            normalized = $"---\nid: {parsed.Id}\nversion: {parsed.Version}\nrole: {parsed.Role}\n"
                         + (parsed.Placeholders.Count > 0 ? $"placeholders: {string.Join(", ", parsed.Placeholders.Order())}\n" : "")
                         + "---\n" + normalized;
        }

        var target = Path.Combine(dir, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, normalized);
        if (setDir)
        {
            config.Set(ConfigScope.User, Key, dir, null);
        }

        // The new prompt is in place; another file of the folder may still be broken, which would stop the next gen.
        try
        {
            _ = new PromptTemplateStore(dir);
        }
        catch (ArrowException ex)
        {
            warnings = [.. warnings, $"Thư mục {dir} còn một prompt khác bị lỗi, arrow gen sẽ dừng cho tới khi sửa: {ex.Message}"];
        }

        return new PromptSetResult(parsed.Id, target, setDir, warnings, dir);
    }

    /// <summary>
    /// Goes back to the prompt of ARROW for <paramref name="name"/>, or for every prompt when it is null. Files are deleted only in
    /// <see cref="ManagedDir"/>. For every prompt, <c>prompts.override_dir</c> is also removed from the layer that sets it; a folder of the
    /// user is kept as it is. One prompt from a folder of the user cannot be reset: <c>CLI_ARGS</c>, the user deletes or renames it.
    /// </summary>
    public PromptResetResult Reset(string? name, string? projectRoot)
    {
        var (dir, origin) = OverrideDir(projectRoot);
        if (dir is null)
        {
            return new PromptResetResult([], false, null);
        }

        var managed = string.Equals(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(ManagedDir).TrimEnd(Path.DirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (name is not null)
        {
            var path = PathOf(name);
            var file = Path.Combine(dir, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file))
            {
                return new PromptResetResult([], false, null);
            }

            if (!managed)
            {
                throw new ArrowException(ErrorCodes.CliArgs,
                    $"{file} nằm trong thư mục riêng (prompts.override_dir = {dir}); ARROW không xoá file ở đó. Xoá hay đổi tên file đó để dùng lại prompt của ARROW.");
            }

            File.Delete(file);
            return new PromptResetResult([path], false, null);
        }

        var deleted = new List<string>();
        if (managed)
        {
            foreach (var path in PromptTemplateStore.Required.Keys)
            {
                var file = Path.Combine(dir, path.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(file))
                {
                    File.Delete(file);
                    deleted.Add(path);
                }
            }
        }

        var unset = origin switch
        {
            ConfigOrigin.User => config.Unset(ConfigScope.User, Key, null),
            ConfigOrigin.Project => config.Unset(ConfigScope.Project, Key, projectRoot),
            _ => false,
        };
        return new PromptResetResult(deleted, unset, managed ? null : dir);
    }

    private static string PathOf(string name) =>
        PromptTemplateStore.PathOf(name)
        ?? throw new ArrowException(ErrorCodes.CliArgs, $"Không có prompt {name}. Xem tên bằng arrow prompts list (ví dụ generation.user.project_aware, repair.user.level1).");

    private (string? Dir, ConfigOrigin Origin) OverrideDir(string? projectRoot)
    {
        var effective = config.Load(projectRoot, NoOverrides);
        var entry = effective.Entries.FirstOrDefault(e => e.Key == Key);
        var dir = effective.Config.Prompts.OverrideDir;
        return (string.IsNullOrWhiteSpace(dir) ? null : dir, entry?.Origin ?? ConfigOrigin.Default);
    }
}
