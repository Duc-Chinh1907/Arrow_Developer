# Nghiệm thu bản phát hành (P11 §9)

## 0.1.0-rc.2 trên máy sạch Windows (15/11/2026)

**Máy:** Windows Sandbox trên Windows 11 Pro. Không có .NET, git, cache Maven hay cấu hình ARROW; chỉ có JDK 17.0.21 (Temurin) và Maven 3.9.16, giải nén từ bản zip chính thức (đã kiểm sha256/sha512), đặt bằng `JAVA_HOME` và `PATH`. Người chạy: Chính.

**Bản thử:** [`v0.1.0-rc.2`](https://github.com/Duc-Chinh1907/Arrow_Developer/releases/tag/v0.1.0-rc.2), file `arrow-0.1.0-rc.2-win-x64.zip`. Model thật: `gpt-6-luna` qua TeamoRouter.

| Bước | Kết quả |
|---|---|
| Kiểm file tải về bằng `SHA256SUMS.txt` (`certutil -hashfile`) | khớp |
| `arrow --version` | `arrow 0.1.0-rc.2 (commit e64dc3c07c0f, build 2026-11-15)` |
| `arrow setup` | gọi thử model OK (2,7 s); bước Java và build tìm đúng JDK 17 và Maven, không có JDK 8/11/21 và Gradle; tải 12 công cụ đo, sha256 khớp; `doctor`: SẴN SÀNG, 5 cảnh báo đúng với máy (không có git, JDK 8/11/21, chưa bật đường dẫn dài) |
| `arrow gen PriceCalculator` trên `maven-verify-junit4` (Java 8) | khối 1 dùng JDK 17 vì máy không có JDK 8, baseline 3 test ×2 trong 46 s; c0 VALID (5 test, 9 assertion, 1,6k token); line, branch, mutation 100%; hỏi rồi ghi `PriceCalculator_ArrowTest.java`; tổng 92,6 s |
| `mvn -q test` trong project | pass |

Góp ý từ phép thử, đã sửa trong 0.1.0:
- Câu hỏi "Tên cho nhà cung cấp này" của `setup` dễ bị nhầm với tên model: nay là "Tên ngắn để gọi nhà cung cấp này trong ARROW, không phải tên model".
- `doctor` ghi JDK còn thiếu là "chỉ cần cho project Java 8", trong khi JDK 17 vẫn build được project Java 8: nay là "nên có cho project Java 8; thiếu thì ARROW thử JDK khác".
- Chữ tiếng Việt chỉ hiện đúng trong `cmd` sau `chcp 65001`; Windows Terminal và PowerShell 7 hiện đúng sẵn.

## Extension VS Code trên máy sạch (19/12/2026)

**Bản thử:** `.vsix` đóng từ `main` `3a3867b` (chưa có tag; `arrow --version` còn in `0.3.0`), model giả `tests/scenarios/valid-at-c0`. Kịch bản (giống nhau trên hai máy): cài `.vsix` bằng `code --install-extension`, chạy bộ test integration của extension (P12 §7) trên thư mục đã cài, chỉ dùng `bin/arrow` đi kèm, rồi `mvn test` trong project. Bộ kit ở `D:\arrow-sandbox\windows` (`arrow-test.wsb`) và `D:\arrow-sandbox\linux` (Dockerfile, `runner.js`), ngoài repo.

| Máy | Kết quả |
|---|---|
| Windows Sandbox (Windows 11 24H2), chỉ có JDK 17.0.20, Maven 3.9.16, VS Code 1.151.1 | cài được; `doctor` thấy JDK 17, Maven, java-helper; 4/4 test (sinh `PriceCalculator`, xem diff, ghi `PriceCalculator_ArrowTest.java`: 84 s); `mvn test` pass |
| Ubuntu 24.04 trong Docker, chỉ có OpenJDK 17.0.21, Maven 3.8.7, VS Code 1.151.1 | cài được; `bin/arrow` mất quyền chạy khi cài (`644`), extension tự đặt `755`; 4/4 test (66 s); `mvn test` pass |

Phát hiện, đã sửa:
- Ubuntu tối giản không có `libicu`: `arrow` dừng ngay ("Couldn't find a valid ICU package"). Máy cài VS Code thường có sẵn (thư viện của VS Code kéo theo). README và `troubleshooting.md` nay ghi cách cài.
- `models test` và `doctor` gợi ý `arrow gen --resume {run_id}` cho lỗi gọi model: nay có gợi ý riêng khi không có run (`hint_without_run` trong `ErrorCatalog`).

## 0.4.0 lên VS Code Marketplace (19/12/2026)

- GitHub Release `v0.4.0` có đủ 3 `.vsix` (bản thử `v0.4.0-rc.2` đã kiểm: sha256, `Publisher="arrow-team"`, `TargetPlatform`, `bin/arrow` quyền 755 trên Linux và macOS; `.vsix` Windows cài được và `arrow.exe` chạy).
- Job `marketplace` lần đầu bị từ chối: `Access Denied: … needs the following permission(s) on the resource /arrow-team`. Organization Azure DevOps nối với thư mục Microsoft Entra **Default Directory** (Azure DevOps đòi Azure subscription khi tạo organization), nên token đứng tên một tài khoản khác với chủ publisher (tài khoản Microsoft cá nhân). Sửa: *Organization settings › Microsoft Entra › Disconnect directory*, đăng nhập lại bằng tài khoản cá nhân (cửa sổ ẩn danh, chọn *Personal account*), tạo token mới (All accessible organizations, Marketplace › Manage, 90 ngày), kiểm bằng `npx @vscode/vsce verify-pat arrow-team`, rồi `gh secret set VSCE_PAT`.
- Chạy lại job: `vsce` báo đã đẩy cả 3 nền tảng, nhưng Marketplace chỉ có `darwin-arm64` (cột *Works with* = 1; `win32-x64` và `linux-x64` trả 404). Chính tải tay 2 `.vsix` còn lại (*⋯ › Update*); sau đó cả 3 nền tảng tải được, và extension cài được từ Marketplace trên Windows và macOS (tìm `@id:arrow-team.arrow-vscode`; tìm "ARROW" thì extension mới đăng bị xếp xa).
- Từ đó phần Marketplace là `marketplace.yml` + `tools/release/publish-marketplace.sh` (P12 §6): từng nền tảng một, chờ đến khi được phục vụ, bỏ qua nền tảng đã có, chạy tay được.

## Chưa làm

- Máy sạch Ubuntu 24.04 (P11 §9): để sau 0.1.0. Bản linux-x64 và osx-arm64 đã chạy `--version` trên runner của chính hệ điều hành đó trong `release.yml`.
