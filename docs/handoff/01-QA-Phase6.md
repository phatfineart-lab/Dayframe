# Dayframe · Kiểm thử độc lập Phase 6 — 15/12/2026

**Hai lỗi cần sửa trước khi phát hành.** Bốn bộ test nền đã qua nhưng chưa bao phủ đầy đủ nhánh More options. Báo cáo này áp dụng cho source Phase 6 trong repository.

## Đối tượng và kết quả

- Đã kiểm tra tính toàn vẹn của 65 file thuộc Dayframe và DayframeSmoke cùng script nhập ảnh khi tạo bản thử riêng.
- Đây là kết quả kiểm tra source. Không cần bản cài trên máy của người dùng để tái hiện.
- Build Release gồm cả hai project, 0 warning và 0 error. DayframeSmoke chạy trên QuietDesktop, dữ liệu tạm và phím tắt giả lập. Giữ Import-DayframePhoto.ps1 ở gốc checkout để kiểm tra luồng nhập ảnh.

| Bộ kiểm thử | Kết quả cuối | Bằng chứng |
|---|---|---|
| Mặc định | PASS | Logic Today, giao ngày, 7 ngày, tính tiến độ, nhắc việc, tray, lưu và khôi phục, ảnh, kiểm tra 9 tab |
| Visual | PASS | Luồng Today, Daily, Quick Add, thử lại Task, cài đặt và xung đột hotkey giả lập. Có 10 ảnh Phase 6 |
| Gallery | PASS | Chọn album, cắt ảnh, đổi thứ tự, lưu và khôi phục |
| Timer alarm | PASS | Pomodoro, báo giờ, ẩn tray, đổi tab và dừng chuông qua callback im lặng |
| Kiểm tra bổ sung A và B | 2 lỗi tái hiện | Xem [bằng chứng](evidence/Probe.md). Đây là kết quả quan sát thực tế, không dựa vào mã thoát của chương trình thăm dò |

Ảnh Today 420 × 440 cho thấy đủ 9 nút bên trái, tiến độ 5/8 = 63%, hai task, hai Daily và một reminder. Tiêu đề dài được rút gọn. Quick Add có ba loại và báo lỗi Daily khi mục tiêu bằng 0.

## A · Ưu tiên cao — mất dữ liệu trong bản nháp nâng cao khi ghi thất bại

1. Trong dữ liệu tạm, mở Quick Add → Reminder, chọn Subscription, nhập tiêu đề và giờ 10:30. Mở More options.
2. Điền Amount = 123000 và Notes = “Keep this note”. Dùng lỗi ghi giả lập của DayframeSmoke cho library.json.tmp trong thư mục thử. Không tạo lỗi trên dữ liệu thật.
3. Xác nhận. Editor đã nhận đủ hai giá trị, không có bản ghi mới vì ghi lỗi. App báo “Your draft was kept”.
4. Hết lỗi ghi, bấm More options lần nữa. Cả Amount và Notes đều trống. Lưu lại từ Quick Add tạo đúng một reminder nhưng hai trường trên vẫn trống khi đọc lại từ đĩa.

**Điểm sửa** — QuickAddWindow.xaml.cs, MoreOptions_Click khoảng dòng 488–510. Editor đóng trước khi host ghi thành công, kết quả nâng cao không còn được giữ khi TryAddReminder trả false. Giữ editor với bản nháp nguyên vẹn khi ghi lỗi, hoặc lưu bản sao đầy đủ trong Quick Add và dùng lại ở cả hai đường thử lại. Không ghi hai lần, không bỏ trường đã nhập.

**Test bắt buộc** — Lỗi ghi → thử lại ngay và lỗi ghi → mở lại More options → lưu. Kiểm đủ Amount, Currency, Notes, ngày giờ, lặp, mốc hủy, Notify và Blink sau khi đọc lại. Hủy không tạo bản ghi, thử lại thành công tạo đúng một. Không để lỗi “Your draft was kept” đánh lừa người dùng.

## B · Ưu tiên cao — More options âm thầm biến giờ sai thành nửa đêm

1. Quick Add → Reminder, nhập tiêu đề và 27:81 vào giờ. Bấm Add reminder. App từ chối đúng.
2. Giữ nguyên giờ lỗi rồi bấm More options. Editor lại mở với 00:00, đã xóa cảnh báo. Nếu tiếp tục xác nhận có nguy cơ lưu nhầm giờ. Phép thử dừng ở editor, không kết luận thông báo thật đã được gửi.

**Điểm sửa** — QuickAddWindow.xaml.cs khoảng dòng 419–458 và 488. Nhánh More options bỏ qua error và badField từ BuildReminderDraft. Chỉ cho phép thiếu tiêu đề để nhập tiếp trong editor. Giữ nguyên đầu vào ngày giờ không hợp lệ, hiển thị lỗi đúng nơi và không dùng giá trị fallback làm thời gian hợp lệ.

**Test bắt buộc** — 27:81, ngày trống và giờ rỗng phải báo lỗi ở cả hai đường. 00:00 do người dùng nhập rõ ràng và 10:30 phải đi qua nguyên vẹn. Kiểm tra nút More options thật bằng sự kiện WPF. Test cũ tự khởi tạo editor từ draft hợp lệ chưa kiểm tra hai nhánh trên.

## Giới hạn

Chưa kiểm tra phím nóng thật từ ứng dụng khác, trả focus về Maya, bộ gõ, nhiều màn hình thật, âm thanh loa hoặc Windows có hiển thị balloon. Không thử các thao tác chiếm focus khi chưa thỏa thuận. [Mã bổ sung](evidence/Probe.md) là mã tái hiện trên bản sao harness, không thay thế suite chính. Khi tích hợp, chuyển quan sát thành assertion trong Phase6Checks.Ui và giữ nguyên đường chạy Gallery.
