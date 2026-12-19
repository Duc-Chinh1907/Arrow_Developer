// Runs one `arrow` command with `--protocol jsonl` (P12 §2–3). No vscode import: the UI is passed in as handlers.
import { spawn, ChildProcess } from "child_process";
import * as path from "path";
import {
  AnswerValue,
  AskLine,
  EventLine,
  HelloLine,
  LineSplitter,
  LogLine,
  TableLine,
  answerLine,
  cancelLine,
  checkHello,
  parseLine,
} from "./protocol";

/** How to start `arrow`: a native file, or `dotnet <Arrow.Cli.dll>` while developing. */
export interface ArrowBinary {
  command: string;
  prefix: string[];
}

/** `arrow` from a path: a `.dll` runs through `dotnet`. */
export function binaryFromPath(file: string): ArrowBinary {
  return /\.dll$/i.test(file) ? { command: "dotnet", prefix: [file] } : { command: file, prefix: [] };
}

export interface RunHandlers {
  onEvent?(event: EventLine): void;
  onLog?(log: LogLine): void;
  onTable?(table: TableLine): void;
  /** Text on stderr or lines that are not protocol lines; never expected, shown in the log. */
  onRaw?(text: string): void;
  /** Answers a question. Questions come one at a time; the command waits. */
  ask?(question: AskLine): Promise<AnswerValue>;
}

export interface RunRequest {
  args: string[];
  cwd?: string;
  /** Extra environment variables, e.g. `ARROW_FAKE_LLM` in tests. */
  env?: Record<string, string>;
  /** Cancels like Ctrl+C: `{"t":"cancel"}`, then the process tree is killed after `killAfterMs`. */
  signal?: AbortSignal;
  killAfterMs?: number;
}

export interface RunOutcome {
  exitCode: number;
  hello?: HelloLine;
  result?: unknown;
  /** Error lines of the command, in order. */
  errors: LogLine[];
  cancelled: boolean;
}

/** Exit codes of P08 §8. */
export const EXIT = { ok: 0, failed: 1, usage: 2, cancelled: 3, internal: 4 } as const;

export class ArrowClient {
  constructor(
    private readonly binary: () => ArrowBinary,
    private readonly globalArgs: () => string[],
  ) {}

  /** Runs one command to its end. Rejects only when the process cannot start or speaks another protocol. */
  run(request: RunRequest, handlers: RunHandlers = {}): Promise<RunOutcome> {
    const binary = this.binary();
    const args = [...binary.prefix, ...request.args, ...this.globalArgs(), "--protocol", "jsonl"];
    return new Promise<RunOutcome>((resolve, reject) => {
      let child: ChildProcess;
      try {
        child = spawn(binary.command, args, {
          cwd: request.cwd,
          env: { ...process.env, NO_COLOR: "1", ...request.env },
          windowsHide: true,
          stdio: ["pipe", "pipe", "pipe"],
        });
      } catch (error) {
        reject(error);
        return;
      }

      const outcome: RunOutcome = { exitCode: EXIT.internal, errors: [], cancelled: false };
      const stdout = new LineSplitter();
      let asking: Promise<void> = Promise.resolve();
      let protocolError: string | null = null;
      let killTimer: NodeJS.Timeout | undefined;

      const write = (text: string) => {
        if (child.stdin && !child.stdin.destroyed && child.stdin.writable) {
          child.stdin.write(text);
        }
      };

      const handle = (line: string) => {
        const parsed = parseLine(line);
        switch (parsed.t) {
          case "hello":
            outcome.hello = parsed;
            protocolError = checkHello(parsed);
            if (protocolError) {
              killTree(child);
            }
            break;
          case "event":
            handlers.onEvent?.(parsed);
            break;
          case "log":
            if (parsed.level === "error" || parsed.level === "fail") {
              outcome.errors.push(parsed);
            }
            handlers.onLog?.(parsed);
            break;
          case "table":
            handlers.onTable?.(parsed);
            break;
          case "result":
            outcome.result = parsed.value;
            break;
          case "ask": {
            const question = parsed;
            // One question at a time, in the order they came.
            asking = asking.then(async () => {
              let value: AnswerValue = null;
              try {
                value = handlers.ask ? await handlers.ask(question) : null;
              } catch {
                value = null;
              }
              write(answerLine(question.id, value));
            });
            break;
          }
          default:
            handlers.onRaw?.(line);
        }
      };

      child.stdout?.setEncoding("utf8");
      child.stdout?.on("data", (chunk: string) => stdout.push(chunk).forEach(handle));
      child.stderr?.setEncoding("utf8");
      child.stderr?.on("data", (chunk: string) => handlers.onRaw?.(chunk));
      child.stdin?.on("error", () => {
        // The process ended while we were writing.
      });

      const onAbort = () => {
        outcome.cancelled = true;
        write(cancelLine());
        killTimer = setTimeout(() => killTree(child), request.killAfterMs ?? 10_000);
      };
      if (request.signal) {
        if (request.signal.aborted) {
          onAbort();
        } else {
          request.signal.addEventListener("abort", onAbort, { once: true });
        }
      }

      child.on("error", (error) => {
        if (killTimer) {
          clearTimeout(killTimer);
        }
        reject(error);
      });
      child.on("close", (code) => {
        if (killTimer) {
          clearTimeout(killTimer);
        }
        request.signal?.removeEventListener("abort", onAbort);
        stdout.end().forEach(handle);
        if (protocolError || !outcome.hello) {
          reject(new Error(protocolError ?? checkHello(undefined) ?? "arrow"));
          return;
        }
        outcome.exitCode = code ?? EXIT.internal;
        resolve(outcome);
      });
    });
  }
}

/** Kills the process and its children (a build may run under it). */
export function killTree(child: ChildProcess): void {
  if (child.exitCode !== null || child.pid === undefined) {
    return;
  }
  if (process.platform === "win32") {
    spawn("taskkill", ["/pid", String(child.pid), "/T", "/F"], { windowsHide: true });
  } else {
    child.kill("SIGKILL");
  }
}

/** The bundled file in the extension (P12 §6), for a platform. */
export function bundledBinary(extensionPath: string, platform: NodeJS.Platform = process.platform): string {
  return path.join(extensionPath, "bin", platform === "win32" ? "arrow.exe" : "arrow");
}
