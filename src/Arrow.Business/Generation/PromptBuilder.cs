using System.Text;
using Arrow.Common;
using Arrow.Common.Errors;
using Arrow.Common.Generation;
using Arrow.Common.Llm;

namespace Arrow.Business.Generation;

/// <summary>The values every prompt of a CUT shares (P02 §3.2).</summary>
/// <param name="CutFqn">FQN of the CUT.</param>
/// <param name="CutPath">Path of the CUT file from the project root.</param>
/// <param name="TestPackage">Package of the CUT; empty for the default package.</param>
/// <param name="TestClassName">Short name of the test class, e.g. <c>OrderService_Arrow2Test</c>.</param>
/// <param name="MetadataPrompt">The text of M, <c>metadata_prompt.txt</c>, in full for every prompt (decision Q4).</param>
/// <param name="CutSource">Source of the CUT, after shrinking when it is long.</param>
public sealed record PromptInput(string CutFqn, string CutPath, string TestPackage, string TestClassName, string MetadataPrompt, string CutSource);

/// <summary>The two messages of a call and the templates behind them.</summary>
public sealed record BuiltPrompt(IReadOnlyList<LlmMessage> Messages, IReadOnlyList<TemplateRef> Templates);

/// <summary>
/// Chooses the templates and fills their placeholders (P02 §3). Pure: it reads no file and calls no model. GENERATE uses the
/// templates of <c>prompts.strategy</c> (<c>zero_shot_project_aware</c> by default); REPAIR uses <c>repair/system.md</c> and the user template of the level.
/// </summary>
public static class PromptBuilder
{
    /// <summary>Attempts shown with every detail; older ones show their round and signature only (P02 §3.4, R03 §6.4).</summary>
    public const int DetailedAttempts = 3;

    /// <summary>Value of an empty <c>extra_context</c>, <c>failed_attempts</c> or <c>error_block</c>.</summary>
    public const string None = "(none)";

    /// <summary>Path of the user template of a repair level.</summary>
    public static string RepairUserPath(int level) => level switch
    {
        1 => "repair/user/level1.md",
        2 => "repair/user/level2.md",
        3 => "repair/user/level3.md",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Mức sửa phải là 1, 2 hoặc 3."),
    };

    /// <summary>
    /// The prompt of the first generation (c0) with the templates of <paramref name="strategy"/> (R02 §3). Only
    /// <c>zero_shot_project_aware</c> gets the repository configuration; the other two templates have no placeholder for it.
    /// With <paramref name="coverage"/> (P02 §3.5) the system prompt ends with <c>coverage/_common.md</c> and the block of each criterion.
    /// </summary>
    public static BuiltPrompt Generation(IPromptTemplateStore templates, PromptInput input, string strategy = GenerationStrategies.Default, IReadOnlyList<string>? coverage = null)
    {
        var values = Shared(input);
        IReadOnlyList<PromptTemplate> blocks = coverage is { Count: > 0 }
            ? [templates.Get(CoverageCriteria.CommonPath), .. coverage.Select(c => templates.Get(CoverageCriteria.TemplatePath(c)))]
            : [];
        return Build(templates.Get(GenerationStrategies.SystemPath(strategy)), templates.Get(GenerationStrategies.UserPath(strategy)), values, blocks);
    }

    /// <summary>
    /// The prompt of a repair round: the failing code is <see cref="RepairRequest.BaseCode"/>; levels 2 and 3 add the extra context and the
    /// failed attempts, level 3 the methods to rewrite. With <c>fixed_minus</c> the user template loses its repository configuration
    /// block (<see cref="WithoutConfiguration"/>). With <paramref name="coverage"/> the system prompt ends with <c>coverage/_repair.md</c>,
    /// which asks to keep the tests of those criteria (P02 §3.5).
    /// </summary>
    public static BuiltPrompt Repair(IPromptTemplateStore templates, PromptInput input, RepairRequest request, IReadOnlyList<string>? coverage = null)
    {
        var values = Shared(input);
        values["failure_summary"] = FailureSummary(templates.Get("repair/failure_summaries.md"), request.State);
        values["error_block"] = OrNone(request.ErrorBlock);
        values["test_source"] = Lf(request.BaseCode).TrimEnd('\n');
        if (request.Level >= 2)
        {
            values["extra_context"] = OrNone(request.ExtraContext);
            values["failed_attempts"] = FormatAttempts(request.FailedAttempts);
        }

        if (request.Level == 3)
        {
            // Inline, as the sentence of level3.md reads: "…in these test methods: `a`, `b`." (P02 §3.2 said one per line; see its note.)
            values["failing_methods"] = string.Join(", ", request.RewriteMethods.Select(m => $"`{m}`"));
        }

        var user = templates.Get(RepairUserPath(request.Level));
        if (request.Mechanism == RepairMechanisms.FixedMinus)
        {
            user = WithoutConfiguration(user);
            values.Remove("repository_configuration");
        }

        IReadOnlyList<PromptTemplate> blocks = [];
        if (coverage is { Count: > 0 })
        {
            values["coverage_criteria"] = string.Join(", ", coverage.Select(CoverageCriteria.DisplayName));
            blocks = [templates.Get(CoverageCriteria.RepairPath)];
        }

        return Build(templates.Get("repair/system.md"), user, values, blocks);
    }

    /// <summary>Version suffix of a template without its repository configuration block, in <c>prompt.json</c>.</summary>
    public const string WithoutConfigurationSuffix = "+no-config";

    /// <summary>
    /// F− (P04 §6.7): the template without the paragraphs that hold <c>{{repository_configuration}}</c> (the heading
    /// "Repository configuration (compatibility constraints):" and its value), so that the rest of the prompt stays the same as F+.
    /// A template without that placeholder is refused, since F− would then be the same as F+.
    /// </summary>
    public static PromptTemplate WithoutConfiguration(PromptTemplate template)
    {
        const string placeholder = "{{repository_configuration}}";
        var paragraphs = Lf(template.Body).Split("\n\n");
        var kept = paragraphs.Where(p => !p.Contains(placeholder, StringComparison.Ordinal)).ToList();
        if (kept.Count == paragraphs.Length)
        {
            throw new ArrowException(ErrorCodes.B2TemplateInvalid, $"{template.Path}: không có {placeholder}, nên không bỏ được khối cấu hình cho fixed_minus.");
        }

        return template with
        {
            Body = string.Join("\n\n", kept),
            Version = template.Version + WithoutConfigurationSuffix,
            Placeholders = template.Placeholders.Where(p => p != "repository_configuration").ToHashSet(StringComparer.Ordinal),
        };
    }

    /// <summary>Short name of a test class from its FQN: <c>a.b.OrderService_ArrowTest</c> → <c>OrderService_ArrowTest</c>.</summary>
    public static string TestClassName(string generatedTestFqn) => generatedTestFqn[(generatedTestFqn.LastIndexOf('.') + 1)..];

    /// <summary>
    /// <c>{{failed_attempts}}</c> (P02 §3.4): in order of round; the last <see cref="DetailedAttempts"/> attempts have their first error and
    /// changed code, older ones only <c>Round r · signature</c>. The heading "Approaches that already failed" is in the template.
    /// </summary>
    public static string FormatAttempts(IReadOnlyList<FailedAttempt> attempts)
    {
        if (attempts.Count == 0)
        {
            return None;
        }

        var ordered = attempts.OrderBy(a => a.Round).ToList();
        var text = new StringBuilder();
        for (var i = 0; i < ordered.Count; i++)
        {
            var attempt = ordered[i];
            text.Append("- Round ").Append(attempt.Round).Append(" · ").Append(attempt.Signature).Append('\n');
            if (i < ordered.Count - DetailedAttempts)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(attempt.FirstError))
            {
                text.Append("  First error: ").Append(attempt.FirstError).Append('\n');
            }

            if (!string.IsNullOrWhiteSpace(attempt.Change))
            {
                text.Append("  Changed code:\n");
                foreach (var line in Lf(attempt.Change).TrimEnd('\n').Split('\n'))
                {
                    text.Append("    ").Append(line).Append('\n');
                }
            }
        }

        return text.ToString().TrimEnd('\n');
    }

    /// <summary>The sentence of <c>repair/failure_summaries.md</c> for a state (a line <c>STATE: sentence</c>).</summary>
    public static string FailureSummary(PromptTemplate summaries, VerificationState state)
    {
        var key = state.ToString().ToUpperInvariant() + ":";
        var line = summaries.Body.Split('\n').FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal))
                   ?? throw new ArrowException(ErrorCodes.B2TemplateInvalid, $"{summaries.Path}: không có câu cho trạng thái {state.ToString().ToUpperInvariant()}.");
        return line[key.Length..].Trim();
    }

    private static Dictionary<string, string> Shared(PromptInput input) => new(StringComparer.Ordinal)
    {
        ["cut_fqn"] = input.CutFqn,
        ["cut_path"] = input.CutPath,
        ["cut_source"] = Lf(input.CutSource).TrimEnd('\n'),
        ["test_package"] = input.TestPackage,
        ["test_class_name"] = input.TestClassName,
        ["repository_configuration"] = Lf(input.MetadataPrompt).TrimEnd('\n'),
    };

    /// <summary>
    /// Each template gets the values it has a placeholder for; values are put in as they are (P02 §3.2). <paramref name="blocks"/> follow
    /// the system template, each after a blank line; without blocks the system message is the template alone, byte for byte.
    /// </summary>
    private static BuiltPrompt Build(PromptTemplate system, PromptTemplate user, Dictionary<string, string> values, IReadOnlyList<PromptTemplate>? blocks = null)
    {
        string Fill(PromptTemplate template) => PromptTemplateStore.Render(template, values.Where(v => template.Placeholders.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal));
        blocks ??= [];
        var systemText = blocks.Count == 0
            ? Fill(system)
            : string.Join("\n\n", [Fill(system).TrimEnd('\n'), .. blocks.Select(b => Fill(b).Trim('\n'))]) + "\n";
        return new BuiltPrompt(
            [new LlmMessage("system", systemText), new LlmMessage("user", Fill(user))],
            [new TemplateRef(system.Id, system.Version, system.Sha256), .. blocks.Select(b => new TemplateRef(b.Id, b.Version, b.Sha256)), new TemplateRef(user.Id, user.Version, user.Sha256)]);
    }

    private static string OrNone(string? value) => string.IsNullOrWhiteSpace(value) ? None : Lf(value).TrimEnd('\n');

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
