// Runs inside VS Code: the extension activates, its commands exist, the CodeLens appears and the CLI answers through it.
import * as assert from "assert";
import * as fs from "fs";
import * as path from "path";
import Mocha from "mocha";
import * as vscode from "vscode";
import type { ArrowApi } from "../../src/extension";
import type { AskLine } from "../../src/protocol";

export function run(): Promise<void> {
  const mocha = new Mocha({ ui: "bdd", timeout: 120_000, color: false });
  mocha.suite.emit("pre-require", global, "suite", mocha);

  describe("ARROW extension", () => {
    const workspace = process.env["ARROW_TEST_WORKSPACE"] as string;

    it("activates on a Java project and registers its commands", async () => {
      const extension = vscode.extensions.all.find((e) => e.packageJSON.name === "arrow-vscode");
      assert.ok(extension, "extension not found");
      await extension.activate();
      const commands = await vscode.commands.getCommands(true);
      for (const id of ["arrow.gen", "arrow.genFile", "arrow.setup", "arrow.doctor", "arrow.models", "arrow.secrets", "arrow.config", "arrow.tools", "arrow.prompts", "arrow.history.refresh"]) {
        assert.ok(commands.includes(id), id);
      }
    });

    it("shows ARROW: Sinh test above the class", async () => {
      const file = vscode.Uri.file(path.join(workspace, "src/main/java/com/acme/billing/PriceCalculator.java"));
      await vscode.window.showTextDocument(file);
      let lenses: vscode.CodeLens[] = [];
      for (let i = 0; i < 20 && lenses.length === 0; i++) {
        lenses = (await vscode.commands.executeCommand<vscode.CodeLens[]>("vscode.executeCodeLensProvider", file)) ?? [];
        await new Promise((r) => setTimeout(r, 250));
      }
      const titles = lenses.map((l) => l.command?.title ?? "");
      assert.ok(titles.some((t) => t.includes("ARROW: Sinh test")), titles.join(", "));
    });

    it("reads the configuration through the CLI", async () => {
      // config.open writes an empty config.json when it is missing, then opens it.
      await vscode.commands.executeCommand("arrow.config.open");
      const editor = vscode.window.activeTextEditor;
      assert.ok(editor && editor.document.fileName.endsWith("config.json"), editor?.document.fileName);
      assert.ok(editor.document.fileName.toLowerCase().startsWith((process.env["ARROW_TEST_HOME"] as string).toLowerCase()), editor.document.fileName);
    });

    // The demo path of P12 §4: CodeLens command → progress → preview diff → write question → file in the project.
    it("generates a test, previews it and writes it on Yes", async function () {
      if (!process.env["ARROW_TEST_MAVEN"]) {
        this.skip();
      }
      this.timeout(600_000);
      const extension = vscode.extensions.all.find((e) => e.packageJSON.name === "arrow-vscode")!;
      const api = (await extension.activate()) as ArrowApi;
      const asked: AskLine[] = [];
      api.setAskHandler(async (q) => {
        asked.push(q);
        return q.kind === "confirm" ? true : null;
      });

      const file = vscode.Uri.file(path.join(workspace, "src/main/java/com/acme/billing/PriceCalculator.java"));
      await vscode.commands.executeCommand("arrow.genFile", file);

      const written = path.join(workspace, "src/test/java/com/acme/billing/PriceCalculator_ArrowTest.java");
      assert.ok(fs.existsSync(written), "no test file; questions: " + JSON.stringify(asked));
      assert.ok(fs.readFileSync(written, "utf8").includes("class PriceCalculator_ArrowTest"));
      assert.ok(asked.some((q) => q.kind === "confirm" && q.question.includes("PriceCalculator_ArrowTest")), JSON.stringify(asked));
      const tabs = vscode.window.tabGroups.all.flatMap((g) => g.tabs).map((t) => t.label);
      assert.ok(tabs.some((label) => label.includes("xem trước")), tabs.join(", "));
      api.setAskHandler(undefined);
    });
  });

  return new Promise((resolve, reject) => mocha.run((failures) => (failures > 0 ? reject(new Error(`${failures} test(s) failed`)) : resolve())));
}
