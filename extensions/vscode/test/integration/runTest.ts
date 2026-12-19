// Starts a real VS Code with the extension (P12 §7). The CLI is the build output of the solution, used through arrow.path.
import { execFileSync } from "child_process";
import * as fs from "fs";
import * as os from "os";
import * as path from "path";
import { runTests } from "@vscode/test-electron";

async function main(): Promise<void> {
  const extensionDevelopmentPath = path.resolve(__dirname, "../../..");
  const extensionTestsPath = path.resolve(__dirname, "suite.js");
  const repo = path.resolve(extensionDevelopmentPath, "../..");
  // The newest build: an old Release build may lack --protocol.
  const dll = ["Release", "Debug"]
    .map((c) => path.join(repo, "src/Arrow.Cli/bin", c, "net10.0/Arrow.Cli.dll"))
    .filter((p) => fs.existsSync(p))
    .sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0];
  // ARROW_TEST_BUNDLED=1: the single file in bin/, as in an installed .vsix (P12 §6), without arrow.path.
  const bundled = process.env["ARROW_TEST_BUNDLED"] === "1" ? path.join(extensionDevelopmentPath, "bin", process.platform === "win32" ? "arrow.exe" : "arrow") : undefined;
  if (bundled && !fs.existsSync(bundled)) {
    throw new Error("No " + bundled);
  }
  if (!dll && !bundled) {
    throw new Error("Build the solution first: dotnet build ARROW.slnx");
  }

  // A workspace with the fixture maven-verify-junit4 and settings that point to the CLI and a fresh ARROW_HOME.
  const workspace = fs.mkdtempSync(path.join(os.tmpdir(), "arrow-ext-ws-"));
  const home = fs.mkdtempSync(path.join(os.tmpdir(), "arrow-ext-home-"));
  fs.cpSync(path.join(repo, "tests/fixtures/maven-verify-junit4"), workspace, { recursive: true });
  fs.mkdirSync(path.join(workspace, ".vscode"), { recursive: true });
  fs.writeFileSync(path.join(workspace, ".vscode/settings.json"), JSON.stringify({ ...(bundled ? {} : { "arrow.path": dll }), "arrow.home": home, "arrow.gen.noMetrics": true }, null, 2));

  // A model that only the fake client answers (P11 §3), with the scenario where c0 is VALID.
  const arrow = (...args: string[]) =>
    bundled ? execFileSync(bundled, [...args, "--home", home], { stdio: "pipe" }) : execFileSync("dotnet", [dll as string, ...args, "--home", home], { stdio: "pipe" });
  arrow("config", "set", "llm.providers.local", '{"kind":"openai-compatible","base_url":"http://localhost:9/v1","secret_ref":null}');
  arrow("config", "set", "llm.models.fake", '{"provider":"local","model_id":"fake-model"}');
  arrow("models", "default", "fake");
  const rules = path.join(repo, "tests/scenarios/valid-at-c0/rules.json");
  let maven = "";
  try {
    execFileSync(process.platform === "win32" ? "where" : "which", ["mvn"], { stdio: "pipe" });
    maven = "1";
  } catch {
    console.log("Maven is not on PATH: the gen test is skipped.");
  }

  await runTests({
    extensionDevelopmentPath,
    extensionTestsPath,
    launchArgs: [workspace, "--disable-extensions", "--skip-welcome", "--skip-release-notes"],
    extensionTestsEnv: { ARROW_TEST_WORKSPACE: workspace, ARROW_TEST_HOME: home, ARROW_EXT_LOG_CONSOLE: "1", ARROW_FAKE_LLM: rules, ARROW_TEST_MAVEN: maven },
  });
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
