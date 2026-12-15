namespace Arrow.Common.Generation;

/// <summary>
/// The coverage criteria of <c>arrow gen --coverage</c> (P02 §3.5, Chính 15/12/2026): each adds the block <c>Prompts/coverage/&lt;name&gt;.md</c>
/// to the system prompt of c0, after <c>coverage/_common.md</c>; repair rounds get <c>coverage/_repair.md</c>. Without the option no block
/// is added and the prompts are the same as before (<c>team-v1</c>). ARROW measures only statement and branch coverage (JaCoCo); the
/// other criteria are asked of the model, not checked.
/// </summary>
public static class CoverageCriteria
{
    public const string Statement = "statement";
    public const string Branch = "branch";
    public const string Condition = "condition";
    public const string Multiple = "multiple";
    public const string Mcdc = "mcdc";
    public const string Path = "path";
    public const string Loop = "loop";
    public const string Ep = "ep";
    public const string Bva = "bva";

    /// <summary>Every criterion.</summary>
    public const string All = "all";

    /// <summary>The criteria in the order of their blocks in the prompt, whatever the order typed.</summary>
    public static IReadOnlyList<string> Ordered { get; } = [Statement, Branch, Condition, Multiple, Mcdc, Path, Loop, Ep, Bva];

    /// <summary>The block shared by every criterion, first.</summary>
    public const string CommonPath = "coverage/_common.md";

    /// <summary>The block added to the system prompt of every repair round.</summary>
    public const string RepairPath = "coverage/_repair.md";

    /// <summary>The block of one criterion.</summary>
    public static string TemplatePath(string criterion) => $"coverage/{criterion}.md";

    /// <summary>The name of a criterion in <c>{{coverage_criteria}}</c> of the repair block.</summary>
    public static string DisplayName(string criterion) => criterion switch
    {
        Statement => "statement coverage",
        Branch => "branch (decision) coverage",
        Condition => "condition coverage",
        Multiple => "multiple condition coverage",
        Mcdc => "MC/DC",
        Path => "basis path coverage",
        Loop => "loop coverage",
        Ep => "equivalence partitioning",
        Bva => "boundary value analysis",
        _ => criterion,
    };

    /// <summary>
    /// The criteria of <paramref name="text"/> (<c>branch,mcdc</c>; spaces and case ignored), in <see cref="Ordered"/> order, with
    /// <see cref="Statement"/> always included; <see cref="All"/> gives every criterion and cannot be combined. Empty for null or blank.
    /// </summary>
    /// <exception cref="ArgumentException">An unknown name, or <c>all</c> with another name; the message is for the user.</exception>
    public static IReadOnlyList<string> Parse(string? text)
    {
        var names = (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            return [];
        }

        if (names.Contains(All))
        {
            return names.Count == 1 ? Ordered : throw new ArgumentException("--coverage all không dùng chung với giá trị khác.");
        }

        var unknown = names.Where(n => !Ordered.Contains(n, StringComparer.Ordinal)).ToList();
        if (unknown.Count > 0)
        {
            throw new ArgumentException($"--coverage không có {string.Join(", ", unknown)}. Dùng một hay nhiều giá trị, cách nhau bằng dấu phẩy: {string.Join(", ", Ordered)}, hoặc {All}.");
        }

        return Ordered.Where(c => c == Statement || names.Contains(c)).ToList();
    }
}
