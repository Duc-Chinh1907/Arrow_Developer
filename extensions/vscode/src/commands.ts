// The other commands of P12 §4: inspect, setup, doctor, models, secrets, config, tools, prompts.
import * as fs from "fs";
import * as path from "path";
import * as vscode from "vscode";
import { Arrow, openFile, workspaceFolderOf } from "./core";
import { isMainJava, projectRootOf } from "./project";

/** The project of the active editor, or the first workspace folder; used as cwd so that `.arrow.json` applies. */
export function currentProject(): string | undefined {
  const file = vscode.window.activeTextEditor?.document.uri;
  if (file?.scheme === "file") {
    const folder = workspaceFolderOf(file.fsPath);
    if (folder) {
      return projectRootOf(file.fsPath, folder, fs.existsSync);
    }
  }
  return workspaceFolderOf();
}

// ---------------------------------------------------------------------------------------------------------------- inspect

interface InspectResult {
  run_id: string;
  run_dir: string;
  outcome: { outcome: string; code: string | null; message: string | null; hint: string | null; first_error: string | null; log: string | null } | null;
  analysis: Record<string, unknown> | null;
  suggestions: string[];
  warnings: string[];
}

export async function inspect(arrow: Arrow, file: string | undefined): Promise<void> {
  if (!file || !isMainJava(file)) {
    void vscode.window.showWarningMessage("Mở một class Java trong src/main/java trước.");
    return;
  }
  const project = projectRootOf(file, workspaceFolderOf(file) ?? path.dirname(file), fs.existsSync);
  const outcome = await vscode.window.withProgress(
    { location: vscode.ProgressLocation.Notification, title: `ARROW: phân tích ${path.basename(file, ".java")}`, cancellable: true },
    (progress, token) => {
      const abort = new AbortController();
      token.onCancellationRequested(() => abort.abort());
      return arrow.run(["inspect", file, "--project", project], { cwd: project, signal: abort.signal, extra: { onEvent: (e) => progress.report({ message: e.message }) } });
    },
  );
  const result = outcome?.result as InspectResult | undefined;
  if (!result) {
    return;
  }
  const lines = [`# ARROW inspect: ${path.basename(file, ".java")}`, "", `Run \`${result.run_id}\` · ${result.run_dir}`, ""];
  if (result.outcome) {
    lines.push(`**Kết quả khối 1:** ${result.outcome.outcome}${result.outcome.code ? ` · ${result.outcome.code}` : ""}`);
    if (result.outcome.message) {
      lines.push("", result.outcome.message);
    }
    if (result.outcome.hint) {
      lines.push("", "→ Cách sửa: " + result.outcome.hint);
    }
    if (result.outcome.first_error) {
      lines.push("", "```", result.outcome.first_error, "```");
    }
  }
  for (const list of [
    ["Gợi ý", result.suggestions],
    ["Cảnh báo", result.warnings],
  ] as const) {
    if (list[1].length > 0) {
      lines.push("", `## ${list[0]}`, "", ...list[1].map((s) => `- ${s}`));
    }
  }
  if (result.analysis) {
    lines.push("", "## Phân tích (metadata)", "", "```json", JSON.stringify(result.analysis, null, 2), "```");
  }
  const doc = await vscode.workspace.openTextDocument({ language: "markdown", content: lines.join("\n") });
  await vscode.window.showTextDocument(doc, { preview: true });
}

// ---------------------------------------------------------------------------------------------------------------- setup, doctor

export async function setup(arrow: Arrow, onDone: () => void): Promise<void> {
  arrow.output.show(true);
  const outcome = await arrow.run(["setup"], { cwd: currentProject() });
  if (outcome?.exitCode === 0) {
    void vscode.window.showInformationMessage("Đã thiết lập ARROW.");
  }
  onDone();
}

interface DoctorResult {
  ready: boolean;
  warnings: number;
  errors: number;
  items: { level: "OK" | "WARNING" | "ERROR"; name: string; detail: string; hint: string | null }[];
}

export async function doctor(arrow: Arrow): Promise<void> {
  const outcome = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: "ARROW: kiểm tra môi trường" }, () =>
    arrow.run(["doctor"], { cwd: currentProject(), quiet: true }),
  );
  const result = outcome?.result as DoctorResult | undefined;
  if (!result) {
    return;
  }
  const lines = ["# ARROW doctor", ""];
  for (const item of result.items) {
    const mark = item.level === "OK" ? "✓" : item.level === "WARNING" ? "!" : "✗";
    lines.push(`- ${mark} **${item.name}** ${item.detail}${item.hint ? `  \n  → Cách sửa: ${item.hint}` : ""}`);
  }
  const verdict = result.ready ? (result.warnings === 0 ? "SẴN SÀNG" : `SẴN SÀNG (${result.warnings} cảnh báo)`) : `CHƯA SẴN SÀNG (${result.errors} lỗi)`;
  lines.push("", `**Kết quả:** ${verdict}`);
  const uri = arrow.virtualDoc("doctor.md", lines.join("\n"));
  await vscode.commands.executeCommand("markdown.showPreview", uri);
  const show = result.ready ? vscode.window.showInformationMessage : vscode.window.showWarningMessage;
  void show(`ARROW: ${verdict}`);
}

// ---------------------------------------------------------------------------------------------------------------- models

interface ModelsListing {
  default_model: string | null;
  models: { name: string; provider: string; host: string; model_id: string; params: string; price: string | null; key: string | null; is_default: boolean }[];
}

export async function chooseModel(arrow: Arrow, onChanged: () => void): Promise<void> {
  const listing = await arrow.read<ModelsListing>(["models"], currentProject());
  if (!listing) {
    return;
  }
  type Item = vscode.QuickPickItem & { action: "default" | "add" | "test"; name?: string };
  const items: Item[] = [
    ...listing.models.map((m): Item => ({
      label: (m.is_default ? "$(check) " : "") + m.name,
      description: `${m.model_id} · ${m.host}`,
      detail: `${m.params}${m.price ? ` · ${m.price} USD/1M token` : ""}${m.key ? ` · khoá ${m.key}` : ""}`,
      action: "default",
      name: m.name,
    })),
    { label: "", kind: vscode.QuickPickItemKind.Separator, action: "add" },
    { label: "$(add) Thêm model…", action: "add" },
    { label: "$(beaker) Thử model mặc định", action: "test" },
  ];
  const picked = await vscode.window.showQuickPick(items, { title: "ARROW: Model", placeHolder: "Chọn model mặc định" });
  if (!picked) {
    return;
  }
  if (picked.action === "add") {
    await addModel(arrow, onChanged);
  } else if (picked.action === "test") {
    await testModel(arrow);
  } else if (picked.name && !listing.models.find((m) => m.name === picked.name)?.is_default) {
    const outcome = await arrow.run(["models", "default", picked.name], { cwd: currentProject() });
    if (outcome?.exitCode === 0) {
      void vscode.window.showInformationMessage(`Model mặc định: ${picked.name}`);
      onChanged();
    }
  }
}

export async function addModel(arrow: Arrow, onChanged: () => void): Promise<void> {
  arrow.output.show(true);
  const outcome = await arrow.run(["models", "add"], { cwd: currentProject() });
  if (outcome?.exitCode === 0) {
    void vscode.window.showInformationMessage("Đã thêm model.");
  }
  onChanged();
}

export async function testModel(arrow: Arrow): Promise<void> {
  const outcome = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: "ARROW: thử model" }, () =>
    arrow.run(["models", "test"], { cwd: currentProject() }),
  );
  const r = outcome?.result as { model: string; provider_host: string; content: string; seconds: number; prefix_matches: boolean | null } | undefined;
  if (r) {
    const text = `${r.model} (${r.provider_host}) trả lời "${r.content.trim()}" trong ${r.seconds.toFixed(1)} s`;
    void (r.prefix_matches === false ? vscode.window.showWarningMessage(text + ", nhưng model_id không khớp tiền tố mong đợi.") : vscode.window.showInformationMessage(text));
  }
}

/** Text of the status bar: the default model. */
export async function defaultModel(arrow: Arrow): Promise<string | null | undefined> {
  const outcome = await arrow.client.run({ args: ["models"], cwd: currentProject() }).catch(() => null);
  return outcome && outcome.exitCode === 0 ? ((outcome.result as ModelsListing).default_model ?? null) : undefined;
}

// ---------------------------------------------------------------------------------------------------------------- secrets

export async function secrets(arrow: Arrow): Promise<void> {
  const listing = await arrow.read<{ secrets: { reference: string; hint: string; source: string }[] }>(["secrets", "list"]);
  if (!listing) {
    return;
  }
  type Item = vscode.QuickPickItem & { action: "set" | "remove" | "none"; reference?: string };
  const items: Item[] = [
    ...listing.secrets.map((s): Item => ({ label: s.reference, description: `${s.hint} · ${/ENVIRONMENT/.test(s.source) ? "biến môi trường" : "kho khoá"}`, action: "none", reference: s.reference })),
    { label: "", kind: vscode.QuickPickItemKind.Separator, action: "none" },
    { label: "$(key) Lưu khoá…", action: "set" },
    { label: "$(trash) Xoá khoá…", action: "remove" },
  ];
  const picked = await vscode.window.showQuickPick(items, { title: "ARROW: Khoá API", placeHolder: "Khoá đã lưu (chỉ hiện 4 ký tự cuối)" });
  if (!picked) {
    return;
  }
  if (picked.action === "set" || (picked.action === "none" && picked.reference)) {
    const reference =
      picked.reference ??
      (await vscode.window.showInputBox({
        title: "ARROW: Lưu khoá",
        prompt: "Tên khoá (secret_ref của nhà cung cấp, ví dụ teamo)",
        validateInput: (v) => (/^[a-z0-9-]+$/.test(v.trim()) ? null : "Chỉ chữ thường a-z, số và dấu -"),
      }));
    if (reference) {
      // The key is asked by the CLI as a masked input (P12 §3.3) and travels on stdin only.
      await arrow.run(["secrets", "set", reference.trim()]);
    }
  } else if (picked.action === "remove") {
    const target = await vscode.window.showQuickPick(
      listing.secrets.filter((s) => !/ENVIRONMENT/.test(s.source)).map((s) => ({ label: s.reference, description: s.hint })),
      { title: "ARROW: Xoá khoá" },
    );
    if (target) {
      const yes = await vscode.window.showWarningMessage(`Xoá khoá ${target.label}?`, { modal: true }, "Xoá");
      if (yes) {
        await arrow.run(["secrets", "remove", target.label]);
      }
    }
  }
}

// ---------------------------------------------------------------------------------------------------------------- config

interface ConfigEntry {
  key: string;
  value: unknown;
  origin: string;
}

export async function config(arrow: Arrow): Promise<void> {
  const cwd = currentProject();
  const listing = await arrow.read<{ entries: ConfigEntry[]; issues: { key: string; value_json: string; rule: string }[] }>(["config", "list"], cwd);
  if (!listing) {
    return;
  }
  const picked = await vscode.window.showQuickPick(
    listing.entries.map((e) => ({ label: e.key, description: JSON.stringify(e.value), detail: `nguồn: ${e.origin.toLowerCase()}`, entry: e })),
    { title: "ARROW: Cấu hình", placeHolder: "Chọn khoá để sửa", matchOnDescription: true },
  );
  if (!picked) {
    return;
  }
  const action = await vscode.window.showQuickPick(
    [
      { label: "$(edit) Sửa giá trị (cho máy này)", id: "set" },
      { label: "$(edit) Sửa giá trị (chỉ cho project này, .arrow.json)", id: "set-project" },
      { label: "$(discard) Xoá khỏi cấu hình người dùng", id: "unset" },
      { label: "$(discard) Xoá khỏi .arrow.json của project", id: "unset-project" },
    ],
    { title: `ARROW: ${picked.label}` },
  );
  if (!action) {
    return;
  }
  if (action.id.startsWith("set")) {
    const value = await vscode.window.showInputBox({
      title: `ARROW: ${picked.label}`,
      prompt: "Giá trị mới (JSON, hoặc chữ thường cho chuỗi)",
      value: typeof picked.entry.value === "string" ? picked.entry.value : JSON.stringify(picked.entry.value),
      ignoreFocusOut: true,
    });
    if (value === undefined) {
      return;
    }
    await arrow.run(["config", "set", picked.label, value, ...(action.id === "set-project" ? ["--project"] : [])], { cwd });
  } else {
    await arrow.run(["config", "unset", picked.label, ...(action.id === "unset-project" ? ["--project"] : [])], { cwd });
  }
}

export async function openConfig(arrow: Arrow): Promise<void> {
  const paths = await arrow.read<{ user: string; project: string | null }>(["config", "path"], currentProject());
  if (!paths) {
    return;
  }
  const choices = [{ label: "Cấu hình người dùng", file: paths.user }];
  // Ask only when the project already has its own layer; "Cấu hình…" can create it (--project).
  if (paths.project && fs.existsSync(paths.project)) {
    choices.push({ label: "Cấu hình project (.arrow.json)", file: paths.project });
  }
  const picked = choices.length === 1 ? choices[0] : await vscode.window.showQuickPick(choices.map((c) => ({ ...c, description: c.file })), { title: "ARROW: Mở cấu hình" });
  if (!picked) {
    return;
  }
  if (!fs.existsSync(picked.file)) {
    fs.mkdirSync(path.dirname(picked.file), { recursive: true });
    fs.writeFileSync(picked.file, "{\n}\n", "utf8");
  }
  await openFile(picked.file);
}

// ---------------------------------------------------------------------------------------------------------------- tools

export async function tools(arrow: Arrow): Promise<void> {
  const listing = await arrow.read<{ tools: { id: string; source: string; path: string; installed: boolean; problem: string | null }[] }>(["tools", "list"]);
  if (!listing) {
    return;
  }
  const missing = listing.tools.filter((t) => !t.installed);
  type Item = vscode.QuickPickItem & { install?: boolean };
  const items: Item[] = [
    ...(missing.length > 0 ? [{ label: `$(cloud-download) Tải ${missing.length} công cụ còn thiếu`, install: true }] : []),
    ...listing.tools.map((t): Item => ({ label: (t.installed ? "$(check) " : "$(circle-slash) ") + t.id, description: t.source, detail: t.problem ?? t.path })),
  ];
  const picked = await vscode.window.showQuickPick(items, { title: "ARROW: Công cụ đo", placeHolder: missing.length === 0 ? "Đã đủ công cụ" : `Thiếu ${missing.length} công cụ` });
  if (picked?.install) {
    const outcome = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: "ARROW: tải công cụ đo", cancellable: true }, (progress, token) => {
      const abort = new AbortController();
      token.onCancellationRequested(() => abort.abort());
      return arrow.run(["tools", "install"], { signal: abort.signal, extra: { onLog: (l) => progress.report({ message: l.text }) } });
    });
    if (outcome?.exitCode === 0) {
      void vscode.window.showInformationMessage("Đã tải công cụ đo.");
    }
  }
}

// ---------------------------------------------------------------------------------------------------------------- prompts

interface PromptInfo {
  id: string;
  path: string;
  version: string;
  custom: boolean;
  placeholders: string[];
  required: string[];
}

export async function prompts(arrow: Arrow): Promise<void> {
  const cwd = currentProject();
  const listing = await arrow.read<{ override_dir: string | null; origin: string; prompts: PromptInfo[]; warnings: string[] }>(["prompts", "list"], cwd);
  if (!listing) {
    return;
  }
  type Item = vscode.QuickPickItem & { prompt?: PromptInfo; action?: "export" | "reset-all" };
  const items: Item[] = [
    ...listing.prompts.map((p): Item => ({
      label: p.id,
      description: `${p.custom ? "riêng" : "ARROW"} · ${p.version}`,
      detail: p.placeholders.length > 0 ? "Placeholder: " + p.placeholders.map((x) => (p.required.includes(x) ? x + "*" : x)).join(", ") : undefined,
      prompt: p,
    })),
    { label: "", kind: vscode.QuickPickItemKind.Separator },
    { label: "$(export) Xuất mọi prompt của ARROW ra thư mục…", action: "export" },
    { label: "$(discard) Dùng lại toàn bộ prompt của ARROW", action: "reset-all" },
  ];
  const picked = await vscode.window.showQuickPick(items, {
    title: "ARROW: Prompt",
    placeHolder: listing.override_dir ? `Prompt riêng ở ${listing.override_dir}` : "Đang dùng toàn bộ prompt của ARROW",
    matchOnDetail: true,
  });
  if (!picked) {
    return;
  }
  if (picked.action === "export") {
    await exportPrompts(arrow);
    return;
  }
  if (picked.action === "reset-all") {
    const yes = await vscode.window.showWarningMessage("Dùng lại toàn bộ prompt của ARROW?", { modal: true }, "Dùng lại");
    if (yes) {
      await arrow.run(["prompts", "reset"], { cwd });
    }
    return;
  }
  const prompt = picked.prompt as PromptInfo;
  const action = await vscode.window.showQuickPick(
    [
      { label: "$(eye) Xem", id: "show" },
      { label: "$(replace) Thay bằng file của tôi…", id: "set" },
      ...(prompt.custom ? [{ label: "$(discard) Dùng lại prompt của ARROW", id: "reset" }] : []),
    ],
    { title: `ARROW: ${prompt.id}` },
  );
  if (action?.id === "show") {
    const shown = await arrow.read<{ prompt: PromptInfo; text: string }>(["prompts", "show", prompt.id], cwd);
    if (shown) {
      const doc = await vscode.workspace.openTextDocument(arrow.virtualDoc(path.basename(prompt.path), shown.text));
      await vscode.languages.setTextDocumentLanguage(doc, "markdown");
      await vscode.window.showTextDocument(doc, { preview: true });
    }
  } else if (action?.id === "set") {
    const file = await vscode.window.showOpenDialog({ title: `Prompt thay cho ${prompt.id}`, canSelectMany: false, filters: { Markdown: ["md", "txt"] } });
    if (file?.[0]) {
      const outcome = await arrow.run(["prompts", "set", prompt.id, file[0].fsPath], { cwd });
      const r = outcome?.result as { warnings?: string[] } | undefined;
      if (outcome?.exitCode === 0) {
        void vscode.window.showInformationMessage(`Đã thay prompt ${prompt.id}.${r?.warnings?.length ? " " + r.warnings.join(" ") : ""}`);
      }
    }
  } else if (action?.id === "reset") {
    await arrow.run(["prompts", "reset", prompt.id], { cwd });
  }
}

export async function exportPrompts(arrow: Arrow): Promise<void> {
  const folder = await vscode.window.showOpenDialog({ title: "Thư mục để xuất prompt", canSelectFolders: true, canSelectFiles: false, canSelectMany: false });
  if (!folder?.[0]) {
    return;
  }
  const outcome = await arrow.run(["prompts", "export", folder[0].fsPath]);
  const r = outcome?.result as { folder: string; written: string[]; skipped: string[] } | undefined;
  if (r) {
    const choice = await vscode.window.showInformationMessage(
      `Đã xuất ${r.written.length} prompt${r.skipped.length ? `, bỏ qua ${r.skipped.length} file đã có` : ""}.`,
      "Mở thư mục",
    );
    if (choice === "Mở thư mục") {
      void vscode.commands.executeCommand("revealFileInOS", vscode.Uri.file(r.folder));
    }
  }
}
