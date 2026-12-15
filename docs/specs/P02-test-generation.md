# P02. Khối 2: Sinh test

**Mục đích:** dựng prompt từ mã nguồn CUT, Repository Metadata M và chỉ dẫn; gọi model qua lớp LLM (P03); rồi tách mã test từ câu trả lời thành **Candidate Unit Test (T)** đã chuẩn hoá. Kết quả là T hợp lệ, hoặc `INVALID_OUTPUT` kèm lý do.

Khối 2 có hai chế độ:

| Chế độ | Gọi từ | Chỉ dẫn | Kết quả |
|---|---|---|---|
| `GENERATE` | P07, sau khối 1 | Template sinh test theo `prompts.strategy` (§3.1); mặc định **repository-aware** (`zero_shot_project_aware`) | c0 |
| `REPAIR` | P04 (vòng sửa) | Template sửa theo mức 1, 2 hoặc 3, dựng từ `RepairRequest` | ct của vòng t |

**Lớp:** `Arrow.Business/Generation`. Template nhúng trong `Arrow.Business/Prompts/`. Gọi model qua `ILlmClient` (P03).

**Nguồn gốc:**
- thuật toán theo R02 §1–5;
- code **viết mới** theo spec này (PLAN §2.1); tham khảo `ARROW_Framework/src/Arrow.Service/Block2` (`PromptBuilder`, `CodeExtractor`) khi gặp trường hợp biên;
- template **giữ nguyên** từ `ARROW_Framework/prompts/` (là dữ liệu, không phải code).

```mermaid
flowchart LR
    A["GenerationContext (+ RepairRequest)"] --> B["3. Chọn template, điền placeholder"]
    B --> C["4. LlmRequest → ILlmClient (P03)"]
    C --> D["5.1 Lấy mã (fence, chữ thừa)"]
    D --> E["5.2 Parse (java-helper)"]
    E -- "lỗi" --> X["INVALID_OUTPUT"]
    E --> F["5.3 Chuẩn hoá package, tên class"]
    F --> G["5.4 Ghép method (mức 3)"]
    G --> H["5.5 code_hash, số test, số assertion"]
    H --> T["CandidateTest"]
```

## 1. Phạm vi

| Có | Không |
|---|---|
| Quy trình `zero_shot_project_aware` khi sinh (mặc định); `zero_shot` và `few_shot` chọn bằng `prompts.strategy` (thêm 18/11/2026) | So sánh quy trình (thực nghiệm RQ1) |
| Prompt sửa mức 1, 2, 3 (Adaptive); các cơ chế fixed của `repair.mechanism` dùng lại `level1.md` (F− bỏ khối cấu hình) hoặc `level2.md` (P04 §6.7, thêm 20/11/2026) | Template riêng cho Fixed Repair |
| Template nhúng sẵn; người dùng có thể ghi đè bằng thư mục riêng | Sửa template trong lúc chạy |
| Mỗi lượt gọi là một lượt hỏi–đáp đơn (system + user) | Hội thoại nhiều lượt, gọi tool |
| Chuẩn hoá package, tên class; ghép method ở mức 3 | Thêm hay sửa import, sửa logic test |

## 2. Đầu vào

### 2.1 `GenerationContext`

```csharp
public sealed record GenerationContext(
    string RunId,
    string CutFqn,
    RepositoryMetadata Metadata,       // P01 §5.1
    string MetadataPrompt,             // metadata_prompt.txt, P01 §5.2
    string CutSource,                  // mã nguồn CUT nguyên văn, đọc từ base
    ModelSettings Model,               // P03 §2: tên, provider, model_id, params, giá
    string ResultDir);                 // thư mục ghi file của lượt này (Mục 6)
```

### 2.2 `RepairRequest` (P04 tạo ra)

```json
{
  "cut_fqn": "com.myshop.service.OrderService",
  "round": 3, "level": 2, "requested_level": 3,
  "state": "COMPILE",
  "base_code": "package com.myshop.service; … class OrderService_ArrowTest { … }",
  "base_round": 1,
  "error_block": "OrderService_ArrowTest.java:[13,6] cannot find symbol\n  symbol: method calcTotal(long)\n  location: class com.myshop.service.OrderService\n…",
  "extra_context": "Constructors and methods of com.myshop.service.OrderService:\n  public OrderService(OrderRepository repo)\n  public long totalPrice(long orderId)\n…",
  "failed_attempts": [
    { "round": 2, "signature": "COMPILE | cannot find symbol | method",
      "first_error": "cannot find symbol: method calcTotal(long) in class com.myshop.service.OrderService",
      "change": "-        long total = service.getTotal(1L);\n+        long total = service.calcTotal(1L);" }
  ],
  "rewrite_methods": []
}
```

Khối 2 **không** quyết định mức hay nội dung `extra_context`. Nó chỉ dựng prompt từ request. Ý nghĩa và cách tính từng trường nằm ở P04.

## 3. Dựng prompt

### 3.1 Template

Mỗi lượt gọi có **2 message**:
- `system`: chỉ dẫn cố định cho việc sinh hoặc việc sửa;
- `user`: dữ liệu của lượt đó.

| File (trong `Prompts/`) | Vai trò | Dùng khi |
|---|---|---|
| `generation/system/zero_shot_project_aware.md` | system | GENERATE |
| `generation/user/project_aware.md` | user | GENERATE |
| `generation/system/zero_shot.md` | system | GENERATE, `prompts.strategy = zero_shot` |
| `generation/system/few_shot.md` | system | GENERATE, `prompts.strategy = few_shot` (có sẵn 2 ví dụ) |
| `generation/user/default.md` | user | GENERATE, `zero_shot` và `few_shot` (không có khối M) |
| `repair/system.md` | system | REPAIR, mọi mức |
| `repair/user/level1.md` | user | REPAIR mức 1 |
| `repair/user/level2.md` | user | REPAIR mức 2 (và khi mức 3 không áp dụng được) |
| `repair/user/level3.md` | user | REPAIR mức 3 |
| `repair/failure_summaries.md` | dữ liệu | Câu mô tả lỗi theo trạng thái, điền vào `{{failure_summary}}` |
| `coverage/_common.md`, `coverage/<tiêu chí>.md` | system, nối sau | GENERATE với `--coverage` (§3.5) |
| `coverage/_repair.md` | system, nối sau | REPAIR của run có `--coverage` (§3.5) |

**Định dạng file template:**
- Phần đầu nằm giữa hai dòng `---` gồm `id`, `version`, `role`, `used_by`, `placeholders`. Phần này **không** gửi cho model.
- Phần còn lại là nội dung message, có các chỗ trống `{{tên}}`.

**Kiểm tra khi nạp** (lúc khởi động `gen`):
- mọi `{{…}}` trong nội dung phải có trong `placeholders` và ngược lại;
- mỗi file phải có `id` đúng như bảng trên.

Sai thì báo `B2_TEMPLATE_INVALID`, không chạy.

**Ghi đè bằng thư mục riêng:**
- `prompts.override_dir` (P09) trỏ tới một thư mục có cùng cấu trúc. File nào có trong thư mục đó thì thay bản nhúng; file nào không có thì giữ bản nhúng.
- Quy tắc cho file ghi đè và nhóm lệnh `arrow prompts`: §3.6.

**Quy trình sinh** (`prompts.strategy`, P09; thêm 18/11/2026, Chính chọn): chọn cặp template của lượt GENERATE theo R02 §3.

| `prompts.strategy` | system | user |
|---|---|---|
| `zero_shot_project_aware` (mặc định) | `generation/system/zero_shot_project_aware.md` | `generation/user/project_aware.md` (có khối M) |
| `zero_shot` | `generation/system/zero_shot.md` | `generation/user/default.md` |
| `few_shot` | `generation/system/few_shot.md` | `generation/user/default.md` |

- Chỉ lượt GENERATE (c0) đổi theo quy trình. Mọi prompt sửa vẫn có khối M, đúng như R02 §2.2.
- Với `zero_shot` và `few_shot`, model không được biết test framework của project (R02 §3); đoán sai thì ra COMPILE hoặc DISCOVERY và phải sửa. Vì vậy khi quy trình khác mặc định, `gen` in `[!] Quy trình sinh test <tên> (prompts.strategy): …` trước khi chạy.
- Ví dụ của `few_shot` là 2 test cố định của R02 §3; nguồn gốc ở `Prompts/generation/fewshot_provenance.json` (không nhúng vào bản build).
- Quy trình đã dùng được ghi vào `run.json` (`config.strategy`); `--resume` giữ quy trình của run cũ (P07 §5.2). `arrow show` và khung đầu phiên tương tác hiện quy trình.
- Không có cờ dòng lệnh: đổi bằng `arrow config set prompts.strategy <tên>`.

**Ghi nhận:** `id`, `version` và sha256 của **từng file** đã dùng được ghi vào `run.json` (`prompts_sha256`) và vào `prompt.json` của từng lượt.

### 3.2 Giá trị của các placeholder

| Placeholder | Có trong | Giá trị |
|---|---|---|
| `cut_fqn` | mọi user | FQN của CUT |
| `cut_path` | mọi user | `paths.cut_path` (tính từ gốc project) |
| `cut_source` | mọi user | Mã nguồn CUT, qua bước rút gọn (Mục 3.3) |
| `test_package` | mọi user | `cut.package`; chuỗi rỗng nếu CUT ở package mặc định |
| `test_class_name` | mọi user | Tên ngắn của `paths.generated_test_fqn`, ví dụ `OrderService_ArrowTest` hoặc `OrderService_Arrow2Test` |
| `repository_configuration` | mọi user | Nội dung `metadata_prompt.txt` (P01 §5.2), **đầy đủ** ở cả GENERATE và mọi mức REPAIR (chốt Q4) |
| `failure_summary` | REPAIR | Dòng của `repair/failure_summaries.md` ứng với `request.state` |
| `error_block` | REPAIR | `request.error_block` |
| `test_source` | REPAIR | `request.base_code` (mã của checkpoint) |
| `extra_context` | REPAIR mức 2, 3 | `request.extra_context`; rỗng thì điền `(none)` |
| `failed_attempts` | REPAIR mức 2, 3 | Dựng từ `request.failed_attempts` theo Mục 3.4; rỗng thì điền `(none)` |
| `failing_methods` | REPAIR mức 3 | `request.rewrite_methods`, viết liền trên một dòng, mỗi tên trong dấu huyền: `` `a`, `b` `` (câu của `level3.md` là "…in these test methods: {{failing_methods}}.", nên danh sách nằm trong câu; sửa ngày 13/11/2026, trước đó spec ghi mỗi dòng một tên) |

- Thiếu giá trị cho một placeholder mà template cần: báo `B2_TEMPLATE_INVALID`, không gửi.
- Giá trị được chèn nguyên văn. Không thoát ký tự, vì template đã đặt mã trong khối ```` ```java ````.

### 3.3 Rút gọn CUT dài

1. `CutSource` không quá 48.000 ký tự: giữ nguyên (`source_truncation = "none"`).
2. Dài hơn: gọi java-helper `shrink_source` với `max_chars = 48000` (P10 §4.5). Kết quả `truncation` là `comments_removed` hoặc `signatures_only`.
3. Ghi `source_truncation` vào `prompt.json`. Có rút gọn thì phát sự kiện `B2.SourceTruncated` để CLI in `[!]`.

### 3.4 Dựng `{{failed_attempts}}`

Theo R03 §6.4:
- **3 lần thử gần nhất** hiện đủ `signature`, `first_error`, `change`;
- **các lần cũ hơn** chỉ hiện một dòng `round` và `signature`.

Dòng tiêu đề "Approaches that already failed" đã có trong template; giá trị của `{{failed_attempts}}` chỉ gồm các mục sau:

```
- Round 1 · COMPILE | cannot find symbol | method
- Round 2 · COMPILE | cannot find symbol | method
  First error: cannot find symbol: method calcTotal(long) in class com.myshop.service.OrderService
  Changed code:
    -        long total = service.getTotal(1L);
    +        long total = service.calcTotal(1L);
- Round 3 · duplicate code (same as round 2)
  Changed code:
    -        long total = service.getTotal(1L);
    +        long total = service.calcTotal(1L);
```

- Thứ tự theo `round` tăng dần.
- `first_error` hoặc `change` rỗng thì bỏ dòng tương ứng.
- Mỗi dòng của `change` thụt 4 dấu cách.

### 3.5 Tiêu chí phủ (`--coverage`)

Thêm 15/12/2026 (Chính), sau góp ý của Hội đồng 1.1 về tiêu chí phủ và để so với đáp án câu 2 đề SWT. `arrow gen --coverage <danh sách>` yêu cầu model nhắm tới các tiêu chí phủ đã chọn. **Mặc định không có**: không có `--coverage` thì prompt giống hệt `team-v1`, từng byte.

| Giá trị | Tiêu chí | File |
|---|---|---|
| `statement` | Phủ câu lệnh, **luôn được thêm** khi có `--coverage` | `coverage/statement.md` |
| `branch` | Phủ nhánh (quyết định), gồm mọi `case` và `default` của switch, fall-through, nhánh `catch` | `coverage/branch.md` |
| `condition` | Phủ điều kiện, tính cả việc `&&`/`\|\|` dừng sớm | `coverage/condition.md` |
| `multiple` | Đa điều kiện: mọi tổ hợp Java thực sự tính; quá 4 điều kiện thì dùng các cặp MC/DC | `coverage/multiple.md` |
| `mcdc` | MC/DC: mỗi điều kiện có một cặp test chỉ khác điều kiện đó mà đổi kết quả; mọi số điều kiện từ 2 | `coverage/mcdc.md` |
| `path` | Đường cơ sở: số đường độc lập = số quyết định + 1 | `coverage/path.md` |
| `loop` | Vòng lặp: 0, 1, 2, số lần thường gặp, max − 1, max; thoát sớm; đệ quy (cơ sở, một bước, sâu hơn) | `coverage/loop.md` |
| `ep` | Phân vùng tương đương, gồm cả **biến cục bộ** tính từ đầu vào | `coverage/ep.md` |
| `bva` | Giá trị biên n − 1, n, n + 1, gồm cả biến cục bộ | `coverage/bva.md` |
| `all` | Cả 9 tiêu chí; không dùng chung với giá trị khác | |

**Cách gắn vào prompt:**
- Danh sách cách nhau bằng dấu phẩy, không phân biệt hoa thường, bỏ khoảng trắng và giá trị lặp. Giá trị lạ, hay `all` đi cùng giá trị khác: `CLI_ARGS`, kèm danh sách hợp lệ.
- Prompt system của c0 (cả 3 quy trình của `prompts.strategy`) là template của quy trình, rồi `coverage/_common.md`, rồi khối của từng tiêu chí **theo thứ tự trong bảng**, không theo thứ tự gõ. Các phần cách nhau một dòng trống. Prompt user không đổi.
- `_common.md` nêu phần chung: tìm quyết định, điều kiện, vòng lặp và vùng giá trị trước khi viết; **bộ test nhỏ nhất** đủ phủ (một test có thể phủ nhiều mục, không thêm test không phủ gì mới); mỗi test có một dòng chú thích nói nó phủ gì; mục không thể chạy tới thì không viết test mà ghi chú lý do; kỳ vọng vẫn là giá trị code trả về.
- Mỗi vòng sửa: prompt system của vòng sửa nối thêm `coverage/_repair.md`, với `{{coverage_criteria}}` là tên các tiêu chí đã chọn. Khối này yêu cầu giữ các test phục vụ tiêu chí: sửa test lỗi thay vì xoá, không bỏ test đã đạt, giữ các dòng chú thích phủ.
- `prompt.json` liệt kê mọi template đã dùng theo đúng thứ tự (template system, các khối coverage, template user), mỗi cái có id, phiên bản (`coverage-v1`) và sha256. Các khối ghi đè được qua `prompts.override_dir` như mọi template.
- Ước tính chi phí (P07 §4) cộng thêm độ dài các khối đã chọn.

**Lưu và hiển thị:** `run.json` `config.coverage` (danh sách theo thứ tự trên, `null` khi không có), giữ khi `--resume`. `gen` in cảnh báo `[!] Prompt yêu cầu model nhắm phủ: statement, branch, mcdc. ARROW chỉ đo được phủ câu lệnh và nhánh (JaCoCo); các tiêu chí khác cần tự kiểm trên bộ test.` `arrow show` in `phủ statement,branch,mcdc`.

**Giới hạn:** khối 4 chỉ đo phủ dòng, nhánh (JaCoCo) và mutation (PIT). Điều kiện, đa điều kiện, MC/DC, đường, vòng lặp, phân vùng và biên chỉ là **yêu cầu trong prompt**, ARROW không kiểm model có làm đúng hay không.

### 3.6 Prompt riêng của người dùng (`arrow prompts`)

Thêm 15/12/2026 (Chính): người dùng thay được prompt của ARROW bằng prompt của mình. Cơ chế vẫn là `prompts.override_dir`; nhóm lệnh `arrow prompts` chỉ giúp dùng nó mà không phải tự dựng thư mục.

| Lệnh | Việc |
|---|---|
| `arrow prompts list` | Mọi prompt: id, nguồn (`ARROW` hoặc `riêng`), phiên bản, placeholder (dấu `*` là bắt buộc khi thay) |
| `arrow prompts show <tên>` | In file đang dùng |
| `arrow prompts export <thư mục> [--force]` | Chép mọi prompt của ARROW ra để sửa; file đã có thì giữ, trừ khi `--force` |
| `arrow prompts set <tên> <file.md>` | Kiểm tra rồi thay một prompt |
| `arrow prompts reset [<tên>]` | Dùng lại prompt của ARROW, một hoặc tất cả |

`<tên>` là id (`repair.user.level1`) hoặc đường dẫn (`repair/user/level1.md`).

**Placeholder của prompt riêng** (khác trước: từng phải trùng hoàn toàn với bản nhúng):

| Prompt | Bắt buộc |
|---|---|
| `generation/user/*` | `{{cut_source}}` |
| `repair/user/level1–3` | `{{cut_source}}`, `{{test_source}}`, `{{error_block}}` |
| `coverage/_repair.md` | `{{coverage_criteria}}` |

- **Thiếu cái bắt buộc:** `B2_TEMPLATE_INVALID`, kèm ý nghĩa của placeholder. Model không có dữ liệu để làm việc nên không gọi.
- **Bỏ cái khác:** nhận, cảnh báo khi `set`, khi `list` và mỗi lần `gen`. Tên lớp và package của test không bắt buộc vì bước chuẩn hoá (§5) đặt lại.
- **Placeholder bản nhúng không có** (ví dụ gõ sai `{{cut_sorce}}`): `B2_TEMPLATE_INVALID`, vì chuỗi đó sẽ được gửi nguyên văn.
- `repair/failure_summaries.md` phải đủ câu cho 6 trạng thái.
- Phần đầu `---` bỏ được: ARROW tự thêm `id`, `version: user`, `role`, `placeholders`. Nếu có thì `id` phải đúng.
- `repair.mechanism = fixed_minus` cần `{{repository_configuration}}` trong `level1.md` (P04 §6.7); thiếu thì `gen` dừng trước lượt gọi đầu tiên.

**Nơi lưu:**
- `set` ghi vào `prompts.override_dir` nếu đã đặt; chưa đặt thì ghi vào `ARROW_HOME/prompts/` và đặt khoá đó ở tầng người dùng. File lỗi thì không ghi gì. Một prompt **khác** trong thư mục bị lỗi thì chỉ cảnh báo.
- `reset` chỉ xoá file trong `ARROW_HOME/prompts/`. Thư mục do người dùng tự đặt không bị đụng tới: `reset` bỏ khoá cấu hình và giữ nguyên file; `reset <tên>` ở thư mục đó báo `CLI_ARGS`.

**Kiểm tra và ghi lại:** mọi prompt riêng được kiểm khi `gen` bắt đầu, trước khi tạo run. `gen` in `[!] Đang dùng prompt riêng (prompts.override_dir = …): <danh sách file>`. `run.json` có `prompts_custom` (danh sách file, `null` khi không có) và `prompts_sha256` của file thật; `arrow show` in `Prompt riêng: …`. Câu trả lời của model vẫn qua §5 và 5 bước xác minh như thường.

## 4. Gọi model

```csharp
var request = new LlmRequest(
    CallId:   mode == Generate ? $"gen/{cutFqn}" : $"repair/{cutFqn}/round_{round}",
    Model:    model.Name,
    Messages: [ new("system", systemText), new("user", userText) ],
    Params:   model.Params);
```

- **`call_id`** là định danh duy nhất của lượt gọi trong run. Cache dùng nó làm một phần khoá (P03 §5), nên hai vòng khác nhau không bao giờ dùng chung câu trả lời, kể cả khi prompt giống hệt nhau.
- **Tham số** lấy nguyên văn từ cấu hình model (P03 §2), giống nhau cho mọi lượt.
- **Lỗi:**
  - lỗi cấu hình (`B2_LLM_CONFIG`, `B2_WRONG_MODEL`) và hết ngân sách (`B2_TOKEN_BUDGET`): ném `ArrowException` lên use case, use case dừng run;
  - lỗi tạm thời đã gọi lại đủ số lần (`B2_LLM_UNAVAILABLE`): ném lên, use case đánh dấu CUT đó là `INFRA`.

## 5. Tách mã từ câu trả lời

Làm theo R02 §4.5, theo đúng thứ tự. Mỗi thao tác được ghi vào `normalization`.

### 5.1 Lấy mã (`CodeExtractor`, code thuần)

1. Mặc định coi **cả câu trả lời là mã**, vì output contract yêu cầu mã thuần, không fence.
2. Có fence ```` ```java ```` hoặc ```` ``` ````: lấy **khối đầu tiên có khai báo kiểu top-level** (`class`, `interface`, `enum`, `record`), ghi `"fence removed"`.
   - Fence mở mà không đóng (output bị cắt): bỏ dòng fence, xét phần còn lại.
3. Cắt chữ thừa **trước** dòng `package`, `import` hoặc khai báo kiểu đầu tiên, và **sau** dấu `}` đóng kiểu đó. Ghi `"prose trimmed"`.
   - Không có `}` đóng (mã bị cắt): giữ tới hết, để bước 5.2 báo lỗi.
4. Sau bước 3 mà không còn ký tự nào khác khoảng trắng, hoặc không có khai báo kiểu nào: `INVALID_OUTPUT`, `invalid_reason = "no_code"`.

### 5.2 Kiểm tra cú pháp

Gọi java-helper `parse` (P10 §4.2):

| Kết quả | Xử lý |
|---|---|
| `parsed = false` | `INVALID_OUTPUT`, `invalid_reason = "parse_error"`, ghi `error` của parser |
| Có nhiều hơn một kiểu top-level | `INVALID_OUTPUT`, `invalid_reason = "multiple_classes"` |
| Đúng một kiểu top-level | Tiếp tục |

Chỉ có **ba** lý do `INVALID_OUTPUT`: `no_code`, `parse_error`, `multiple_classes`. Sai package hay sai tên class **không** làm candidate bị loại: chúng được chuẩn hoá ở bước 5.3.

### 5.3 Chuẩn hoá tên

Gọi java-helper `rename_class` (P10 §4.3) với `new_name = test_class_name` và `package = test_package`:
- thêm hoặc sửa `package` cho đúng package của CUT;
- đổi tên class chính cùng mọi tham chiếu tới tên cũ trong file;
- bỏ khai báo `package` hay `import` bị lặp nguyên dòng. Bước này do `CodeExtractor` làm (code thuần), trước khi gọi `rename_class`.

Ghi các thao tác vào `normalization`, ví dụ `"package: added"`, `"class: OrderServiceTest → OrderService_ArrowTest"`.

**Không** thêm hay sửa import, **không** sửa logic test. Lỗi do model gây ra là lỗi thật của candidate, để khối 3 phát hiện và sửa.

### 5.4 Ghép method (chỉ REPAIR mức 3)

Khi `rewrite_methods` khác rỗng: gọi java-helper `splice_methods` (P10 §4.6) với
- `base = request.base_code`;
- `response` = mã đã chuẩn hoá ở bước 5.3;
- `methods = rewrite_methods`.

Kết quả:
- mã ghép là mã của candidate;
- `dropped` ghi vào `dropped_methods`;
- ghi `normalization`: `"splice: replaced <n>, dropped <m>, added imports <k>"`.

### 5.5 Số liệu của candidate

Trên mã **cuối cùng**, sau mọi bước chuẩn hoá và ghép:

| Trường | Cách tính |
|---|---|
| `code_hash` | java-helper `strip_comments_hash` (P10 §4.4): SHA-256 của mã đã bỏ comment và thu khoảng trắng, dạng `sha256:<hex>` |
| `test_method_count` | java-helper `list_test_methods` (P10 §4.7) |
| `assertion_count` | java-helper `count_assertions` (P10 §4.8) |

`code_hash` **phải** tính sau bước ghép ở 5.4, vì khối 3 so `seen_hash` trên chính bản đã ghép (R03 §6.4).

### 5.6 Câu trả lời bị cắt

`finish_reason = "length"`: vẫn xử lý bình thường theo 5.1–5.5, thường sẽ ra `parse_error`. Ghi `finish_reason` vào `candidate.json`, và phát sự kiện `B2.Truncated` để CLI gợi ý tăng `max_tokens` của model.

## 6. Đầu ra

Thư mục:
- GENERATE: `targets/<cut>/block2/`;
- REPAIR: `targets/<cut>/block3/round_<k>/`.

| File | Nội dung | Ghi khi |
|---|---|---|
| `prompt.json` | `call_id`, `messages`, `params`, `templates` (`id`, `version`, `sha256` mỗi file), `source_truncation` | **Trước** khi gọi model |
| `response.json` | Body gốc của API (P03 §3), đã qua `Redactor` | Sau khi gọi |
| `usage.json` | P03 §7 | Sau khi gọi |
| `candidate.java` | Mã đã chuẩn hoá. Không có khi `INVALID_OUTPUT` | Sau bước 5 |
| `candidate.json` | Dưới đây | Sau bước 5 |

```json
{
  "cut_fqn": "com.myshop.service.OrderService",
  "mode": "REPAIR", "round": 3, "level": 2,
  "model": "gpt-x",
  "valid_output": true, "invalid_reason": null, "parse_error": null,
  "test_fqn": "com.myshop.service.OrderService_ArrowTest",
  "test_path": "shop-core/src/test/java/com/myshop/service/OrderService_ArrowTest.java",
  "code_hash": "sha256:9f3c…", "test_method_count": 6, "assertion_count": 11,
  "normalization": ["prose trimmed", "class: OrderServiceTests → OrderService_ArrowTest"],
  "dropped_methods": [], "finish_reason": "stop"
}
```

```csharp
public sealed record CandidateTest(
    bool ValidOutput, string? InvalidReason, string? Code,
    string TestFqn, string TestPath, string? CodeHash,
    int TestMethodCount, int AssertionCount,
    IReadOnlyList<string> Normalization, IReadOnlyList<string> DroppedMethods, string? FinishReason);

public sealed record GenerationResult(CandidateTest Candidate, LlmUsage Usage, PromptRecord Prompt);
```

## 7. Mã lỗi

| Mã | Kết quả | Khi nào | Gợi ý |
|---|---|---|---|
| `B2_INVALID_OUTPUT` | Candidate không hợp lệ, không phải INFRA | `no_code`, `parse_error`, `multiple_classes` | Ở c0: thử lại, hoặc đổi model. Trong chain: P04 tính là một vòng và lên mức |
| `B2_TEMPLATE_INVALID` | Dừng trước khi chạy | Template thiếu hoặc thừa placeholder, sai `id`, file ghi đè sai | Sửa hoặc xoá thư mục `prompts.override_dir` |

Các mã `B2_LLM_*`, `B2_WRONG_MODEL`, `B2_TOKEN_BUDGET` thuộc P03.

**c0 `INVALID_OUTPUT`:**
- **không** vào khối 3, vì không có mã để sửa (R02 §6);
- kết quả của CUT là `INVALID_OUTPUT`;
- CLI gợi ý chạy lại hoặc đổi model.

## 8. Interface

```csharp
public interface ITestGenerator
{
    Task<GenerationResult> GenerateAsync(GenerationContext context, CancellationToken ct);
    Task<GenerationResult> RepairAsync(GenerationContext context, RepairRequest request, CancellationToken ct);
}

public interface IPromptTemplateStore      // DataAccess
{
    PromptTemplate Get(string id);          // đã bỏ phần đầu file, kèm version, sha256, placeholders
    IReadOnlyList<PromptTemplate> All();
}
```

**Sự kiện tiến độ:** `B2.Prompt` (số ký tự, có rút gọn không), `B2.Calling`, `B2.Response` (token, thời gian, `finish_reason`), `B2.Candidate` (hợp lệ hay không, `normalization`).

## 9. Kiểm thử

**Unit:**
- Nạp template: bỏ phần đầu file; `placeholders` thừa hoặc thiếu; sai `id`; ghi đè từng file; ghi đè sai tập placeholder.
- Điền placeholder cho GENERATE và REPAIR mức 1, 2, 3; thiếu giá trị thì báo lỗi.
- `{{failed_attempts}}`: 0, 1, 3, 5 lần thử; 3 lần gần nhất có đủ chi tiết; lần cũ hơn chỉ có signature.
- `CodeExtractor`: mã thuần; có fence `java`; fence trơn; fence không đóng; chữ thừa trước và sau; chỉ có chữ; mã bị cắt.
- Phân loại `INVALID_OUTPUT` qua `parse` giả: `no_code`, `parse_error`, `multiple_classes`.
- Chuẩn hoá: sai package, thiếu package, sai tên class có tham chiếu bên trong, import lặp.
- Mức 3: ghép method, `dropped_methods`.
- `code_hash` tính sau khi ghép.
- `call_id` đúng dạng cho GENERATE và REPAIR.
- Không có import nào được thêm (so trước và sau).

**Integration** (java-helper thật, `FakeLlmClient`):
- `GenerateAsync` trên `maven-verify-junit4`: đủ 5 file đầu ra, mã đã chuẩn hoá compile được (kiểm tra bằng khối 3).
- `RepairAsync` mức 3 với câu trả lời chỉ có 1/2 method lỗi: 1 method được thay, 1 method bị bỏ.

**Nghiệm thu:** smoke với model thật (P11 §1) sinh c0 cho 2 class của fixture. `prompt.json` có đủ khối M, và không có khoá API.

## 10. Ví dụ

**GENERATE: câu trả lời có fence và tên class sai.**

Câu trả lời của model:

````
Here is the test:
```java
package com.myshop.service;
import org.junit.jupiter.api.Test;
import static org.junit.jupiter.api.Assertions.*;
class OrderServiceTest {
  @Test void totalIsZeroForEmptyOrder() { assertEquals(0, new OrderService(new InMemoryRepo()).totalPrice(1L)); }
}
```
Hope this helps.
````

Kết quả:
- `normalization = ["fence removed", "class: OrderServiceTest → OrderService_ArrowTest"]` (cả chữ ngoài fence bị bỏ cùng fence, nên không có `prose trimmed`; ví dụ cũ ghi sai);
- `valid_output = true`, `test_method_count = 1`, `assertion_count = 1`.

Import thiếu của `InMemoryRepo` (nếu có) **không** được thêm. Khối 3 sẽ báo `COMPILE` và sửa ở vòng sau.

**REPAIR mức 3:**
- `rewrite_methods = ["totalPriceAddsTax", "rejectsNull"]`;
- câu trả lời chỉ có `totalPriceAddsTax` (sửa xong) và thêm helper `newOrder()`.

Kết quả:
- `totalPriceAddsTax` được thay;
- `rejectsNull` bị bỏ (`dropped_methods = ["rejectsNull"]`);
- `newOrder()` được thêm;
- mọi method khác của checkpoint giữ nguyên từng ký tự;
- `code_hash` tính trên bản đã ghép.
