using Arrow.Business.Generation;
using Arrow.Common;
using Arrow.Common.Errors;
using Arrow.Common.Generation;

namespace Arrow.Business.Tests.Generation;

/// <summary>
/// Template store and prompt builder (P02 §3, §9). Parity tests rewritten from <c>Block2Tests</c> and <c>PromptTests</c> of ARROW_Framework
/// (<c>RepairPromptsByLevelAlwaysCarryFullMetadata</c>, <c>FailedAttemptsShowDetailsOnlyForLastThree</c>,
/// <c>FailureSummaryComesFromDataFile</c>, <c>RenderFillsEveryPlaceholderOnce</c>, <c>RenderRejectsMissingExtraOrUndeclaredValues</c>,
/// <c>LoadsAllRealPromptTemplates</c>, <c>TemplateShaIgnoresLineEndingsAndFrontMatterIsRequired</c>); only the product templates remain.
/// </summary>
public sealed class PromptTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "arrow-prompt-tests", Guid.NewGuid().ToString("N")[..10]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static readonly PromptTemplateStore Store = new();

    private const string MetadataPrompt = """
        - Build tool: Maven 3.9.6 (module shop-core, multi-module project, build root .)
        - Java version: 8 (compile with JDK 8; do not use language features or APIs newer than Java 8)
        - Test framework: JUnit 4 (4.13.2); mocking: Mockito 3.12.4; assertions: none beyond JUnit
        - Dependencies (direct): junit:junit:4.13.2
        - Project structure: modules shop-api, shop-core; CUT package com.acme.shop
        - Source path: shop-core/src/main/java
        - Test path: shop-core/src/test/java/com/acme/shop/OrderService_ArrowTest.java
        """;

    private static PromptInput Input(string source = "package com.acme.shop;\npublic class OrderService { public long totalPrice(long id) { return 0; } }\n") => new(
        "com.acme.shop.OrderService",
        "shop-core/src/main/java/com/acme/shop/OrderService.java",
        "com.acme.shop",
        "OrderService_ArrowTest",
        MetadataPrompt,
        source);

    // ── Templates ────────────────────────────────────────────────────────────────

    // Parity: LoadsAllRealPromptTemplates, RealPromptSetIsConsistent (the 3 generation strategies since 18/11/2026, the 11 coverage blocks since 15/12/2026)
    [Fact]
    public void LoadsTheEmbeddedTemplates()
    {
        var all = Store.All();
        Assert.Equal(21, all.Count);
        Assert.Equal(PromptTemplateStore.Required.Values.Order(), all.Select(t => t.Id).Order());
        Assert.All(all, t =>
        {
            Assert.NotEmpty(t.Version);
            Assert.DoesNotContain("---", t.Body.Split('\n')[0], StringComparison.Ordinal);
            Assert.Matches("^[0-9a-f]{64}$", t.Sha256);
            Assert.False(t.Overridden);
        });
        Assert.Empty(Store.OverriddenFiles);

        var user = Store.Get("generation/user/project_aware.md");
        Assert.Equal(new[] { "cut_fqn", "cut_path", "test_package", "test_class_name", "repository_configuration", "cut_source" }.Order(), user.Placeholders.Order());
        Assert.Equal("team-v1", user.Version);
        Assert.StartsWith("The class under test is {{cut_fqn}} (file {{cut_path}}).", user.Body, StringComparison.Ordinal);
        Assert.Empty(Store.Get("repair/system.md").Placeholders);
        Assert.Throws<ArrowException>(() => Store.Get("generation/user/nope.md"));
    }

    private const string Header = "---\nid: repair.system\nversion: v9\nrole: system\nused_by: test\n";

    // Parity: TemplateShaIgnoresLineEndingsAndFrontMatterIsRequired
    [Fact]
    public void ShaIgnoresLineEndingsAndTheFrontMatterIsRequired()
    {
        var lf = PromptTemplateStore.Parse("repair/system.md", Header + "---\nBody line\n", "repair.system", false);
        var crlf = PromptTemplateStore.Parse("repair/system.md", (Header + "---\nBody line\n").Replace("\n", "\r\n", StringComparison.Ordinal), "repair.system", false);
        Assert.Equal(lf.Sha256, crlf.Sha256);
        Assert.Equal("Body line\n", crlf.Body);
        Assert.Equal(("v9", "system"), (lf.Version, lf.Role));

        Assert.Equal(ErrorCodes.B2TemplateInvalid, Assert.Throws<ArrowException>(() => PromptTemplateStore.Parse("x.md", "no front matter", "x", false)).Code);
        Assert.Equal(ErrorCodes.B2TemplateInvalid, Assert.Throws<ArrowException>(() => PromptTemplateStore.Parse("x.md", "---\nid: x\nno closing line", "x", false)).Code);
    }

    [Fact]
    public void PlaceholdersMustMatchInBothDirectionsAndTheIdMustBeRight()
    {
        var extraInBody = Assert.Throws<ArrowException>(() => PromptTemplateStore.Parse("a.md", Header + "---\nHello {{name}}\n", "repair.system", false));
        Assert.Contains("name", extraInBody.Message, StringComparison.Ordinal);
        var missingInBody = Assert.Throws<ArrowException>(() => PromptTemplateStore.Parse("a.md", Header + "placeholders: name\n---\nHello\n", "repair.system", false));
        Assert.Contains("name", missingInBody.Message, StringComparison.Ordinal);
        var wrongId = Assert.Throws<ArrowException>(() => PromptTemplateStore.Parse("a.md", Header + "---\nHello\n", "repair.user.level1", false));
        Assert.Contains("repair.system", wrongId.Message, StringComparison.Ordinal);
        Assert.All(new[] { extraInBody, missingInBody, wrongId }, e => Assert.Equal(ErrorCodes.B2TemplateInvalid, e.Code));
    }

    // Parity: RenderFillsEveryPlaceholderOnce, RenderRejectsMissingExtraOrUndeclaredValues
    [Fact]
    public void RenderFillsEveryPlaceholderInOnePass()
    {
        var template = PromptTemplateStore.Parse("t.md", "---\nid: t\nversion: v1\nrole: user\nplaceholders: a, b\n---\n{{a}} and {{b}} and {{a}}\n", "t", false);
        // A value that itself contains {{b}} (source code can) is not filled again.
        Assert.Equal("{{b}} and 2 and {{b}}\n", PromptTemplateStore.Render(template, new Dictionary<string, string> { ["a"] = "{{b}}", ["b"] = "2" }));

        Assert.Contains("b", Assert.Throws<ArrowException>(() => PromptTemplateStore.Render(template, new Dictionary<string, string> { ["a"] = "1" })).Message, StringComparison.Ordinal);
        Assert.Contains("c", Assert.Throws<ArrowException>(() => PromptTemplateStore.Render(template, new Dictionary<string, string> { ["a"] = "1", ["b"] = "2", ["c"] = "3" })).Message, StringComparison.Ordinal);
    }

    private string WriteOverride(string path, string content, string folder = "")
    {
        var root = Path.Combine(_root, folder);
        var file = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return root;
    }

    [Fact]
    public void AnOverrideReplacesOnlyItsFileAndKeepsThePlaceholders()
    {
        var embedded = Store.Get("repair/system.md");
        var dir = WriteOverride("repair/system.md", "---\nid: repair.system\nversion: custom-1\nrole: system\n---\nYou are my own repair assistant.\n");

        var store = new PromptTemplateStore(dir);

        Assert.Equal(["repair/system.md"], store.OverriddenFiles);
        var custom = store.Get("repair/system.md");
        Assert.Equal(("custom-1", true, "You are my own repair assistant.\n"), (custom.Version, custom.Overridden, custom.Body));
        Assert.NotEqual(embedded.Sha256, custom.Sha256);
        // Other files keep the embedded text.
        Assert.Equal(Store.Get("repair/user/level1.md").Sha256, store.Get("repair/user/level1.md").Sha256);
        Assert.False(store.Get("repair/user/level1.md").Overridden);
    }

    // P02 §3.6 (Chính, 15/12/2026): an override keeps the required placeholders; leaving out another one is a warning.
    [Fact]
    public void AnOverrideWithoutARequiredPlaceholderIsRefused()
    {
        var fewer = "---\nid: repair.user.level1\nversion: x\nrole: user\nplaceholders: cut_fqn, cut_source\n---\n{{cut_fqn}}\n{{cut_source}}\n";
        var error = Assert.Throws<ArrowException>(() => new PromptTemplateStore(WriteOverride("repair/user/level1.md", fewer)));
        Assert.Equal(ErrorCodes.B2TemplateInvalid, error.Code);
        Assert.Contains("repair/user/level1.md (ghi đè): thiếu placeholder bắt buộc {{error_block}} = lỗi biên dịch hoặc lỗi chạy cần sửa; {{test_source}} = mã bộ test đang lỗi", error.Message, StringComparison.Ordinal);

        // A missing folder is an error too, not a silent fallback.
        Assert.Equal(ErrorCodes.B2TemplateInvalid, Assert.Throws<ArrowException>(() => new PromptTemplateStore(Path.Combine(_root, "nowhere"))).Code);
    }

    [Fact]
    public void AnOverrideMayLeaveOutOptionalPlaceholdersAndItsFrontMatter()
    {
        var store = new PromptTemplateStore(WriteOverride("generation/user/project_aware.md", "Write tests for this class:\n{{cut_source}}\n"));
        var custom = store.Get("generation/user/project_aware.md");
        Assert.Equal(("generation.user.project_aware", "user", "user", true), (custom.Id, custom.Version, custom.Role, custom.Overridden));
        Assert.Equal(["cut_source"], custom.Placeholders);
        Assert.Contains(store.OverrideWarnings, w => w.Contains("{{repository_configuration}} (cấu hình project", StringComparison.Ordinal));
        Assert.Equal(5, store.OverrideWarnings.Count);

        // The prompt is built from the placeholders the file has.
        var built = PromptBuilder.Generation(store, Input());
        Assert.Equal("Write tests for this class:\n" + Input().CutSource.TrimEnd('\n') + "\n", built.Messages[1].Content);
    }

    [Fact]
    public void AnOverrideWithAnUnknownPlaceholderOrAMissingStateIsRefused()
    {
        var typo = Assert.Throws<ArrowException>(() => new PromptTemplateStore(WriteOverride("generation/user/default.md", "{{cut_sorce}} {{cut_source}}\n")));
        Assert.Contains("placeholder lạ {{cut_sorce}}", typo.Message, StringComparison.Ordinal);

        var summaries = "COMPILE: a\nUNKNOWN: b\nDISCOVERY: c\nRUNTIME: d\nASSERTION: e\n";
        var missing = Assert.Throws<ArrowException>(() => new PromptTemplateStore(WriteOverride("repair/failure_summaries.md", summaries, "b")));
        Assert.Contains("thiếu câu cho trạng thái REGRESSION", missing.Message, StringComparison.Ordinal);

        Assert.Throws<ArrowException>(() => new PromptTemplateStore(WriteOverride("repair/system.md", "---\nid: repair.wrong\n---\nx\n", "c")));
    }

    // ── Builder ──────────────────────────────────────────────────────────────────

    [Fact]
    public void GenerationPromptHasTheMessagesTemplatesAndFullMetadata()
    {
        var prompt = PromptBuilder.Generation(Store, Input());

        Assert.Equal(["system", "user"], prompt.Messages.Select(m => m.Role));
        Assert.Equal(["generation.system.zero_shot_project_aware", "generation.user.project_aware"], prompt.Templates.Select(t => t.Id));
        Assert.Equal(Store.Get("generation/user/project_aware.md").Sha256, prompt.Templates[1].Sha256);
        var user = prompt.Messages[1].Content;
        Assert.DoesNotContain("{{", user, StringComparison.Ordinal);
        Assert.Contains("The class under test is com.acme.shop.OrderService (file shop-core/src/main/java/com/acme/shop/OrderService.java).", user, StringComparison.Ordinal);
        Assert.Contains("- Package of the test class: com.acme.shop\n- Test class name: OrderService_ArrowTest", user, StringComparison.Ordinal);
        Assert.Contains("<project>\n- Build tool: Maven 3.9.6", user, StringComparison.Ordinal);
        Assert.Contains("<source>\npackage com.acme.shop;\npublic class OrderService { public long totalPrice(long id) { return 0; } }\n</source>", user, StringComparison.Ordinal);
        Assert.Contains("Technique: using the source code and the project information", prompt.Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", prompt.Messages[0].Content, StringComparison.Ordinal);
    }

    // R02 §3: only zero_shot_project_aware tells the model the repository configuration; few_shot adds two fixed examples.
    [Theory]
    [InlineData(GenerationStrategies.ZeroShot, "generation.system.zero_shot")]
    [InlineData(GenerationStrategies.FewShot, "generation.system.few_shot")]
    public void TheOtherStrategiesHaveNoRepositoryConfiguration(string strategy, string systemId)
    {
        var prompt = PromptBuilder.Generation(Store, Input(), strategy);

        Assert.Equal([systemId, "generation.user.default"], prompt.Templates.Select(t => t.Id));
        var user = prompt.Messages[1].Content;
        Assert.DoesNotContain("{{", user, StringComparison.Ordinal);
        Assert.Contains("The class under test is com.acme.shop.OrderService (file shop-core/src/main/java/com/acme/shop/OrderService.java).", user, StringComparison.Ordinal);
        Assert.Contains("- Package of the test class: com.acme.shop\n- Test class name: OrderService_ArrowTest", user, StringComparison.Ordinal);
        Assert.DoesNotContain("<project>", user, StringComparison.Ordinal);
        Assert.DoesNotContain("Maven 3.9.6", user, StringComparison.Ordinal);
        Assert.Equal(strategy == GenerationStrategies.FewShot, prompt.Messages[0].Content.Contains("public class DefaultJwtServiceTest", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnknownStrategyIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PromptBuilder.Generation(Store, Input(), "two_shot"));

    [Fact]
    public void SourceCodeWithBracesAndPlaceholdersIsPutInAsItIs()
    {
        var source = "class A { String s = \"{{cut_fqn}}\"; }";
        Assert.Contains("String s = \"{{cut_fqn}}\";", PromptBuilder.Generation(Store, Input(source)).Messages[1].Content, StringComparison.Ordinal);
    }

    private static RepairRequest Request(int level, IReadOnlyList<FailedAttempt>? attempts = null, IReadOnlyList<string>? rewrite = null, VerificationState state = VerificationState.Compile) => new(
        "com.acme.shop.OrderService", 3, level, level, state,
        "package com.acme.shop;\npublic class OrderService_ArrowTest { }\n", 1,
        "OrderService_ArrowTest.java:[14,30] cannot find symbol\n  symbol:   method getTotal(long)",
        level >= 2 ? "Constructors, methods and fields of com.acme.shop.OrderService:\n  public long totalPrice(long orderId)" : null,
        attempts ?? [], rewrite ?? []);

    // Parity: RepairPromptsByLevelAlwaysCarryFullMetadata
    [Fact]
    public void RepairPromptsByLevelAlwaysCarryFullMetadata()
    {
        FailedAttempt[] attempts = [new(1, "COMPILE | cannot find symbol | method", "cannot find symbol: method getTotal(long)", "-  a\n+  b")];
        var level1 = PromptBuilder.Repair(Store, Input(), Request(1));
        var level2 = PromptBuilder.Repair(Store, Input(), Request(2, attempts));
        var level3 = PromptBuilder.Repair(Store, Input(), Request(3, attempts, ["totalPriceAddsTax", "cancelsTwice"]));

        foreach (var prompt in new[] { level1, level2, level3 })
        {
            Assert.Equal(["repair.system"], prompt.Templates.Take(1).Select(t => t.Id));
            var text = prompt.Messages[1].Content;
            Assert.StartsWith("The test class below failed ARROW's verification. It does not compile.", text, StringComparison.Ordinal);
            Assert.Contains("Repository configuration (compatibility constraints):\n- Build tool: Maven 3.9.6", text, StringComparison.Ordinal);
            Assert.Contains("Failure output:\nOrderService_ArrowTest.java:[14,30] cannot find symbol", text, StringComparison.Ordinal);
            Assert.Contains("Current test class:\n```java\npackage com.acme.shop;\npublic class OrderService_ArrowTest { }\n```", text, StringComparison.Ordinal);
            Assert.Contains("Target CUT com.acme.shop.OrderService (shop-core/src/main/java/com/acme/shop/OrderService.java):", text, StringComparison.Ordinal);
            Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Approaches that already failed", level1.Messages[1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Additional information", level1.Messages[1].Content, StringComparison.Ordinal);
        Assert.Contains("Additional information for this failure:\nConstructors, methods and fields of com.acme.shop.OrderService:", level2.Messages[1].Content, StringComparison.Ordinal);
        Assert.Contains("- Round 1 · COMPILE | cannot find symbol | method\n  First error: cannot find symbol: method getTotal(long)\n  Changed code:\n    -  a\n    +  b", level2.Messages[1].Content, StringComparison.Ordinal);
        // P02 §3.2 said one name per line with "- "; level3.md reads "…in these test methods: {{failing_methods}}.", so the list is inline.
        Assert.Contains("The failure is located in these test methods: `totalPriceAddsTax`, `cancelsTwice`.", level3.Messages[1].Content, StringComparison.Ordinal);
        Assert.Equal("repair.user.level3", level3.Templates[1].Id);
    }

    // P04 §6.7: F− is the F+ prompt without the repository configuration block, and nothing else changes.
    [Fact]
    public void FixedMinusLeavesOutOnlyTheRepositoryConfiguration()
    {
        var plus = PromptBuilder.Repair(Store, Input(), Request(1) with { Mechanism = RepairMechanisms.FixedPlus });
        var minus = PromptBuilder.Repair(Store, Input(), Request(1) with { Mechanism = RepairMechanisms.FixedMinus });
        var text = minus.Messages[1].Content;
        Assert.DoesNotContain("Repository configuration", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Maven 3.9.6", text, StringComparison.Ordinal);
        Assert.Contains("- Class name: OrderService_ArrowTest\n\nFailure output:\n", text, StringComparison.Ordinal);

        var configuration = "Repository configuration (compatibility constraints):\n" + Input().MetadataPrompt.TrimEnd('\n') + "\n\n";
        Assert.Equal(plus.Messages[1].Content.Replace(configuration, "", StringComparison.Ordinal), text);
        Assert.Equal(plus.Messages[0].Content, minus.Messages[0].Content);
        Assert.Equal(plus.Templates[1].Version + PromptBuilder.WithoutConfigurationSuffix, minus.Templates[1].Version);
        Assert.Equal(plus.Templates[1].Sha256, minus.Templates[1].Sha256);
    }

    // --coverage (P02 §3.5, Chính 15/12/2026): the blocks follow the system template in a fixed order; without it nothing changes.
    [Fact]
    public void CoverageBlocksFollowTheSystemPrompt()
    {
        var plain = PromptBuilder.Generation(Store, Input());
        Assert.Equal(plain.Messages, PromptBuilder.Generation(Store, Input(), coverage: []).Messages);
        Assert.Equal(["generation.system.zero_shot_project_aware", "generation.user.project_aware"], plain.Templates.Select(t => t.Id));

        var built = PromptBuilder.Generation(Store, Input(), coverage: CoverageCriteria.Parse("mcdc, Branch"));
        Assert.Equal(
            ["generation.system.zero_shot_project_aware", "coverage.common", "coverage.statement", "coverage.branch", "coverage.mcdc", "generation.user.project_aware"],
            built.Templates.Select(t => t.Id));
        Assert.All(built.Templates.Skip(1).Take(4), t => Assert.Equal("coverage-v1", t.Version));
        Assert.Equal(plain.Messages[1], built.Messages[1]);

        var system = built.Messages[0].Content;
        Assert.StartsWith(plain.Messages[0].Content.TrimEnd('\n') + "\n\nCoverage goal\n", system, StringComparison.Ordinal);
        Assert.True(system.IndexOf("Statement coverage", StringComparison.Ordinal) < system.IndexOf("Branch (decision) coverage", StringComparison.Ordinal));
        Assert.True(system.IndexOf("Branch (decision) coverage", StringComparison.Ordinal) < system.IndexOf("Modified condition/decision coverage (MC/DC)", StringComparison.Ordinal));
        Assert.DoesNotContain("Loop coverage", system, StringComparison.Ordinal);
        Assert.DoesNotContain("\n\n\n", system, StringComparison.Ordinal);
        Assert.EndsWith(".\n", system, StringComparison.Ordinal);

        // Every strategy gets the blocks.
        Assert.Contains("Boundary value analysis", PromptBuilder.Generation(Store, Input(), GenerationStrategies.FewShot, ["statement", "bva"]).Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void RepairKeepsTheCoverageTests()
    {
        var plain = PromptBuilder.Repair(Store, Input(), Request(1));
        var built = PromptBuilder.Repair(Store, Input(), Request(1), ["statement", "branch", "mcdc"]);
        Assert.Equal(plain.Messages[1], built.Messages[1]);
        Assert.Equal(["repair.system", "coverage.repair", "repair.user.level1"], built.Templates.Select(t => t.Id));
        Assert.Contains(
            "\n\nCoverage to keep\nThe test class was written to meet these coverage criteria: statement coverage, branch (decision) coverage, MC/DC. While you repair it,",
            built.Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Coverage to keep", plain.Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void CoverageCriteriaAreParsed()
    {
        Assert.Empty(CoverageCriteria.Parse(null));
        Assert.Empty(CoverageCriteria.Parse(" , "));
        Assert.Equal(["statement"], CoverageCriteria.Parse("statement"));
        Assert.Equal(["statement", "branch", "ep", "bva"], CoverageCriteria.Parse("bva,EP, branch,bva"));
        Assert.Equal(CoverageCriteria.Ordered, CoverageCriteria.Parse("all"));
        Assert.Equal(9, CoverageCriteria.Ordered.Count);
        Assert.Contains("không dùng chung", Assert.Throws<ArgumentException>(() => CoverageCriteria.Parse("all,branch")).Message, StringComparison.Ordinal);
        Assert.Contains("--coverage không có decision", Assert.Throws<ArgumentException>(() => CoverageCriteria.Parse("decision,branch")).Message, StringComparison.Ordinal);
        foreach (var criterion in CoverageCriteria.Ordered)
        {
            Assert.Equal("coverage." + criterion, Store.Get(CoverageCriteria.TemplatePath(criterion)).Id);
        }
    }

    // F2 uses the level 2 template as it is, with the signature of each failed attempt (Chính, 20/11/2026).
    [Fact]
    public void FixedLevel2UsesTheLevel2Template()
    {
        FailedAttempt[] attempts = [new(1, "COMPILE | cannot find symbol | method", "cannot find symbol", null)];
        var adaptive = PromptBuilder.Repair(Store, Input(), Request(2, attempts));
        var f2 = PromptBuilder.Repair(Store, Input(), Request(2, attempts) with { Mechanism = RepairMechanisms.FixedLevel2 });
        Assert.Equal(adaptive.Messages, f2.Messages);
        Assert.Contains("- Round 1 · COMPILE | cannot find symbol | method", f2.Messages[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void FixedMinusNeedsTheConfigurationPlaceholder()
    {
        var template = Store.Get("repair/user/level1.md");
        var without = PromptBuilder.WithoutConfiguration(template);
        var ex = Assert.Throws<ArrowException>(() => PromptBuilder.WithoutConfiguration(without));
        Assert.Equal(ErrorCodes.B2TemplateInvalid, ex.Code);
    }

    [Fact]
    public void EmptyExtraContextAndAttemptsAreNone()
    {
        var level2 = PromptBuilder.Repair(Store, Input(), Request(2) with { ExtraContext = "  ", ErrorBlock = "" }).Messages[1].Content;
        Assert.Contains("Additional information for this failure:\n(none)", level2, StringComparison.Ordinal);
        Assert.Contains("Failure output:\n(none)", level2, StringComparison.Ordinal);
        Assert.Contains(":\n(none)\n\nCurrent test class", level2, StringComparison.Ordinal);
    }

    // Parity: FailedAttemptsShowDetailsOnlyForLastThree. Empty is "(none)" (P02 §3.4), where the old code wrote "- (none)".
    [Fact]
    public void FailedAttemptsShowDetailsOnlyForTheLastThree()
    {
        const string change = "-        long total = service.getTotal(1L);\n+        long total = service.calcTotal(1L);";
        FailedAttempt[] attempts =
        [
            new(1, "COMPILE | cannot find symbol | method", "cannot find symbol: method getTotal(long, boolean)", "-x\n+y"),
            new(2, "COMPILE | cannot find symbol | method", "cannot find symbol: method calcTotal(long) in class com.acme.shop.OrderService", change),
            new(3, "duplicate code (same as round 2)", null, change),
            new(4, "invalid output: no Java class found", "", null),
        ];

        Assert.Equal("""
            - Round 1 · COMPILE | cannot find symbol | method
            - Round 2 · COMPILE | cannot find symbol | method
              First error: cannot find symbol: method calcTotal(long) in class com.acme.shop.OrderService
              Changed code:
                -        long total = service.getTotal(1L);
                +        long total = service.calcTotal(1L);
            - Round 3 · duplicate code (same as round 2)
              Changed code:
                -        long total = service.getTotal(1L);
                +        long total = service.calcTotal(1L);
            - Round 4 · invalid output: no Java class found
            """.ReplaceLineEndings("\n"), PromptBuilder.FormatAttempts(attempts));
        Assert.Equal("(none)", PromptBuilder.FormatAttempts([]));

        // Zero, one and five attempts; the order is by round.
        Assert.Equal("- Round 1 · s\n  First error: e", PromptBuilder.FormatAttempts([new(1, "s", "e", null)]));
        var five = PromptBuilder.FormatAttempts(Enumerable.Range(1, 5).Reverse().Select(r => new FailedAttempt(r, "sig" + r, "err" + r, null)).ToList());
        Assert.Equal(["- Round 1 · sig1", "- Round 2 · sig2"], five.Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)).Take(2));
        Assert.DoesNotContain("err1", five, StringComparison.Ordinal);
        Assert.DoesNotContain("err2", five, StringComparison.Ordinal);
        Assert.Contains("err3", five, StringComparison.Ordinal);
        Assert.Contains("err5", five, StringComparison.Ordinal);
    }

    // Parity: FailureSummaryComesFromDataFile
    [Fact]
    public void FailureSummaryComesFromTheDataFile()
    {
        var summaries = Store.Get("repair/failure_summaries.md");
        Assert.Equal("Its test methods run, but some assertions fail.", PromptBuilder.FailureSummary(summaries, VerificationState.Assertion));
        Assert.StartsWith("Its test methods pass when run alone", PromptBuilder.FailureSummary(summaries, VerificationState.Regression), StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.B2TemplateInvalid, Assert.Throws<ArrowException>(() => PromptBuilder.FailureSummary(summaries, VerificationState.Valid)).Code);
    }

    [Fact]
    public void RepairStatesChangeTheSummarySentence()
    {
        Assert.Contains("It compiles, but the test runner did not discover", PromptBuilder.Repair(Store, Input(), Request(1, state: VerificationState.Discovery)).Messages[1].Content, StringComparison.Ordinal);
        Assert.Equal("repair/user/level2.md", PromptBuilder.RepairUserPath(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => PromptBuilder.RepairUserPath(4));
        Assert.Equal("OrderService_Arrow2Test", PromptBuilder.TestClassName("com.acme.shop.OrderService_Arrow2Test"));
        Assert.Equal("A_ArrowTest", PromptBuilder.TestClassName("A_ArrowTest"));
    }
}
