# ARROW: Java Unit Test bằng LLM

ARROW sinh unit test cho class Java bằng mô hình ngôn ngữ lớn (LLM), rồi kiểm tra bộ test trên build thật của project. Nếu bộ test lỗi, ARROW tự sửa. Sau đó ARROW đo chất lượng bộ test. File test chỉ được ghi vào project khi bạn đồng ý, và **không bao giờ ghi đè file có sẵn**.

## Tính năng

- **Sinh test ngay trong editor**:
  - bấm `ARROW: Sinh test` phía trên class;
  - hoặc chuột phải trên file `.java`, trên nhiều file đã chọn, hay trên cả một package.
- **Xác minh 5 bước trên build thật** (Maven hoặc Gradle, JUnit 4, JUnit 5 hoặc TestNG): bộ test phải compile được, được tìm thấy, chạy không lỗi, mọi assertion đều đúng, và không làm hỏng test có sẵn.
- **Tự sửa (Adaptive Repair):** gặp lỗi thì ARROW gửi lại cho model, tối đa 12 vòng. Bạn theo dõi được từng vòng trong sidebar.
- **Đo chất lượng:** line coverage, branch coverage, mutation score (PIT) và test smell (tsDetect).
- **Xem trước rồi mới ghi:** trước khi hỏi ghi, ARROW mở diff của bộ test. File được ghi là `<Class>_ArrowTest.java`.
- **Lịch sử:** mọi lần chạy, kết quả của từng class, từng vòng sửa và các file kết quả. Chạy tiếp được một lần chạy bị ngắt.
- **Tiêu chí phủ:** yêu cầu model nhắm tới phủ nhánh, điều kiện, MC/DC, phân vùng tương đương, giá trị biên…
- Dùng model của bạn: nhà cung cấp tương thích OpenAI, Anthropic, hoặc Ollama chạy trên máy.

## Cần có

- JDK (8, 11, 17 hoặc 21, tuỳ project) và Maven hoặc Gradle.
- Một model LLM và khoá API của nhà cung cấp (không cần khoá nếu dùng Ollama).

Extension đã có sẵn chương trình `arrow` bên trong, không cần cài .NET. Trên Linux, `arrow` cần thư viện ICU (`libicu`); máy cài VS Code thường đã có sẵn.

## Bắt đầu

1. Mở Command Palette, chạy **ARROW: Thiết lập**. Trình thiết lập hỏi:
   - nhà cung cấp, khoá API (nhập ẩn) và model;
   - JDK và Maven/Gradle trên máy;
   - có tải công cụ đo không.
2. Chạy **ARROW: Kiểm tra môi trường** để chắc mọi thứ đã sẵn sàng.
3. Mở một class trong `src/main/java`, rồi bấm **ARROW: Sinh test** phía trên class.

## Lệnh

| Lệnh | Việc |
|---|---|
| ARROW: Sinh test cho class… | Chọn một hoặc nhiều class của workspace |
| ARROW: Sinh test cho class này (tuỳ chọn…) | Chọn model, số vòng sửa, tiêu chí phủ, bỏ đo, dry-run… |
| ARROW: Sinh test từ repo GitHub… | Sinh test cho class của một repo GitHub, không cần clone |
| ARROW: Phân tích project và class này | Build root, JDK, test framework, baseline; không gọi model |
| ARROW: Chọn model… / Thêm model / Thử model | Quản lý model |
| ARROW: Khoá API… | Lưu hoặc xoá khoá API, chỉ hiện 4 ký tự cuối |
| ARROW: Cấu hình… / Mở config.json | Xem và sửa cấu hình |
| ARROW: Công cụ đo… | Tải JaCoCo, PIT, tsDetect |
| ARROW: Prompt… | Xem prompt, hoặc thay bằng prompt của bạn |

## Setting

| Setting | Ý nghĩa |
|---|---|
| `arrow.gen.model`, `arrow.gen.rounds`, `arrow.gen.coverage`, `arrow.gen.noMetrics`, `arrow.gen.noPit`, `arrow.gen.jobs` | Mặc định khi sinh test |
| `arrow.codeLens` | Hiện hay ẩn `ARROW: Sinh test` phía trên class |
| `arrow.path` | Dùng một file `arrow` khác bản đi kèm |
| `arrow.home` | Thư mục dữ liệu của ARROW; mặc định dùng chung với ARROW CLI |

## Quyền riêng tư

- Mã nguồn của class được gửi tới nhà cung cấp model mà bạn chọn. Nếu dùng Ollama thì mã không rời khỏi máy.
- Khoá API nằm trong kho khoá của ARROW: DPAPI trên Windows, file quyền 600 trên Linux và macOS. Khoá không bao giờ được ghi vào log.

## Giấy phép

MIT
