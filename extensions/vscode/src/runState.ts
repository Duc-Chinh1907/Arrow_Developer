// The state of the running `gen`, rebuilt from its events (P07 §10). Pure code, unit tested; the tree view draws it.
import { EventLine } from "./protocol";

export type Block = "B1" | "B2" | "B3" | "B4" | "APPLY";

export const BLOCK_LABELS: Record<Block, string> = {
  B1: "Khối 1 · Phân tích",
  B2: "Khối 2 · Sinh test",
  B3: "Khối 3 · Xác minh và sửa",
  B4: "Khối 4 · Đo chất lượng",
  APPLY: "Ghi file",
};

export interface BlockLine {
  text: string;
  level: EventLine["level"];
  done: boolean;
}

/** What APPLY.Planned says, for the preview before the write question (P12 §3.2). */
export interface PlannedWrite {
  cut: string;
  path: string;
  final: string;
  projectRoot: string;
  renamed: boolean;
  projectChanged: boolean;
}

export interface TargetState {
  fqn: string;
  name: string;
  state: "waiting" | "running" | "done";
  result?: string;
  blocks: Map<Block, BlockLine>;
  rounds: string[];
  warnings: string[];
  planned?: PlannedWrite;
}

/** Event types that end a block. */
const BLOCK_DONE = new Set(["B1.Done", "B1.Blocked", "B2.Candidate", "B3.Final", "B4.Done", "APPLY.Written", "APPLY.Skipped"]);

export class RunState {
  runId?: string;
  runDir?: string;
  finished = false;
  readonly targets = new Map<string, TargetState>();
  /** Run-level lines: estimate, stop, warnings without a class. */
  readonly notes: string[] = [];

  apply(e: EventLine): void {
    const data = e.data ?? {};
    switch (e.type) {
      case "RUN.Started":
        this.runId = str(data["run_id"]) ?? this.runId;
        this.runDir = str(data["run_dir"]) ?? this.runDir;
        return;
      case "RUN.TargetsResolved":
        for (const fqn of Array.isArray(data["targets"]) ? (data["targets"] as unknown[]) : []) {
          if (typeof fqn === "string") {
            this.target(fqn);
          }
        }
        return;
      case "RUN.TargetStarted":
        if (e.cut_fqn) {
          this.target(e.cut_fqn).state = "running";
        }
        return;
      case "RUN.TargetDone":
        if (e.cut_fqn) {
          const t = this.target(e.cut_fqn);
          t.state = "done";
          t.result = str(data["result"]) ?? t.result;
        }
        return;
      case "RUN.Finished":
        this.finished = true;
        for (const t of this.targets.values()) {
          if (t.state === "running") {
            t.state = "done";
          }
        }
        this.notes.push(e.message);
        return;
    }

    if (!e.cut_fqn) {
      if (e.type !== "RUN.TargetStarted" && (e.level !== "INFO" || e.type === "RUN.Estimate" || e.type === "RUN.Stopping")) {
        this.notes.push(e.message);
      }
      return;
    }

    const t = this.target(e.cut_fqn);
    if (t.state === "waiting") {
      t.state = "running";
    }
    if (e.level === "WARNING") {
      t.warnings.push(e.message);
    }
    const block = blockOf(e.type);
    if (!block) {
      return;
    }
    if (e.type === "B3.Round") {
      t.rounds.push(e.message);
      return;
    }
    if (e.type === "B3.Verified" && typeof data["round"] === "number" && data["round"] > 0) {
      // A repair round prints its B3.Round line; this would repeat it.
      return;
    }
    if (e.type === "APPLY.Planned") {
      t.planned = {
        cut: e.cut_fqn,
        path: str(data["path"]) ?? "",
        final: str(data["final"]) ?? "",
        projectRoot: str(data["project_root"]) ?? "",
        renamed: data["renamed"] === true,
        projectChanged: data["project_changed"] === true,
      };
    }
    if (e.level === "WARNING" && t.blocks.get(block)) {
      return;
    }
    t.blocks.set(block, { text: e.message, level: e.level, done: BLOCK_DONE.has(e.type) || e.level === "ERROR" });
  }

  /** The writes planned since the last question, newest last. */
  planned(): PlannedWrite[] {
    return [...this.targets.values()].map((t) => t.planned).filter((p): p is PlannedWrite => p !== undefined);
  }

  /** A short line for the progress notification. */
  summary(): string {
    const all = [...this.targets.values()];
    const running = all.find((t) => t.state === "running");
    const done = all.filter((t) => t.state === "done").length;
    const prefix = all.length > 1 ? `[${done}/${all.length}] ` : "";
    if (!running) {
      return prefix + (all.length > 0 && done === all.length ? "Xong" : "Đang chuẩn bị…");
    }
    const lastRound = running.rounds[running.rounds.length - 1];
    const block = (["APPLY", "B4", "B3", "B2", "B1"] as Block[]).find((b) => running.blocks.has(b));
    const text = block === "B3" && lastRound ? lastRound : block ? running.blocks.get(block)?.text : "Bắt đầu";
    return `${prefix}${running.name}: ${text ?? ""}`;
  }

  private target(fqn: string): TargetState {
    let t = this.targets.get(fqn);
    if (!t) {
      t = { fqn, name: fqn.slice(fqn.lastIndexOf(".") + 1), state: "waiting", blocks: new Map(), rounds: [], warnings: [] };
      this.targets.set(fqn, t);
    }
    return t;
  }
}

export function blockOf(type: string): Block | undefined {
  const prefix = type.split(".")[0];
  return prefix === "B1" || prefix === "B2" || prefix === "B3" || prefix === "B4" || prefix === "APPLY" ? prefix : undefined;
}

function str(value: unknown): string | undefined {
  return typeof value === "string" ? value : undefined;
}
