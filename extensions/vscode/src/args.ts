// Command lines of `arrow gen` (P08 §2.2). Pure code, unit tested.

/** The coverage criteria of `--coverage` (P02 §3.5), in the order of the CLI. */
export const COVERAGE_CRITERIA = ["statement", "branch", "condition", "multiple", "mcdc", "path", "loop", "ep", "bva"] as const;

/** Vietnamese labels of the criteria, for the pickers. */
export const COVERAGE_LABELS: Record<string, string> = {
  statement: "Câu lệnh (statement)",
  branch: "Nhánh (branch)",
  condition: "Điều kiện (condition)",
  multiple: "Đa điều kiện (multiple)",
  mcdc: "MC/DC",
  path: "Đường đi (path)",
  loop: "Vòng lặp (loop)",
  ep: "Phân vùng tương đương (EP)",
  bva: "Giá trị biên (BVA)",
};

/** Options of one `gen`; undefined or empty leaves the CLI default. The research options (`--c0*`) are not offered (P12 §1). */
export interface GenOptions {
  model?: string;
  rounds?: number | null;
  noRepair?: boolean;
  noMetrics?: boolean;
  noPit?: boolean;
  freshBaseline?: boolean;
  noConfirmRegression?: boolean;
  dryRun?: boolean;
  jobs?: number | null;
  maxTokens?: number | null;
  coverage?: string[];
}

/** What to generate for. */
export type GenTarget =
  | { kind: "files"; project: string; files: string[] }
  | { kind: "package"; project: string; packageName: string }
  | { kind: "repo"; url: string; ref?: string; classes: string[] }
  | { kind: "resume"; runId: string };

/** The arguments of `arrow gen` for a target and options, without the global options. */
export function genArgs(target: GenTarget, options: GenOptions): string[] {
  const args = ["gen"];
  switch (target.kind) {
    case "files":
      args.push(...target.files, "--project", target.project);
      break;
    case "package":
      args.push("--package", target.packageName, "--project", target.project);
      break;
    case "repo":
      args.push(...target.classes, "--repo", target.url);
      if (target.ref) {
        args.push("--ref", target.ref);
      }
      break;
    case "resume":
      // The settings of the old run win (P07 §5); no other option is passed.
      args.push("--resume", target.runId);
      return args;
  }

  if (options.model) {
    args.push("--model", options.model);
  }
  if (options.rounds !== undefined && options.rounds !== null) {
    args.push("--rounds", String(options.rounds));
  }
  if (options.jobs !== undefined && options.jobs !== null) {
    args.push("--jobs", String(options.jobs));
  }
  if (options.maxTokens !== undefined && options.maxTokens !== null) {
    args.push("--max-tokens", String(options.maxTokens));
  }
  const coverage = (options.coverage ?? []).filter((c) => (COVERAGE_CRITERIA as readonly string[]).includes(c));
  if (coverage.length > 0) {
    args.push("--coverage", coverage.join(","));
  }
  const flags: [boolean | undefined, string][] = [
    [options.noRepair, "--no-repair"],
    [options.noMetrics, "--no-metrics"],
    [options.noPit, "--no-pit"],
    [options.freshBaseline, "--fresh-baseline"],
    [options.noConfirmRegression, "--no-confirm-regression"],
    [options.dryRun, "--dry-run"],
  ];
  for (const [on, flag] of flags) {
    if (on) {
      args.push(flag);
    }
  }
  return args;
}

/** The global options that every command gets: `--home` when set. `--protocol jsonl` is added by the client. */
export function globalArgs(home: string | undefined): string[] {
  return home && home.trim().length > 0 ? ["--home", home.trim()] : [];
}

/** A whole number in [min, max], or undefined for an empty text; null for a wrong one. */
export function parseBoundedInt(text: string, min: number, max: number): number | undefined | null {
  const trimmed = text.trim();
  if (trimmed.length === 0) {
    return undefined;
  }
  if (!/^\d+$/.test(trimmed)) {
    return null;
  }
  const value = Number.parseInt(trimmed, 10);
  return value >= min && value <= max ? value : null;
}
