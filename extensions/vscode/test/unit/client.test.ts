import * as fs from "fs";
import * as os from "os";
import * as path from "path";
import { describe, expect, it } from "vitest";
import { ArrowClient, binaryFromPath, bundledBinary } from "../../src/client";
import { AskLine, EventLine, LogLine } from "../../src/protocol";

const fake = path.join(__dirname, "fake-arrow.js");
const client = (mode: string) => new ArrowClient(() => ({ command: process.execPath, prefix: [fake, mode] }), () => []);

describe("client with a fake arrow", () => {
  it("passes events and logs, answers questions in order and returns the result", async () => {
    const events: EventLine[] = [];
    const logs: LogLine[] = [];
    const asked: AskLine[] = [];
    const outcome = await client("ask").run(
      { args: [] },
      {
        onEvent: (e) => events.push(e),
        onLog: (l) => logs.push(l),
        ask: async (q) => {
          asked.push(q);
          return q.kind === "confirm" ? false : [1];
        },
      },
    );
    expect(outcome.exitCode).toBe(0);
    expect(outcome.hello?.protocol).toBe("1.0");
    expect(events.map((e) => e.type)).toEqual(["RUN.Started"]);
    expect(logs.map((l) => l.text)).toEqual(["Khối 1 xong"]);
    expect(asked.map((q) => q.id)).toEqual([1, 2]);
    expect(outcome.result).toEqual({ write: false, pick: [1] });
  });

  it("cancels through stdin", async () => {
    const abort = new AbortController();
    const outcome = await client("hang").run({ args: [], signal: abort.signal }, { onEvent: () => abort.abort() });
    expect(outcome.exitCode).toBe(3);
    expect(outcome.cancelled).toBe(true);
  });

  it("keeps the error lines of a failed command", async () => {
    const outcome = await client("fail").run({ args: [] });
    expect(outcome.exitCode).toBe(2);
    expect(outcome.errors[0]?.error?.code).toBe("B1_NO_BUILD_FILE");
  });

  it("refuses a CLI without the protocol or with another major", async () => {
    await expect(client("old").run({ args: [] })).rejects.toThrow("0.4.0");
    await expect(client("v2").run({ args: [] })).rejects.toThrow("cập nhật extension");
  });

  it("rejects when the file does not exist", async () => {
    const missing = new ArrowClient(() => ({ command: path.join(os.tmpdir(), "no-such-arrow-" + Date.now()), prefix: [] }), () => []);
    await expect(missing.run({ args: [] })).rejects.toThrow();
  });

  it("runs a dll through dotnet and finds the bundled file", () => {
    expect(binaryFromPath("C:/a/Arrow.Cli.dll")).toEqual({ command: "dotnet", prefix: ["C:/a/Arrow.Cli.dll"] });
    expect(binaryFromPath("/usr/bin/arrow")).toEqual({ command: "/usr/bin/arrow", prefix: [] });
    expect(bundledBinary("/ext", "win32")).toBe(path.join("/ext", "bin", "arrow.exe"));
    expect(bundledBinary("/ext", "linux")).toBe(path.join("/ext", "bin", "arrow"));
  });
});

// The real CLI, when it has been built (dotnet build ARROW.slnx); skipped otherwise.
// The newest build: an old one may lack --protocol.
const dll = ["Debug", "Release"]
  .map((c) => path.resolve(__dirname, "../../../../src/Arrow.Cli/bin", c, "net10.0/Arrow.Cli.dll"))
  .filter((p) => fs.existsSync(p))
  .sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0];

describe.skipIf(!dll)("client with the real CLI", () => {
  const home = fs.mkdtempSync(path.join(os.tmpdir(), "arrow-ext-"));
  const real = new ArrowClient(() => binaryFromPath(dll as string), () => ["--home", home]);

  it("reads the result object of a command", async () => {
    const outcome = await real.run({ args: ["config", "path"], cwd: home });
    expect(outcome.exitCode).toBe(0);
    expect(outcome.hello?.protocol).toMatch(/^1\./);
    expect((outcome.result as { user: string }).user).toContain(home);
  });

  it("stores a key asked as a secret, without printing it", async () => {
    const logs: string[] = [];
    const outcome = await real.run(
      { args: ["secrets", "set", "teamo"], cwd: home },
      { ask: async (q) => (q.kind === "secret" ? "sk-test-SECRET-123" : null), onLog: (l) => logs.push(l.text) },
    );
    expect(outcome.exitCode).toBe(0);
    expect(JSON.stringify(outcome.result)).not.toContain("SECRET");
    expect(logs.join("\n")).not.toContain("SECRET");
    const list = await real.run({ args: ["secrets", "list"], cwd: home });
    expect(JSON.stringify(list.result)).toContain("teamo");
  });
}, 60_000);
