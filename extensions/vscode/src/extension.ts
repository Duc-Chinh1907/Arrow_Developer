// Entry point of the ARROW extension (P12): commands, CodeLens, status bar, the two sidebar trees.
import * as fs from "fs";
import * as path from "path";
import * as vscode from "vscode";
import * as commands from "./commands";
import { Arrow, askWithDialogs, openFile } from "./core";
import { AnswerValue, AskLine } from "./protocol";
import { GenController } from "./gen";
import { isMainJava, testableClasses } from "./project";
import { HistoryNode, HistoryView, RunView } from "./views";

let controller: GenController | undefined;

/** What `activate` returns; only the integration tests use it, to answer the questions without dialogs. */
export interface ArrowApi {
  setAskHandler(handler: ((q: AskLine) => Promise<AnswerValue>) | undefined): void;
}

export function activate(context: vscode.ExtensionContext): ArrowApi {
  const arrow = new Arrow(context);
  const runView = new RunView();
  const history = new HistoryView(arrow);
  const gen = new GenController(arrow, runView, history);
  controller = gen;

  const status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 50);
  status.command = "arrow.models";
  status.tooltip = "ARROW: model mặc định. Bấm để đổi.";
  const refreshStatus = async () => {
    const model = await commands.defaultModel(arrow);
    status.text = model === undefined ? "$(beaker) ARROW" : `$(beaker) ARROW: ${model ?? "chưa có model"}`;
    status.show();
  };
  void refreshStatus();

  const activeFile = (uri?: vscode.Uri) => (uri?.scheme === "file" ? uri.fsPath : vscode.window.activeTextEditor?.document.uri.fsPath);
  const register = (id: string, run: (...args: never[]) => unknown) => context.subscriptions.push(vscode.commands.registerCommand(id, run));

  context.subscriptions.push(
    status,
    vscode.window.registerTreeDataProvider("arrow.run", runView),
    vscode.window.registerTreeDataProvider("arrow.history", history),
    vscode.languages.registerCodeLensProvider({ language: "java", scheme: "file" }, new GenCodeLens(arrow)),
    vscode.workspace.onDidChangeConfiguration((e) => {
      if (e.affectsConfiguration("arrow.path") || e.affectsConfiguration("arrow.home")) {
        void refreshStatus();
        history.refresh();
      }
    }),
  );

  // Sinh test
  register("arrow.gen", () => gen.genPick());
  register("arrow.genFile", (uri?: vscode.Uri) => {
    const file = activeFile(uri);
    return file ? gen.genFiles([file], false) : gen.genPick();
  });
  register("arrow.genFileWithOptions", (uri?: vscode.Uri) => {
    const file = activeFile(uri);
    return file ? gen.genFiles([file], true) : gen.genPick();
  });
  register("arrow.genFiles", (uri?: vscode.Uri, selected?: vscode.Uri[]) => {
    const uris = selected && selected.length > 0 ? selected : uri ? [uri] : [];
    return gen.genFiles(
      uris.map((u) => u.fsPath),
      false,
    );
  });
  register("arrow.genPackage", (uri?: vscode.Uri) => (uri ? gen.genPackage(uri.fsPath) : undefined));
  register("arrow.genRepo", () => gen.genRepo());
  register("arrow.cancel", () => gen.cancel());

  // Các lệnh khác
  register("arrow.inspect", (uri?: vscode.Uri) => commands.inspect(arrow, activeFile(uri)));
  register("arrow.setup", () => commands.setup(arrow, () => void refreshStatus()));
  register("arrow.doctor", () => commands.doctor(arrow));
  register("arrow.models", () => commands.chooseModel(arrow, () => void refreshStatus()));
  register("arrow.models.add", () => commands.addModel(arrow, () => void refreshStatus()));
  register("arrow.models.test", () => commands.testModel(arrow));
  register("arrow.secrets", () => commands.secrets(arrow));
  register("arrow.config", () => commands.config(arrow));
  register("arrow.config.open", () => commands.openConfig(arrow));
  register("arrow.tools", () => commands.tools(arrow));
  register("arrow.prompts", () => commands.prompts(arrow));
  register("arrow.prompts.export", () => commands.exportPrompts(arrow));
  register("arrow.showOutput", () => arrow.output.show(true));

  // Lịch sử
  register("arrow.history.refresh", () => history.refresh());
  register("arrow.history.openFile", (file: string) => openFile(file, true));
  register("arrow.history.openFinal", (node: HistoryNode) => {
    if (node?.kind === "target") {
      return openFile(path.join(node.runDir, "targets", node.cut.replace(/[<>:"/\\|?*\u0000-\u001f]/g, "_"), "block3", "final.java"));
    }
    return undefined;
  });
  register("arrow.history.openRunFolder", (node: HistoryNode) => {
    const dir = node?.kind === "run" ? history.runDir(node.run.run_id) : node?.kind === "target" ? node.runDir : undefined;
    if (dir && fs.existsSync(dir)) {
      void vscode.commands.executeCommand("revealFileInOS", vscode.Uri.file(dir));
    } else if (node?.kind === "run") {
      void vscode.window.showInformationMessage("Mở run trong cây (bấm mũi tên) rồi thử lại.");
    }
  });
  register("arrow.history.resume", async (node: HistoryNode) => {
    if (node?.kind !== "run") {
      return;
    }
    const show = await arrow.read<{ run: { project?: { root?: string | null } } }>(["show", node.run.run_id]);
    await gen.resume(node.run.run_id, show?.run.project?.root ?? undefined);
  });

  return {
    setAskHandler: (handler) => {
      arrow.askHandler = handler ?? askWithDialogs;
    },
  };
}

export function deactivate(): void {
  // A running gen is cancelled like Ctrl+C; the run can be resumed later (P07 §5).
  controller?.cancel();
}

/** "ARROW: Sinh test" above each concrete class of src/main/java. */
class GenCodeLens implements vscode.CodeLensProvider {
  private readonly changed = new vscode.EventEmitter<void>();
  readonly onDidChangeCodeLenses = this.changed.event;

  constructor(private readonly arrow: Arrow) {
    vscode.workspace.onDidChangeConfiguration((e) => {
      if (e.affectsConfiguration("arrow.codeLens")) {
        this.changed.fire();
      }
    });
  }

  provideCodeLenses(document: vscode.TextDocument): vscode.CodeLens[] {
    if (this.arrow.setting<boolean>("codeLens") === false || !isMainJava(document.uri.fsPath)) {
      return [];
    }
    return testableClasses(document.getText()).flatMap(({ line }) => {
      const range = new vscode.Range(line, 0, line, 0);
      return [
        new vscode.CodeLens(range, { title: "$(beaker) ARROW: Sinh test", command: "arrow.genFile", arguments: [document.uri] }),
        new vscode.CodeLens(range, { title: "Tuỳ chọn…", command: "arrow.genFileWithOptions", arguments: [document.uri] }),
        new vscode.CodeLens(range, { title: "Phân tích", command: "arrow.inspect", arguments: [document.uri] }),
      ];
    });
  }
}
