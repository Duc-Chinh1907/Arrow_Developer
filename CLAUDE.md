# CLAUDE.md

This file provides guidance to Claude Code when working in this repository.

## Working with Chính

- Chính (GitHub `Duc-Chinh1907`) owns this project and **codes it alone**. Other members of team SET490_G2 only review the docs, watch the milestone demos and may help run the GĐ7 validation.
- Reply in **Vietnamese**, addressing the user as "anh" and referring to yourself as "em".
- Code, identifiers and commit messages are in English. User-facing CLI messages are in Vietnamese (`ui.language = vi`).
- Push to GitHub, create releases or publish packages **only when Chính asks**. The repo `Duc-Chinh1907/Arrow_Developer` is **public** (checked 19/12/2026; it was private for a while), so never commit secrets, `runs/`, `work/`, `docs.zip` or machine-specific config.

## What this is

**ARROW Developer CLI** (`arrow`) is an end-user tool for Java developers:
- It analyses a Maven/Gradle project (a local folder or a GitHub URL with a ref).
- It generates a unit test for a class with an LLM.
- It verifies the test in 5 steps on the real build, then repairs it with **Adaptive Repair**.
- It measures JaCoCo, PIT and tsDetect.
- It writes `<CUT>_ArrowTest.java` into the project **only with the user's consent, never overwriting**.

It is the product version of the team's research framework. There is **no research mode**: no manifest, EvoSuite, RQ reports, shards or pilot. The only research option is `repair.mechanism` (Fixed Repair and the TN2 branches, decided 20/11/2026); `arrow gen --c0` (repair an existing suite) serves TN2 and the pilot but is a normal product feature.

## Documents (read before coding a phase)

- `docs/PLAN_CODE.vi.md`: the plan, phases GĐ0–GĐ8 done one after another. **Follow it.**
- `docs/ARCHITECTURE.vi.md`: overview of the 4 blocks and the 3 layers.
- `docs/specs/P00…P12`: the product specs, each standalone.
- `docs/reference/00…05` (`Rxx`): the team's algorithm specs.
  - Precedence: P-spec wins on product matters (input, UI, storage); R-spec wins on algorithms unless the P-spec says "khác R".
  - `reference/` is a **verbatim copy** of `D:\Ky9\DoAn\ReportDoAn\ARROW_Developer\docs\0*.md`, which Chính edits. When he says a team spec changed:
    1. Diff it after normalizing the table padding, because most of the diff is column alignment.
    2. Copy it into `reference/`.
    3. Update the affected P-specs and PLAN.
  - Never copy or cite spec 06 (console UI, dropped) or spec 07 (ignored).

## Decisions already made (do not reopen)

- **.NET 10 LTS.** Projects: `Arrow.Cli → Arrow.Business → Arrow.DataAccess`, all referencing `Arrow.Common`.
  - DataAccess does process, HTTP and file I/O.
  - Business makes the decisions.
  - Progress is reported through `IProgress<ArrowEvent>`; questions to the user go through `IConfirmation`.
- **Write the C# code new, following the P-specs** (decided 12/11/2026, replacing the 10/11 "copy the code" decision; see PLAN §2.1). From the team's implementation `D:\Ky9\DoAn\ReportDoAn\ARROW_Framework` (net8.0, research-oriented):
  - **copy verbatim** only `tools/java-helper` (Java), the product prompts in `prompts/`, `tools/tools.lock.json` (minus EvoSuite) and the 5 fixtures, each in its own commit noting source and date;
  - for the log/report parsers and algorithm classes (`JavacErrorParser`, `TestResultClassifier`, `SignatureBuilder`, `CheckpointComparer`, `AdaptiveRepairPolicy`, `ResultParsers`, `EffectivePomReader`, `GradleProbe` init script…), **rewrite** them and open the old code only for edge cases. Copying a regex or constant table is fine with a `// from ARROW_Framework/<file>` comment; copying whole `.cs` files is not;
  - its C# tests become **parity tests**: rewrite them against the new interfaces, keeping the same inputs and expected outputs;
  - where the old code and a P-spec differ, the P-spec wins; note the difference in the PR;
  - **never modify or build inside `ARROW_Framework`**; copy it to a temp folder first;
  - **do not read** its `litellm.config.local.yaml` or `machine.local.json`, which hold secrets.
- `-Werror` → `UNKNOWN`, exactly as R03 §3.2.
- **Test file name:** `<CUT>_ArrowTest`. On a collision use `<CUT>_Arrow<k>Test` (k = 2…99), ask the user before writing it, and warn when the Surefire includes don't match.
- Tool versions come from `ARROW_Framework/tools/tools.lock.json`, without EvoSuite.
- Repair defaults: N = 5, `early_stop_p` = 3 (must be ≥ 3).
- **Tests use xUnit v3** (decided 12/11/2026, replacing xUnit 2.9.x). A test that lacks a tool or JDK calls `Assert.Skip`/`Assert.SkipUnless`; it never returns early and passes silently.
- The team spec changes of 10/11/2026 are **not in ARROW_Framework**, so the old code and its tests do not cover them:
  - maven-compiler-plugin 2.x javac format (GĐ4);
  - error-message class names for COMPILE `extra_context` (GĐ4);
  - extra `count_assertions` kinds (GĐ1).
- Decided 15/11/2026: command `arrow`, `PackageId` `ArrowDev` (assembly stays `Arrow.Cli`), license MIT, releases on GitHub only (no NuGet.org).
- Decided 15/11/2026: repair defaults stay N = 5, P = 3; `arrow gen --no-pit` skips PIT (`GenerateTestsUseCase.MeasuredTools`, `RunConfig.NoPit`).
- Decided 18/11/2026: `prompts.strategy` (config only, no CLI flag) chooses the c0 prompt among the three R02 §3 strategies; default `zero_shot_project_aware`. `zero_shot.md`, `few_shot.md`, `user/default.md` and `fewshot_provenance.json` were copied verbatim from `ARROW_Framework/prompts/generation`. Repair prompts do not depend on it. A non-default strategy prints a warning; `run.json` `config.strategy` keeps it for `--resume`.
- Decided 18/11/2026: step 5 confirms a regression before it counts (`verification.confirm_regression`, default on; `--no-confirm-regression`). The failing existing tests run alone in one command, 3 times, on a copy without the generated test (`Verifier.IsolatedArguments`); a test failing at least once there is suspected flaky (`module_flaky`, warning). Tests passing all 3 times face one more module run with the generated test and are a regression only if they fail again. A missing test (b) or a generated test failing with the module (c) is a regression at once. P04 §3.5 marks it "khác R03". This replaced the short-lived `--regression-runs` of PR #45.
- Decided 19/11/2026: the c0 prompts are the team's `team-v1` set, kept in `docs/reference/generation/` and copied verbatim into `src/Arrow.Business/Prompts/generation/` (same ids and placeholders; few-shot example code unchanged). The repair prompts are still `v2-draft2`. R02 §9.2 still quotes the old prompt text.
- Decided 20/11/2026 (Chính, reopening "no Fixed Repair"): `repair.mechanism` (config only, no CLI flag) = `adaptive` (default) | `fixed_plus` (F+) | `fixed_minus` (F−) | `fixed_l2` (F2) for the team's TN2 (`docs/reference/cac_thuc_nghiem*.md`).
  - `FixedRepairPolicy` (`RepairPolicies.Create`): always repairs the latest version, verifies duplicate code (only records `duplicate_of_round`), no early stop, ends with the latest version (R03 §6.6).
  - F− = the F+ prompt without the paragraph holding `{{repository_configuration}}` (`PromptBuilder.WithoutConfiguration`, version suffix `+no-config`); F2 = `level2.md` every round, `failed_attempts` = every earlier round with its signature.
  - `run.json` `config.mechanism`, kept by `--resume`; `request.json`/`decision.json`/`final.json` have `mechanism`; a non-default mechanism prints a warning. P04 §6.7.
- Decided 20/11/2026 (Chính): `repair.rounds`/`--rounds` go up to 12 (`RepairSettings.MaxRounds`), for the pilot that measures 12 rounds to choose N.
- Decided 20/11/2026 (Chính), for TN2 and the pilot (frozen c0, cross repair): `arrow gen <class> --c0 <file> [--c0-model <label>] [--c0-state <STATE>]`, a normal feature shown in help (P04 §6.8).
  - One class only. Block 2 makes no model call: `TestGenerator.LoadAsync` normalises the file like an answer and writes `candidate.*` (mode `FILE`).
  - c0 is verified again and the chain starts from the new state; a c0 now VALID is not repaired. `final.json` has `c0_source`, `c0_previous_state`.
  - The tool records `generation_model`, `repair_model`, `same_model` in `final.json` and `decision.json` (`same_model` null when `--c0-model` is missing).
  - `run.json` `config.c0` (`C0File`: file, sha256, generation_model, previous_state) and `runs/<run>/c0_input.java` for `--resume`. A `--c0` run never takes a found run, and a run with `config.c0` is never offered to another `gen`.
- Decided 15/12/2026 (Chính), after the committee review 1.1 (coverage criteria, SWT answers): `arrow gen --coverage <list>` (CLI only) = `statement` (always added), `branch`, `condition`, `multiple`, `mcdc`, `path`, `loop`, `ep`, `bva`, or `all` (P02 §3.5).
  - Blocks in `src/Arrow.Business/Prompts/coverage/` (written by Claude, version `coverage-v1`): `_common.md` then each criterion, appended to the c0 system prompt in `CoverageCriteria.Ordered` order; repair rounds get `_repair.md` (`{{coverage_criteria}}`): keep the tests of those criteria.
  - Default none: without the option the prompts are byte for byte `team-v1`. `run.json` `config.coverage`, kept by `--resume`; a warning says only statement and branch are measured.
- Decided 15/12/2026 (Chính): end users may replace ARROW's prompts with `arrow prompts list|show|export|set|reset` (P02 §3.6, `PromptsUseCase`), on top of `prompts.override_dir`.
  - Required placeholders only (`PromptTemplateStore.RequiredPlaceholders`): `cut_source`; for repair also `test_source` and `error_block`; `coverage_criteria`. Missing or unknown ones are `B2_TEMPLATE_INVALID`; leaving out the others is a warning. This replaced "the same set as the embedded file".
  - `set` writes into `ARROW_HOME/prompts` unless `prompts.override_dir` is set; `reset` never deletes files outside `ARROW_HOME/prompts`. `run.json` `prompts_custom`.
- Decided 19/12/2026 (Chính), reopening "IDE extension out of scope": a **VS Code extension** for end users, on the VS Code Marketplace, done by 23/12/2026 (defence 24/12). Spec P12; plan in PRs `ide/protocol`, `ide/extension`, `ide/release`.
  - The extension is a thin TypeScript shell in `extensions/vscode/` that runs the bundled single-file `arrow` with the hidden global option `--protocol jsonl` (P12 §3); it never repeats the work of the blocks.
  - It covers every end-user command and option, **not** `--c0*`, `repair.mechanism` or `prompts.strategy`.
  - One platform-specific `.vsix` per rid (`win32-x64`, `linux-x64`, `darwin-arm64`), attached to the GitHub Release; versions without a suffix go to the Marketplace with the secret `VSCE_PAT`. The listing is public, like the repo; publisher `arrow-team` (Chính, 19/12/2026), extension id `arrow-team.arrow-vscode`.
- Nothing is open for the team review any more.

## Secrets

- An LLM key is read only from `ARROW_SECRET_<REF>` environment variables (e.g. `ARROW_SECRET_TEAMO` for `https://api.teamorouter.com/v1`) or from the secret store.
- **Never** write a key into a file, a test, a commit, memory or chat output.
- Tests use the fake key `sk-test-SECRET-123`.
- Automated tests never call a real model; they use `FakeLlmClient`.

## Machine (Windows 11)

- .NET SDK 10.0.404 and 9.0.320 in `C:\Program Files\dotnet`.
- JDKs 8, 11, 17, 21 in `D:\Ky9\DoAn\ARROW\Java-version\runtime\jdk-<n>`. User environment variables `JAVA_HOME_<n>_X64` point to them (the CI convention). Plain `java` on PATH is Oracle JDK 17.
- Maven 3.9.16; Gradle 8.14.3 in `%LOCALAPPDATA%\Programs\gradle\gradle-8.14.3\bin` (on the user PATH); git; `gh`, logged in as `Duc-Chinh1907`.
- Validation repos for GĐ7 come from `D:\Ky9\DoAn\ARROW\preflight_manifest\*\technical_eligible_manifest.jsonl` (the strict ones are empty; Chính's choice, 14/11/2026).
- **Shell gotchas:**
  - The console is cp1252: set `PYTHONIOENCODING=utf-8` before printing Vietnamese from Python.
  - In GNU sed, `\|` means alternation; use the Edit tool for markdown tables.
  - In PowerShell 5.1, `Invoke-WebRequest` is slow and returns bytes for some text files; prefer `curl.exe`.

## Status

- Docs: done and reviewed (12/11/2026). The team review of the docs is in progress and does not block GĐ0.
- Plan: about 11.5–12 weeks, one phase after another; M1 demo after about 6.5 weeks (PLAN §7).
- GĐ0 step 1 done (12/11/2026): `docs/baseline-arrow-framework.md`. All 211 old test cases pass on net8.0 and net10.0; 117 of 164 methods are to be rewritten as parity tests.
- GĐ0 step 2 done (12/11/2026): solution scaffold pushed to `main`. Build with `dotnet build ARROW.slnx`, test with `dotnet test --solution ARROW.slnx` (Microsoft.Testing.Platform, set in `global.json`). Text files are LF everywhere (`.gitattributes`). In PowerShell 5.1, `Get-Content`/`Set-Content` corrupt UTF-8 files (they add a BOM and garble `§`), so edit files with the Edit tool or bash.
- `main` is protected (13/11/2026, Chính's choice): changes only through PRs, both `build-test` checks must pass, no approval needed (he codes alone), no admin bypass, no force-push. Work on `gd<n>/<task>` branches; merge with `gh pr merge <n> --merge --delete-branch` after CI is green.
- GĐ0 step 3 done (12/11/2026), branch `gd0/copy-assets`: 7 product prompts in `src/Arrow.Business/Prompts/`, `tools/tools.lock.json` (12 entries, no EvoSuite), 5 fixtures in `tests/fixtures/`. The sha256 values are in the commit messages, for comparison when the team changes a source.
- GĐ0 step 4 done (12/11/2026), PR `gd0/common`: `Arrow.Common` has `ArrowJson` (P00 §5), the shared enums and records (`ProjectTarget`, `CutInfo`, `TargetResult`, `RunInfo`, `ArrowEvent`), `ErrorCodes` (57 codes), `ErrorCatalog` (embedded vi/en JSON, `{name}` placeholders) and `ArrowException`. Its tests live in `Arrow.Business.Tests/Common`. Embedded resources whose names contain `.vi.`/`.en.` need `WithCulture="false"`.
- GĐ0 step 5 done (13/11/2026), PR `gd0/dataaccess`: `ArrowHome`, `UserConfigStore` (5 layers with origins), `SecretStore` (DPAPI / mode 600, env first), `RunStore`, `Redactor`, `AtomicFile`, `JsonlFile`, `ProcessRunner` (kills the tree, P00 §5 log, 2 MB + 2 MB above 5 MB); config records and `ArrowDefaults` (embedded `defaults.json`) in Common; `ConfigValidator` in Business. 107 tests pass.
  - `cmd.exe` prints in the console code page, not UTF-8: keep non-ASCII text out of `.cmd` test scripts.
- GĐ0 step 6 done (13/11/2026), PR `gd0/cli`: `CliApp` (System.CommandLine 2.0.14; root is a plain `Command` named `CliApp.CommandName = "arrow"` so help does not show the assembly name, which stays `Arrow.Cli` until the team decides the name), `Renderer` (rich/plain/json), `ExitCodes`, `config` and `secrets` commands, `ConfigUseCase`/`SecretsUseCase` in Business, `FileAppLog` (P09 §7). 139 tests pass, including E2E on the real executable.
  - Tests run the CLI in-process through `CliRunner` (`--home` temp folder, fake streams, empty environment); use `RunWithInputAsync` to pass stdin.
- GĐ0 step 7 done (13/11/2026), PR `gd0/fixtures`: `maven-no-tests` (Java 8, JUnit 5, no test), `maven-testng` (Java 11, TestNG 7.10), `maven-wrapper-junit5` (Java 11, `mvnw` → Maven 3.9.9), `maven-existing-arrowtest` (Java 8, JUnit 4, `_ArrowTest` exists → `_Arrow2Test`), each with README and `.arrow-sample/`; `NewFixtureTests` builds them on temp copies. 144 tests pass.
  - The 5 copied fixtures still lack `.arrow-sample/` and the README fields of P11 §2; add them in GĐ5, when block 4 needs them.
  - **Windows:** start Maven by its absolute path (`…\bin\mvn.cmd`). Starting `"mvn.cmd"` by name from .NET exits 1 with no output. Block 1 (GĐ2) must resolve build tools to absolute paths.
  - **TestNG + Surefire:** several classes are reported together in `TEST-TestSuite.xml`, and reports of an earlier run stay in `surefire-reports/` until `clean`; `junitreports/` holds duplicates. The report reader of GĐ2 must not count them twice.
- GĐ0 step 8 done (13/11/2026), PR `gd0/ci`: `.github/workflows/ci.yml` (P11 §5.1) on `windows-latest` and `ubuntu-latest`, green with 0 skipped tests. Test steps filter by xUnit trait: `--filter-not-trait "Category=Integration" --filter-not-trait "Category=E2E"`, `--filter-trait "Category=Integration"`, `--filter-trait "Category=E2E"` (Ubuntu only), each with `--ignore-exit-code 8`. Mark new integration tests `[Trait("Category", "Integration")]` or `"E2E"`, otherwise they run as unit tests.
  - Step still to add: `ARROW_HOME/config.json` pointing to the JDKs (GĐ2). `mvn verify` of java-helper was added in GĐ1.
  - Write paths in tests with `Path.Combine`/temp folders: `D:/x` is a relative path on Linux.
  - Since 16/12/2026 CI runs `arrow tools install` before the tests and caches the result (`arrow-tools-<OS>-<hash of tools.lock.json>`, folder `arrow-quality-tools` in the temp folder): failed downloads had skipped the measuring tests and failed two E2E tests on PRs #54 and #55.
- **GĐ0 is complete** (13/11/2026), branch protection included.
- GĐ1 done (13/11/2026), PR `gd1/java-helper`: java-helper copied verbatim (fingerprint `b687e0f2d605db9d`), then 1.1.0 with `list_classes` and the R03 §3.6 assertion kinds (25 JUnit tests); `JavaHelperClient`, `JavaHelperPool`, `JavaHelperJar` in `Arrow.DataAccess/JavaHelper`; CI runs `mvn verify` of java-helper before `dotnet build`. 160 .NET tests pass.
  - **Build order:** `mvn -q -f tools/java-helper/pom.xml package` (or `verify`) first, then `dotnet build`; the jar is embedded only if it exists. After changing java-helper, rebuild both, and keep `JavaHelperJar.Version` equal to `Main.VERSION`.
  - java-helper tests need a JDK ≥ 17 in `JAVA_HOME_17_X64` or `JAVA_HOME_21_X64`; without it or without the jar they are skipped.
- GĐ2 (block 1, P01) in 4 PRs (13/11/2026): #8 readers and rules (`Arrow.DataAccess/Build`, `Arrow.Business/Analysis`), #9 sources and tools (`Source/`, `Tools/`, `BuildExecutor`), #10 `ProjectAnalyzer`/`ModuleAnalyzer`/`AnalysisCache`, and the PR with `arrow inspect` and `arrow doctor` (`IInspectUseCase`, `IDoctorUseCase`, `IConfirmation`).
  - Block 1 keeps the user's project untouched: every integration test compares the fixture fingerprint before and after.
  - Tests of the commands use fake use cases: `CliRunner.Services` replaces them after `CompositionRoot` registers the real ones.
  - Real-repo trials (`arrow inspect … --repo <url> --ref <full sha>`; the ref must be a full SHA, a short one is refused): `gephi/graphstore` (Maven, TestNG, 1,841 tests, block 1 in 76 s), `intendia-oss/qualifier` (multi-module Maven, JDK 8, 12 s), `tolpp/memguard` (Gradle with a 2017 wrapper; see the PR).
  - Java allows a top-level class in a file with another name, so the source root comes from the package, not from the class name.
  - Run `arrow` from the build output: `dotnet src/Arrow.Cli/bin/Debug/net10.0/Arrow.Cli.dll <command> --home <short ascii folder>`.
- GĐ3 (LLM and block 2) in 3 PRs (13/11/2026): #12 the LLM layer (`Arrow.DataAccess/Llm`, `Arrow.Business/Llm`), #13 block 2 (`Arrow.Business/Generation`: `PromptTemplateStore`, `PromptBuilder`, `CodeExtractor`, `TestGenerator`), and the PR with `arrow setup`, `arrow models` and the model lines of `doctor`.
  - The chain for a run is `ReplayingLlmClient` → `LlmGateway` → provider client, built by `ILlmClientFactory.Create`; `CreateProvider` gives the bare client for `models test` and `doctor` (one send, no 20/60/120 s retries).
  - Tests of HTTP use `FakeHttp` and `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`), so no test waits for a retry.
  - `ARROW_FAKE_LLM=<rules file>` makes the CLI use `FakeLlmClient` (P11 §3.1) and print `[!] FAKE LLM` first.
  - The CLI wizard asks through `IWizardPrompter` (`SpectreWizardPrompter`); tests give a scripted one and `CliRunner.Interactive = true`.
  - **Not smoke-tested with a real model yet:** `ARROW_SECRET_TEAMO` was not set on the machine. Run `arrow setup`, then `arrow models test` once.
- GĐ4 (block 3 and milestone M1, P04) in 4 PRs: `gd4/classify`, `gd4/policy`, `gd4/verifier`, `gd4/gen`. Use the larger model for this phase.
  - PR `gd4/classify` (13/11/2026): verification models in `Arrow.Common/Verification` (`VerifyResult`: a null `State` is INFRA, written `"INFRA"`), and in `Arrow.Business/Repair` `JavacErrorParser` (maven-compiler-plugin 2.x, lint warnings under `-Werror`), `TestResultClassifier`, `RegressionChecker`, `SignatureBuilder`, `BuildErrorExtractor`, `FailureDiagnoser`, `CheckpointComparer`, `LineDiff`.
  - Where the P-spec changed the old behaviour: the project frame uses `project_structure.packages` and the CUT package, falling back to the first frame; error blocks are ≤ 60 lines and diffs ≤ 15 lines *including* the "more" line; first errors ≤ 200 characters including `…`; the REGRESSION block has a separate part for case (c); `initializationError` is not a failing method.
  - PR `gd4/policy` (13/11/2026): `AdaptiveRepairPolicy`, `RoundDecision` (`decision.json`), `RepairCounters`, `ChainVersion`, `RoundOutcome`, `IRepairPolicy` in `Arrow.Business/Repair`. The runner calls `DuplicateOf` before verifying, never applies an INFRA round, and fills `extra_context` and the `llm_*`/`build_seconds` fields of the decision. Stagnation is checked before the budget (P04 §6.3 pseudo-code).
  - PR `gd4/verifier` (14/11/2026): `Verifier` (`SuiteFiles`, `TaskContext`, `VerifyOptions`, `IVerifier`) and `ExtraContextBuilder` in `Arrow.Business/Repair`.
    - Each verification copies the snapshot to `work/<run>/v-<8 hex>`: steps 1–2 share it, step 5 gets another. Infrastructure retries also use new copies. The verifier makes paths in failures relative, since `FailureDiagnoser` does not see the workspace.
    - Logs go to `<OutputDir>/logs/<step>[-try<k>].log` and reports to `<OutputDir>/reports/<step>/`. The runner (PR 4) writes `verify.json`. c0 needs an output folder (e.g. `block3/c0/`) that P09 §5.2 does not list.
    - `extra_context` warnings come from java-helper failures; they never stop the round.
    - Unit tests use a fake `IBuildExecutor` and `FakeHelper` (`tests/Arrow.Business.Tests/Repair/VerifierTests.cs`). `VerifierIntegrationTests` run block 1 and then the verifier on the fixtures (about 4 min, including a 3 × 20 s timeout).
    - `ProcessRunnerTests` once asserted that stderr comes after stdout. Two pipes have no fixed order, so that assertion was wrong. `ProcessRunner` now waits for the null line of each stream.
  - PR `gd4/gen` (14/11/2026), **milestone M1**:
    - `RepairRunner` (`IRepairRunner`, `RepairOptions`, `FinalTestSuite` = `final.json`).
    - `GenerateTestsUseCase` (minimal: one class, blocks 1–3, `result.json`, `apply.json`, history line), `CutPicker` (shared with inspect), `RunProgress`.
    - `ProjectFileWriter` in `Arrow.DataAccess/Apply`, and `arrow gen`.
    - `IAnalyzerHost` also gives `JavaHelpers` and `Verifier`, so one java-helper pool serves blocks 1–3.
    - Scenarios: `tests/scenarios/valid-at-c0` and `o8-o3-o4-o7-o1`, for `maven-verify-junit4`/`PriceCalculator`. `GenExecutableTests` (E2E) run the executable with `ARROW_FAKE_LLM`.
    - Manual check: `arrow config set llm.providers.local '{"kind":"openai-compatible","base_url":"http://localhost:9/v1","secret_ref":null}'`, `arrow config set llm.models.fake '{"provider":"local","model_id":"fake-model"}'`, `arrow models default fake`, then `ARROW_FAKE_LLM=<rules.json> arrow gen PriceCalculator --project <copy> --no-metrics --yes`.
    - Real model (14/11/2026): Chính ran `arrow setup` (model `gpt6Luna` = `gpt-6-luna` on TeamoRouter, key `teamo` in the secret store); `arrow models test` OK; `arrow gen PriceCalculator --no-metrics --yes` on a copy of `maven-verify-junit4` gave c0 ASSERTION 5/6, then VALID in round 1, 46 s, 3.7k tokens; `mvn test` of the copy passes. **GĐ4 is complete.**
- GĐ5 (block 4, P05) in 3 PRs: `gd5/tools`, `gd5/parsers`, `gd5/quality`.
  - PR `gd5/tools` (14/11/2026): `ToolStore`/`ToolLock` in `Arrow.DataAccess/Tools` (`tools/tools.lock.json` embedded as `Arrow.DataAccess.Tools.tools.lock.json`; HTTPS from Maven Central or `ARROW_MAVEN_MIRROR`; sha256 check, `.part` then rename, `tools/tools.installed.json`; `EnsureMavenArtifactAsync` checks the `.sha1` of Maven Central), `ToolsUseCase`, `arrow tools list|install`. A real `arrow tools install` downloads the 12 tools in about 5 s and every sha256 matches.
  - PR `gd5/parsers` (14/11/2026): `Arrow.Common/Quality` (`CoverageResult`, `MutationResult` with `survivors_sample`, `SmellResult`, `ToolOutcome`, `QualityResult`), and in `Arrow.Business/Quality` `ResultParsers` (JaCoCo CSV, `mutations.xml`, tsDetect CSV), `PitSetup` (JDK, classpath, launch classpath, arguments) and `JacocoSetup` (agent option).
  - PR `gd5/quality` (14/11/2026):
    - `SuitePreparer`, `JacocoTool`, `PitTool`, `TsDetectTool`, `JavaRunner`, `QualityService` (`QualityTools.cs`), wired into `arrow gen` when the final suite is VALID and measuring is on.
    - `IBuildExecutor.RunAsync` takes `extraJavaToolOptions` (the JaCoCo agent). `IAnalyzerHost` also gives `Builds` and `Workspaces`.
    - Copies are `work/<run>/q-<tool>-<6 hex>` and `ts-<6 hex>`; files go to `targets/<cut>/block4/` (`jacoco.json`, `pit.json`, `tsdetect.json`, `outcome.json`, the raw CSV/XML and `logs/`).
    - `.arrow-sample/` added to `maven-verify-junit4`, `maven-multi-junit5`, `gradle-junit5`; READMEs give the measured values. The `maven-testng` README said 100% line and branch; the measurement gives 90% and 86%, since its sample never adds a positive amount.
    - `QualityIntegrationTests` measure the 4 fixtures (about 3 min; tools downloaded once into `%TEMP%/arrow-quality-tools`).
- **GĐ5 is complete** when PR `gd5/quality` is merged.
- GĐ5 is complete (PRs #19–#21).
- GĐ6 (full `arrow gen`, interactive session; P06, P07, P08) in PRs: `gd6/multi`, `gd6/apply`, `gd6/resume`, `gd6/show`, `gd6/display`, `gd6/repl`.
  - PR `gd6/multi` (14/11/2026):
    - `GenerateTestsUseCase` takes a `GenerateRequest` (several classes, `--package`, `--jobs`). It runs the cost estimate and question of P07 §4, then runs targets in parallel with `SemaphoreSlim(jobs)`, sharing one model client and block 1 per module (`AnalysisCache`).
    - A P03 stop starts no new target, and the exit codes follow P07 §9.
    - The per-target pipeline is `TargetPipeline` (`PipelineShared`, `TargetRun`); the write step is `ProjectApplier`, run after all targets. `TestWritePolicy` replaces it in `gd6/apply`.
    - `ToolStore` retries HTTP 429/5xx and network errors (2/5/10 s or `Retry-After` ≤ 30 s): Maven Central answered 429 after many test downloads. `GenExecutableTests` copy tools from `%TEMP%/arrow-quality-tools/tools`.
    - New scenario `tests/scenarios/two-classes`.
  - PR `gd6/apply` (14/11/2026):
    - `TestWritePolicy` and `ApplyStep` in `Arrow.Business/Apply` implement P06 in full, replacing `ProjectApplier`.
    - Checks: §3 (inside `test_root`, CUT unchanged, name still free).
    - Naming (§4.2): when the name appeared during the run, the policy picks the next `_Arrow<k>Test`, renames with java-helper `rename_class`, and verifies once more on a fresh copy (`targets/<cut>/apply/reverify`). If the file appears at the moment of writing, it renames once more.
    - Questions: one for one class, or one multi-select for several (`IConfirmation.ChooseManyAsync`, Spectre `MultiSelectionPrompt`). A changed CUT is never written with `--yes`.
    - `TargetRun` keeps the `TaskContext`, which the second verification needs.
  - PR `gd6/resume` (14/11/2026), P07 §5:
    - `arrow gen --resume <run>`, or an unfinished `gen` run of the same project from the last 7 days that the user agrees to resume (`--yes` agrees; no keyboard starts a new run).
    - The settings of the old run win, with a warning when the options differ.
    - The project must be unchanged: a local project must have the same `source_tree_hash` once the files this run wrote are ignored (`LocalProjectTree.SourceTreeHashWithout`, paths from `apply.json`); a repository must have the same commit. Otherwise `GEN_RESUME_MISMATCH`.
    - DONE targets other than BLOCKED/INFRA are kept; a kept target without `apply.json` still goes to the write step, rebuilt from `final.json` and `final.java`. Other targets are deleted and run again, and model calls replay from `llm_cache`. Block 1 runs again too, since `work/<run>` is deleted at the end of a run.
    - `IRunStore.Recent(limit)` lists runs newest first. Scenario `stop-at-second` gives a P03 stop at the second class.
  - PR `gd6/show` (14/11/2026):
    - `ShowRunUseCase` (`HistoryView`, `RunView`, `TargetView`, `RoundView`) and `ShowCommand`: `arrow history [--limit]`, `arrow show <run> [<class>]`, with `--json`.
    - A run that ends by Ctrl+C or an error also gets its `history.jsonl` line (P07 §8).
  - PR `gd6/display` (14/11/2026), P08 §3:
    - `GenEventPrinter` prints one line per block (`Khối 1 …` from the richer `B1.Done` message of `ProjectAnalyzer.Summary`, `Khối 2 c0 · tokens · s`, `Khối 3 c0: …` plus the round lines, `Khối 4 …`), `[i/n]` with several classes, and the time in plain mode.
    - Events go through a bounded channel; Info events are dropped when it is full (P07 §10).
    - Rich mode with several classes draws a Spectre `Live` table from the first started class.
    - `SettlingConfirmation` prints the queue and ends the live table before any question.
    - `IRenderer.Ansi` exposes the Spectre console of rich mode. Ctrl+C was already exit 3 through the cancellation token.
  - PR `gd6/repl` (14/11/2026), P08 §5:
    - `arrow` alone opens the session when there is a keyboard and no `--json`; otherwise it prints the help. Inside a session, a line of options only prints the help instead of opening a second session.
    - `ISessionUseCase` (`SessionUseCase`): banner from the build files of the root and of modules one folder below; class list from java-helper `list_classes` on every `src/main/java`; `HistoryFile` = `ARROW_HOME/repl_history`.
    - `Arrow.Cli/Repl`: `LineEditor` (`IKeySource`; history ≤ 500 lines, Tab, `/` lists the commands), `InteractiveSession` (slash commands → CLI arguments with `--project` and the `/model` override), `SpectreClassPicker` (asks a filter first: Spectre 0.57 has no search in `MultiSelectionPrompt`).
    - Ctrl+C: `Program` calls `CliApp.Interrupt()`, which cancels only the running command of the session; twice within 2 s leaves. `ConsoleKeySource` sets `Console.TreatControlCAsInput` while a line is edited.
    - Tests use a scripted `IKeySource`, a fake `ISessionUseCase` and a fake runner (`InteractiveSessionTests`, `LineEditorTests`).
  - PR `gd6/setup` (14/11/2026), P08 §2.5:
    - `arrow setup` has all 5 steps: `IMachineSetupUseCase` (`MachineChoice`, `MachineFound`) finds the JDKs and Maven/Gradle with the user's corrections on top of `java.*`, and saves only the corrected paths; step 5 asks whether to download the tools, which happens after `Lưu?` (`ToolsCommand.InstallAsync`), then `doctor`.
    - `SetupCommand.OfferFirstRunAsync`: the first `arrow` or `arrow gen` without a user `config.json` asks `Chưa thiết lập. Chạy arrow setup ngay?` (not with `--yes`, `--json` or no keyboard).
    - With several classes, `arrow gen` warnings start with the class name.
    - E2E `ThreeClassesOfAMultiModuleProject` (scenario `multi-module`): `shop-api` declares no test framework, so `TaxPolicy` ends COMPILE by stagnation (P01 §4.5); `OrderService` and `Greeter` (outside the reactor) are VALID; one baseline per module.
- GĐ7 (real repositories) in PRs #29 (`gd7/pilot`) and `gd7/fixes` (14/11/2026):
  - `tools/validation/sample_validation_set.py` → `docs/validation-set.json` (seed 20261114); results and decisions for the team in `docs/validation.md`. Chính chose 10 repositories (13 classes): 10 VALID, 1 REGRESSION, 1 BLOCKED, 1 INFRA.
  - Run validation from a copy of the build output (`%TEMP%/arrow-gd7/bin`), not from `bin/`, which a running `arrow` locks. Write class lists with LF: a CR stays in the last argument.
  - Fixes: pasted class names are trimmed and `TargetDir` replaces characters a folder cannot have; `ErrorCatalog.With` fills `run_id`/`log_path`; `doctor` checks the measuring tools; source roots include Gradle `include`s and Maven `<modules>` (subprojects without a build file); a leftover `work/<run>` is deleted before a run; test names in prompts ≤ 200 characters (`FailureDiagnoser.TestName`).
  - Decided by Chính (14/11/2026, PR `gd7/decisions`): no older PIT plugin (old JUnit Platform keeps `B4_PIT_FAILED`); a baseline timeout is not retried (`RunStepAsync(retryTimeout: false)`; network errors still are); a VALID suite with line < 30% or mutation 0% gets the live `B4.WeakSuite` warning before the write question (`TargetPipeline.WeakSuite`).
  - PR `gd7/resume-found` (#32): a run found without `--resume` whose project changed is not resumed; a new run starts with a warning (`StillTheSame`). Write path checked with `--project` on jaqy (twice, `_Arrow2Test`), fresco (nested module), jbock (Gradle) (`validation.md` §5.1).
  - **GĐ7 is complete** (15/11/2026): the team reviewed and accepted `docs/validation.md`; Ollama is not run (Chính's choice).
- GĐ8 (packaging, P11 §7–§8) in PRs #34 (`gd8/package`) and `gd8/release`:
  - `Arrow.Cli.csproj` packs the dotnet tool `ArrowDev` (command `arrow`, MIT, README inside). `Directory.Build.targets` writes the commit and build date as assembly metadata; `arrow --version` prints `arrow <ver> (commit <12 hex>, build <date>)`. **XML comments in MSBuild files must not contain `--`** (it broke restore with an empty `TargetFramework`).
  - `release.yml` on a tag `v*`: calls `ci.yml` (`workflow_call`), checks the tag against `<Version>` and `CHANGELOG.md`, publishes single files on each OS (osx-arm64 on macOS for the ad-hoc signature), renames them to `arrow`, packs the tool, writes `SHA256SUMS.txt`, creates the GitHub Release. No NuGet.org.
  - `docs/troubleshooting.md` is generated by `TroubleshootingDocTests` from `ErrorCatalog.vi.json`; after changing the catalog run that test with `ARROW_UPDATE_DOCS=1`.
  - The machine's `~/.m2` and `~/.gradle` are links to `D:\build_cache\.m2` and `D:\build_cache\.gradle`; when that folder disappeared (15/11/2026) Maven and Gradle failed, and it was recreated empty.
  - Trials: `v0.1.0-rc.1` failed on win-x64 (`tee /dev/stderr` in Git Bash on the Windows runner; tag left as it is), `v0.1.0-rc.2` released as a pre-release. `CliApp.Version` reads the informational version so that a suffix like `-rc.2` is kept.
  - Clean-machine check (P11 §9) on Windows Sandbox with rc.2: passed (`docs/release-check.md`); Ubuntu is left for after 0.1.0. The old sandbox kit in `D:\arrow-sandbox` is gone.
  - 0.1.0 released from PR `gd8/v0.1.0` with the tag `v0.1.0`.
- Team copy (Chính, 15/11/2026): the team repo `dungng2808/ARROW` holds this project in `ARROW_Developer_CLI/`, added with `git subtree add` (history kept) through its PR #3. This repo stays the source: development, CI and releases happen here. To bring changes into the team repo, use the clone `D:\arrow-team` (not `D:\Ky9\DoAn\ARROW`, which has uncommitted files): a branch from its `main`, `git subtree pull --prefix=ARROW_Developer_CLI https://github.com/Duc-Chinh1907/Arrow_Developer.git main`, then a PR there. Chính has push rights there, not admin.
- After 0.1.0 (15–16/11/2026), from the review `docs/phanbien/chay-song-song-khoi-1-va-khoi-4.md` §5 (parallel modes not done):
  - PR #41: block 4 compiles the suite once (`SuitePreparer` shares one copy; `QualityService` releases it) and skips PIT when JaCoCo line is 0%.
  - PR #42: block 1 reuses a baseline from `ARROW_HOME/cache/baseline/<key>.json` (`BaselineCacheKey`, `BaselineCacheStore`, 7 days; `--fresh-baseline`; `verification.baseline_cache`). P01 §6.2 marks it "khác R01".
  - 0.2.0 released from PR `gd8/v0.2.0` with the tag `v0.2.0`.
- `docs.zip` in the root is a copy Chính made for the team. Keep it out of git.
- Team test of 55 Java fixtures (11/12/2026, `ARROW-Kiem-Thu-Java/`, untracked, ran build `203fb8e` = `1ae898d` with `--rounds 2 --no-metrics`, Qwen): 39 match, 16 differ. TN1–TN3 and the pilot are finished and also ran `1ae898d`; cite that commit, not "0.2.0". Chính chose 4 changes that leave TN results unchanged (branch `post/diagnostics-and-warnings`):
  - `B1_CUT_UNPARSABLE` (58 codes) for a CUT whose file does not parse (`ProjectWorkspace.Unparsed`, `ClassLocator.Unparsable`);
  - `BuildFailureClassifier.IsMissingArtifact` knows Maven 3.9 BOM/parent/annotation-processor failures; `MissingArtifactLine` for the message; the other JDKs are still tried;
  - `SuiteChecks` + `B3.SuiteWarning` (P04 §7.1): `no_cut_method_called` (java-helper `called_methods`, classes only) and `changed_expectations` (`FinalTestSuite.ChangedExpectations`). Warnings only.
  - Not done, to decide after TN: a hanging test as a test outcome instead of INFRA (L01–L05), an embedded-DB hint in the prompt (B01–B05).
  - Merged as PR #52; synced to the team repo as its PR #14.
- 0.3.0 released from PR `gd8/v0.3.0` with the tag `v0.3.0` (11/12/2026): `prompts.strategy`, confirmed regressions, `team-v1` prompts, `repair.mechanism`, 12 rounds, `--c0`, and the changes of PR #52.
- VS Code extension (P12), PR `ide/protocol` (19/12/2026): `--protocol jsonl` in `src/Arrow.Cli/Protocol/`.
  - `ProtocolChannel` reads stdin on a background thread; an answer may come before its question; after the end of stdin every question gets null.
  - `ProtocolRenderer` (`RenderMode.Protocol`), `ProtocolConfirmation`, `ProtocolWizardPrompter`, `ProtocolEventSink`.
  - Commands test `renderer.IsStructured()` (JSON or protocol) instead of `Mode == Json`, and `context.CanPrompt` instead of `HasKeyboard`.
  - `{"t":"cancel"}` cancels the linked token of `CliApp.Execute`.
  - `RUN.Started` has `run_id`/`run_dir`; `APPLY.Planned` has `final`, `test_fqn`, `project_root`, `renamed`, `project_changed` (instead of the `W.Preview` event of the plan).
  - Tests: `ProtocolTests`, `ModelsSetupCommandTests.SetupRunsThroughTheProtocol`, E2E `GenExecutableTests.TheProtocolAsksBeforeWriting`. `CliRunner.RunWithStreamsAsync` takes a live stdin.
  - On Linux and macOS the secret store is a mode-600 file, so a test that greps `ARROW_HOME` for the key must skip `secrets/`.
- VS Code extension, PR `ide/extension` (19/12/2026), in `extensions/vscode/`: TypeScript 5.9, esbuild, engine `^1.95`, publisher `arrow-team` since PR `gd8/v0.4.0-rc.1` (was the placeholder `arrow-dev`).
  - Code without vscode imports, unit tested with vitest: `protocol.ts`, `args.ts`, `project.ts`, `runState.ts`, `client.ts` (`ArrowClient` spawns `arrow … --protocol jsonl`; a `.dll` path runs through `dotnet`).
  - VS Code side: `core.ts` (`Arrow`: log channel, `run`/`read`, questions as dialogs, `askHandler`), `gen.ts` (`GenController`), `commands.ts`, `views.ts` (`RunView`, `HistoryView`), `extension.ts`.
  - Tests: `npx vitest run`; `npm run build && npm run compile:integration && npm run test:integration`, which downloads VS Code into `.vscode-test/` and needs a built solution.
    - Tests pick the **newest** `Arrow.Cli.dll` (Debug or Release): an old Release build without `--protocol` failed them.
    - CI runs both on Ubuntu inside `build-test`, the integration test under `xvfb-run`.
  - F5 in `extensions/vscode` (`.vscode/launch.json`): set `arrow.path` to the Debug `Arrow.Cli.dll`, or copy a published single file into `extensions/vscode/bin/` (gitignored).
- VS Code extension, PR `ide/release` (19/12/2026), P12 §6:
  - `release.yml` `package` job: per rid, copies the single file into `extensions/vscode/bin/`, sets the vsix version to `<Version>` without suffix (`--pre-release` when there is one), `vsce package --target win32-x64|linux-x64|darwin-arm64` → `dist/arrow-vscode-<Version>-<target>.vsix`, checks the vsix holds `extension/bin/arrow[.exe]`.
  - Job `marketplace` (versions without suffix only) calls `marketplace.yml` since PR `post/marketplace-job`; see the 0.4.0 bullet.
  - `core.ts` sets the exec bit of `bin/arrow` on Linux/macOS. `ARROW_TEST_BUNDLED=1 npm run test:integration` tests the bundled single file instead of `arrow.path`.
  - Clean-machine check of the extension (19/12/2026, `docs/release-check.md`): Windows Sandbox and Ubuntu 24.04 in Docker, both 4/4 and `mvn test` pass. Kits outside the repo: `D:\arrow-sandbox\windows` (`arrow-test.wsb` maps the local JDK 17, Maven, Node, VS Code, `extensions/vscode` and `tests`; results in `out/`) and `D:\arrow-sandbox\linux` (Dockerfile; run with `docker run --init -e DONT_PROMPT_WSL_INSTALL=1`, since `xvfb-run` hangs as PID 1 and the VS Code CLI asks about WSL on Docker Desktop).
  - From that check (PR `post/libicu-doctor-hint`): the Linux single file needs `libicu` (documented, no invariant mode); `ErrorEntry.HintWithoutRun` (`hint_without_run`) replaces a `--resume {run_id}` hint when there is no run (`models test`, `doctor`, `setup`).
  - Chính created the Marketplace publisher `arrow-team` and the secret `VSCE_PAT` (19/12/2026).
- 0.4.0-rc.1 from PR `gd8/v0.4.0-rc.1` (19/12/2026): `<Version>` 0.4.0-rc.1, publisher `arrow-team`, `repository`/`bugs`/`homepage` in the extension's `package.json`; the tag `v0.4.0-rc.1` first runs the `.vsix` step of `release.yml`.
  - `v0.4.0-rc.1` stopped at the `.vsix` check on win-x64 (no `unzip` in Git Bash on the Windows runner; tag left as it is, no release). The check now uses Python `zipfile` (`python`, else `python3`); `v0.4.0-rc.2` from PR `gd8/v0.4.0-rc.2`.
- 0.4.0 released from PR `gd8/v0.4.0` with the tag `v0.4.0` (19/12/2026): the VS Code extension, its protocol and the fixes of PR #60; the `marketplace` job publishes `arrow-team.arrow-vscode` with `VSCE_PAT` (`docs/release-check.md`).
  - `VSCE_PAT`: token of Chính's Azure DevOps organization `ngochinh1925`, which had to be **disconnected from the Entra "Default Directory"** (otherwise `Access Denied … on the resource /arrow-team`: the token belongs to the directory user, the publisher to his personal Microsoft account). Scope Marketplace › Manage, All accessible organizations, 90 days: renew before about 18/03/2027, check with `npx @vscode/vsce verify-pat arrow-team`.
  - The job pushed 3 files and reported each as published, but only darwin-arm64 appeared; Chính uploaded win32-x64 and linux-x64 by hand. PR `post/marketplace-job`: `marketplace.yml` (called by `release.yml`, also `workflow_dispatch` with a version) runs `tools/release/publish-marketplace.sh`: the `.vsix` of the GitHub Release one platform at a time, skips a platform the Marketplace already serves (`vspackage?targetPlatform=`, 1-byte range), waits up to 15 min for each, fails on a missing one; `DRY_RUN=1` publishes nothing.
  - Users find it with `@id:arrow-team.arrow-vscode` (a search for "ARROW" ranks a new extension far down).
