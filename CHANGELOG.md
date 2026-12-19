# Changelog

Định dạng theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/); phiên bản theo [SemVer](https://semver.org/lang/vi/).

## [0.4.0] - 2026-12-19

Extension VS Code trên Marketplace: tìm **ARROW** trong Extensions, hoặc `code --install-extension arrow-team.arrow-vscode`. Đã thử trên máy sạch Windows và Ubuntu: [`docs/release-check.md`](docs/release-check.md).

### Thêm

- **Extension VS Code** (`extensions/vscode/`), có mọi chức năng của CLI cho người dùng cuối:
  - sinh test từ CodeLens, chuột phải hay Command Palette, cho một class, nhiều class, một package hoặc một repo GitHub;
  - tiến độ theo từng khối và từng vòng sửa trong sidebar; xem trước diff rồi mới ghi;
  - lịch sử và chạy tiếp;
  - thiết lập, model, khoá API, cấu hình, kiểm tra môi trường, công cụ đo, prompt riêng.

  Mỗi bản phát hành có một `.vsix` cho từng nền tảng (Windows x64, Linux x64, macOS Apple Silicon), đã kèm sẵn `arrow`, đính vào GitHub Release; bản chính thức có trên VS Code Marketplace.
- Giao thức JSON Lines cho extension VS Code: tuỳ chọn ẩn `--protocol jsonl` làm mọi lệnh in event, dòng chữ, bảng, câu hỏi và kết quả thành dòng JSON trên stdout, rồi đọc câu trả lời và lệnh huỷ từ stdin. `arrow setup`, `arrow models add` và `arrow secrets set` chạy được qua giao thức. Không có tuỳ chọn này thì CLI chạy như trước.

- `arrow gen --coverage <tiêu chí,…>` yêu cầu model nhắm tới các tiêu chí phủ đã chọn: `statement`, `branch`, `condition`, `multiple` (đa điều kiện), `mcdc`, `path`, `loop`, `ep` (phân vùng tương đương), `bva` (giá trị biên), hoặc `all`. Mỗi tiêu chí là một khối trong `Prompts/coverage/`, nối sau prompt sinh; vòng sửa được dặn giữ các test phục vụ tiêu chí. Mặc định không yêu cầu, prompt giữ nguyên. ARROW chỉ đo được phủ câu lệnh và nhánh; các tiêu chí khác cần tự kiểm.
- Nhóm lệnh `arrow prompts` để dùng **prompt riêng**: `list`, `show`, `export <thư mục>`, `set <tên> <file.md>`, `reset [<tên>]`. Prompt riêng không cần phần đầu `---`. Thiếu placeholder bắt buộc (ví dụ `{{cut_source}}`) hoặc gõ sai tên thì bị từ chối trước khi gọi model; bỏ placeholder khác thì chỉ cảnh báo. `arrow gen` cảnh báo khi dùng prompt riêng, `run.json` và `arrow show` ghi lại.

### Sửa

- Lỗi gọi model trong `arrow models test`, `arrow doctor` và `arrow setup` không còn gợi ý `arrow gen --resume {run_id}` (không có run nào để chạy tiếp); nay gợi ý kiểm tra mạng, khoá, `base_url`, `model_id` rồi chạy lại `arrow models test`.
- README và trang xử lý sự cố ghi rõ: trên Linux `arrow` cần thư viện ICU (`libicu`); bản Linux tối giản thiếu nó thì `arrow` dừng ngay khi chạy.
- Class không khai báo `package` không còn bị báo `B4_JACOCO_FAILED`; JaCoCo đo được như class khác.

## [0.4.0-rc.2] - 2026-12-19

Bản chạy thử thứ hai của 0.4.0: sửa bước kiểm `.vsix` của `release.yml` trên Windows (Git Bash của runner không có `unzip`). Nội dung như mục 0.4.0 bên trên.

## [0.4.0-rc.1] - 2026-12-19 (không phát hành)

Bản chạy thử của 0.4.0, để kiểm bước đóng `.vsix` của `release.yml`; dừng ở bước kiểm `.vsix` trên Windows. Nội dung như mục 0.4.0 bên trên.

## [0.3.0] - 2026-12-11

### Thêm

- Chọn quy trình sinh test c0 bằng `arrow config set prompts.strategy <tên>`: `zero_shot_project_aware` (mặc định, có cấu hình project), `zero_shot` hoặc `few_shot` (2 ví dụ cố định). Hai quy trình sau không cho model biết test framework của project nên dễ lỗi biên dịch hơn; ARROW cảnh báo khi dùng chúng. `arrow show` và khung đầu phiên tương tác hiện quy trình đã dùng; chạy tiếp một run giữ quy trình cũ.
- Bước 5 **xác nhận regression** trước khi ghi: test sẵn có bị fail được chạy riêng 3 lần, không có test mới; fail ít nhất một lần thì nghi chập chờn, không tính (chỉ cảnh báo); đạt cả 3 lần thì chạy lại module cùng test mới, vẫn fail mới là REGRESSION. Bật mặc định; tắt bằng `arrow gen --no-confirm-regression` hoặc `verification.confirm_regression = false`.
- Hai cảnh báo trên bộ test VALID, in trước câu hỏi ghi file (sau đợt kiểm thử 55 project của nhóm): bộ test **không gọi method nào** của class (chỉ tạo đối tượng), và kỳ vọng **bị vòng sửa đổi** cho khớp code (liệt kê test, kỳ vọng ban đầu và kết quả thực tế: code có thể có bug). Bộ test vẫn VALID và vẫn được đề nghị ghi.
- **Sửa một bộ test có sẵn:** `arrow gen <class> --c0 <file.java>` dùng bộ test trong file làm c0 thay vì gọi model sinh, rồi xác minh và sửa nó như thường. `--c0-model <nhãn>` ghi model đã viết bộ test đó; kết quả ghi `generation_model`, `repair_model` và `same_model` (sửa chéo khi model sửa khác model viết). `--c0-state` ghi trạng thái trước đây của bộ test. Run giữ bản sao code nên `--resume` không cần file gốc; run có `--c0` không bao giờ được tự đề nghị chạy tiếp.
- Chọn cơ chế sửa bằng `arrow config set repair.mechanism <tên>` cho thực nghiệm của nhóm: `adaptive` (mặc định), `fixed_plus` (prompt mức 1 mọi vòng, luôn sửa từ bản mới nhất), `fixed_minus` (như `fixed_plus` nhưng prompt không có cấu hình project) hoặc `fixed_l2` (prompt mức 2 mọi vòng). Ba cơ chế fixed không rollback, không dừng sớm và kết thúc bằng bản mới nhất; ARROW cảnh báo khi dùng chúng. `arrow show` và khung đầu phiên tương tác hiện cơ chế; chạy tiếp một run giữ cơ chế cũ.

### Thay đổi

- Class có lỗi cú pháp Java giờ báo `B1_CUT_UNPARSABLE` kèm vị trí lỗi, thay cho `B1_CUT_MISSING` ("không có class") với gợi ý dùng FQN.
- Thiếu BOM nhập, POM cha hay annotation processor giờ báo `B1_DEPENDENCY_RESOLUTION` kèm tên artifact, thay cho lỗi build chung `B1_BASELINE_BUILD_FAILED`.
- Số vòng sửa tối đa tăng từ 10 lên **12** (`--rounds`, `repair.rounds`), để pilot của nhóm đo tới 12 vòng rồi chọn N. Mặc định vẫn 5.
- Prompt sinh test c0 (cả 3 quy trình) dùng bản `team-v1` nhóm đã chốt, thay bản nháp `v2-draft`: câu ngắn và rõ hơn, thêm quy tắc tránh lỗi biên dịch (chỉ dùng thư viện có trong project, `assertThrows` theo phiên bản JUnit, tính năng theo phiên bản Java) và tránh làm hỏng test khác. Prompt sửa không đổi.

## [0.2.0] - 2026-11-16

### Thêm

- `arrow gen --no-pit`: không đo mutation bằng PIT (bước đo lâu nhất); JaCoCo và tsDetect vẫn đo. Chạy tiếp một run giữ đúng lựa chọn này.

### Nhanh hơn

- Khối 4 biên dịch bộ test **một lần** cho cả JaCoCo và PIT; trước đây PIT biên dịch lại (8–23 s mỗi class trên repo thật). Số đo không đổi.
- Khối 4 bỏ PIT khi JaCoCo đo được line 0%: test không chạy dòng nào của class thì mọi mutant đều sống.
- Khối 1 **dùng lại baseline** đã đo của lần chạy trước khi project, build và JDK không đổi (tối đa 7 ngày): lần `inspect` hay `gen` thứ hai trên cùng project không chạy lại test sẵn có. `--fresh-baseline` buộc đo lại; `verification.baseline_cache = false` tắt hẳn.

## [0.1.0] - 2026-11-15

Bản đầu tiên. Đã thử trên máy sạch Windows: [`docs/release-check.md`](docs/release-check.md).

### Có trong bản này

- **`arrow gen`**: sinh unit test cho một hoặc nhiều class Java bằng LLM, xác minh 5 bước trên build thật (biên dịch, tìm thấy test, chạy, assertion, regression với test sẵn có), sửa tự động bằng Adaptive Repair (mặc định tối đa 5 vòng), đo JaCoCo, PIT và tsDetect, rồi hỏi trước khi ghi `<Class>_ArrowTest.java` vào project. Không bao giờ ghi đè: tên đã có thì dùng `<Class>_Arrow2Test`, …
- Project Maven hoặc Gradle, thư mục trên máy hoặc repo GitHub (`--repo <url> --ref <sha>`); JUnit 4, JUnit 5, TestNG; Java 8, 11, 17, 21; nhiều module.
- Nhiều class một lần (`--package`, `--jobs`), ước tính chi phí và hỏi trước, ngân sách `--max-tokens`, chạy tiếp run bị ngắt (`--resume`).
- Cảnh báo khi bộ test VALID nhưng kiểm tra rất ít (line < 30% hoặc mutation 0%).
- Phiên tương tác `arrow`: `/gen` với ô chọn class, `/model`, `/project`, lịch sử lệnh, Tab.
- `arrow setup` (model, khoá, quyền riêng tư, JDK và Maven/Gradle, công cụ đo), `arrow doctor`, `arrow inspect`, `arrow history`, `arrow show`, `arrow models`, `arrow config`, `arrow secrets`, `arrow tools`.
- Nhà cung cấp LLM tương thích OpenAI (OpenAI, OpenRouter, TeamoRouter, Ollama…) và Anthropic. Khoá API chỉ nằm trong kho khoá của máy hoặc biến môi trường `ARROW_SECRET_<TÊN>`.
- Hai cách cài: `dotnet tool install -g ArrowDev` (cần .NET 10), hoặc file chạy độc lập cho Windows x64, Linux x64, macOS arm64.

### Đã kiểm trên repo thật (GĐ7)

13 class của 10 repo GitHub: 10 class cho bộ test VALID, 4 class đạt line và mutation từ 50% trở lên. Chi tiết và giới hạn của kết quả: [`docs/validation.md`](docs/validation.md).

### Sau 0.1.0-rc.2

- `setup`: câu hỏi tên nhà cung cấp nói rõ đó không phải tên model.
- `doctor`: JDK còn thiếu là "nên có", vì ARROW thử JDK khác khi thiếu.

## [0.1.0-rc.2] - 2026-11-15

Bản chạy thử thứ hai của 0.1.0: sửa bước kiểm `--version` của `release.yml` trên Windows. Nội dung như mục 0.1.0 bên dưới.

## [0.1.0-rc.1] - 2026-11-15 (không phát hành)

Bản chạy thử của 0.1.0, để kiểm quy trình phát hành (`release.yml`). Nội dung như mục 0.1.0 bên dưới.
