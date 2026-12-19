// The two trees of the ARROW sidebar: the running `gen`, and the history (`arrow history` / `arrow show`).
import * as vscode from "vscode";
import { Arrow } from "./core";
import { BLOCK_LABELS, Block, RunState, TargetState } from "./runState";

// ---------------------------------------------------------------------------------------------------------------- current run

type RunNode =
  | { kind: "target"; target: TargetState }
  | { kind: "block"; block: Block; text: string; level: string; done: boolean; running: boolean }
  | { kind: "round"; text: string }
  | { kind: "note"; text: string };

export class RunView implements vscode.TreeDataProvider<RunNode> {
  private readonly changed = new vscode.EventEmitter<void>();
  readonly onDidChangeTreeData = this.changed.event;
  state: RunState | undefined;
  private pending: NodeJS.Timeout | undefined;

  show(state: RunState): void {
    this.state = state;
    this.refresh();
  }

  /** Redraws at most every 200 ms: a run sends many events. */
  refresh(): void {
    if (!this.pending) {
      this.pending = setTimeout(() => {
        this.pending = undefined;
        this.changed.fire();
      }, 200);
    }
  }

  getChildren(node?: RunNode): RunNode[] {
    const state = this.state;
    if (!state) {
      return [];
    }
    if (!node) {
      const targets: RunNode[] = [...state.targets.values()].map((target) => ({ kind: "target", target }));
      return [...targets, ...state.notes.map((text): RunNode => ({ kind: "note", text }))];
    }
    if (node.kind === "target") {
      const t = node.target;
      const children: RunNode[] = [];
      for (const block of ["B1", "B2", "B3", "B4", "APPLY"] as Block[]) {
        const line = t.blocks.get(block);
        if (line) {
          children.push({ kind: "block", block, text: line.text, level: line.level, done: line.done, running: t.state === "running" && !line.done });
          if (block === "B3") {
            children.push(...t.rounds.map((text): RunNode => ({ kind: "round", text })));
          }
        }
      }
      children.push(...t.warnings.map((text): RunNode => ({ kind: "note", text: "! " + text })));
      return children;
    }
    return [];
  }

  getTreeItem(node: RunNode): vscode.TreeItem {
    switch (node.kind) {
      case "target": {
        const t = node.target;
        const item = new vscode.TreeItem(t.name, vscode.TreeItemCollapsibleState.Expanded);
        item.description = t.result ?? (t.state === "waiting" ? "chờ" : t.state === "running" ? "đang chạy" : "");
        item.tooltip = t.fqn;
        item.iconPath =
          t.state === "running"
            ? new vscode.ThemeIcon("sync~spin")
            : t.state === "waiting"
              ? new vscode.ThemeIcon("circle-outline")
              : t.result === "VALID"
                ? new vscode.ThemeIcon("pass", new vscode.ThemeColor("testing.iconPassed"))
                : new vscode.ThemeIcon("error", new vscode.ThemeColor("testing.iconFailed"));
        return item;
      }
      case "block": {
        const item = new vscode.TreeItem(BLOCK_LABELS[node.block]);
        item.description = node.text;
        item.tooltip = node.text;
        item.iconPath =
          node.level === "ERROR"
            ? new vscode.ThemeIcon("error", new vscode.ThemeColor("testing.iconFailed"))
            : node.running
              ? new vscode.ThemeIcon("loading~spin")
              : new vscode.ThemeIcon("check");
        return item;
      }
      case "round": {
        const item = new vscode.TreeItem(node.text.trim());
        item.iconPath = new vscode.ThemeIcon("debug-step-over");
        return item;
      }
      case "note": {
        const item = new vscode.TreeItem(node.text);
        item.tooltip = node.text;
        item.iconPath = new vscode.ThemeIcon(node.text.startsWith("!") ? "warning" : "info");
        return item;
      }
    }
  }
}

// ---------------------------------------------------------------------------------------------------------------- history

interface HistoryRun {
  run_id: string;
  started_at: string;
  project_name: string | null;
  cuts: string[];
  valid: number;
  written: number;
  status: string;
}

interface ShowRun {
  run: { run_id: string; status: string; project?: { root?: string | null } };
  run_dir: string;
  targets: { cut_fqn: string; state: string; result: { result?: string; rounds_run?: number; metrics?: Record<string, number | null> | null } | null }[];
}

interface ShowTarget {
  rounds: { round: number; level: number | null; result: string; comparison: string | null; decision: string | null }[];
  files: Record<string, string | null>;
}

export type HistoryNode =
  | { kind: "run"; run: HistoryRun }
  | { kind: "target"; runId: string; runDir: string; cut: string; result?: string; detail: string }
  | { kind: "round"; text: string }
  | { kind: "file"; label: string; path: string };

const FILE_LABELS: Record<string, string> = {
  final: "Bộ test cuối (final.java)",
  c0: "Bộ test đầu tiên (c0)",
  result: "result.json",
  final_json: "final.json",
  metadata: "metadata.json",
  quality: "Chất lượng (outcome.json)",
  apply: "apply.json",
};

export class HistoryView implements vscode.TreeDataProvider<HistoryNode> {
  private readonly changed = new vscode.EventEmitter<void>();
  readonly onDidChangeTreeData = this.changed.event;
  private readonly runDirs = new Map<string, string>();

  constructor(private readonly arrow: Arrow) {}

  refresh(): void {
    this.changed.fire();
  }

  runDir(runId: string): string | undefined {
    return this.runDirs.get(runId);
  }

  async getChildren(node?: HistoryNode): Promise<HistoryNode[]> {
    if (!node) {
      const history = await this.arrow.read<{ runs: HistoryRun[] }>(["history", "--limit", "30"]);
      return (history?.runs ?? []).map((run) => ({ kind: "run", run }));
    }
    if (node.kind === "run") {
      const show = await this.arrow.read<ShowRun>(["show", node.run.run_id]);
      if (!show) {
        return [];
      }
      this.runDirs.set(node.run.run_id, show.run_dir);
      return show.targets.map((t) => ({
        kind: "target",
        runId: node.run.run_id,
        runDir: show.run_dir,
        cut: t.cut_fqn,
        result: t.result?.result,
        detail: describeTarget(t.result),
      }));
    }
    if (node.kind === "target") {
      const show = await this.arrow.read<ShowTarget>(["show", node.runId, node.cut]);
      if (!show) {
        return [];
      }
      const rounds = show.rounds.map((r): HistoryNode => ({
        kind: "round",
        text: `${r.round === 0 ? "c0" : `vòng ${r.round}`}${r.level ? ` · mức ${r.level}` : ""} → ${r.result}${r.comparison ? ` · ${r.comparison}` : ""}${r.decision ? ` · ${r.decision}` : ""}`,
      }));
      const files = Object.entries(show.files)
        .filter((entry): entry is [string, string] => typeof entry[1] === "string")
        .map(([key, file]): HistoryNode => ({ kind: "file", label: FILE_LABELS[key] ?? key, path: file }));
      return [...rounds, ...files];
    }
    return [];
  }

  getTreeItem(node: HistoryNode): vscode.TreeItem {
    switch (node.kind) {
      case "run": {
        const r = node.run;
        const item = new vscode.TreeItem(`${formatTime(r.started_at)} · ${r.project_name ?? "?"}`, vscode.TreeItemCollapsibleState.Collapsed);
        item.description = `${r.valid}/${r.cuts.length} VALID · ${r.written} đã ghi · ${r.status}`;
        item.tooltip = `${r.run_id}\n${r.cuts.join(", ")}`;
        item.contextValue = r.status === "COMPLETED" ? "run" : "run-unfinished";
        item.iconPath = new vscode.ThemeIcon(r.status === "COMPLETED" ? (r.valid === r.cuts.length ? "pass" : "warning") : "debug-pause");
        return item;
      }
      case "target": {
        const item = new vscode.TreeItem(node.cut.slice(node.cut.lastIndexOf(".") + 1), vscode.TreeItemCollapsibleState.Collapsed);
        item.description = node.detail;
        item.tooltip = node.cut;
        item.contextValue = "target";
        item.iconPath =
          node.result === "VALID"
            ? new vscode.ThemeIcon("pass", new vscode.ThemeColor("testing.iconPassed"))
            : new vscode.ThemeIcon("error", new vscode.ThemeColor("testing.iconFailed"));
        return item;
      }
      case "round": {
        const item = new vscode.TreeItem(node.text);
        item.iconPath = new vscode.ThemeIcon("debug-step-over");
        return item;
      }
      case "file": {
        const item = new vscode.TreeItem(node.label);
        item.iconPath = vscode.ThemeIcon.File;
        item.resourceUri = vscode.Uri.file(node.path);
        item.command = { command: "arrow.history.openFile", title: "Mở file", arguments: [node.path] };
        return item;
      }
    }
  }
}

function describeTarget(result: ShowRun["targets"][number]["result"]): string {
  if (!result) {
    return "chưa xong";
  }
  const parts = [result.result ?? "?"];
  if (result.rounds_run) {
    parts.push(`${result.rounds_run} vòng`);
  }
  const m = result.metrics;
  if (m) {
    const pct = (v: number | null | undefined) => (typeof v === "number" ? `${Math.round(v * 100)}%` : "-");
    parts.push(`line ${pct(m["line"])} · branch ${pct(m["branch"])} · mutation ${pct(m["mutation"])}`);
  }
  return parts.join(" · ");
}

function formatTime(iso: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString("vi-VN", { hour12: false, day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}
