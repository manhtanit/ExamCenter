# Exam Center

App Windows cho điểm thi, theo spec [docs/spec/exam-center-desktop-spec.md](docs/spec/exam-center-desktop-spec.md):

- Một màn **Login** dùng chung.
- Hai khu vực trong cùng một app, chung phiên đăng nhập:
  - **Admissions Manager (AM)**: tiếp nhận thí sinh.
  - **Delivery Manager (DM)**: điều phối phòng thi.
- **Màn làm bài demo** toàn màn hình: Readiness Sample Test B1, 10 màn bài tập trong ba phần, kèm 9 ảnh và 4 tệp MP3.

Giao diện app bằng tiếng Anh, đúng như spec.

## Cài bằng Setup.exe (không cần cài .NET)

Nhấp đúp `ExamCenter-win-Setup.exe`. Bộ cài:
- Cài vào `%LOCALAPPDATA%\ExamCenter`, không cần quyền admin.
- Tạo shortcut **Exam Center** ở Desktop và Start Menu, rồi mở app.
- Cài Microsoft Edge WebView2 Runtime nếu Windows chưa có. Runtime này dùng cho màn thi Readiness.

App kèm sẵn .NET runtime và mặc định chạy chế độ demo, dùng các tài khoản ở bảng bên dưới.
Gỡ cài đặt trong **Settings → Apps → Installed apps**.

Tạo bộ cài (chạy được trên Linux, macOS hoặc Git Bash trên Windows; cần .NET 10 SDK và `dotnet tool install -g vpk`):
```
./scripts/package.sh            # → artifacts/installer/ExamCenter-win-Setup.exe (+ bản Portable.zip)
```
Bản này **chưa ký số**:
- Smart App Control sẽ chặn hẳn.
- SmartScreen hiện cảnh báo "Windows protected your PC"; bấm **More info → Run anyway** để chạy.

Muốn phát hành thật cần chứng chỉ ký số, ví dụ Azure Trusted Signing. Có chứng chỉ thì đặt `SIGN_TEMPLATE` (lệnh ký, trong đó `{{file}}` là file cần ký) trước khi chạy script.

## Nhập toàn bộ dữ liệu từ file Excel (.xlsx)

Ở chế độ chạy một máy (demo), màn **Login** có thêm:
- **Template…**: lưu file mẫu `ExamCenter-data.xlsx`, có sẵn dữ liệu demo và sheet **Instructions** hướng dẫn từng cột.
- **Import data…**: chọn file đã sửa. App kiểm tra từng dòng trước, rồi hiện tóm tắt để bạn xác nhận.
  - Import **thay toàn bộ** dữ liệu: tài khoản, lịch thi, cả tiếp nhận và bài làm cũ.
  - Có lỗi ở bất kỳ dòng nào thì không nhập gì; app liệt kê lỗi theo sheet và số dòng.
- **Reset to demo data**: bỏ file đã nhập, quay về dữ liệu demo.

Dữ liệu đã nhập được giữ khi mở lại app: bản sao lưu tại `%LOCALAPPDATA%\ExamCenter\data.xlsx`.

| Sheet | Cột |
|---|---|
| `Site` | `SiteCode`, `SiteName`, `TimeZone` (vd. `Asia/Ho_Chi_Minh`) — đúng 1 dòng |
| `Rooms` | `RoomCode`, `RoomName` |
| `Workstations` | `WorkstationId`, `RoomCode` |
| `Staff` | `Username`, `Password` (≥ 6 ký tự), `DisplayName`, `Role` = `Admissions` / `Proctor` / `Supervisor`, `Rooms` (mã phòng cách nhau dấu phẩy; trống = mọi phòng) |
| `Schedule` | `Date`, `Time`, `RoomCode`, `TestingId`, `FirstName`, `LastName`, `NativeFirstName`, `NativeLastName`, `Phone`, `CCID`, `RegID`, `Client`, `ExamCode`, `ExamTitle`, `LengthMinutes`, `Language`, `Deliverable` (Y/N), `Status` (`Prepared` / `Admitted` / `Present`), `ExamForm` |

Lưu ý:
- File chứa mật khẩu dạng chữ thường, cần giữ cẩn thận. Trong app, mật khẩu được lưu dạng băm.
- Nội dung đề thi (câu hỏi, audio) không nằm trong file Excel, mà lấy từ `Content/*/form.json`.
- Trên server thật, import khi khởi động bằng lệnh `dotnet run --project src/ExamCenter.Api -- --import data.xlsx`.
  Màn Login ở chế độ server không cho import, vì như vậy ai đứng ở máy trạm cũng thay được toàn bộ tài khoản.

## Chạy thử trên Ubuntu

Cần .NET 10 SDK. Script tìm `dotnet` trong `PATH` và `~/.dotnet/dotnet`.

```bash
./scripts/run-local.sh
```

Mở [Exam Center Local Preview](http://127.0.0.1:5074) trong Chrome hoặc Firefox. Trang này dẫn tới các bản xem trước Login, AM Schedule, Admission Steps và DM Appointment Selection. Để thử **Readiness Sample Test B1** trong bản xem trước DM, bấm **Mark Present → Start → Start Test**. Đề mẫu có 10 màn hình bài tập và phát 4 tệp MP3 từ thư mục cục bộ. Chọn **Webcam Check → Start camera** để thử camera thật của Ubuntu trong trình duyệt.

Script chạy API Exam Center thật trên `127.0.0.1`, khởi tạo dữ liệu demo trong SQLite và lưu trạng thái ở `${XDG_STATE_HOME:-$HOME/.local/state}/exam-center`. Nếu bản xem trước đang chạy, script in địa chỉ để mở lại. Nếu cổng thuộc ứng dụng khác, dùng `EXAMCENTER_PORT=5075 ./scripts/run-local.sh`. Dùng `EXAMCENTER_STATE_DIR` cùng một cổng riêng để chạy demo với dữ liệu riêng. Nhấn `Ctrl+C` trong terminal đang chạy server để dừng.

Để dùng đầy đủ app Desktop, bao gồm AM/DM dùng chung dữ liệu, hãy chạy bộ cài Windows trong một máy ảo Windows có KVM. Nếu cần chụp ảnh trong app WPF, kết nối webcam vào máy ảo và kiểm tra thiết bị trong Windows trước khi mở Exam Center.

## Chạy thử từ mã nguồn trên Windows (chế độ demo, một lệnh)

Cần **Windows 10/11** và **.NET 10 SDK**.

```
git clone <repo> ExamCenter
cd ExamCenter
dotnet run --project src/ExamCenter.Desktop
```

Ở chế độ demo, app chạy luôn API bên trong, trên `127.0.0.1`, dùng SQLite. Không cần cài server hay PostgreSQL.
Mỗi lần mở app, dữ liệu demo được tạo lại từ đầu trong `%LOCALAPPDATA%\ExamCenter\demo`.

| Tài khoản (mật khẩu `demo123`) | Quyền |
|---|---|
| `admissions.demo` | AM: xem lịch, Admit, Revoke, xem số điện thoại |
| `proctor.demo` | DM: chỉ Room 02 (Mark Present, Start) |
| `supervisor.demo` | Cả AM và DM, mọi phòng. Đổi khu vực qua menu **Services → Delivery Manager** hoặc **Application → Admissions Manager** |

Máy demo mặc định là `WS-02`, thuộc Room 02.

Dữ liệu demo gồm các lịch thi hôm nay, giờ Việt Nam, từ 3:00 PM:

| Thí sinh | Phòng | Trạng thái |
|---|---|---|
| Rivera Sam | Room 02 | Prepared |
| Chen Casey | Room 02 | Admitted |
| Rao Jamie | Room 02 | Prepared, không Deliverable |
| Jordan Alex | Room 02 | Prepared |
| Green Taylor | Room 02 | Present |
| Tran Riley | Room 02 | Admitted |

Room 01 cũng có lịch, trong đó có thí sinh có tên bản địa. Ngày mai có thêm vài lịch.

### Luồng thử từ đầu đến cuối (khoảng 10 phút)

1. Đăng nhập `supervisor.demo`. App mở **Schedule** của AM, ô 3:00pm hôm nay được chọn.
2. Chọn **Jordan, Alex** rồi bấm **Admit** để làm 8 bước:
   - Bước 1–3: tick ô xác nhận, bấm **Next step**. Bước 3 có thêm **Report invalid ID**.
   - Bước 4: bảng ký tự mở; ký bằng chuột, tick **Signature matches…**, bấm **OK**.
     Thử lỗi thiết bị: `Ctrl+Shift+N` (pad chưa sẵn sàng), `Ctrl+Shift+D` (rút ra rồi cắm lại).
   - Bước 5: **Capture**, chọn **Freeze**, rồi **Use this photo**. App dùng webcam thật; **Change Device** chuyển lần lượt qua các camera đang cắm.
     Ở chế độ demo, danh sách có thêm *Simulated Camera (demo)* cho máy không có webcam.
     Nếu Windows chặn camera, mở Settings → Privacy & security → Camera và bật cả **Let desktop apps access your camera**.
   - Bước 6–7: tick ô xác nhận, bấm **Next step**.
   - Bước 8: **Admit**, xác nhận. Hộp thoại **Admitted** hiện ra, cột **A** được tick.
3. **Services → Delivery Manager**. Lịch Jordan hiện ở **Appointment Selection** cùng ảnh vừa chụp.
4. Bấm **Mark Present**, rồi **Start**, rồi **Start Test**. Màn làm bài mở toàn màn hình.
   - Câu trả lời tự lưu; đổi phần vẫn giữ nội dung.
   - Bấm **Review & Submit**, rồi **Submit Test**.
   - Sau khi nộp, bấm **Close (proctor)** để quay về.
   - Giám thị thoát giữa chừng (không nộp bài) bằng `Ctrl+Shift+F12`.
5. Mở **Start** lại trên lịch đang **Started** thì app mở đúng phiên thi cũ, không tạo phiên mới.

### Nếu Windows chặn app (Smart App Control)

App chưa được ký số. Máy bật **Smart App Control** sẽ báo `An Application Control policy has blocked this file (0x800711C7)`. Cách xử lý:
- Kiểm tra trong Windows Security → App & browser control → Smart App Control.
- Chạy trên máy đã tắt Smart App Control. Lưu ý: trên nhiều bản Windows 11, đã tắt thì không bật lại được nếu không cài lại Windows.
- Lâu dài: ký số bản MSI, ví dụ bằng Azure Trusted Signing.

`UseAppHost=false` giúp app chạy qua `dotnet.exe` (đã được Microsoft ký) nên ít bị chặn hơn, nhưng không chắc tránh được.

## Chạy với server thật (nhiều máy)

1. Khởi động PostgreSQL: `docker compose up -d`, hoặc tự cài PostgreSQL rồi sửa `ConnectionStrings:ExamCenter`.
2. Chạy server điểm thi, có tạo dữ liệu demo:
   ```
   dotnet run --project src/ExamCenter.Api -- --seed-demo
   ```
   Server lắng nghe `https://0.0.0.0:7443` (cấu hình trong `src/ExamCenter.Api/appsettings.json`).
   Chạy nhanh trên SQLite không cần Postgres:
   `Database__Provider=Sqlite ConnectionStrings__ExamCenter="Data Source=examcenter.db" dotnet run --project src/ExamCenter.Api -- --seed-demo`
3. Trên từng máy trạm:
   ```
   dotnet run --project src/ExamCenter.Desktop -- --server https://<máy-chủ>:7443 --workstation WS-01 --area AM
   ```
   Có thể đặt sẵn `Server:Url`, `Workstation:Id` và `Workstation:DefaultArea` trong `appsettings.json` của Desktop.

## Cấu trúc

| Project | Nội dung |
|---|---|
| `src/ExamCenter.Contracts` | DTO dùng chung cho API và Desktop, cấu hình JSON |
| `src/ExamCenter.Server` | EF Core model, service, endpoint `/api/v1/*`, seed, kho evidence, worker khoá bài hết giờ. Đề mặc định của demo là `Content/readiness-b1/form.json`. |
| `src/ExamCenter.Api` | Host ASP.NET Core 10 cho server điểm thi (PostgreSQL hoặc SQLite) |
| `src/ExamCenter.Desktop` | WPF .NET 10 (MVVM, CommunityToolkit.Mvvm). Chạy được cả ở chế độ demo (server chạy trong app) và chế độ server thật |
| `tests/ExamCenter.Server.Tests` | 24 test tích hợp: API thật trên SQLite tạm, có đồng hồ điều khiển được |

Các quyết định chính:
- **Chuyển trạng thái:** mọi thao tác nhận `expectedVersion` và trả `409` khi lịch đã bị đổi ở máy khác.
  Cập nhật lịch, ghi sự kiện kiểm toán và lưu bản ghi idempotency nằm trong cùng một transaction.
  Gửi lại với cùng `Idempotency-Key` thì nhận lại đúng kết quả cũ.
- **Start Test:** mỗi lịch chỉ có một `ExamAttempt` (ràng buộc unique). Gửi lại Start thì trả về phiên đang có.
- **Lưu câu trả lời:** lưu theo câu, `revision` chỉ tăng. Hết hạn thì server khoá bài; `ExpiryWorker` chạy mỗi 15 giây, đồng thời bài cũng được khoá ngay khi có request tới.
- **Bằng chứng:** ảnh và chữ ký nằm trong thư mục riêng (`EvidenceRoot`), chỉ tải được qua API sau khi kiểm tra quyền. Log không ghi mật khẩu, token, ảnh hay chữ ký.
- **Thiết bị:** camera dùng WinRT `MediaCapture` (`MediaCaptureCamera`, sau interface `ICameraCapture`). Bảng ký nằm sau `ISignaturePad`: ô ký nhận chuột, touchpad, bút và cảm ứng; trạng thái thiết bị đang giả lập cho tới khi có SDK của hãng.

## Phát triển

```
dotnet build ExamCenter.slnx
dotnet test tests/ExamCenter.Server.Tests
```

Trên Linux/macOS vẫn build được project WPF (`EnableWindowsTargeting`) nhưng không chạy được.

## Chưa làm trong bản này

- **Ký số bộ cài** (hiện là Setup.exe chưa ký, đóng gói bằng Velopack), cấu hình kiosk (Shell Launcher, Keyboard Filter). Màn thi hiện chỉ toàn màn hình, luôn nằm trên cùng và chặn nút đóng.
- **Bảng ký thật** qua SDK của hãng. Webcam đã dùng camera thật qua WinRT `MediaCapture`; ở chế độ demo có thêm camera giả lập cho máy không có webcam.
- **EF migrations:** hiện dùng `EnsureCreated`. Cần thêm migrations trước khi chạy production.
- **Chấm điểm** và giới hạn lượt nghe audio: đề đã có trường `audioPlayLimit` nhưng app chưa áp dụng; bản mẫu cho nghe lại thoải mái.
- **Chưa chạy thử trên Windows:** giao diện WPF mới build trên Linux. Backend có test tích hợp.
