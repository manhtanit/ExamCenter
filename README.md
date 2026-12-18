# DM

App Windows cho điểm thi, theo spec [docs/spec/exam-center-desktop-spec.md](docs/spec/exam-center-desktop-spec.md):

- Một màn **Login** dùng chung.
- Hai khu vực trong cùng một app, chung phiên đăng nhập:
  - **Admissions Manager (AM)**: tiếp nhận thí sinh.
  - **Delivery Manager (DM)**: điều phối phòng thi.
- **Màn làm bài demo** toàn màn hình: Readiness Sample Test B1, 120 phút và 18 màn bài tập trong ba phần, kèm 9 ảnh và 4 tệp MP3.

Giao diện app bằng tiếng Anh, đúng như spec.

## Cài bằng Setup.exe (không cần cài .NET)

Nhấp đúp `ExamCenter-win-Setup.exe`. Bộ cài:
- Cài vào `%LOCALAPPDATA%\ExamCenter`, không cần quyền admin.
- Tạo shortcut **DM** ở Desktop và Start Menu, rồi mở app.
- Cài Microsoft Edge WebView2 Runtime nếu Windows chưa có. Runtime này dùng cho màn thi Readiness.

App kèm sẵn .NET runtime và mặc định chạy chế độ demo, dùng các tài khoản ở bảng bên dưới.

Mở nút bánh răng trên màn Login để chọn **Change logo…** hoặc **Reset logo**. Logo tùy chỉnh được lưu trên máy.
Gỡ cài đặt trong **Settings → Apps → Installed apps**.

Trong cùng menu, **Candidate setup…** lưu hồ sơ và lịch B1 ở `%LOCALAPPDATA%\ExamCenter\candidate-setup.json`. Khi mở lại DM, nhập lại mật khẩu đã đặt trong form. AM chọn lịch của thí sinh sau khi đăng nhập. Với cấu hình máy chủ riêng, tài khoản dùng Candidate setup cần quyền tiếp nhận và mở bài ở phòng đã chọn.

Tạo bộ cài (chạy được trên Linux, macOS hoặc Git Bash trên Windows; cần .NET 10 SDK và `dotnet tool install -g vpk`):
```
./scripts/package.sh            # → artifacts/installer/ExamCenter-win-Setup.exe (+ bản Portable.zip)
```
Bản này **chưa ký số**:
- SmartScreen có thể hiện cảnh báo "Windows protected your PC". Nếu Windows hiện lựa chọn **More info → Run anyway**, bạn có thể chọn để tiếp tục với bộ cài tải từ trang Releases của dự án.
- Smart App Control có thể chặn bộ cài. Xem [câu hỏi thường gặp của Microsoft](https://support.microsoft.com/en-gb/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions).

Muốn phát hành thật cần chứng chỉ ký số, ví dụ Azure Trusted Signing. Có chứng chỉ thì đặt `SIGN_TEMPLATE` (lệnh ký, trong đó `{{file}}` là file cần ký) trước khi chạy script.

### Cập nhật tại chỗ

Mở bánh răng trên màn Login rồi chọn **Check for Updates…**. DM kiểm tra bản phát hành ổn định trên [GitHub Releases](https://github.com/manhtanit/ExamCenter/releases). Khi có bản mới, chọn **Update and restart**. Velopack thay thư mục chương trình `current` và giữ dữ liệu nằm bên ngoài thư mục đó, gồm Candidate setup, file Excel đã nhập và logo tùy chỉnh.

- Khi phát hành bản mới, đính kèm `releases.win.json` và các gói `.nupkg` được liệt kê trong đó vào GitHub Release. Các tệp được tạo trong `artifacts/installer` khi chạy `scripts/package.sh`.
- Quản trị viên có thể đặt `EXAMCENTER_UPDATE_SOURCE` thành đường dẫn tuyệt đối đến thư mục cập nhật hoặc địa chỉ HTTPS của nguồn Velopack nội bộ. Nếu không cấu hình, DM tự dùng GitHub Releases.
- Nếu đang dùng một bản cũ và chạy `Setup.exe` để cài đè, sao lưu `candidate-setup.json`, `data.xlsx` và thư mục `branding` từ `%LOCALAPPDATA%\ExamCenter` trước khi chạy bộ cài. Setup có thể thay toàn bộ thư mục cài khi cài đè.

## Nhập toàn bộ dữ liệu từ file Excel (.xlsx)

Ở chế độ chạy một máy, mở nút bánh răng trên màn **Login** rồi chọn **Demo data** để xem các thao tác:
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

Mở [DM Local Preview](http://127.0.0.1:5074) trong Chrome hoặc Firefox. Bản mock giữ trạng thái thí sinh trong cùng tab. Nhập chữ vào cả hai ô Login để mở **Admissions Manager**, chọn một lịch **Prepared** và hoàn tất sáu mục **Admit**. Sau bước sáu, bấm **Admit** trong hộp thoại xác nhận để mở ngay màn làm bài của thí sinh. Đề mẫu B1 có 120 phút, 18 màn bài tập và 4 tệp MP3 cục bộ. Phần Đọc có 10 màn, mỗi màn có một đoạn và một câu hỏi. Trang đầu có lối vào trực tiếp từng màn và công cụ **Webcam Check** riêng.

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

Với dữ liệu mẫu tích hợp, điền chữ vào cả hai ô rồi bấm **Login**. Tên bất kỳ dùng quyền Supervisor Demo. Dùng các tên dưới đây để thử từng vai trò. Tài khoản từ Excel hoặc server riêng vẫn dùng mật khẩu được cấp.

| Tên đăng nhập demo | Quyền |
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

1. Điền chữ vào cả hai ô rồi bấm **Login**. Dùng tên bất kỳ ngoài `admissions.demo` và `proctor.demo` để truy cập cả AM và DM. App mở **Schedule** của AM, ô 3:00pm hôm nay được chọn.
2. Chọn **Jordan, Alex** rồi bấm **Admit**. Tick ô xác nhận và bấm **Next step** ở từng bước. Bước 3 có thêm **Report invalid ID**. Sau bước 6, bấm **Admit** trong hộp thoại xác nhận để mở ngay bài thi ở máy trạm của phòng.
3. Sau khi hoàn tất bài B1, bấm **Finish** và **Return to Admissions Manager**. Nếu đã đóng bài giữa chừng, có thể dùng **Start** trên lịch đang **Started** trong Delivery Manager để mở lại cùng lượt thi.
4. Nếu dùng tài khoản chỉ có quyền Admissions, **Admit** vẫn lưu lịch. Tài khoản có quyền Delivery có thể bắt đầu bài từ **Appointment Selection**.

### Nếu Windows chặn app (Smart App Control)

App chưa được ký số. Nếu Windows báo `An Application Control policy has blocked this file (0x800711C7)`, kiểm tra **Windows Security → App & browser control → Smart App Control**. Chính sách của máy có thể yêu cầu bộ cài đã ký số hoặc phê duyệt của quản trị viên.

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
