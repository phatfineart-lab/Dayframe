> Tài liệu gốc trước triển khai Phase 6, dùng để đối chiếu yêu cầu. Công việc tiếp theo ở [HANDOFF](../../HANDOFF.md).

# Dayframe · Phase 6 | Brief sản phẩm

**Mục tiêu** — Người dùng liếc vào widget để biết việc tiếp theo, cập nhật thói quen tại chỗ và ghi nhanh một việc từ bất kỳ ứng dụng nào khi Dayframe đang chạy. Chỉ thêm một tab Today. Quick Add là cửa sổ tạm.

**Bối cảnh** — Dayframe là widget Windows .NET 8 WPF, đang ở Phase 5. Giao diện tiếng Anh, trao đổi và báo cáo bằng tiếng Việt. Người dùng làm việc trên nhiều cửa sổ, cần giữ kích thước widget và tránh mọi lần bật cửa sổ ngoài ý muốn. Giữ nguyên tên Dayframe trong Phase 6.

## A. Today Dashboard

Giữ kích thước hiện tại 420 × 440 DIP khi chuyển tab và tôn trọng kích thước người dùng tự chỉnh. Ở 96 DPI, 420 × 440 DIP tương ứng 420 × 440 px. Không đặt cứng chiều cao mới. Dùng lại thanh tiêu đề, biểu tượng, PIN, Minimize, Close, phong cách kính pastel, màu nhấn và mật độ hiện có. Giữ khả năng đọc tiếng Việt có dấu trên nền sáng.

- **Thanh bên** — Today, Image, Music, Focus, Reminder, Calendar, Daily, Tasks, Settings. Chín nút vuông, không cuộn, Settings dưới cùng. Giữ Alt+1…8 như cũ, thêm Alt+9 cho Today. Phân biệt rõ việc đang chọn và cảnh báo. Giữ hiệu ứng ẩn và hiện ở Image.
- **Đầu trang** — Lời chào ngắn theo buổi, ngày địa phương và nút “+” có nhãn trợ năng “Quick Add”. Không hardcode tên riêng.
- **Today's progress** — Một thanh mỏng và số đã xong trên tổng số. Một task có lịch hôm nay hoặc một Daily đạt mục tiêu tính là một việc. Không đưa reminder, việc quá hạn từ ngày trước hay việc chưa có lịch vào mẫu số. Ví dụ 2/3 task và 3/5 Daily hoàn thành cho kết quả 5/8, làm tròn 63%. Khi không có việc, hiển thị “Nothing planned yet” và nút thêm.
- **Up next** — Đưa việc quá hạn chưa xong lên trước, sau đó việc đang diễn ra và việc sắp tới theo giờ. Task qua đêm giao với hôm nay xuất hiện một lần. Bấm dòng mở đúng task theo ID. Xem được task chưa lên lịch qua liên kết đến Tasks.
- **Daily** — Hiện số đã xong và các dòng có thể thao tác trực tiếp. Checkbox cho mục tiêu 1, nút tăng và số đếm cho mục tiêu nhiều lần. Dùng cùng quy tắc hoàn tác và thứ tự như tab Daily. Bấm tên để mở đúng mục.
- **Upcoming reminders** — Hiện việc cần chú ý và hạn trong 7 ngày, ưu tiên quá hạn, hôm nay và hạn gần nhất. Phân biệt “Cancel by” với “Renewal”. Bấm để mở đúng reminder. Không tự gửi thông báo khi hiển thị.
- **Mật độ** — Ở 420 × 440, cố gắng thấy tiêu đề, tiến độ, 2 task, 2 Daily và 1 reminder cùng lúc. Cho từng nhóm đường dẫn “View all” kèm số còn lại. Tránh danh sách cuộn lồng nhau. Trạng thái rỗng phải gọn, dòng dài có cách đọc đầy đủ.

## B. Global Quick Add

**Tình huống chính** — Đang làm việc trong Maya, bấm Ctrl+Alt+Space, nhập “Gửi invoice”, chọn Tomorrow và 09:00 rồi Enter. Việc mới xuất hiện trong Tasks và lịch đúng ngày. Cửa sổ soạn đóng, người dùng tiếp tục làm việc ở Maya. Nếu Dayframe đang ẩn ở tray thì vẫn ẩn.

- Cùng một cửa sổ từ nút “+” của Today, menu tray và phím tắt toàn hệ thống. Chỉ chủ động nhận focus khi người dùng gọi. Hiện gần góc dưới bên phải màn hình đang làm việc, trong vùng khả dụng, tránh che taskbar. Không di chuyển hoặc đổi PIN của cửa sổ chính.
- Ba lựa chọn “Task / Reminder / Daily”. Ô tiêu đề nhận focus ngay. Chuyển loại giữ tiêu đề. Tab và Shift+Tab di chuyển được, Enter lưu, Esc hủy. Không lưu khi người dùng đang chọn ngày hoặc xác nhận ký tự bằng bộ gõ.
- **Task** — Thêm việc không lịch hoặc chọn Today, Tomorrow, ngày cụ thể cùng giờ bắt đầu và kết thúc. Theo quy tắc lịch của Tasks. Không tự đặt giờ cho mục chưa có lịch.
- **Reminder** — Chọn ngày, giờ, loại, dùng mặc định nhắc hiện có. “More options” mở trình sửa đầy đủ với bản nháp đã điền. Hủy không tạo bản ghi. Không tự đánh dấu đã xử lý.
- **Daily** — Tên và mục tiêu số nguyên 1–999, mặc định 1. Thêm cuối danh sách, cập nhật Today ngay.
- Lỗi nhập liệu hoặc ghi đĩa giữ lại bản nháp và hiển thị cách sửa. Nhấn giữ phím hoặc Enter hai lần chỉ tạo một mục. Gọi lại khi hộp đang mở đưa focus về bản nháp đó.

## C. Quy ước đề xuất để duyệt cùng concept

1. Settings → General cho phép chọn trang khi mở app. Mặc định “Last used” bảo toàn hành vi cũ. Các lựa chọn khác là các tab chính, không gồm Library hay Quick Add.
2. Settings → Productivity có bật/tắt và đổi phím tắt. Đề xuất Ctrl+Alt+Space, chỉ đăng ký khi bật. Nếu bị chiếm, báo rõ và vẫn dùng được nút “+” cùng menu tray.
3. Khoảng hiển thị reminder là hôm nay và 6 ngày tiếp theo theo giờ Windows, cộng các mục đang cần chú ý. Tôn trọng Snooze, trạng thái đã xong và tạm dừng. Một dòng cho mỗi reminder, ưu tiên hạn cần xử lý sớm hơn.
4. Task giao ngày được tính theo khoảng [bắt đầu, kết thúc). Task kết thúc đúng 00:00 không thuộc ngày sau. Daily 1/2 đóng góp 0 việc hoàn thành cho tới khi đạt 2/2.
