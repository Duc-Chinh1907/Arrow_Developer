# P12. Extension VS Code

**Mục đích:** quy định extension VS Code của ARROW. Extension cho người dùng cuối làm mọi việc của `arrow` ngay trong editor: sinh test cho class đang mở, xem tiến độ, xem trước bộ test rồi ghi, xem lịch sử, thiết lập model. Spec cũng quy định giao thức JSON Lines (`--protocol jsonl`) mà extension dùng để nói chuyện với CLI.

**Nguồn gốc:** quyết định của Chính ngày 19/12/2026, mở lại mục "Extension cho IDE: ngoài phạm vi v1" của ARCHITECTURE §1. Không có spec nhóm (R) tương ứng.

## 1. Phạm vi

- Extension là **lớp vỏ mỏng**. Nó chạy file thực thi `arrow` và không làm lại việc nào của 4 khối. Mọi quyết định (xác minh, sửa, ghi file theo P06) vẫn nằm trong CLI.
- Có mọi lệnh và tuỳ chọn của CLI dành cho người dùng cuối (P08 §2), **trừ** các tuỳ chọn cho thực nghiệm của nhóm: `--c0`, `--c0-model`, `--c0-state`, `repair.mechanism`, `prompts.strategy`. Người cần chúng dùng CLI.
- Giao diện tiếng Việt, như `ui.language = vi`.

## 2. Kiến trúc

```
VS Code ──(spawn)──> arrow <lệnh> … --protocol jsonl
   ▲   stdin: answer, cancel            │
   └──────── stdout: hello, event, log, table, ask, result
```

- Mỗi lệnh là một tiến trình `arrow`. Không có server chạy nền.
- File thực thi: bản single-file đóng sẵn trong `.vsix` (`bin/arrow` hoặc `bin/arrow.exe`, Mục 6). Setting `arrow.path` thay bằng file khác.
- Dữ liệu (`ARROW_HOME`) dùng chung với CLI, nên run tạo từ extension cũng hiện trong `arrow history` và ngược lại. Setting `arrow.home` truyền `--home`.

## 3. Giao thức `--protocol jsonl`

### 3.1 Bật

- Tuỳ chọn toàn cục, **ẩn** khỏi help, chỉ nhận giá trị `jsonl`.
- Khi có `--protocol`:
  - stdout chỉ chứa dòng JSON (mã UTF-8, kết thúc bằng `\n`, mỗi dòng một đối tượng), stderr để trống;
  - không mở phiên tương tác;
  - lệnh được coi là hỏi được người dùng, dù stdin không phải bàn phím (`CommandContext.CanPrompt`).
- Không có `--protocol` thì CLI chạy y như trước.

### 3.2 Dòng ra (stdout)

Mỗi dòng có trường `t`:

| `t` | Trường | Khi nào |
|---|---|---|
| `hello` | `protocol` (`"1.0"`), `version`, `commit` | Dòng đầu tiên của mỗi lệnh |
| `event` | `at`, `type`, `cut_fqn`, `index`, `total`, `level`, `message`, `data` | Mỗi `ArrowEvent` (P07 §10), cùng trường với `events.jsonl`. Không lọc, không bỏ event |
| `log` | `level` (`line`, `ok`, `warn`, `step`, `fail`, `error`), `text`; `hint` với `fail`/`error`; `error` (`ErrorInfo`) với `error` | Mỗi dòng chữ mà lệnh in ra ở chế độ thường |
| `table` | `headers`, `rows` | Một bảng |
| `result` | `value` | Đối tượng kết quả của lệnh, cùng schema với `--json` (P08 §7) |
| `ask` | `id`, `kind`, `question`, và trường theo loại (Mục 3.3) | Một câu hỏi; lệnh chờ câu trả lời |

Lệnh coi chế độ này như `--json`: in đối tượng kết quả (`result`) thay cho bản tóm tắt bằng chữ. Mã thoát giữ như P08 §8.

Hai event mang thêm dữ liệu cho extension:
- `RUN.Started`: `run_id`, `run_dir` (đường dẫn tuyệt đối).
- `APPLY.Planned` (ngay trước câu hỏi ghi file):
  - `path`, `test_fqn`, `project_root`;
  - `final`: đường dẫn tuyệt đối của `block3/final.java`;
  - `renamed`: tên đã đổi sau khi chạy;
  - `project_changed`: CUT đã đổi.

### 3.3 Câu hỏi và câu trả lời

Extension trả lời bằng một dòng trên stdin: `{"t":"answer","id":<id>,"value":<giá trị>}`.

| `kind` | Trường thêm | `value` | Thiếu hoặc `null` |
|---|---|---|---|
| `confirm` | `default` | `true`/`false` | Lấy `default` |
| `one` | `options` | chỉ số (từ 0) | Bỏ (không chọn) |
| `many` | `options`, `preselected` | mảng chỉ số | Bỏ (không chọn gì) |
| `text` | `default` | chuỗi; chuỗi rỗng = `default` | Quay lại |
| `secret` | | chuỗi; chuỗi rỗng = bỏ qua | Quay lại |
| `select` | `options`, `can_go_back` | chỉ số | Quay lại; nếu không có quay lại thì lấy lựa chọn đầu |

- `confirm`, `one`, `many` là các câu hỏi của `IConfirmation`, gồm câu hỏi chi phí, chạy tiếp và ghi file (P08 §4.1, P06 §4). `text`, `secret`, `select`, `confirm` là các câu hỏi của wizard `arrow setup` và `arrow models add` (P08 §2.5). `arrow secrets set` hỏi khoá bằng `secret`.
- `id` tăng dần từ 1 trong mỗi lệnh. Câu trả lời có thể đến trước câu hỏi (một script ghi sẵn mọi câu trả lời); CLI giữ nó lại cho tới khi hỏi.
- Khi stdin đã đóng, mọi câu hỏi còn lại coi như nhận `null`.
- `--yes` vẫn đồng ý mọi câu hỏi và không gửi `ask`, như P08 §4.1.
- Dòng stdin không phải JSON, hoặc có `t` lạ, bị bỏ qua kèm một dòng `log` `warn`. CLI không bao giờ in lại nội dung dòng đó.

### 3.4 Huỷ

- `{"t":"cancel"}` trên stdin có tác dụng như Ctrl+C (P07 §8): lệnh dừng với mã thoát 3, run được đánh dấu CANCELLED và chạy tiếp được (P07 §5).
- Trên Windows không gửi được Ctrl+C cho tiến trình con, nên extension luôn huỷ bằng dòng này. Sau 10 giây mà tiến trình chưa kết thúc thì extension mới kill cả cây tiến trình.

### 3.5 Bí mật

- Khoá API chỉ đi qua pipe stdin, dưới dạng câu trả lời `secret`. Không ghi nó vào app log, log của giao thức hay output.
- Extension không lưu khoá; khoá nằm trong kho khoá của ARROW (P09).

### 3.6 Phiên bản

- `hello.protocol` có dạng `MAJOR.MINOR`. Thêm trường hay loại dòng mới thì tăng MINOR; đổi nghĩa hoặc bỏ trường thì tăng MAJOR.
- Extension từ chối CLI có MAJOR khác và báo cần cập nhật.

## 4. Chức năng của extension

| Nhóm | Cách gọi | Lệnh CLI |
|---|---|---|
| Sinh test | CodeLens `ARROW: Sinh test` trên class trong `src/main/java`; chuột phải trên file `.java` (chọn nhiều file được), trên thư mục package, trên editor; Command Palette | `gen <file…>` / `gen --package` |
| Sinh test từ repo | Command Palette: URL và ref | `gen --repo --ref` |
| Tuỳ chọn khi sinh | Chọn "Chạy với mặc định" hoặc "Tuỳ chọn…": model, số vòng, tiêu chí phủ, không sửa, không đo, không PIT, đo baseline lại, không xác nhận regression, số class song song, ngân sách token, dry-run | các tuỳ chọn của `gen` |
| Tiến độ | Notification có nút Huỷ, Output channel `ARROW`, cây "Run hiện tại" (khối 1–4, từng vòng sửa) | event |
| Xem trước và ghi | Khi có `APPLY.Planned`: mở diff `final.java` ↔ file đích, rồi hỏi Ghi/Không ghi (hoặc chọn nhiều) | `ask` ghi file |
| Lịch sử | Cây trong sidebar: run → class → vòng; mở `final.java`, log, thư mục run; chạy tiếp | `history`, `show`, `gen --resume` |
| Phân tích | Command Palette | `inspect` |
| Thiết lập | Lệnh `ARROW: Thiết lập`; tự đề nghị khi chưa có `config.json` | `setup` |
| Model | Thanh trạng thái hiện model mặc định, bấm vào để đổi; thêm và thử model | `models list/add/test/default` |
| Khoá API | Liệt kê, lưu (ô nhập ẩn), xoá | `secrets` |
| Cấu hình | Xem, sửa, xoá khoá; mở `config.json` | `config` |
| Kiểm tra môi trường | Kết quả ✓/✗ | `doctor` |
| Công cụ đo | Liệt kê, tải (có tiến độ) | `tools` |
| Prompt | Liệt kê, xem (tài liệu chỉ đọc), xuất ra thư mục, thay bằng file, dùng lại prompt của ARROW | `prompts` |

## 5. Setting

| Khoá | Mặc định | Ý nghĩa |
|---|---|---|
| `arrow.path` | (trống: dùng bản trong `.vsix`) | File thực thi `arrow` khác |
| `arrow.home` | (trống: `ARROW_HOME` hoặc mặc định) | Truyền `--home` |
| `arrow.gen.rounds`, `arrow.gen.noMetrics`, `arrow.gen.noPit`, `arrow.gen.coverage`, `arrow.gen.jobs` | (trống: theo cấu hình ARROW) | Giá trị mặc định khi "Chạy với mặc định" |
| `arrow.codeLens` | `true` | Hiện CodeLens |

## 6. Đóng gói và phát hành

- Mã nguồn ở `extensions/vscode/` (TypeScript, đóng gói bằng esbuild). Phiên bản bằng `<Version>` của `Directory.Build.props`.
- `release.yml`, theo từng rid, chép bản single-file vào `bin/` rồi tạo `.vsix` riêng cho mỗi nền tảng:

  | rid | `--target` |
  |---|---|
  | `win-x64` | `win32-x64` |
  | `linux-x64` | `linux-x64` |
  | `osx-arm64` | `darwin-arm64` |

- Phiên bản của `.vsix` là `<Version>` bỏ hậu tố (Marketplace chỉ nhận `x.y.z`); bản có hậu tố (`-rc.<n>`) được đóng với `--pre-release`. Tên file giữ đủ phiên bản: `arrow-vscode-<Version>-<target>.vsix`. Bước đóng gói kiểm tra `.vsix` có `extension/bin/arrow[.exe]`.
- Mọi `.vsix` được đính vào GitHub Release.
- Bản không có hậu tố được đưa lên VS Code Marketplace bằng workflow `marketplace.yml` (`release.yml` gọi sau khi tạo GitHub Release) với secret `VSCE_PAT`. Bản `-rc` chỉ có trên GitHub.
  - Script `tools/release/publish-marketplace.sh` lấy `.vsix` từ GitHub Release và đẩy **từng nền tảng một**: nền tảng Marketplace đã phục vụ thì bỏ qua; sau mỗi lần `vsce publish` thì chờ (tối đa 15 phút) đến khi Marketplace phục vụ nền tảng đó; nền tảng còn thiếu thì job lỗi.
  - Khi bước này lỗi, chạy tay `marketplace.yml` (Actions › marketplace › Run workflow, nhập phiên bản): nó chỉ đẩy nền tảng còn thiếu. Không có token thì tải `.vsix` lên tay ở trang publisher (*⋯ › Update*).
  - Lý do (0.4.0): `vsce publish` đẩy cả 3 file trong 15 giây và báo thành công cả 3, nhưng Marketplace chỉ nhận bản đầu tiên.
- Trên Linux và macOS, extension đặt quyền chạy cho `bin/arrow` nếu thiếu (VS Code không giữ quyền của file trong `.vsix`).
- Extension trên Marketplace là công khai. Người dùng vẫn cần JDK và Maven/Gradle trên máy; README hướng dẫn chạy `ARROW: Thiết lập` rồi `ARROW: Kiểm tra môi trường`.

## 7. Kiểm thử

**Giao thức (`Arrow.Cli.Tests/ProtocolTests`, unit):**
- mọi dòng stdout là JSON và có `t`;
- `hello` là dòng đầu;
- `APPLY.Planned` đến trước `ask`;
- câu trả lời `true`/`false` được dùng; thiếu câu trả lời thì lấy mặc định; `--yes` không hỏi;
- `cancel` cho mã thoát 3;
- dòng stdin hỏng bị bỏ qua mà không in lại;
- `secrets set` hỏi bằng `secret` và khoá không lộ ra;
- lỗi cú pháp tham số là một dòng `log` có `error`;
- tuỳ chọn ẩn khỏi help.

**Wizard (`ModelsSetupCommandTests.SetupRunsThroughTheProtocol`):** `setup` chạy hết qua giao thức.

**E2E (`GenExecutableTests.TheProtocolAsksBeforeWriting`):** file thực thi thật với model giả trên `maven-verify-junit4`; trả lời Ghi thì có file, Không ghi thì không.

**Extension (`extensions/vscode/test/`):**
- `unit/pure.test.ts` (vitest): tách dòng, đọc `hello`, ghép tham số `gen`, tìm project root và package, tìm class trong file, trạng thái run dựng lại từ event.
- `unit/client.test.ts` (vitest):
  - `ArrowClient` với một `arrow` giả viết bằng Node: trả lời câu hỏi theo thứ tự, huỷ, giữ dòng lỗi, từ chối CLI cũ hoặc khác MAJOR;
  - với CLI thật (bản build mới nhất), nếu đã build: đọc kết quả, và lưu khoá qua câu hỏi `secret`.
- `integration/` (`@vscode/test-electron`, chạy trên CI Ubuntu dưới `xvfb`): VS Code thật mở bản sao `maven-verify-junit4` với model giả. Với `ARROW_TEST_BUNDLED=1` test dùng bản single-file trong `bin/` thay cho `arrow.path`, như khi cài `.vsix`.
  - Extension được kích hoạt và có đủ lệnh; CodeLens hiện trên class; `config.open` đọc được cấu hình qua CLI.
  - `arrow.genFile` chạy hết: có diff xem trước, câu hỏi ghi nhận "Có", và file `_ArrowTest` được ghi.
  - Hộp thoại được thay bằng `ArrowApi.setAskHandler`, giá trị mà `activate` trả về, chỉ để test dùng.
