// The JSON Lines protocol of `arrow … --protocol jsonl` (P12 §3). Pure code: no vscode import, so it is unit tested.

/** Major version of the protocol this extension speaks; the CLI sends it in `hello.protocol`. */
export const PROTOCOL_MAJOR = 1;

/** Lowest CLI version that has `--protocol`. */
export const MIN_ARROW_VERSION = "0.4.0";

export interface HelloLine {
  t: "hello";
  protocol: string;
  version: string;
  commit: string;
}

/** An `ArrowEvent` (P07 §10). */
export interface EventLine {
  t: "event";
  at: string;
  type: string;
  cut_fqn: string | null;
  index: number | null;
  total: number | null;
  level: "INFO" | "WARNING" | "ERROR";
  message: string;
  data: Record<string, unknown>;
}

export interface ErrorInfo {
  code: string | null;
  message: string;
  hint: string | null;
  log: string | null;
}

export interface LogLine {
  t: "log";
  level: "line" | "ok" | "warn" | "step" | "fail" | "error";
  text: string;
  hint?: string | null;
  error?: ErrorInfo;
}

export interface TableLine {
  t: "table";
  headers: string[];
  rows: string[][];
}

export interface ResultLine {
  t: "result";
  value: unknown;
}

export type AskKind = "confirm" | "one" | "many" | "text" | "secret" | "select";

export interface AskLine {
  t: "ask";
  id: number;
  kind: AskKind;
  question: string;
  default?: boolean | string | null;
  options?: string[];
  preselected?: boolean[];
  can_go_back?: boolean;
}

export type ProtocolLine = HelloLine | EventLine | LogLine | TableLine | ResultLine | AskLine;

/** The value of an answer (P12 §3.3); null means "default", "gave up" or "back" depending on the kind. */
export type AnswerValue = boolean | number | number[] | string | null;

/** Splits a byte stream into lines; keeps a partial last line until the next chunk. */
export class LineSplitter {
  private buffer = "";

  /** The complete lines in `chunk`, without their `\n` (and `\r`). */
  push(chunk: string): string[] {
    this.buffer += chunk;
    const parts = this.buffer.split("\n");
    this.buffer = parts.pop() ?? "";
    return parts.map((p) => (p.endsWith("\r") ? p.slice(0, -1) : p)).filter((p) => p.length > 0);
  }

  /** What is left when the stream ends. */
  end(): string[] {
    const rest = this.buffer.trim();
    this.buffer = "";
    return rest.length > 0 ? [rest] : [];
  }
}

/** Parses one stdout line; a line that is not a protocol object becomes a `log` line, so nothing is lost. */
export function parseLine(line: string): ProtocolLine {
  try {
    const value = JSON.parse(line) as unknown;
    if (value !== null && typeof value === "object" && typeof (value as { t?: unknown }).t === "string") {
      return value as ProtocolLine;
    }
  } catch {
    // Not JSON: fall through.
  }
  return { t: "log", level: "line", text: line };
}

/** The stdin line that answers question `id`. */
export function answerLine(id: number, value: AnswerValue): string {
  return JSON.stringify({ t: "answer", id, value }) + "\n";
}

/** The stdin line that cancels the command (P12 §3.4). */
export function cancelLine(): string {
  return JSON.stringify({ t: "cancel" }) + "\n";
}

/** Null when the CLI speaks this protocol; otherwise the message to show. */
export function checkHello(hello: HelloLine | undefined): string | null {
  if (!hello) {
    return `File arrow này không hỗ trợ extension. Cần ARROW ${MIN_ARROW_VERSION} trở lên.`;
  }
  const major = Number.parseInt(hello.protocol.split(".")[0] ?? "", 10);
  if (major !== PROTOCOL_MAJOR) {
    return `ARROW ${hello.version} dùng giao thức ${hello.protocol}, extension cần ${PROTOCOL_MAJOR}.x. Hãy cập nhật ${major > PROTOCOL_MAJOR ? "extension" : "ARROW"}.`;
  }
  return null;
}
