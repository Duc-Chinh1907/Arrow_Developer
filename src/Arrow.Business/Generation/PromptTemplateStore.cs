using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Arrow.Common.Errors;

namespace Arrow.Business.Generation;

/// <summary>A prompt template after loading (P02 §3.1). The front matter is removed from <see cref="Body"/>.</summary>
/// <param name="Path">Path below <c>Prompts/</c> with <c>/</c>, e.g. <c>repair/user/level1.md</c>.</param>
/// <param name="Id">Id from the front matter.</param>
/// <param name="Version">Version from the front matter.</param>
/// <param name="Role"><c>system</c>, <c>user</c> or <c>data</c>.</param>
/// <param name="Placeholders">Names declared in the front matter, which equal the <c>{{…}}</c> of the body.</param>
/// <param name="Body">The content of the message, with LF line endings.</param>
/// <param name="Sha256">sha256 of the whole file (front matter included) with LF line endings, in hex: the value of <c>prompts_sha256</c>.</param>
/// <param name="Overridden">The file comes from <c>prompts.override_dir</c>.</param>
public sealed record PromptTemplate(string Path, string Id, string Version, string Role, IReadOnlySet<string> Placeholders, string Body, string Sha256, bool Overridden);

/// <summary>The templates of block 2 (P02 §8).</summary>
public interface IPromptTemplateStore
{
    /// <summary>The template at <paramref name="path"/>, e.g. <c>generation/user/project_aware.md</c>.</summary>
    PromptTemplate Get(string path);

    /// <summary>Every template of <see cref="PromptTemplateStore.Required"/>.</summary>
    IReadOnlyList<PromptTemplate> All();

    /// <summary>Paths of the files taken from <c>prompts.override_dir</c>, for the warning <c>[!] Dùng template tuỳ chỉnh</c>.</summary>
    IReadOnlyList<string> OverriddenFiles { get; }
}

/// <summary>
/// Loads the embedded templates and, when <c>prompts.override_dir</c> is set, the files that replace them (P02 §3.1, §3.6). Every file
/// is checked at load time, before any run starts, and a file that fails is <c>B2_TEMPLATE_INVALID</c>:
/// - an embedded file must have a front matter whose <c>placeholders</c> equal the <c>{{…}}</c> of its body, and the <c>id</c> of its path;
/// - an override (<see cref="ParseOverride"/>) may omit the front matter; it must keep the placeholders of
///   <see cref="RequiredPlaceholders"/> and use no placeholder the embedded file does not have. Leaving out another one is a warning
///   (<see cref="OverrideWarnings"/>).
/// </summary>
public sealed partial class PromptTemplateStore : IPromptTemplateStore
{
    /// <summary>The files of block 2 and the <c>id</c> each must have.</summary>
    public static IReadOnlyDictionary<string, string> Required { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["generation/system/zero_shot_project_aware.md"] = "generation.system.zero_shot_project_aware",
        ["generation/user/project_aware.md"] = "generation.user.project_aware",
        ["generation/system/zero_shot.md"] = "generation.system.zero_shot",
        ["generation/system/few_shot.md"] = "generation.system.few_shot",
        ["generation/user/default.md"] = "generation.user.default",
        ["repair/system.md"] = "repair.system",
        ["repair/user/level1.md"] = "repair.user.level1",
        ["repair/user/level2.md"] = "repair.user.level2",
        ["repair/user/level3.md"] = "repair.user.level3",
        ["repair/failure_summaries.md"] = "repair.failure_summaries",
        ["coverage/_common.md"] = "coverage.common",
        ["coverage/_repair.md"] = "coverage.repair",
        ["coverage/statement.md"] = "coverage.statement",
        ["coverage/branch.md"] = "coverage.branch",
        ["coverage/condition.md"] = "coverage.condition",
        ["coverage/multiple.md"] = "coverage.multiple",
        ["coverage/mcdc.md"] = "coverage.mcdc",
        ["coverage/path.md"] = "coverage.path",
        ["coverage/loop.md"] = "coverage.loop",
        ["coverage/ep.md"] = "coverage.ep",
        ["coverage/bva.md"] = "coverage.bva",
    };

    /// <summary>
    /// Placeholders an override must keep (Chính, 15/12/2026): without them the model does not see the class, the failing test or its
    /// error. The others may be left out with a warning; the class and package names are set again by the normalisation (P02 §5).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> RequiredPlaceholders { get; } = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        ["generation/user/project_aware.md"] = new HashSet<string>(["cut_source"], StringComparer.Ordinal),
        ["generation/user/default.md"] = new HashSet<string>(["cut_source"], StringComparer.Ordinal),
        ["repair/user/level1.md"] = new HashSet<string>(["cut_source", "test_source", "error_block"], StringComparer.Ordinal),
        ["repair/user/level2.md"] = new HashSet<string>(["cut_source", "test_source", "error_block"], StringComparer.Ordinal),
        ["repair/user/level3.md"] = new HashSet<string>(["cut_source", "test_source", "error_block"], StringComparer.Ordinal),
        ["coverage/_repair.md"] = new HashSet<string>(["coverage_criteria"], StringComparer.Ordinal),
    };

    /// <summary>What each placeholder holds, for the messages about overrides.</summary>
    public static IReadOnlyDictionary<string, string> PlaceholderMeaning { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cut_fqn"] = "tên đầy đủ của class cần test",
        ["cut_path"] = "đường dẫn file của class cần test",
        ["cut_source"] = "mã nguồn class cần test",
        ["test_package"] = "package của lớp test",
        ["test_class_name"] = "tên lớp test",
        ["repository_configuration"] = "cấu hình project: Java, test framework, thư viện, đường dẫn",
        ["failure_summary"] = "câu mô tả loại lỗi của bộ test",
        ["error_block"] = "lỗi biên dịch hoặc lỗi chạy cần sửa",
        ["test_source"] = "mã bộ test đang lỗi",
        ["extra_context"] = "thông tin bổ sung về API và method liên quan",
        ["failed_attempts"] = "các lần sửa trước đã thất bại",
        ["failing_methods"] = "các test method cần viết lại",
        ["coverage_criteria"] = "các tiêu chí phủ đã chọn",
    };

    private const string ResourcePrefix = "Arrow.Business.Prompts.";

    private readonly Dictionary<string, PromptTemplate> _templates = new(StringComparer.Ordinal);

    /// <param name="overrideDir">Folder with the same layout as <c>Prompts/</c>; null or a missing folder means no override.</param>
    public PromptTemplateStore(string? overrideDir = null)
    {
        foreach (var (path, id) in Required)
        {
            _templates[path] = Parse(path, ReadEmbedded(path), id, overridden: false);
        }

        var overridden = new List<string>();
        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            if (!Directory.Exists(overrideDir))
            {
                throw Invalid($"prompts.override_dir không có: {overrideDir}");
            }

            foreach (var (path, id) in Required)
            {
                var file = System.IO.Path.Combine(overrideDir, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
                if (!File.Exists(file))
                {
                    continue;
                }

                _templates[path] = ParseOverride(path, File.ReadAllText(file), _templates[path], out var fileWarnings);
                warnings.AddRange(fileWarnings);
                overridden.Add(path);
            }
        }

        OverriddenFiles = overridden;
        OverrideWarnings = warnings;
    }

    public IReadOnlyList<string> OverriddenFiles { get; }

    /// <summary>Placeholders the overrides leave out (not required ones), one line each.</summary>
    public IReadOnlyList<string> OverrideWarnings { get; }

    /// <summary>The path of a template named by its <c>id</c> (<c>repair.user.level1</c>) or its path (<c>repair/user/level1.md</c>); null when none.</summary>
    public static string? PathOf(string name)
    {
        var trimmed = name.Trim().Replace('\\', '/');
        return Required.FirstOrDefault(r => r.Value == trimmed || r.Key == trimmed || r.Key == trimmed + ".md").Key;
    }

    /// <summary>The embedded file of <paramref name="path"/> as it is, front matter included (for <c>arrow prompts export</c>).</summary>
    public static string EmbeddedText(string path) => ReadEmbedded(path).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A file that replaces <paramref name="embedded"/> (P02 §3.6). The front matter may be left out: the <c>id</c> is then the one of the
    /// path, the version <c>user</c> and the placeholders those of the body. A front matter that is given must have the right <c>id</c>,
    /// and its <c>placeholders</c>, if listed, must equal the body. The body must keep <see cref="RequiredPlaceholders"/> and may use only
    /// placeholders of <paramref name="embedded"/>; the others it leaves out are returned as <paramref name="warnings"/>.
    /// </summary>
    public static PromptTemplate ParseOverride(string path, string fileText, PromptTemplate embedded, out IReadOnlyList<string> warnings)
    {
        var text = fileText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var withHeader = text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---\n", 3, StringComparison.Ordinal) > 0;
        if (!withHeader)
        {
            var used = UsedPlaceholders(text);
            text = $"---\nid: {embedded.Id}\nversion: user\nrole: {embedded.Role}\n" + (used.Count > 0 ? $"placeholders: {string.Join(", ", used.Order())}\n" : "") + "---\n" + text;
        }
        else if (!HeaderLines(text).ContainsKey("placeholders"))
        {
            var used = UsedPlaceholders(text[(text.IndexOf("\n---\n", 3, StringComparison.Ordinal) + 5)..]);
            if (used.Count > 0)
            {
                text = "---\n" + $"placeholders: {string.Join(", ", used.Order())}\n" + text[4..];
            }
        }

        var custom = Parse(path, text, embedded.Id, overridden: true);
        var unknown = custom.Placeholders.Except(embedded.Placeholders).Order().ToList();
        if (unknown.Count > 0)
        {
            throw Invalid($"{path} (ghi đè): placeholder lạ {Names(unknown.Select(u => "{{" + u + "}}"))}. Placeholder dùng được: {Names(embedded.Placeholders.Order().Select(u => "{{" + u + "}}"))}.");
        }

        var missing = RequiredPlaceholders.GetValueOrDefault(path, new HashSet<string>()).Except(custom.Placeholders).Order().ToList();
        if (missing.Count > 0)
        {
            throw Invalid($"{path} (ghi đè): thiếu placeholder bắt buộc " + string.Join("; ", missing.Select(m => "{{" + m + "}} = " + PlaceholderMeaning.GetValueOrDefault(m, m)))
                          + ". Thiếu nó model không có dữ liệu để làm việc; thêm placeholder vào chỗ muốn đặt dữ liệu.");
        }

        if (path == "repair/failure_summaries.md")
        {
            var states = new[] { "COMPILE", "UNKNOWN", "DISCOVERY", "RUNTIME", "ASSERTION", "REGRESSION" };
            var absent = states.Where(s => !custom.Body.Split('\n').Any(l => l.StartsWith(s + ":", StringComparison.Ordinal))).ToList();
            if (absent.Count > 0)
            {
                throw Invalid($"{path} (ghi đè): thiếu câu cho trạng thái {string.Join(", ", absent)} (mỗi dòng dạng TRẠNG_THÁI: câu).");
            }
        }

        warnings = embedded.Placeholders.Except(custom.Placeholders).Order()
            .Select(o => $"Prompt riêng {path} không dùng {{{{{o}}}}} ({PlaceholderMeaning.GetValueOrDefault(o, o)}): model không nhận được thông tin này.")
            .ToList();
        return custom;
    }

    private static Dictionary<string, string> HeaderLines(string text)
    {
        var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
        var header = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text[4..end].Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                header[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        return header;
    }

    public PromptTemplate Get(string path) =>
        _templates.TryGetValue(path, out var template) ? template : throw Invalid($"không có template {path}");

    public IReadOnlyList<PromptTemplate> All() => Required.Keys.Select(p => _templates[p]).ToList();

    /// <summary>
    /// Reads one template: front matter between two <c>---</c> lines (<c>id</c>, <c>version</c>, <c>role</c>, <c>used_by</c>,
    /// <c>placeholders</c>), then the body. The front matter is required.
    /// </summary>
    public static PromptTemplate Parse(string path, string fileText, string expectedId, bool overridden)
    {
        var text = fileText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            throw Invalid($"{path}: thiếu phần đầu file (--- … ---).");
        }

        var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
        if (end < 0)
        {
            throw Invalid($"{path}: phần đầu file không có dòng --- đóng.");
        }

        var header = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text[4..end].Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                header[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        var body = text[(end + 5)..];
        var id = header.GetValueOrDefault("id", "");
        if (id != expectedId)
        {
            throw Invalid($"{path}: id là '{id}', cần '{expectedId}'.");
        }

        var declared = (header.GetValueOrDefault("placeholders") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);
        var used = UsedPlaceholders(body);
        var undeclared = used.Except(declared).Order().ToList();
        var unused = declared.Except(used).Order().ToList();
        if (undeclared.Count > 0 || unused.Count > 0)
        {
            throw Invalid($"{path}: placeholder không khớp. Có trong nội dung mà không khai báo: {Names(undeclared)}. Khai báo mà không có trong nội dung: {Names(unused)}.");
        }

        return new PromptTemplate(path, id, header.GetValueOrDefault("version", ""), header.GetValueOrDefault("role", ""), declared, body, sha, overridden);
    }

    [GeneratedRegex(@"\{\{([a-z_]+)\}\}")]
    private static partial Regex Placeholder();

    /// <summary>Names of the <c>{{…}}</c> in a body.</summary>
    public static IReadOnlySet<string> UsedPlaceholders(string body) =>
        Placeholder().Matches(body).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Fills the placeholders in one pass, so a value that contains <c>{{x}}</c> (source code can) is not filled again. A value
    /// missing for a placeholder, or a value for a name the template does not have, is <c>B2_TEMPLATE_INVALID</c>: nothing is sent.
    /// </summary>
    public static string Render(PromptTemplate template, IReadOnlyDictionary<string, string> values)
    {
        var missing = template.Placeholders.Where(p => !values.ContainsKey(p)).Order().ToList();
        if (missing.Count > 0)
        {
            throw Invalid($"{template.Path}: thiếu giá trị cho {Names(missing)}.");
        }

        var extra = values.Keys.Where(k => !template.Placeholders.Contains(k)).Order().ToList();
        if (extra.Count > 0)
        {
            throw Invalid($"{template.Path}: có giá trị cho placeholder mà template không có: {Names(extra)}.");
        }

        return Placeholder().Replace(template.Body, m => values[m.Groups[1].Value]);
    }

    private static string ReadEmbedded(string path)
    {
        var assembly = typeof(PromptTemplateStore).Assembly;
        // The logical name keeps the separators of the platform that built the assembly.
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n =>
                n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n[ResourcePrefix.Length..].Replace('\\', '/') == path)
            ?? throw Invalid($"template nhúng {path} không có trong bản build này.");
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string Names(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count == 0 ? "(không có)" : string.Join(", ", list);
    }

    private static ArrowException Invalid(string detail) => new(ErrorCodes.B2TemplateInvalid, detail);
}
