// What every command shares: the client, the log, the questions as VS Code dialogs, virtual documents.
import * as fs from "fs";
import * as path from "path";
import * as vscode from "vscode";
import { globalArgs } from "./args";
import { ArrowBinary, ArrowClient, RunHandlers, RunOutcome, binaryFromPath, bundledBinary } from "./client";
import { AnswerValue, AskLine, EventLine, LogLine, TableLine } from "./protocol";

/** Scheme of read-only documents made by the extension: empty left side of a diff, prompts, reports. */
export const DOC_SCHEME = "arrow-doc";

const BACK = "← Quay lại";

export class Arrow {
  readonly output: vscode.OutputChannel;
  readonly client: ArrowClient;
  /** Answers the questions of the CLI; dialogs, or a script in the integration tests (`ArrowApi.setAskHandler`). */
  askHandler: (q: AskLine) => Promise<AnswerValue> = askWithDialogs;
  private readonly docs = new Map<string, string>();
  private readonly docChanged = new vscode.EventEmitter<vscode.Uri>();
  private docCounter = 0;

  constructor(readonly context: vscode.ExtensionContext) {
    this.output = vscode.window.createOutputChannel("ARROW");
    this.client = new ArrowClient(
      () => this.binary(),
      () => globalArgs(this.setting<string>("home")),
    );
    context.subscriptions.push(
      this.output,
      vscode.workspace.registerTextDocumentContentProvider(DOC_SCHEME, {
        onDidChange: this.docChanged.event,
        provideTextDocumentContent: (uri) => this.docs.get(uri.path) ?? "",
      }),
    );
  }

  setting<T>(key: string): T | undefined {
    return vscode.workspace.getConfiguration("arrow").get<T>(key);
  }

  /** `arrow.path`, else the bundled file, else `arrow` on PATH. */
  binary(): ArrowBinary {
    const configured = (this.setting<string>("path") ?? "").trim();
    if (configured.length > 0) {
      return binaryFromPath(configured);
    }
    const bundled = bundledBinary(this.context.extensionPath);
    if (!fs.existsSync(bundled)) {
      return { command: "arrow", prefix: [] };
    }
    if (process.platform !== "win32") {
      // An installed .vsix may lose the executable bit of bin/arrow.
      try {
        fs.accessSync(bundled, fs.constants.X_OK);
      } catch {
        fs.chmodSync(bundled, 0o755);
      }
    }
    return { command: bundled, prefix: [] };
  }

  /** A read-only document with `text`; the name is shown in the tab. */
  virtualDoc(name: string, text: string): vscode.Uri {
    const uri = vscode.Uri.from({ scheme: DOC_SCHEME, path: `/${++this.docCounter}/${name}` });
    this.docs.set(uri.path, text);
    this.docChanged.fire(uri);
    return uri;
  }

  log(text: string): void {
    const time = new Date().toLocaleTimeString("vi-VN", { hour12: false });
    for (const line of text.replace(/\r/g, "").split("\n")) {
      if (line.length > 0) {
        this.output.appendLine(`${time} ${line}`);
        if (process.env["ARROW_EXT_LOG_CONSOLE"]) {
          // Integration tests read the log on the console.
          console.log(`[arrow] ${line}`);
        }
      }
    }
  }

  /**
   * Runs a command and logs everything. Questions become dialogs (P12 §3.3); `extra` adds handlers, e.g. the progress of gen.
   * A process that cannot start, or an old CLI, gives an error message and null.
   */
  async run(args: string[], options: { cwd?: string; signal?: AbortSignal; extra?: RunHandlers; quiet?: boolean } = {}): Promise<RunOutcome | null> {
    this.log("> arrow " + args.join(" "));
    try {
      const outcome = await this.client.run(
        { args, cwd: options.cwd, signal: options.signal },
        {
          onEvent: (e) => {
            this.logEvent(e);
            options.extra?.onEvent?.(e);
          },
          onLog: (l) => {
            this.logLine(l);
            options.extra?.onLog?.(l);
          },
          onTable: (t) => {
            this.logTable(t);
            options.extra?.onTable?.(t);
          },
          onRaw: (text) => this.log(text),
          ask: (q) => (options.extra?.ask ? options.extra.ask(q) : this.askHandler(q)),
        },
      );
      if (!options.quiet) {
        this.reportErrors(outcome);
      }
      return outcome;
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      const notFound = /ENOENT/.test(message);
      this.log("[X] " + message);
      const choice = await vscode.window.showErrorMessage(
        notFound ? "Không chạy được arrow: không tìm thấy file thực thi. Kiểm tra setting arrow.path." : "Không chạy được arrow: " + message,
        "Mở setting",
        "Xem log",
      );
      if (choice === "Mở setting") {
        void vscode.commands.executeCommand("workbench.action.openSettings", "arrow.path");
      } else if (choice === "Xem log") {
        this.output.show(true);
      }
      return null;
    }
  }

  /** The result object of a read command, or undefined after an error (already shown). */
  async read<T>(args: string[], cwd?: string): Promise<T | undefined> {
    const outcome = await this.run(args, { cwd });
    return outcome && outcome.exitCode === 0 ? (outcome.result as T) : undefined;
  }

  /** Shows the first error of a failed command, with its hint and a button to the log. */
  reportErrors(outcome: RunOutcome): void {
    if (outcome.exitCode === 0 || outcome.cancelled) {
      return;
    }
    const first = outcome.errors[0];
    if (!first) {
      return;
    }
    const text = first.error ? `${first.error.code ?? ""} ${first.error.message}`.trim() : first.text;
    const hint = first.error?.hint ?? first.hint;
    void vscode.window.showErrorMessage(hint ? `${text} → ${hint}` : text, "Xem log").then((c) => {
      if (c === "Xem log") {
        this.output.show(true);
      }
    });
  }

  private logEvent(e: EventLine): void {
    const marker = e.level === "ERROR" ? "[X]" : e.level === "WARNING" ? "[!]" : "[>]";
    const prefix = e.index && e.total && e.total > 1 ? `[${e.index}/${e.total}] ` : "";
    this.log(`${marker} ${prefix}${e.message}`);
  }

  private logLine(l: LogLine): void {
    const marker = { line: "", ok: "[OK] ", warn: "[!] ", step: "[>] ", fail: "[X] ", error: "[X] " }[l.level] ?? "";
    this.log(marker + l.text);
    if (l.hint) {
      this.log("  → Cách sửa: " + l.hint);
    }
    if (l.error?.log) {
      this.log("  Log: " + l.error.log);
    }
  }

  private logTable(t: TableLine): void {
    const widths = t.headers.map((h, i) => Math.max(h.length, ...t.rows.map((r) => (r[i] ?? "").length)));
    const format = (cells: string[]) => cells.map((c, i) => c.padEnd(widths[i] ?? 0)).join("  ").trimEnd();
    this.log([format(t.headers), widths.map((w) => "-".repeat(w)).join("  "), ...t.rows.map(format)].join("\n"));
  }
}

/** The questions of P12 §3.3 as VS Code dialogs. Escape gives null: "no" for a yes/no question, "back" in the setup wizard. */
export async function askWithDialogs(q: AskLine): Promise<AnswerValue> {
  switch (q.kind) {
    case "confirm": {
      const yes = "Có";
      const no = "Không";
      const choice = await vscode.window.showInformationMessage(q.question, { modal: true }, yes, no);
      return choice === undefined ? false : choice === yes;
    }
    case "one": {
      const items = (q.options ?? []).map((label, index) => ({ label, index }));
      const picked = await vscode.window.showQuickPick(items, { title: "ARROW", placeHolder: q.question, ignoreFocusOut: true });
      return picked ? picked.index : null;
    }
    case "many": {
      const items = (q.options ?? []).map((label, index) => ({ label, index, picked: q.preselected?.[index] ?? false }));
      const picked = await vscode.window.showQuickPick(items, { title: "ARROW", placeHolder: q.question, canPickMany: true, ignoreFocusOut: true });
      return picked ? picked.map((p) => p.index) : null;
    }
    case "select": {
      const items = (q.options ?? []).map((label, index) => ({ label, index }));
      if (q.can_go_back) {
        items.push({ label: BACK, index: -1 });
      }
      const picked = await vscode.window.showQuickPick(items, { title: "ARROW", placeHolder: q.question, ignoreFocusOut: true });
      return picked && picked.index >= 0 ? picked.index : null;
    }
    case "text": {
      const value = await vscode.window.showInputBox({
        title: "ARROW",
        prompt: q.question + " (Esc để quay lại)",
        value: typeof q.default === "string" ? q.default : "",
        ignoreFocusOut: true,
      });
      return value === undefined ? null : value;
    }
    case "secret": {
      const value = await vscode.window.showInputBox({
        title: "ARROW",
        prompt: q.question + " (Enter để bỏ qua, Esc để quay lại)",
        password: true,
        ignoreFocusOut: true,
      });
      return value === undefined ? null : value;
    }
    default:
      return null;
  }
}

/** The workspace folder of a file, or the first one. */
export function workspaceFolderOf(file?: string): string | undefined {
  if (file) {
    const folder = vscode.workspace.getWorkspaceFolder(vscode.Uri.file(file));
    if (folder) {
      return folder.uri.fsPath;
    }
  }
  return vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
}

/** Opens a file in the editor when it exists. */
export async function openFile(file: string | undefined | null, preview = false): Promise<void> {
  if (file && fs.existsSync(file)) {
    await vscode.window.showTextDocument(vscode.Uri.file(path.resolve(file)), { preview });
  } else if (file) {
    void vscode.window.showWarningMessage("Không thấy file " + file);
  }
}
