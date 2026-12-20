# Đặc tả màn làm bài Readiness cho ExamCenter

## Phạm vi và nguồn nội dung

Đặc tả này mô tả màn làm bài toàn màn hình mở từ **Admissions Manager → Admit** hoặc **Delivery Manager → Start Test** khi lịch được gán một đề Readiness. Nhãn, hướng dẫn, câu hỏi và lựa chọn hiển thị bằng tiếng Anh. Màn thi gồm ba phần theo thứ tự **Reading → Listening and Speaking → Writing**. Mỗi trang có một nhiệm vụ chính. Một nhiệm vụ đọc có thể chứa nhiều câu trả lời ngắn.

| Nguồn | Nội dung đã xác minh | Phạm vi có thể triển khai |
|---|---|---|
| `docs/reference-images/` | 19 ảnh của **Readiness Test B2 Form 1**. Trong ảnh có 13 màn hình bài tập và 6 ảnh hướng dẫn hoặc kết thúc, trong đó hai ảnh cuối cùng thể hiện cùng một trạng thái. | Dùng để đối chiếu cấu trúc, nội dung chữ nhìn thấy và trạng thái từng màn. Chưa có danh sách đề B2 đầy đủ, tệp âm thanh B2 và tệp ảnh gốc B2. |
| `pearson-b1-sample.zip` | **Readiness Sample Test B1** có 10 màn hình bài tập, 4 tệp MP3 gốc đã kiểm tra và 9 tệp hình ảnh. | Dùng làm bộ nội dung chạy được từ đầu đến cuối trong bản luyện tập. Gói có `questions.json` và học liệu cục bộ. |

Mỗi đề có mã, tiêu đề và phiên bản riêng. Câu hỏi, lựa chọn, đoạn đọc, hình và audio phải đến từ cùng phiên bản đề. Bản dựng B2 từ ảnh hiện là bản minh họa cho 13 màn đã thấy. Bản B2 đầy đủ cần ngân hàng câu hỏi đúng phiên bản, audio của từng câu nghe, ảnh gốc và cấu hình thời gian hoặc lượt phát cho các câu chưa xác minh. Các ảnh chụp màn hình là tài liệu đối chiếu. Học liệu và điều khiển của ứng dụng được hiển thị thành các thành phần riêng.

Luồng hiện có của **Level 3 English Practice** dùng nội dung, cách xem lại bài và đồng hồ theo [đặc tả desktop](exam-center-desktop-spec.md#màn-làm-bài-mở-từ-start). Chọn hành vi Readiness theo cấu hình đề. Điểm tích hợp WPF là [TestWindow](../../src/ExamCenter.Desktop/Views/TestWindow.xaml), [TestViewModel](../../src/ExamCenter.Desktop/ViewModels/TestViewModel.cs) và gói nội dung phiên bản hóa theo [form.json hiện tại](../../src/ExamCenter.Server/Content/l3-practice/form.json).

## Bố cục màn thi

Ảnh tham chiếu cho thấy tên đề và thời gian ở đầu trang, hướng dẫn xuất hiện trước học liệu, vùng làm bài đặt giữa trang, nút **Next** ở cuối và **Finish** ở màn kết thúc. Dải đen có nút đỏ và thời gian ghi ở góc trên là lớp phủ của công cụ quay màn hình. Thanh **Record** bên trong câu Nói mới là điều khiển của bài thi.

Màn Readiness của ExamCenter dùng bố cục dưới đây để giữ thứ tự đọc và thao tác trên cả màn hình máy thi thông thường lẫn màn hình hẹp.

| Vùng | Hiển thị và bố trí |
|---|---|
| Đầu cửa sổ | Thanh xanh navy hiển thị tên đề, **Content completed** và đồng hồ toàn bài trên desktop khi có thời hạn. Dải dưới đánh dấu phần hiện tại và hiển thị số bài đã hoàn thành trong mỗi phần. |
| Hướng dẫn | Tiêu đề tác vụ và hướng dẫn tiếng Anh đặt trước học liệu. Dòng ngữ cảnh cho biết đang ở bài nào trong phần. |
| Học liệu và câu trả lời | Vùng làm bài sáng, phẳng và mở, không có thẻ lớn bao trang. Dạng đọc dài đặt đoạn đọc bên trái, ví dụ và các ô ngắn bên phải. Dạng điền khuyết đặt thông báo và lựa chọn cạnh ảnh minh họa. Dạng mô tả ảnh đặt ảnh cạnh vùng ghi âm. Dạng viết đặt đề phía trên ô nhập rộng. Màn hẹp xếp các cột thành một. |
| Điều khiển âm thanh | Khối **Playback** có nút phát, trạng thái bằng chữ và thanh tiến trình. Khối **Record response** có đếm ngược khi chuẩn bị, trạng thái ghi và chỉ báo mức mic khi thu. Các câu nghe rồi nói xếp hai khối ở giữa, khối phát ở trên. Câu đọc thành tiếng đặt khối ghi phía trên đoạn văn. |
| Cuối cửa sổ | Nút **Next** hoặc **Finish** đặt giữa chân màn. Vùng nội dung cuộn độc lập để nút và tiến độ luôn thấy được. Thông báo lưu hoặc lỗi xuất hiện ở chân màn khi cần. |

Giữ tỉ lệ ảnh, bao toàn bộ vùng ảnh mô tả và dùng nhãn gắn với từng điều khiển. Thứ tự focus theo thứ tự đọc. Hỗ trợ Tab, Shift+Tab, kích hoạt nút bằng Enter hoặc Space, chọn radio bằng phím mũi tên và đổi trạng thái từ được chọn bằng Space. Chuyển focus vào tiêu đề hướng dẫn khi đổi trang. Bộ đếm cập nhật trực quan theo giây, trình đọc màn hình chỉ nhận các mốc quan trọng và thay đổi trạng thái.

## Trình tự và quy tắc chuyển trang

1. Tải phiên bản đề đã gán. Nếu nội dung hoặc học liệu bắt buộc không tải được, hiển thị lỗi và cho thử lại tại màn hiện tại.
2. Nếu đề yêu cầu thiết bị, chạy kiểm tra loa rồi mic. Phát âm thanh thử, để người dùng xác nhận nghe rõ. Ghi một đoạn thử và nghe lại trước khi vào phần thi. Hiển thị lỗi rõ ràng khi mic bị từ chối hoặc mất kết nối.
3. Mở giới thiệu từng phần trước câu đầu. Phần Nghe và Nói có hai màn hướng dẫn riêng khi gói nội dung cung cấp. Các màn hướng dẫn không tính vào tổng màn hình bài tập.
4. **Next** chốt trang đang làm và mở trang tiếp theo. Nếu còn trường trống, hiện cảnh báo với **Continue** và **Cancel**. **Cancel** giữ nguyên trang, dữ liệu đang nhập và thời hạn. **Continue** lưu phần đã trả lời và đánh dấu những trường còn lại là bỏ trống. Câu Nói không có bản ghi dùng cảnh báo riêng. Cảnh báo bỏ trống được quan sát trong luồng Pearson đã chạy, các ảnh B2 không thể hiện hộp thoại này.
5. Luồng Readiness chỉ tiến về trước. Sau khi lưu và xác nhận đã chuyển trang, khóa câu trước trên cả UI và phiên máy chủ. Tiến độ tính theo số màn bài tập đã chốt. Giữ trạng thái **Answered**, **Partly answered** hoặc **Unanswered** trong dữ liệu phiên.
6. Sau câu cuối, mở **End of Test**. **Finish** hoàn tất phiên đúng một lần và đóng màn làm bài theo quy trình DM. Với bản luyện tập không có dịch vụ chấm, màn hoàn tất xác nhận đã kết thúc bài. Chỉ dùng thông báo chấm điểm khi phiên được cấu hình chấm.

**Thời gian.** Ảnh B2 cho thấy ngân sách phần là 25 phút Đọc, 30 phút Nghe và Nói, 15 phút Viết. Mốc 25 phút của Đọc được suy ra từ thời gian còn lại gần đầu phần. Xác nhận mốc bắt đầu chính xác trước khi dùng cho lượt B2 chính thức. Đề có thể dùng thời hạn toàn phần, thời hạn giai đoạn của câu, hoặc cả hai. Dùng thời hạn đến trước khi cả hai có hiệu lực. Hết giờ khóa đầu vào liên quan và lưu phần đã nhập. Hết giờ của màn viết lại mới phát sinh giai đoạn phản hồi nếu phần thi vẫn còn thời gian. Hành vi tự chuyển phần lúc hết giờ là cấu hình của ExamCenter cần xác nhận với nguồn B2. Đề mẫu B1 chạy trên Chrome không hiển thị đồng hồ theo phần ở các màn đã thu thập. Các giới hạn ghi rõ trong câu vẫn áp dụng.

## Hành vi từng dạng bài

| Dạng | Trình bày | Tương tác và trạng thái |
|---|---|---|
| Đọc rồi trả lời ngắn | Đoạn đọc còn thấy trong suốt màn. Khối **Example** chứa câu mẫu và đáp án có sẵn. Mỗi câu đánh số có ô nhập riêng. | Ví dụ chỉ đọc. Hướng dẫn tối đa ba từ cho mỗi câu. Nếu vượt, hiện phản hồi cạnh trường và giữ nguyên chữ đã nhập. |
| Điền từ hoặc cụm từ | Hiện chỗ trống trong thông báo cùng ba lựa chọn A, B, C. Giữ ảnh nếu câu có ảnh minh họa. | Chỉ chọn một đáp án. Thay đổi lựa chọn trước **Next**. Giữ nguyên thứ tự và cách viết của đề. |
| Đọc thành tiếng | Hướng dẫn, đoạn đọc và thành phần ghi âm. | Đếm 25 giây chuẩn bị, phát tín hiệu bắt đầu, chuyển sang **Recording**. Độ dài ghi âm lấy từ cấu hình câu. |
| Mô tả ảnh | Hiện toàn bộ ảnh cùng thời gian chuẩn bị và trạng thái ghi âm. | 25 giây chuẩn bị, sau tín hiệu có 40 giây trả lời. Dừng ghi khi hết thời gian hoặc khi kết thúc theo hành vi của đề. |
| Nghe và lặp lại | Thành phần phát phía trên thành phần ghi âm. | Chỉ phát một lượt. Sau khi bắt đầu nghe, chuyển sang chuẩn bị và ghi âm theo mốc của câu. Điều khiển ghi âm chưa hoạt động lúc còn chờ phát. |
| Nghe hội thoại và trả lời | Hiện audio và vùng ghi âm. Câu hỏi được nghe trong audio nếu dữ liệu chỉ cung cấp bản ghi. | Thành phần phát và đếm giờ chuẩn bị có thể cùng xuất hiện như ảnh `5924.jpg`. Mốc đếm và số lượt phát nằm trong cấu hình câu. |
| Nghe và chọn từ khác | Hiện audio phía trên đoạn văn. Các từ giữ bố cục của đoạn gốc. | Mỗi từ có định danh theo vị trí. Bấm chọn hoặc bỏ chọn từng từ, kể cả khi có nhiều từ giống nhau. Dấu câu hiển thị theo văn bản gốc. |
| Chép chính tả | Hiện audio và ô nhập nhiều dòng. | Phát một lượt. Cho phép gõ và sửa trong thời gian còn lại của trang. Khởi tạo ô trống. |
| Đọc rồi viết lại | Hiện đoạn nguồn, vùng soạn và bộ đếm giai đoạn. | Hiện đoạn nguồn trong 30 giây. Sau đó ẩn đoạn khỏi màn hình và cây trợ năng, bật vùng soạn và bắt đầu tối đa 90 giây để trả lời. Mở lại phiên tiếp tục đúng giai đoạn. |
| Viết luận | Hiện đề cố định, ô viết nhiều dòng, **Word count** và thời gian còn lại. | Tối đa 10 phút và yêu cầu ít nhất 75 từ. Cập nhật bộ đếm khi gõ hoặc dán. Hiển thị nếu chưa đủ từ và giữ nguyên bài viết khi người dùng xác nhận chuyển tiếp. |

### Phát, ghi âm và lưu bài

- Gắn từng bản ghi đề với đúng mã câu. Tải trước metadata, hiện **Ready → Playing → Complete**, và cập nhật tiến trình theo tệp thực tế. Với câu một lượt, chặn tua và phát lại sau khi lần phát hợp lệ đã bắt đầu. Lỗi trước khi audio thực sự phát cho phép thử lại. Ghi lại trạng thái lượt phát cùng phiên để khi mở lại không tự cấp thêm lượt.
- Trạng thái ghi âm gồm **Waiting**, **Beginning in … seconds**, **Recording**, **Saving** và **Complete**. Dừng thiết bị khi rời câu, khi hết giờ hoặc khi hủy phiên. Mất mic, không có tín hiệu hoặc lỗi lưu phải hiện trạng thái tương ứng. Nếu câu bị bỏ trống, lưu cờ bỏ trống thay vì tạo tệp giả.
- Lưu nháp theo câu. Khi bấm **Next** hoặc **Finish**, đồng bộ câu trả lời và trạng thái phiên trước khi chuyển. Trong lúc chờ, khóa thao tác nhấn lặp. Nếu đồng bộ lỗi, giữ trang và cho thử lại. Máy chủ dùng phiên, phiên bản đề, mã câu và trạng thái dự kiến để xử lý yêu cầu gửi lại. Khi khôi phục phiên, nạp câu đã chốt, trang hiện tại, đồng hồ và trạng thái phát đã lưu.

## Đối chiếu 19 ảnh B2

Tên tệp bên dưới trỏ đến bộ ảnh chụp cục bộ trong `docs/reference-images/`. Bộ cài và gói phát hành dùng học liệu của đề mẫu B1.

| Ảnh | Màn hình | Chi tiết cần kiểm tra |
|---|---|---|
| `5913.jpeg` | Đọc, trả lời ngắn | Đoạn Innovate UK, khối ví dụ với `university`, bốn ô trả lời. |
| `5914.jpeg` | Điền khuyết Café/Bar | Thông báo, ba lựa chọn, ảnh nhóm người ở bàn ăn. |
| `5915.jpeg` | Điền khuyết về triển lãm | Thông báo, ba lựa chọn, ảnh phòng trưng bày. |
| `5916.jpeg` | Giới thiệu Section 2 | Danh sách sáu dạng bài, minh họa người đeo tai nghe. |
| `5917.jpg` | Hướng dẫn phát và ghi âm | Hai minh họa trạng thái phát và ghi. |
| `5918.jpeg` | Mẹo trả lời phần Nói | Ba mẹo về tốc độ, độ tự nhiên và âm lượng. |
| `5919.jpeg` | Đọc thành tiếng | Đoạn về chuyến đi xe đạp. |
| `5920.jpeg` | Đọc thành tiếng | Đoạn về Internet. |
| `5921.jpeg` | Đọc thành tiếng | Đoạn về các biến thể tiếng Anh. |
| `5922.jpeg` | Mô tả ảnh | Ảnh người đi bộ đường núi, 25 giây chuẩn bị và 40 giây trả lời. |
| `5923.jpg` | Nghe và lặp lại | **Play** ở trạng thái **Ready**, phần ghi vẫn chờ. |
| `5924.jpg` | Nghe hội thoại và trả lời | **Playing** và bộ đếm chuẩn bị cùng hiển thị. |
| `5925.jpeg` | Nghe và chọn từ khác | Đoạn về khảo cổ và trạng thái **Playing**. |
| `5926.jpg` | Chép chính tả | **Complete**, thanh tiến trình đầy. Chữ gõ thử trong ảnh là dữ liệu của lượt chụp. |
| `5927.jpg` | Giới thiệu Section 3 | Hai dạng bài viết lại và viết luận. |
| `5928.jpeg` | Đọc rồi viết lại | Đoạn Bob và Alice, vùng soạn, đồng hồ giai đoạn. |
| `5929.jpg` | Viết luận | Đề về nông thôn và thành phố, số từ, đồng hồ. |
| `5930.jpg`, `5931.jpg` | Kết thúc | Cùng trạng thái **End of Test**, nút **Finish**. |

### Nội dung B2 đọc được từ ảnh

Các đoạn dưới đây giữ lời văn tiếng Anh. Dấu gạch dưới biểu thị vị trí chỗ trống. Câu nghe trong ảnh chỉ có hướng dẫn. Nội dung thực sự phát của bốn mục nghe được đánh dấu cần audio gốc.

**5913 · Reading · Innovate UK**

> In partnership with a university, businesses can get from £25,000 to £10 million from Innovate UK to fund a research and development programme.
>
> Innovate UK - the government’s innovation agency - runs collaborative R&D funding competitions to solve specific technical or societal challenges. Funding is available to businesses in the following areas:
> - science, engineering or technology sectors
> - agri-tech, biomedical, energy or industrial biotechnology industries
>
> Alternatively, if you are looking for a relatively small amount of funding to work with the University to investigate the feasibility of a new idea, the Innovation Voucher scheme may be able to help you get the support you need.
>
> We recently held a seminar to present the detail about all of the latest innovation funding which is available to businesses. You can download the information from the seminar here.

Example · Who can the businesses collaborate with? → `university`

1. What does the funding enable the businesses to set up?
2. What kind of problems do the funding competitions aim to find an answer to?
3. What alternative funding programme is available to businesses?
4. How does the university publicise information of its funding programmes?

**5914–5915 · Reading · Gap fill**

| Ảnh | Nội dung | Lựa chọn theo thứ tự |
|---|---|---|
| 5914 | **Café/Bar**. _____ every day from early in the morning to late at night, we offer breakfast, lunch and evening meals. | A Served · B Open · C Full |
| 5915 | This month we are running a series of fun workshops and shows _____ at families to introduce children to the fascinating world of art. | A advertised · B positioned · C aimed |

**5919–5921 · Speaking · Read aloud**

> **5919.** We began our bicycle tour in the early morning, when the temperature was still cool, but by midday it was uncomfortably warm. The first two kilometers were downhill and quite easy, but after that the road climbed steeply again. However, the magnificent views were worth the effort.

> **5920.** These days it's almost impossible to imagine a world without the Internet, or to estimate its influence on our daily lives. We use it to do everything from watching a movie to talking to a friend on the other side of the world. The Internet has brought people together and redefined our relationship with the outside world.

> **5921.** There are many different varieties of English spoken in the world today. Most of these varieties developed in nations that were colonized by the United Kingdom or in nations that were heavily influenced by the United States. It is difficult to estimate the exact number of English varieties spoken since new varieties are still being discovered and developed.

**5922–5926 · Speaking and Listening**

| Ảnh | Nội dung hiện trên màn | Học liệu B2 cần bổ sung |
|---|---|---|
| 5922 | Look at the picture. You have 25 seconds to prepare. After the beep, speak into the microphone and describe the picture. You have 40 seconds to give your response. | Tệp ảnh gốc người đi bộ đường núi. |
| 5923 | Listen to the recording. Repeat the sentence exactly as you hear it. You will hear the sentence only once. | Bản ghi câu cần lặp lại. |
| 5924 | Listen to the conversation. Give a short, simple answer to the question. | Bản ghi hội thoại và câu hỏi. |
| 5925 | Listen to the recording. Click on the words in the text that are different from what you hear. | Bản ghi bài nói. |
| 5926 | Listen to the recording and type what you hear. You will hear the sentence only once. | Bản ghi câu chính tả. |

> **5925.** Archaeology is just digging up and surveying the material remains of the past, so it sounds pretty straightforward but it actually expands to everything from human remains to the articles that we use, to buildings to whole landscapes, not just digging them up but also once you’ve got the stuff out of the earth you’ve got to figure out what it is, you’ve gotta investigate it.

**5928–5929 · Writing**

> **5928.** Bob and Alice go to an Italian restaurant every month. They enjoy the food and are good friends with the owner. Recently, the owner told them that he will be selling the restaurant because he wants to retire. A Mexican restaurant will take its place. Bob and Alice will miss the Italian restaurant, but they will give the new restaurant a try.

> **5929.** "It is better to live in the countryside than in a big city." Do you agree or disagree with this statement? Why or why not?

## Bộ nội dung đề mẫu để nghiệm thu luồng

Đề hiển thị tên B2 và có 120 phút. Nội dung sử dụng bộ câu hỏi và học liệu của đề mẫu B1 hiện có. Phiên bản 4 có mười màn Đọc, mỗi màn gồm một đoạn và năm câu hỏi. Có thể dùng **Back** trong phần Đọc để quay lại màn trước và sửa đáp án. Lượt thi đã bắt đầu giữ nội dung của phiên bản được giao lúc mở bài.

| Phần | Thứ tự màn hình bài tập trong đề mẫu |
|---|---|
| Reading | Màn 1–4 chọn một đáp án. Màn 5–7 chọn hai đáp án. Màn 8–10 nhập câu trả lời ngắn. |
| Listening and Speaking | 1. Đọc đoạn Museum of the Moving Image. 2. Mô tả ảnh. 3. Lặp lại câu. 4. Trả lời sau khi nghe hội thoại. 5. Chọn từ khác trong đoạn về thể thao ở trường. 6. Chép chính tả. |
| Writing | 1. Viết lại đoạn Mrs Jones mua cá. 2. Viết luận về việc giáo viên luôn giao bài tập về nhà. |

| Màn B1 Sample | Tệp MP3 gốc trong thư mục `audio/` |
|---|---|
| Listening and Speaking · 3 | `39243-135185_86_b1_new.mp3` |
| Listening and Speaking · 4 | `39244-138105_91_b1_new.mp3` |
| Listening and Speaking · 5 | `39248-132703_90_b1_new.mp3` |
| Listening and Speaking · 6 | `39246-134757_85_b1_new.mp3` |

## Tiêu chí nghiệm thu

1. Chạy bộ đề mẫu mở rộng từ giới thiệu phần Đọc đến **End of Test** đi qua đủ 18 màn bài tập theo thứ tự 10–6–2. Bốn câu nghe phát đúng bốn tệp tương ứng và ảnh mô tả hiển thị đầy đủ.
2. Mỗi ảnh B2 đối chiếu được với một màn hoặc trạng thái trong bảng. Phần văn bản có thể so sánh trực tiếp với ảnh. Kiểm tra bản B2 đầy đủ chỉ bắt đầu khi đủ học liệu và danh sách câu của đúng phiên bản.
3. Các trường nhập, nhóm radio, từ có thể chọn, bộ phát và bộ ghi thao tác được bằng bàn phím. **Cancel** giữ câu hiện tại. **Continue** xác nhận phần còn trống. Bấm **Next** hai lần liên tiếp chỉ chốt một trang.
4. Câu một lượt không phát lại sau khi tải lại phiên. Đoạn viết lại biến mất khi hết 30 giây. Giai đoạn trả lời tối đa 90 giây, đề luận tối đa 10 phút, số từ cập nhật ngay khi sửa. Thời hạn phần giới hạn các giai đoạn con.
5. Mất âm thanh, mất mic hoặc lưu thất bại hiển thị lỗi đúng câu. Mở lại phiên khôi phục trang, câu trả lời, đồng hồ và trạng thái lượt phát. **Finish** hoàn tất đúng một lần. Kiểm tra hồi quy xác nhận **Level 3 English Practice** vẫn có luồng xem lại theo cấu hình hiện có.
