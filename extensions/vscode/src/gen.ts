// `arrow gen` from the editor (P12 §4): pick classes, options, progress, preview before the write question, summary.
import * as fs from "fs";
import * as os from "os";
import * as path from "path";
import * as vscode from "vscode";
import { COVERAGE_CRITERIA, COVERAGE_LABELS, GenOptions, GenTarget, genArgs, parseBoundedInt } from "./args";
import { EXIT } from "./client";
import { Arrow, openFile, workspaceFolderOf } from "./core";
import { isMainJava, packageOfFolder, projectRootOf } from "./project";
import { AskLine } from "./protocol";
import { PlannedWrite, RunState } from "./runState";
import { HistoryView, RunView } from "./views";

interface TargetResult {
  cut_fqn: string;
  result: string;
  rounds_run?: number;
  error?: { code: string | null; message: string; hint: string | null } | null;
  apply?: { decision: string; path: string | null } | null;
  metrics?: Record<string, number | null> | null;
}

interface GenResult {
  run_id: string;
  run_dir: string;
  status: string;
  exit_code: number;
  targets: TargetResult[];
  warnings: string[];
}

export class GenController {
  private abort: AbortController | undefined;

  constructor(
    private readonly arrow: Arrow,
    private readonly runView: RunView,
    private readonly history: HistoryView,
  ) {}

  get running(): boolean {
    return this.abort !== undefined;
  }

  cancel(): void {
    if (this.abort) {
      this.arrow.log("[!] Đang huỷ…");
      this.abort.abort();
    }
  }

  /** One or several `.java` files of the same project. */
  async genFiles(files: string[], withOptions: boolean): Promise<void> {
    const java = files.filter(isMainJava);
    if (java.length === 0) {
      void vscode.window.showWarningMessage("Chọn file .java trong src/main/java.");
      return;
    }
    const roots = new Set(java.map((f) => projectRootOf(f, workspaceFolderOf(f) ?? path.dirname(f), fs.existsSync)));
    if (roots.size > 1) {
      void vscode.window.showWarningMessage("Các class được chọn thuộc nhiều project. Hãy chọn class của cùng một project.");
      return;
    }
    const project = [...roots][0] as string;
    const options = await this.options(withOptions, java.length);
    if (options) {
      await this.start({ kind: "files", project, files: java }, options, project);
    }
  }

  /** Every concrete class of a package folder (`--package`). */
  async genPackage(folder: string): Promise<void> {
    const packageName = packageOfFolder(folder);
    if (!packageName) {
      void vscode.window.showWarningMessage("Thư mục này không phải một package dưới src/main/java.");
      return;
    }
    const project = projectRootOf(path.join(folder, "_"), workspaceFolderOf(folder) ?? folder, fs.existsSync);
    const options = await this.options(true, 2);
    if (options) {
      await this.start({ kind: "package", project, packageName }, options, project);
    }
  }

  /** Classes picked from the workspace. */
  async genPick(): Promise<void> {
    const uris = await vscode.workspace.findFiles("**/src/main/java/**/*.java", "{**/node_modules/**,**/target/**,**/build/**,**/.git/**}", 5000);
    if (uris.length === 0) {
      void vscode.window.showWarningMessage("Không thấy class Java nào trong src/main/java của workspace.");
      return;
    }
    const items = uris
      .map((uri) => {
        const relative = vscode.workspace.asRelativePath(uri);
        const match = /src[\\/]main[\\/]java[\\/](.*)\.java$/.exec(relative);
        return { label: path.basename(uri.fsPath, ".java"), description: match ? (match[1] ?? "").replace(/[\\/]/g, ".") : relative, file: uri.fsPath };
      })
      .sort((a, b) => a.label.localeCompare(b.label));
    const picked = await vscode.window.showQuickPick(items, {
      title: "ARROW: Sinh test",
      placeHolder: "Gõ để lọc; chọn một hoặc nhiều class (phím cách), Enter để chạy",
      canPickMany: true,
      matchOnDescription: true,
    });
    if (picked && picked.length > 0) {
      await this.genFiles(
        picked.map((p) => p.file),
        false,
      );
    }
  }

  /** A class of a GitHub repository (`--repo`, `--ref`). */
  async genRepo(): Promise<void> {
    const url = await vscode.window.showInputBox({
      title: "ARROW: Sinh test từ repo GitHub (1/3)",
      prompt: "URL https của repo",
      placeHolder: "https://github.com/<chủ>/<repo>",
      ignoreFocusOut: true,
      validateInput: (v) => (/^https:\/\/github\.com\/[^/\s]+\/[^/\s]+/.test(v.trim()) ? null : "Cần URL dạng https://github.com/<chủ>/<repo>"),
    });
    if (!url) {
      return;
    }
    const ref = await vscode.window.showInputBox({
      title: "ARROW: Sinh test từ repo GitHub (2/3)",
      prompt: "Nhánh, tag hoặc SHA đầy đủ (để trống: nhánh mặc định)",
      ignoreFocusOut: true,
    });
    if (ref === undefined) {
      return;
    }
    const classes = await vscode.window.showInputBox({
      title: "ARROW: Sinh test từ repo GitHub (3/3)",
      prompt: "Tên class (tên ngắn hoặc FQN), cách nhau bằng dấu cách",
      ignoreFocusOut: true,
      validateInput: (v) => (v.trim().length > 0 ? null : "Cần ít nhất một class"),
    });
    if (!classes) {
      return;
    }
    const names = classes.split(/[\s,]+/).filter((c) => c.length > 0);
    const options = await this.options(false, names.length);
    if (options) {
      await this.start({ kind: "repo", url: url.trim(), ref: ref.trim() || undefined, classes: names }, options, workspaceFolderOf() ?? os.homedir());
    }
  }

  /** Continues an interrupted run (P07 §5); the settings of that run win. */
  async resume(runId: string, projectRoot?: string): Promise<void> {
    const cwd = projectRoot && fs.existsSync(projectRoot) ? projectRoot : (workspaceFolderOf() ?? os.homedir());
    await this.start({ kind: "resume", runId }, {}, cwd);
  }

  /** The options from the settings, or asked one by one when `ask`. Null when the user gave up. */
  private async options(ask: boolean, classes: number): Promise<GenOptions | null> {
    const defaults: GenOptions = {
      model: this.arrow.setting<string>("gen.model") || undefined,
      rounds: this.arrow.setting<number | null>("gen.rounds") ?? undefined,
      noMetrics: this.arrow.setting<boolean>("gen.noMetrics") ?? false,
      noPit: this.arrow.setting<boolean>("gen.noPit") ?? false,
      coverage: this.arrow.setting<string[]>("gen.coverage") ?? [],
      jobs: this.arrow.setting<number | null>("gen.jobs") ?? undefined,
    };
    if (!ask) {
      return defaults;
    }

    const title = "ARROW: Tuỳ chọn sinh test";
    const flagItems: { label: string; detail: string; key: keyof GenOptions; picked: boolean }[] = [
      { label: "Không sửa", detail: "Chỉ sinh và xác minh c0 (--no-repair)", key: "noRepair", picked: false },
      { label: "Không đo chất lượng", detail: "Bỏ khối 4: JaCoCo, PIT, tsDetect (--no-metrics)", key: "noMetrics", picked: defaults.noMetrics === true },
      { label: "Không đo mutation", detail: "Bỏ PIT, bước đo lâu nhất (--no-pit)", key: "noPit", picked: defaults.noPit === true },
      { label: "Đo baseline lại", detail: "Không dùng baseline đã lưu (--fresh-baseline)", key: "freshBaseline", picked: false },
      { label: "Không xác nhận regression", detail: "Test sẵn có fail ở bước 5 là regression ngay (--no-confirm-regression)", key: "noConfirmRegression", picked: false },
      { label: "Chạy thử (dry-run)", detail: "Chạy đủ nhưng không ghi vào project (--dry-run)", key: "dryRun", picked: false },
    ];
    const flags = await vscode.window.showQuickPick(flagItems, { title: `${title} (1/4)`, placeHolder: "Bật tuỳ chọn (phím cách), Enter để tiếp", canPickMany: true, ignoreFocusOut: true });
    if (!flags) {
      return null;
    }
    const options: GenOptions = { ...defaults, noMetrics: false, noPit: false };
    for (const f of flags) {
      (options as Record<string, unknown>)[f.key] = true;
    }

    const coverage = await vscode.window.showQuickPick(
      COVERAGE_CRITERIA.map((c) => ({ label: COVERAGE_LABELS[c] ?? c, criterion: c, picked: (defaults.coverage ?? []).includes(c) })),
      { title: `${title} (2/4)`, placeHolder: "Tiêu chí phủ yêu cầu model nhắm tới (để trống: không yêu cầu)", canPickMany: true, ignoreFocusOut: true },
    );
    if (!coverage) {
      return null;
    }
    options.coverage = coverage.map((c) => c.criterion);

    const models = await this.arrow.read<{ default_model: string | null; models: { name: string; host: string; model_id: string }[] }>(["models"]);
    if (models && models.models.length > 0) {
      const items = [
        { label: `Mặc định${models.default_model ? ` (${models.default_model})` : ""}`, name: "" },
        ...models.models.map((m) => ({ label: m.name, description: `${m.model_id} · ${m.host}`, name: m.name })),
      ];
      const model = await vscode.window.showQuickPick(items, { title: `${title} (3/4)`, placeHolder: "Model", ignoreFocusOut: true });
      if (!model) {
        return null;
      }
      options.model = model.name || undefined;
    }

    if (!options.noRepair) {
      const rounds = await vscode.window.showInputBox({
        title: `${title} (4/4)`,
        prompt: "Số vòng sửa tối đa, 1–12 (để trống: theo cấu hình, mặc định 5)",
        value: options.rounds ? String(options.rounds) : "",
        ignoreFocusOut: true,
        validateInput: (v) => (parseBoundedInt(v, 1, 12) === null ? "Nhập số từ 1 đến 12, hoặc để trống" : null),
      });
      if (rounds === undefined) {
        return null;
      }
      options.rounds = parseBoundedInt(rounds, 1, 12) ?? undefined;
    }

    if (classes > 1) {
      const jobs = await vscode.window.showInputBox({
        title,
        prompt: "Số class chạy song song, 1–8 (để trống: theo cấu hình)",
        value: options.jobs ? String(options.jobs) : "",
        ignoreFocusOut: true,
        validateInput: (v) => (parseBoundedInt(v, 1, 8) === null ? "Nhập số từ 1 đến 8, hoặc để trống" : null),
      });
      if (jobs === undefined) {
        return null;
      }
      options.jobs = parseBoundedInt(jobs, 1, 8) ?? undefined;
    }

    const budget = await vscode.window.showInputBox({
      title,
      prompt: "Ngân sách token của cả run (để trống: không giới hạn)",
      ignoreFocusOut: true,
      validateInput: (v) => (parseBoundedInt(v, 1, Number.MAX_SAFE_INTEGER) === null ? "Nhập một số nguyên dương, hoặc để trống" : null),
    });
    if (budget === undefined) {
      return null;
    }
    options.maxTokens = parseBoundedInt(budget, 1, Number.MAX_SAFE_INTEGER) ?? undefined;
    return options;
  }

  private async start(target: GenTarget, options: GenOptions, cwd: string): Promise<void> {
    if (this.abort) {
      const choice = await vscode.window.showWarningMessage("ARROW đang chạy một lần sinh test khác.", "Huỷ lần đó", "Để nó chạy");
      if (choice === "Huỷ lần đó") {
        this.cancel();
      }
      return;
    }

    const abort = new AbortController();
    this.abort = abort;
    const state = new RunState();
    this.runView.show(state);
    void vscode.commands.executeCommand("setContext", "arrow.running", true);
    void vscode.commands.executeCommand("arrow.run.focus");
    const previewed = new Set<string>();

    try {
      const outcome = await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Notification, title: "ARROW", cancellable: true },
        async (progress, token) => {
          token.onCancellationRequested(() => abort.abort());
          progress.report({ message: "Đang chuẩn bị…" });
          return this.arrow.run(genArgs(target, options), {
            cwd,
            signal: abort.signal,
            quiet: true,
            extra: {
              onEvent: (e) => {
                state.apply(e);
                this.runView.refresh();
                progress.report({ message: state.summary() });
              },
              ask: async (q: AskLine) => {
                const fresh = state.planned().filter((p) => !previewed.has(p.cut));
                if (fresh.length > 0 && (q.kind === "confirm" || q.kind === "one" || q.kind === "many")) {
                  fresh.forEach((p) => previewed.add(p.cut));
                  await this.preview(fresh);
                }
                return this.arrow.askHandler(q);
              },
            },
          });
        },
      );
      this.runView.refresh();
      if (outcome) {
        // Not awaited: the command ends while the notification waits for a click.
        void this.summarize(outcome.exitCode, outcome.cancelled, outcome.result as GenResult | undefined, outcome.errors[0]?.error ?? null, cwd);
      }
    } finally {
      this.abort = undefined;
      void vscode.commands.executeCommand("setContext", "arrow.running", false);
      this.history.refresh();
    }
  }

  /** Opens the test about to be written next to its place in the project (P12 §4 "Xem trước và ghi"). */
  private async preview(planned: PlannedWrite[]): Promise<void> {
    for (const p of planned.slice(0, 5)) {
      if (!p.final || !fs.existsSync(p.final)) {
        continue;
      }
      const target = path.join(p.projectRoot, p.path);
      const left = fs.existsSync(target) ? vscode.Uri.file(target) : this.arrow.virtualDoc(path.basename(p.path) + " (chưa có)", "");
      await vscode.commands.executeCommand("vscode.diff", left, vscode.Uri.file(p.final), `ARROW: ${path.basename(p.path)} (xem trước)`, { preview: false });
    }
  }

  private async summarize(exitCode: number, cancelled: boolean, result: GenResult | undefined, error: { code: string | null; message: string; hint: string | null } | null, cwd: string): Promise<void> {
    if (cancelled || exitCode === EXIT.cancelled) {
      const choice = await vscode.window.showWarningMessage("Đã huỷ. Phần đã xong được giữ lại để chạy tiếp.", "Chạy tiếp");
      if (choice === "Chạy tiếp" && result?.run_id) {
        await this.resume(result.run_id, cwd);
      }
      return;
    }
    if (!result) {
      const text = error ? `${error.code ?? ""} ${error.message}`.trim() : "ARROW dừng mà không có kết quả.";
      const choice = await vscode.window.showErrorMessage(error?.hint ? `${text} → ${error.hint}` : text, "Xem log");
      if (choice === "Xem log") {
        this.arrow.output.show(true);
      }
      return;
    }

    const targets = result.targets;
    for (const warning of new Set(result.warnings)) {
      this.arrow.log("[!] " + warning);
    }
    if (targets.length === 1) {
      const t = targets[0] as TargetResult;
      const written = t.apply?.decision === "written" && t.apply.path ? path.join(cwd, t.apply.path) : undefined;
      const finalJava = path.join(result.run_dir, "targets", safeDir(t.cut_fqn), "block3", "final.java");
      if (t.result === "VALID") {
        const metrics = describeMetrics(t.metrics);
        if (written) {
          const choice = await vscode.window.showInformationMessage(`${shortName(t.cut_fqn)}: VALID${metrics}. Đã ghi ${t.apply?.path}.`, "Mở file");
          if (choice === "Mở file") {
            await openFile(written);
          }
        } else {
          const choice = await vscode.window.showInformationMessage(`${shortName(t.cut_fqn)}: VALID${metrics}. Không ghi vào project (${decisionText(t.apply?.decision)}).`, "Mở bộ test");
          if (choice === "Mở bộ test") {
            await openFile(finalJava);
          }
        }
      } else {
        const reason = t.error ? ` · ${t.error.code ? t.error.code + " · " : ""}${t.error.message}` : "";
        const choice = await vscode.window.showWarningMessage(`${shortName(t.cut_fqn)}: ${t.result}${reason}`, "Xem log", "Mở bộ test");
        if (choice === "Xem log") {
          this.arrow.output.show(true);
        } else if (choice === "Mở bộ test") {
          await openFile(finalJava);
        }
      }
      return;
    }

    const valid = targets.filter((t) => t.result === "VALID").length;
    const written = targets.filter((t) => t.apply?.decision === "written").length;
    const choice = await vscode.window.showInformationMessage(`${valid}/${targets.length} class VALID · ${written} file đã ghi.`, "Xem lịch sử", "Xem log");
    if (choice === "Xem lịch sử") {
      void vscode.commands.executeCommand("arrow.history.focus");
    } else if (choice === "Xem log") {
      this.arrow.output.show(true);
    }
  }
}

function shortName(fqn: string): string {
  return fqn.slice(fqn.lastIndexOf(".") + 1);
}

/** `ProjectAnalyzer.TargetDir`: characters a folder cannot have become `_`. */
function safeDir(fqn: string): string {
  return fqn.replace(/[<>:"/\\|?*\u0000-\u001f]/g, "_");
}

function describeMetrics(m: Record<string, number | null> | null | undefined): string {
  if (!m) {
    return "";
  }
  const pct = (v: number | null | undefined) => (typeof v === "number" ? `${Math.round(v * 100)}%` : "-");
  return ` · line ${pct(m["line"])} · branch ${pct(m["branch"])} · mutation ${pct(m["mutation"])}`;
}

function decisionText(decision: string | undefined): string {
  switch (decision) {
    case "declined":
      return "đã chọn không ghi";
    case "dry_run":
      return "dry-run";
    case "remote_project":
      return "repo GitHub, chỉ lưu trong runs/";
    case "blocked":
      return "bị chặn";
    case "skipped_non_interactive":
      return "cần đồng ý";
    default:
      return decision ?? "-";
  }
}
