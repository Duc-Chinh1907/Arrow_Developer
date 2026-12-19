// A stand-in for `arrow … --protocol jsonl` in the client tests (P12 §3). The first argument picks the behaviour.
const readline = require("readline");

const mode = process.argv[2];
const out = (o) => process.stdout.write(JSON.stringify(o) + "\n");

if (mode === "old") {
  // An old CLI: no hello line.
  process.stdout.write("arrow 0.3.0\n");
  process.exit(0);
}

out({ t: "hello", protocol: mode === "v2" ? "2.0" : "1.0", version: "0.4.0", commit: "test" });
if (mode === "v2") {
  setTimeout(() => process.exit(0), 5000);
  return;
}

const input = readline.createInterface({ input: process.stdin });
const waiting = new Map();
input.on("line", (line) => {
  const message = JSON.parse(line);
  if (message.t === "cancel") {
    out({ t: "log", level: "warn", text: "Đã huỷ." });
    process.exit(3);
  }
  if (message.t === "answer" && waiting.has(message.id)) {
    waiting.get(message.id)(message.value);
  }
});
const ask = (q) => new Promise((resolve) => {
  waiting.set(q.id, resolve);
  out({ t: "ask", ...q });
});

(async () => {
  if (mode === "ask") {
    out({ t: "event", at: "2026-12-19T00:00:00Z", type: "RUN.Started", cut_fqn: null, index: null, total: null, level: "INFO", message: "arrow gen", data: { run_id: "r1" } });
    // Split a line across two writes.
    process.stdout.write('{"t":"log","level":"ok",');
    setTimeout(async () => {
      process.stdout.write('"text":"Khối 1 xong"}\n');
      const write = await ask({ id: 1, kind: "confirm", question: "Ghi?", default: true });
      const pick = await ask({ id: 2, kind: "many", question: "Chọn", options: ["A", "B"], preselected: [true, false] });
      out({ t: "result", value: { write, pick } });
      process.exit(0);
    }, 20);
  } else if (mode === "hang") {
    out({ t: "event", at: "2026-12-19T00:00:00Z", type: "RUN.Started", cut_fqn: null, index: null, total: null, level: "INFO", message: "arrow gen", data: {} });
  } else if (mode === "fail") {
    out({ t: "log", level: "error", text: "B1_NO_BUILD_FILE · Không có file build", error: { code: "B1_NO_BUILD_FILE", message: "Không có file build", hint: "Mở thư mục project", log: null } });
    process.exit(2);
  }
})();
