import * as path from "path";
import { describe, expect, it } from "vitest";
import { genArgs, globalArgs, parseBoundedInt } from "../../src/args";
import { isMainJava, packageOfFolder, projectRootOf, testableClasses } from "../../src/project";
import { LineSplitter, answerLine, cancelLine, checkHello, parseLine } from "../../src/protocol";
import { RunState } from "../../src/runState";
import { EventLine } from "../../src/protocol";

describe("protocol", () => {
  it("splits chunks into lines and keeps a partial line", () => {
    const s = new LineSplitter();
    expect(s.push('{"t":"hel')).toEqual([]);
    expect(s.push('lo"}\r\n{"t":"log"}\n\n{"t"')).toEqual(['{"t":"hello"}', '{"t":"log"}']);
    expect(s.end()).toEqual(['{"t"']);
  });

  it("turns a line that is not a protocol object into a log line", () => {
    expect(parseLine("plain text")).toEqual({ t: "log", level: "line", text: "plain text" });
    expect(parseLine("[1,2]")).toMatchObject({ t: "log" });
    expect(parseLine('{"t":"result","value":3}')).toEqual({ t: "result", value: 3 });
  });

  it("writes answers and cancel as one line each", () => {
    expect(answerLine(2, [0, 3])).toBe('{"t":"answer","id":2,"value":[0,3]}\n');
    expect(answerLine(1, null)).toBe('{"t":"answer","id":1,"value":null}\n');
    expect(cancelLine()).toBe('{"t":"cancel"}\n');
  });

  it("accepts protocol 1.x only", () => {
    expect(checkHello({ t: "hello", protocol: "1.0", version: "0.4.0", commit: "x" })).toBeNull();
    expect(checkHello({ t: "hello", protocol: "1.7", version: "0.9.0", commit: "x" })).toBeNull();
    expect(checkHello({ t: "hello", protocol: "2.0", version: "1.0.0", commit: "x" })).toContain("cập nhật extension");
    expect(checkHello(undefined)).toContain("0.4.0");
  });
});

describe("gen arguments", () => {
  it("passes files, project and every option", () => {
    expect(
      genArgs(
        { kind: "files", project: "/p", files: ["/p/src/main/java/A.java", "/p/src/main/java/B.java"] },
        { model: "gpt-x", rounds: 7, jobs: 2, maxTokens: 50000, coverage: ["branch", "bogus", "bva"], noPit: true, dryRun: true, noRepair: false },
      ),
    ).toEqual([
      "gen", "/p/src/main/java/A.java", "/p/src/main/java/B.java", "--project", "/p",
      "--model", "gpt-x", "--rounds", "7", "--jobs", "2", "--max-tokens", "50000", "--coverage", "branch,bva", "--no-pit", "--dry-run",
    ]);
  });

  it("leaves the defaults to the CLI", () => {
    expect(genArgs({ kind: "package", project: "/p", packageName: "com.acme" }, { rounds: null, coverage: [] })).toEqual(["gen", "--package", "com.acme", "--project", "/p"]);
  });

  it("builds a repository run and a resume", () => {
    expect(genArgs({ kind: "repo", url: "https://github.com/a/b", ref: "main", classes: ["Foo"] }, { noMetrics: true })).toEqual([
      "gen", "Foo", "--repo", "https://github.com/a/b", "--ref", "main", "--no-metrics",
    ]);
    expect(genArgs({ kind: "resume", runId: "20261219-1" }, { model: "ignored" })).toEqual(["gen", "--resume", "20261219-1"]);
  });

  it("adds --home only when set", () => {
    expect(globalArgs(undefined)).toEqual([]);
    expect(globalArgs("  ")).toEqual([]);
    expect(globalArgs(" D:/h ")).toEqual(["--home", "D:/h"]);
  });

  it("parses bounded numbers", () => {
    expect(parseBoundedInt("", 1, 12)).toBeUndefined();
    expect(parseBoundedInt(" 5 ", 1, 12)).toBe(5);
    expect(parseBoundedInt("13", 1, 12)).toBeNull();
    expect(parseBoundedInt("2.5", 1, 12)).toBeNull();
  });
});

describe("project", () => {
  const root = path.resolve("/ws/shop");
  const files = new Set([path.join(root, "pom.xml"), path.join(root, "core", "pom.xml")]);
  const exists = (p: string) => files.has(path.resolve(p));

  it("takes the topmost build file below the workspace folder", () => {
    expect(projectRootOf(path.join(root, "core", "src", "main", "java", "a", "A.java"), root, exists)).toBe(root);
    expect(projectRootOf(path.join(root, "core", "src", "main", "java", "a", "A.java"), path.join(root, "core"), exists)).toBe(path.join(root, "core"));
  });

  it("falls back to the workspace folder", () => {
    expect(projectRootOf(path.resolve("/other/src/A.java"), path.resolve("/other"), () => false)).toBe(path.resolve("/other"));
  });

  it("finds the package of a folder", () => {
    expect(packageOfFolder(path.resolve("/ws/shop/core/src/main/java/com/acme/order"))).toBe("com.acme.order");
    expect(packageOfFolder(path.resolve("/ws/shop/core/src/main/java"))).toBeNull();
    expect(packageOfFolder(path.resolve("/ws/shop/core/src/test/java/com"))).toBeNull();
  });

  it("knows production files", () => {
    expect(isMainJava(path.resolve("/p/src/main/java/a/A.java"))).toBe(true);
    expect(isMainJava(path.resolve("/p/src/test/java/a/ATest.java"))).toBe(false);
  });

  it("lists concrete top-level classes only", () => {
    const source = [
      "package a;",
      "/* class Fake { */",
      "public final class Order {",
      '  String s = "class Inner {";',
      "  class Inner {}",
      "}",
      "abstract class Base {}",
      "interface Port {}",
      "enum Kind { A, B }",
      "record Point(int x) {}",
    ].join("\n");
    expect(testableClasses(source)).toEqual([
      { line: 2, name: "Order" },
      { line: 8, name: "Kind" },
      { line: 9, name: "Point" },
    ]);
  });
});

describe("run state", () => {
  const event = (type: string, cut: string | null, message: string, data: Record<string, unknown> = {}, level: EventLine["level"] = "INFO"): EventLine => ({
    t: "event", at: "2026-12-19T00:00:00Z", type, cut_fqn: cut, index: null, total: null, level, message, data,
  });

  it("follows the blocks and rounds of each class", () => {
    const s = new RunState();
    s.apply(event("RUN.Started", null, "arrow gen", { run_id: "r1", run_dir: "/runs/r1" }));
    s.apply(event("RUN.TargetsResolved", null, "2 class", { targets: ["com.a.Order", "com.a.Cart"] }));
    s.apply(event("RUN.TargetStarted", "com.a.Order", "start"));
    s.apply(event("B1.Done", "com.a.Order", "Maven · JDK 17"));
    s.apply(event("B3.Verified", "com.a.Order", "c0: COMPILE", { round: 0 }));
    s.apply(event("B3.Round", "com.a.Order", "vòng 1 · mức 1 → VALID"));
    s.apply(event("B3.Verified", "com.a.Order", "vòng 1: VALID", { round: 1 }));
    s.apply(event("APPLY.Planned", "com.a.Order", "Sẽ ghi X", { path: "src/test/java/com/a/Order_ArrowTest.java", final: "/runs/r1/final.java", project_root: "/p" }));

    expect([s.runId, s.runDir]).toEqual(["r1", "/runs/r1"]);
    const order = s.targets.get("com.a.Order")!;
    expect(order.state).toBe("running");
    expect(order.blocks.get("B3")?.text).toBe("c0: COMPILE");
    expect(order.rounds).toEqual(["vòng 1 · mức 1 → VALID"]);
    expect(s.targets.get("com.a.Cart")!.state).toBe("waiting");
    expect(s.planned()).toEqual([
      { cut: "com.a.Order", path: "src/test/java/com/a/Order_ArrowTest.java", final: "/runs/r1/final.java", projectRoot: "/p", renamed: false, projectChanged: false },
    ]);
    expect(s.summary()).toBe("[0/2] Order: Sẽ ghi X");

    s.apply(event("RUN.TargetDone", "com.a.Order", "done", { result: "VALID" }));
    expect(s.targets.get("com.a.Order")!).toMatchObject({ state: "done", result: "VALID" });
  });

  it("keeps warnings and run-level notes", () => {
    const s = new RunState();
    s.apply(event("RUN.Estimate", null, "Ước tính ~45k token"));
    s.apply(event("B4.WeakSuite", "com.a.Order", "Bộ test yếu", {}, "WARNING"));
    expect(s.notes).toEqual(["Ước tính ~45k token"]);
    expect(s.targets.get("com.a.Order")!.warnings).toEqual(["Bộ test yếu"]);
  });
});
