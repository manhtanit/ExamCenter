# Đặc tả ứng dụng desktop quản lý điểm thi

Xây một ứng dụng Windows bằng **C# + .NET 10 LTS + WPF**, với một màn đăng nhập dùng chung và hai khu vực làm việc **Admissions Manager (AM)** và **Delivery Manager (DM)**. AM và DM là hai khu vực trong cùng một ứng dụng Windows và dùng chung phiên đăng nhập. Quyền của nhân viên quyết định khu vực nào hiển thị. Các cửa sổ tác vụ thuộc khu vực đang mở.

AM dùng nền xám sáng trung tính, bảng và vùng làm việc trắng, với khung cửa sổ Windows 11 mặc định. Mọi cửa sổ nghiệp vụ, hộp thoại và trạng thái của DM dùng theme riêng với thanh tiêu đề xanh và nền trắng ấm. Đăng nhập dùng splash xanh của Exam Center và hộp thoại nền ấm. Màn làm bài dùng giao diện xanh–trắng toàn màn hình. Bố cục từng màn phù hợp thao tác tại điểm thi. Tài liệu *instruction Peason app.pdf*, trang 2–7, là tham chiếu cho luồng vận hành. *Level.pdf*, trang 5–21, là tham chiếu cho các dạng bài Nghe, Đọc và Viết.

Các prototype HTML minh họa dữ liệu và thiết bị mẫu. Đặc tả WPF và API ở cuối tài liệu mô tả hành vi triển khai.

## 1. Phạm vi

Bản đầu dùng cho một điểm thi có nhiều phòng, giao diện tiếng Anh, các máy trạm kết nối cùng máy chủ điểm thi.

| Khu vực | Công việc | Kết quả |
|---|---|---|
| Đăng nhập | Xác thực tài khoản nhân viên. | Tạo phiên làm việc gắn với nhân viên và điểm thi. |
| AM · Tiếp nhận | Tìm lịch thi, đối chiếu giấy tờ, chụp ảnh, thu chữ ký, xác nhận tiếp nhận. | Lịch chuyển sang **Admitted** và xuất hiện ở DM. |
| DM · Điều phối | Xem thí sinh theo phòng, đối chiếu ảnh, xác nhận có mặt và ghi nhận bắt đầu. | Lưu người thao tác, phòng, máy thi nếu có và thời điểm bắt đầu. |

Nút **Start** mở màn làm bài cho lịch thi đã chọn. Lịch demo mặc định dùng **Readiness Sample Test B2** với 18 màn hình bài tập trong ba phần. Luồng đề Readiness được mô tả trong [đặc tả Readiness](readiness-test-spec.md).

## 2. Thiết kế giao diện chung

Dùng WPF `ResourceDictionary` theo khu vực. [CSS của prototype](exam-center-ui.css) mô phỏng giao diện AM sáng, có mật độ và đường viền gần kiểu Swing trên Windows. Bản ứng dụng vẫn là WPF và dùng chrome mặc định của hệ điều hành. Theme DM được áp cho toàn bộ cửa sổ và hộp thoại trước khi vào bài thi. Khi phiên thi mở, giao diện chuyển sang bộ màu của màn làm bài.

| Phạm vi | Đặc tả |
|---|---|
| AM | Thanh tiêu đề và nút cửa sổ mặc định do Windows vẽ. Nền cửa sổ, toolbar và header bảng `#EEEEEE`. Vùng nội dung trắng `#FFFFFF`. Hàng chọn và ô giờ chọn `#222222`, chữ trắng. Chữ nội dung Tahoma 12 DIP. |
| Viền AM | Nút gần phẳng, viền 1 DIP với cạnh trên và trái `#FAFAFA`, cạnh dưới và phải `#808080`. Ô nhập viền xám 1 DIP. Cột bảng có đường chia dọc mảnh. Chữ nút disabled `#A0A0A0`. WPF dùng `WindowStyle=SingleBorderWindow` và màu chrome do Windows quyết định. |
| DM (các màn thao tác) | Thanh tiêu đề xanh `#1E5AA8`, nền trắng ấm `#FBFAF4`, nền phụ `#F0EEE4`, viền mảnh. Bảng có khung cyan `#258FB5`, dòng chọn `#08789D` chữ trắng. Hộp thoại dùng cùng màu và kiểu nút phẳng. |
| Login | Splash xanh của Exam Center phía sau hộp thoại nền ấm `#FBFAF4`. Hai nút Login và Exit cùng nền `#EEEBDF`, viền `#C5BFAE` và chữ tối. |
| Màn thi | Màu chủ đạo `#1E5AA8`, nền trắng hoặc xám xanh nhạt `#EEF2F6`, font Segoe UI và điều khiển phẳng. |
| Phản hồi | Thành công `#20704B`, lỗi `#A52137` trên nền `#FFF2F3`. Thông báo có văn bản và trạng thái có nhãn đọc được. |
| Bàn phím | Tab đổi focus, Enter kích hoạt nút mặc định, Esc đóng hộp thoại có thể hủy, F5 tải lại Schedule và Appointment Selection. Kiểm tra Windows scaling 100%, 125% và 150%. |

## 3. Màn đăng nhập dùng chung

[Mở bản HTML](login-ui/login.html) · [Trạng thái sai thông tin](login-ui/login.html?state=error) · [Trạng thái Signing in](login-ui/login.html?state=signing)

![Màn đăng nhập dùng chung](exam-center-mockups/sign-in.png)

Splash **Exam Center** kích thước 580 × 376 DIP, có tên hai khu vực Admissions và Delivery. Hộp thoại **Exam Center - Login** kích thước 348 × 285 DIP nằm phía phải trên splash. Ô **Username** và **Password** nền sáng `#FFFDF8` khi bật. **Login** và **Exit** dùng cùng kiểu nút phẳng và nằm cạnh hai trường. **Login Help** và **Version** nằm ở chân form. Lấy version từ build khi triển khai. Trong mockup, version mẫu là **0.1.0**.

| Trạng thái | Hành vi | Mockup |
|---|---|---|
| Sẵn sàng | Focus vào Username khi chưa có tên nhập. **Login** là nút mặc định, mnemonic **Alt+L** trên WPF. Dùng `PasswordBox` và xóa mật khẩu khi rời màn. | Ảnh chính ở trên |
| Đang xác thực | Hiện **Signing in…** và thanh tiến trình không xác định trên splash. Khóa gửi lặp trong khi xác thực. Dành vùng trạng thái trong hộp thoại cho lỗi. | [Signing in](exam-center-mockups/sign-in-signing.png) |
| Sai thông tin | Hiện **The user name or password is incorrect.** dưới hai trường. Xóa mật khẩu và trả focus về Password. | [Invalid credentials](exam-center-mockups/sign-in-error.png) |
| Mất kết nối | Hiện **Cannot connect to the test center server. Please try again.** trong cùng vùng. | [Connection error](exam-center-mockups/sign-in-connection.png) |

Dùng **Login Help** để hướng dẫn liên hệ quản trị viên điểm thi. Quyết định cho bản đầu: quản lý tài khoản nằm ở quy trình quản trị của điểm thi, nên form không có **Manage Account**. Khi đăng nhập thành công, mở khu vực được cấp quyền. Tài khoản có cả hai quyền mở khu vực mặc định của máy trạm và có thể chuyển khu vực qua menu được cấp quyền.

## 4. AM · Tiếp nhận thí sinh

### Schedule và thanh bên AM

**[Mở prototype AM Schedule và Exam Monitor](am-schedule-preview.html)**

![AM Schedule với cột Client, lưới giờ và chi tiết nhiều dòng](exam-center-mockups/am-schedule.png)

- Thanh tiêu đề **Exam Center — Admissions Manager (Site {siteCode})** dùng chrome Windows mặc định, theo sau là **File / Services / Help**. Nút **Open Delivery Manager** ở mép phải mở **Appointment Selection** trong cùng phiên đăng nhập khi tài khoản có quyền DM. Cây trái trên nền trắng gồm **Schedule** với icon lưới đỏ, **Exam Monitor** với icon màn hình xanh, đường nối và nút **+/−**. Mục đang mở có nền xanh tím đậm.
- Lưới tuần có bảy ngày, mỗi hàng là một khung giờ. **Previous** và **Next** chuyển tuần. Header ghi **Exams starting during each hour** và ngày bắt đầu tuần. Ô góc trên trái để trống. Nhãn giờ dùng dạng **2:00pm** và tiêu đề ngày có viền nổi nhẹ. Kịch bản mẫu có các hàng từ 2:00 PM đến 9:00 PM. Thanh cuộn dọc giữ header và tự đưa giờ đã chọn vào vùng nhìn nếu nằm ngoài vùng hiện tại. Chọn ô lịch để lọc danh sách theo ngày và giờ.
- Bảng có **Time, Candidate, Client, CCID, Exam Code, Length, D, A**. **Client** hiển thị đơn vị sở hữu đề được cấu hình; fixture dùng **Exam Center English**. **CCID** độc lập với mã điểm thi và có thể để trống nếu chưa được cấp. Trong fixture 3:00pm các ô CCID trống. Dòng đầu của khung giờ dùng chữ đậm. **D** và **A** là checkbox chỉ đọc, viền đủ bốn cạnh ở cả dòng thường lẫn dòng được chọn. Lịch có **A** phải có **D**. Giá trị **Length** tính bằng phút.
- Dưới bảng là khối chi tiết có cuộn với ba dòng **Status**, **Exam** và **Phone**. Chỉ hiển thị số điện thoại cho người có quyền. Thanh cuối gồm **Sort Columns**, **Ascending / Descending**, **Admit**, **Revoke Admission**, **Refresh Schedule**, **Print**.
- **Search by CCID** áp bộ lọc khi bấm **Search**; **Clear** xóa bộ lọc. **Show native names** dùng tên bản địa nếu hồ sơ có dữ liệu. **Refresh Schedule** giữ lịch, ô giờ, thứ tự và lựa chọn còn hợp lệ. **Print** in kết quả theo bộ lọc và thứ tự hiện hành.

| Trạng thái | Hành vi | Mockup |
|---|---|---|
| Exam Monitor | Chọn ngày và phòng, xem lịch ở **Admitted**, **Present** và **Started**. Chế độ chỉ đọc. | [Exam Monitor](exam-center-mockups/am-exam-monitor.png) |
| Revoke Admission | Chỉ bật khi có quyền và lịch còn **Admitted**. Hộp thoại hiện tên thí sinh trước khi xác nhận. Máy chủ đưa lịch về **Prepared** nếu vẫn Deliverable và bỏ khỏi hàng đợi DM. | [Confirm Revoke Admission](exam-center-mockups/am-revoke-admission.png) |
| Admitted | Sau khi máy chủ xác nhận, xuất hiện dấu **A**, **Admit** bị khóa và **Revoke Admission** bật. Hộp thoại gọn, rộng tối đa 265 DIP, có biểu tượng thông tin xanh. **OK**, **×** và Esc đều đóng thông báo. | [Admitted](exam-center-mockups/am-admitted.png) |

### Admit trực tiếp

Trong Schedule, chọn lịch **Prepared** và bấm **Admit** để mở màn làm bài với tài khoản có quyền Delivery ở phòng đó. Tài khoản chỉ có quyền Admissions tiếp nhận lịch để nhân viên Delivery mở bài.

### Admission Steps (tham chiếu giao diện cũ)

**[Mở prototype các bước xác minh và hộp thoại](am-capture-dialogs-preview.html)**

![AM Admission Steps và lối thoát Cancel](exam-center-mockups/am-verification.png)

Giữ thông tin **Candidate / Testing ID / Time / Exam Code / Exam Title** ở đầu cửa sổ. Giờ trong mockup là **3:45 PM**, trùng lịch đang chọn trên Schedule. Cửa sổ mở tối đa với chrome mặc định. Cột trái chiếm khoảng 26%, nền trắng và dùng checkbox trạng thái chỉ đọc. Checkbox là điều khiển riêng với nút chọn bước. Trên prototype, input bị khóa; trên WPF, trạng thái theo binding một chiều và ô trạng thái nằm ngoài luồng focus. Bước hoàn tất có dấu ✓ xanh trong ô, bước chưa hoàn tất có ô trống. Tiêu đề *Admission Steps:* in nghiêng. Bước hiện tại in đậm, cỡ 13,5 DIP so với 12 DIP ở các bước khác. Chọn bước bằng cả dòng. Cột phải có tiêu đề hướng dẫn và thao tác của bước đang chọn. **Cancel** ở chân màn và nút **×** ở thanh tiêu đề dùng cùng luồng xác nhận thoát.

| Bước | Hành vi |
|---|---|
| 1 · Distribute rules and complete the log sheet if applicable | Phát nội quy và điền log sheet khi ca thi yêu cầu. |
| 2 · Request identification | Yêu cầu thí sinh xuất trình giấy tờ cần thiết. |
| 3 · Manually check IDs | Kiểm tra loại giấy tờ, hiệu lực, tên, ảnh và ghi tên trên giấy tờ vào log sheet khi cần. **Next step** bật sau khi xác nhận ID hợp lệ. Nếu ID không hợp lệ, dùng **Cancel** hoặc **Report invalid ID**, không cho vào thi, tạo case ghi lý do và trở về Schedule. |
| 4 · Capture signature and verify that signatures match | Chọn bước để mở **Signature Capture Pad**. Đối chiếu chữ ký với giấy tờ trước khi ghi nhận. |
| 5 · Capture photograph | Bấm **Capture**, xem camera, chọn **Freeze** để xem lại và **Use this photo** để xác nhận. Thumbnail chỉ cập nhật sau khi ảnh được lưu. |
| 6 · Show candidate where to store belongings | Chỉ nơi cất đồ và đánh dấu đã hướng dẫn. [Mockup bước 6](exam-center-mockups/am-step-storage.png) |
| 7 · Offer an erasable noteboard and pen | Cung cấp bảng có thể xóa và bút, rồi đánh dấu đã hoàn tất. [Mockup bước 7](exam-center-mockups/am-step-noteboard.png) |
| 8 · Admit | Chỉ bật sau khi bảy bước trước đủ và hồ sơ vẫn hợp lệ. Hộp thoại xác nhận hiện tên, ca và phòng trước khi gửi. [Mockup bước 8](exam-center-mockups/am-step-admit.png) · [Confirm Admission](exam-center-mockups/am-confirm-admission.png) |

#### Signature Capture Pad

![Hộp thoại thu và đối chiếu chữ ký](exam-center-mockups/am-capture-signature.png)

Hai dòng đầu hiện tên và trạng thái thiết bị. Hộp thoại dùng chrome Windows mặc định. Vùng ký trắng, viền 1 DIP và tỉ lệ xấp xỉ 1,75:1. Giám thị đánh dấu **Signature matches the identification document** để bật **OK** sau khi có chữ ký. Footer có **Options** đang khóa, **OK**, **Clear**, **Cancel**. **Clear** chỉ xóa bản nháp và xác nhận đối chiếu hiện tại. **Cancel**, **×** và Esc bỏ bản nháp, trả focus về bước 4.

| Lỗi | Hành vi | Mockup |
|---|---|---|
| Thiết bị chưa sẵn sàng | Khóa thao tác ký và **OK**, hiện **Retry**. | [Pad not ready](exam-center-mockups/am-signature-not-ready.png) |
| Thiết bị bị rút ra | Báo mất kết nối, khóa ghi nhận đến khi nối lại. | [Pad disconnected](exam-center-mockups/am-signature-disconnected.png) |
| Lưu thất bại | Giữ bản nháp đã đối chiếu để thử lưu lại. | [Save error](exam-center-mockups/am-signature-save-error.png) |

#### Capture Photo

Sau khi chọn **Use this photo**, kiểm tra ảnh thu nhỏ ở bước 5 rồi bấm **Next** để tiếp tục. Nút **Next** chỉ khả dụng khi đã lưu ảnh.

![Hộp thoại camera, ảnh xem trước và nút Use this photo](exam-center-mockups/am-capture-photo.png)

Hộp thoại dùng chrome Windows mặc định. Khung preview tỉ lệ 4:3, có dải tối trên và dưới. Đặt hộp thoại thấp hơn và lệch phải trên màn hình rộng để giữ hướng dẫn và thumbnail phía sau trong tầm nhìn. **Live** hiển thị luồng camera. **Freeze** chỉ giữ khung hình để giám thị xem. **Use this photo** lưu ảnh và cập nhật thumbnail. **Change Device** có viền rõ ràng, khi đổi camera thì trở về **Live**. **Cancel** đóng hộp thoại và giữ ảnh trước đó. Dừng camera khi đổi thiết bị hoặc đóng hộp thoại.

Hai hộp thoại WPF dùng `ShowDialog()` với `Owner` là **Admission Steps**. Cửa sổ cha bị khóa thao tác và vẫn giữ nguyên độ sáng. Prototype dùng backdrop trong suốt, góc bo và bóng nhẹ cho hộp thoại. Ghi bằng chứng qua API trước khi đánh dấu hoàn tất. Máy chủ kiểm tra quyền, phiên bản, checklist, ca thi và bằng chứng trước khi chuyển **Admitted**. Nếu gặp lỗi lưu thiết bị, giữ trạng thái hồ sơ và cho phép thử lại.

## 5. DM · Điều phối phòng thi

### Appointment Selection

![DM Appointment Selection với Mark Present và thông tin thí sinh](exam-center-mockups/dm-room.png)

- Cửa sổ **Appointment Selection** mở ở **576 × 440 DIP**, có thanh tiêu đề xanh, nền trắng ấm và nút phẳng. Có nút thu nhỏ, đóng và thay đổi kích thước. Bảng co giãn và cuộn khi một phòng có nhiều hồ sơ. **Candidate Information** nằm phía trên bảng.
- Menu **Application / View / Appointment / Tools / Language / Help**. **Appointment** có **Mark Present** và **Start**, dùng cùng lệnh và điều kiện với nút ở chân cửa sổ.
- Cột trái chiếm khoảng một phần ba chiều ngang, với ô chọn ngày trên cùng và **Search name…** phía dưới. **View → Room Summary** hiển thị số lịch **Admitted / Present / Started** của phòng. Bên phải hiện hai dòng tên và **Testing ID**, cùng ảnh chân dung 112 × 149 DIP của hồ sơ đang chọn. Phạm vi phòng do máy trạm xác định.
- Bảng gồm **Time, First Name, Last Name, Exam Title, Language, Status, RegID**. Dòng chọn dùng nền cyan và chữ trắng. Cột **Time** hiển thị chiều sắp xếp. Tiêu đề đề thi dài rút gọn trong ô, có tooltip để xem đầy đủ. Thanh cuối hiện tài khoản, **Exam View** và mã máy trạm. Dùng **Asset: Unknown** nếu chưa có mã.
- **Mark Present** bật khi chọn lịch **Admitted** đủ quyền. Sau khi máy chủ xác nhận **Present**, **Start** bật. **Start** mở hộp thoại kiểm tra tên, đề và máy trạm, rồi **Start Test** mới mở phiên thi. **Exit** về màn đăng nhập.
- Khi không có lựa chọn, khóa hai thao tác và hiện **No appointment selected.** Khi ảnh lỗi, giữ hồ sơ và cho **Retry** tại vùng ảnh. **Tools > Refresh** hoặc F5 làm mới danh sách. Ứng dụng làm mới định kỳ và khi quay lại cửa sổ. Mất kết nối thì giữ danh sách đang xem và khóa cập nhật.

| Trạng thái | Mockup |
|---|---|
| Sau khi đánh dấu có mặt, **Start** bật | [Present](exam-center-mockups/dm-present.png) |
| Xác nhận mở đúng bài và máy trạm | [Start Test confirmation](exam-center-mockups/dm-start-confirm.png) |
| Bộ lọc hết kết quả | [No appointment selected](exam-center-mockups/dm-empty.png) |
| Ảnh tải thất bại | [Photo unavailable / Retry](exam-center-mockups/dm-photo-error.png) |
| Tổng hợp phòng | [Room Summary](exam-center-mockups/dm-room-summary.png) |
| Hướng dẫn thao tác | [Appointment Selection Help](exam-center-mockups/dm-help.png) |
| Thoát khu vực điều phối | [Exit](exam-center-mockups/dm-exit.png) |

### Màn làm bài mở từ Start

**[Mở prototype DM → Start → Readiness Sample Test B2](dm-start-test-preview.html).** Bản mẫu trình duyệt mở sẵn **Appointment Selection** với một lịch **Admitted**. Bấm **Mark Present → Start → Start Test**. Bài Readiness có 10 màn hình bài tập, 9 ảnh và 4 tệp MP3 lưu cùng prototype. Tải lại trang trong cùng tab khôi phục câu trả lời văn bản, tiến độ và lượt phát đã dùng. Dùng localhost để thử mic. [Đặc tả Readiness](readiness-test-spec.md) mô tả giao diện và các trạng thái của bài mẫu này.

Với lịch B2 demo trên Windows, **Start Test** mở cùng trình làm bài trong cửa sổ WebView2 toàn màn hình của ExamCenter. App đóng gói học liệu cục bộ, đồng bộ trang đang làm và câu trả lời với phiên thi. **Finish** chốt phiên qua API rồi cho phép trở lại Delivery Manager. Bản ghi mic được lưu cục bộ trên máy thi.

### Màn Level 3 English Practice trong ứng dụng WPF

Tham chiếu dạng bài trong *Level.pdf*, trang 5–21. Đây là cẩm nang bài thi trên giấy. Giao diện số chuyển các ô đáp án và khung viết sang điều khiển bàn phím và chuột. Phần Speaking được tổ chức riêng theo tài liệu.

![Màn Listening có audio và ba đáp án](exam-center-mockups/dm-test-listening.png)

![Màn Reading có đoạn đọc và câu hỏi](exam-center-mockups/dm-test-reading.png)

![Màn Writing có hai đề và bộ đếm từ](exam-center-mockups/dm-test-writing.png)

| Phần | Dạng bài | Điều khiển |
|---|---|---|
| 1 · Listening | Nghe và chọn một trong ba đáp án | Audio và nhóm radio |
| 2 · Listening and Writing | Nghe và chép chính tả | Audio có đoạn nghe lại và vùng nhập văn bản |
| 3 · Listening | Nghe và hoàn thành ghi chú | Audio và các trường trả lời ngắn |
| 4 · Reading | Chọn từ hoặc cụm từ còn thiếu | Đoạn ngắn và nhóm radio |
| 5 · Reading | Đọc và chọn một trong ba đáp án | Đoạn đọc và nhóm radio |
| 6 · Reading | Trả lời ngắn | Đoạn đọc và các trường trả lời ngắn |
| 7 · Reading | Hoàn thành ghi chú | Đoạn đọc và các trường điền khuyết |
| 8 · Writing | Viết email 90–120 từ dựa trên nội dung phần 7 | Đoạn tham chiếu, ô viết và bộ đếm từ |
| 9 · Writing | Chọn một trong hai chủ đề và viết 150–200 từ | Nhóm chọn chủ đề, ô viết và bộ đếm từ |

**Bố cục.** Màn làm bài chiếm toàn bộ vùng hiển thị và dùng bảng màu xanh–trắng dành cho thí sinh. Thanh đầu của bài thi hiển thị tên bài và thời gian, không dùng thanh tiêu đề cửa sổ thường. Bên trong là trang bài thi sáng, có tiêu đề phần, hướng dẫn, học liệu và vùng trả lời. Thanh bên liệt kê chín phần và đánh dấu phần đã trả lời. Thanh đầu có thời gian còn lại. Hàng dưới có **Previous** và **Next** để đổi phần, cùng **Review & Submit** để xem lại. Ở phần 9, chỉ hiện **Previous** và **Review & Submit**. Màn xem lại có một nút **Submit Test**. Nhãn giao diện dùng tiếng Anh.

**Luồng thi.** Chọn mục khác hoặc dùng **Previous / Next** giữ nội dung đang nhập. Bộ đếm từ và giới hạn từ là hướng dẫn hiển thị. Màn **Review your answers** cho biết từng phần đã trả lời hay còn thiếu. **Submit Test** mở hộp thoại xác nhận. Sau khi nộp hoặc hết giờ, bài bị khóa và hiện **Test submitted**. Bản mẫu dùng thời lượng 120 phút cho luồng Nghe–Đọc–Viết; bộ đề demo có số câu rút gọn.

**Triển khai WPF/API.** **Start Test** tạo hoặc trả về phiên thi hiện tại cùng phiên bản đề và thời hạn do máy chủ cấp. Đổi trạng thái lịch sang **Started** trong cùng giao dịch tạo phiên. Nếu đề chưa sẵn sàng, giữ lịch ở **Present** và cho giám thị thử lại. Màn thi tải đúng đề qua phiên thi được cấp cho lịch và máy trạm. Lưu tự động theo câu và lưu trước khi đổi phần hoặc nộp bài, hiển thị lỗi nếu bản lưu chưa được xác nhận. Khi mở lại phiên, tải bản đã lưu và tiếp tục theo thời hạn ban đầu. Máy chủ khóa sửa sau thời hạn và hoàn tất bài trên dữ liệu đã lưu. Thiết kế nội dung hỗ trợ cấu hình lượt phát audio theo từng phần. Bản mẫu cho phép phát lại để tiện kiểm tra giao diện.

**Máy thi quản lý.** WPF mở nội dung thi toàn màn hình trên tài khoản máy thi chuyên dụng. Cấu hình kiosk Win32 qua Windows Shell Launcher và áp chính sách Keyboard Filter để hạn chế Alt+Tab trên máy thi được quản trị. Giám thị có lối thoát theo quyền và quy trình vận hành. Prototype chỉ yêu cầu fullscreen của trình duyệt, có thể thoát bằng phím chuẩn của trình duyệt. [Windows Shell Launcher](https://learn.microsoft.com/en-us/windows/configuration/kiosk-shelllauncher) · [Khuyến nghị Keyboard Filter cho kiosk](https://learn.microsoft.com/en-us/windows/configuration/assigned-access/recommendations)

### Chuyển trạng thái

| Từ | Thao tác | Sang | Điều kiện phía máy chủ |
|---|---|---|---|
| `SCHEDULED` · Prepared | **Admit** | `ADMITTED` · Admitted | Lịch Deliverable. Đủ đối chiếu giấy tờ, ảnh và chữ ký theo cấu hình ca thi. |
| `ADMITTED` · Admitted | **Revoke Admission** | `SCHEDULED` · Prepared nếu Deliverable | Có quyền thu hồi. Lịch vẫn ở `ADMITTED` tại thời điểm cập nhật. Giữ sự kiện và bằng chứng tiếp nhận để kiểm toán. |
| `ADMITTED` · Admitted | **Mark Present** | `PRESENT` · Present | Có quyền trên phòng và lịch đang ở đúng trạng thái. |
| `PRESENT` · Present | **Start Test** | `STARTED` · Started | Có quyền trên phòng, lịch đủ điều kiện, phiên bản đề sẵn sàng và có số máy hợp lệ nếu ca thi yêu cầu gán máy. Tạo phiên thi trong cùng giao dịch. |
| `STARTED` · Started | **Submit Test** hoặc hết giờ | `SUBMITTED` · Submitted | Chốt bản trả lời đã lưu của phiên và khóa mọi cập nhật tiếp theo. |

Mỗi chuyển trạng thái ghi mã lịch, trạng thái trước và sau, người thao tác, máy trạm và thời điểm. Khi hai máy cùng cập nhật một hồ sơ, máy chủ chỉ chấp nhận cập nhật trên phiên bản hiện hành. Máy nhận lỗi tải lại bản ghi và hiển thị trạng thái mới nhất.

## 6. Stack và hợp đồng kỹ thuật

| Lớp | Lựa chọn | Cách dùng |
|---|---|---|
| Desktop | C# · .NET 10 LTS · WPF/XAML · MVVM | Một executable Windows x64. Dùng `DataGrid`, `GridSplitter`, `PasswordBox` và resource giao diện chung. |
| API điểm thi | ASP.NET Core 10 qua HTTPS | Quản lý phiên, quyền, lịch thi, bằng chứng và chuyển trạng thái. Desktop gọi API qua `HttpClient`. |
| Cơ sở dữ liệu | PostgreSQL + EF Core | Lưu lịch, nhân viên, quyền, phòng, máy thi và sự kiện. Lưu thời gian UTC và hiển thị theo múi giờ điểm thi. |
| Ảnh và chữ ký | Kho tệp riêng trên máy chủ điểm thi | Cơ sở dữ liệu lưu định danh tệp và loại bằng chứng. API kiểm tra quyền khi tải. Giữ tệp ngoài thư mục phục vụ tĩnh. Thời hạn lưu do đơn vị vận hành cấu hình. |
| Thiết bị | Lớp tích hợp camera Windows và SDK hãng cho bảng ký | Tách `ICameraCapture` và `ISignaturePad` để dùng bản giả lập khi phát triển. Model bảng ký quyết định SDK và kiến trúc tiến trình. |
| Đóng gói | MSI có chữ ký, desktop `win-x64` | Cấu hình URL máy chủ, điểm thi và phòng mặc định theo máy trạm. Giám thị mở app bằng tài khoản Windows thông thường. |

Mô hình dữ liệu tối thiểu gồm `StaffAccount`, `PermissionGrant`, `Candidate`, `Appointment`, `Room`, `Workstation`, `EvidenceFile` và `AppointmentEvent`. `Appointment` giữ trạng thái hiện tại và `version`. Máy chủ kiểm tra quyền trên mọi yêu cầu. Các quyền gồm `admissions.read`, `admissions.admit`, `admissions.revoke`, `delivery.read`, `delivery.mark-present` và `delivery.start`, giới hạn theo điểm thi hoặc phòng được cấp. Màn thi bổ sung `ExamForm` lưu phiên bản đề, `ExamAttempt` lưu lịch thi và thời hạn, và `AttemptAnswer` lưu câu trả lời theo mã câu. Máy chủ kiểm tra quyền truy cập phiên thi trên từng yêu cầu.

| Endpoint | Hợp đồng |
|---|---|
| `POST /api/v1/auth/sessions` | Xác thực tài khoản, cấp phiên và trả quyền làm việc. |
| `DELETE /api/v1/auth/sessions/current` | Kết thúc phiên hiện tại. |
| `GET /api/v1/appointments` | Lọc theo ngày, phòng, ca, trạng thái và từ khóa. Hỗ trợ lọc theo khoảng giờ bắt đầu của ô đang chọn. Số lịch trong **Schedule** được tổng hợp theo ngày và giờ của điểm thi trước khi áp dụng phân trang. Trả danh sách phân trang với CCID, RegID, tên, tên bản địa nếu có, mã và tên bài thi, thời lượng, ngôn ngữ, cờ Deliverable, trạng thái và máy thi nếu có. |
| `GET /api/v1/appointments/{id}` | Trả chi tiết, số điện thoại nếu được phép xem, bước xác minh và `version` hiện tại. |
| `POST /api/v1/appointments/{id}/evidence` | Tải ảnh hoặc chữ ký, trả `evidenceId` để AM dùng khi xác nhận. |
| `GET /api/v1/appointments/{id}/evidence/{evidenceId}` | Tải bằng chứng đã được cấp quyền, ví dụ ảnh trên DM. |
| `POST /api/v1/appointments/{id}/admit` | Nhận danh sách bước đã xác nhận, kết quả đối chiếu, định danh ảnh và chữ ký, cùng `expectedVersion`. |
| `POST /api/v1/appointments/{id}/revoke-admission` | Nhận `expectedVersion`, kiểm tra quyền thu hồi và chỉ chuyển hồ sơ đang ở `ADMITTED`. |
| `POST /api/v1/appointments/{id}/mark-present` | Nhận `expectedVersion` và xác nhận có mặt. |
| `POST /api/v1/appointments/{id}/start` | Nhận `expectedVersion` và `workstationId` nếu cần. Trả `attemptId`, phiên bản đề và `expiresAt`. Gửi lại cùng yêu cầu trả phiên hiện hành. |
| `GET /api/v1/test-attempts/{id}` | Tải cấu trúc đề, học liệu, câu trả lời đã lưu, thời gian máy chủ và hạn kết thúc. |
| `PUT /api/v1/test-attempts/{id}/answers/{questionId}` | Ghi câu trả lời theo câu và phiên bản ghi. Chỉ chấp nhận khi phiên còn mở và còn thời gian. |
| `POST /api/v1/test-attempts/{id}/submit` | Chốt phiên và trả trạng thái đã nộp. Xử lý thử lại theo khóa idempotency. |

Các API chuyển trạng thái nhận `Idempotency-Key` để gửi lại an toàn khi mất phản hồi. Cập nhật lịch và ghi sự kiện kiểm toán trong cùng giao dịch. Trả `409 Conflict` khi phiên bản đã thay đổi. Không ghi mật khẩu, token, ảnh hoặc chữ ký vào log ứng dụng.

## 7. Tiêu chí nghiệm thu

1. **Đăng nhập và quyền.** Điều khiển được bằng bàn phím. Tài khoản AM chỉ truy cập dữ liệu và thao tác AM. Tài khoản DM chỉ truy cập phòng được cấp. API thực thi cùng các giới hạn.
2. **Luồng qua hai máy.** AM tiếp nhận trên máy A. DM trên máy B thấy lịch sau lần làm mới tiếp theo, tải đúng ảnh, xác nhận có mặt và ghi nhận bắt đầu.
3. **Thiết bị.** Mở độc lập hai hộp thoại, kiểm tra Clear/OK/Cancel của chữ ký và Live/Freeze/Change Device của camera, bao gồm xem trước ở **Freeze**, lưu và quay về khi chọn **Use this photo**. **Admit** chỉ bật ở bước 8 sau khi đủ bảy bước trước. Kiểm tra chụp và ký trên đúng model triển khai, kể cả rút thiết bị, cắm lại và thử lưu lại bằng chứng.
4. **Đồng thời và gửi lại.** Hai máy cập nhật cùng một lịch chỉ tạo một chuyển trạng thái. Gửi lại sau khi hết thời gian chờ trả kết quả của thao tác trước đó.
5. **Mất kết nối.** Hiện trạng thái kết nối và thời điểm tải gần nhất. Chỉ hiển thị thao tác thành công sau khi máy chủ xác nhận.
6. **Giao diện.** Kiểm tra từng màn theo font và theme được mô tả trong đặc tả. Ở mức hiển thị 100%, 125% và 150%, nhãn tiếng Anh, trạng thái, nút chính và focus bàn phím đều nhìn rõ. Dev kiểm tra việc mở **Schedule** và **Exam Monitor** bằng chuột và bàn phím, chuyển tuần và chọn ô giờ. Số lịch tại ô giờ phải khớp tổng số lịch của bảng đã lọc khi chưa áp bộ lọc tìm kiếm.

7. **Bảng và thanh thao tác AM.** Kiểm tra các trạng thái dòng, checkbox chỉ đọc, sắp xếp ổn định và nút thu hồi theo trạng thái. Hộp thoại **Admitted** chỉ hiện sau khi cập nhật thành công. **Print** xuất đúng danh sách đã lọc, theo thứ tự đang chọn.

8. **DM và màn làm bài.** Kiểm tra khối **Candidate Information** nằm phía trên bảng và đổi theo lịch đang chọn. Khi bộ lọc hết kết quả, **Start** bị khóa. Kiểm tra **Mark Present** ở nút và menu đưa lịch **Admitted** sang **Present**, sau đó cả nút **Start** và **Appointment > Start** mở đúng đề, mở lại không tạo phiên thứ hai, audio phát được, câu trả lời còn sau khi đổi phần, bộ đếm từ cập nhật, nộp bài có xác nhận và hết giờ khóa chỉnh sửa.

## Tham chiếu kỹ thuật

- [Tổng quan Windows Presentation Foundation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/)
- [Vòng đời hỗ trợ .NET](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)
