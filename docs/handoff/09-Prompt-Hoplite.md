# Prompt giao Hoplite · Phase 8

**Concept đã được duyệt ngày 15/12/2026.** Sao chép phần bên dưới để giao việc cho Hoplite. [Brief](08-Brief-Phase8.md) và [bộ concept](concepts/phase8/) đã có trong repo.

---

Hãy triển khai Phase 8 Habit Tracker cho Dayframe, ứng dụng Windows WPF .NET 8 tại https://github.com/phatfineart-lab/Dayframe. Đọc HANDOFF.md, docs/handoff/03-Runbook.md, docs/handoff/08-Brief-Phase8.md và docs/handoff/concepts/phase8/Habit-Tracker.html đi kèm. Dùng docs/handoff/concepts/phase8/overview.png và docs/handoff/concepts/phase8/progress.png làm mốc so sánh. Tạo nhánh riêng từ origin/main mới nhất có đủ tài liệu Phase 8. Giữ các thay đổi mới hơn mốc mã nguồn ghi trong brief.

Chủ dự án đã duyệt concept. Triển khai đúng thiết kế trong Daily → Checklist / Habits. Giữ nguyên 9 tab, kích thước 420 × 440 DIP, phong cách glass và UI tiếng Anh. Bảng 7 ngày hiển thị được 6 thói quen, Month so sánh tỷ lệ từng thói quen, bấm vào hàng mở lịch chi tiết có Streak, Best và kết quả ngày đã chọn. Đối chiếu cả 2/3, tháng 6 hàng và dữ liệu rỗng. Không thêm tab mới hoặc yêu cầu tạo lại thói quen.

Điểm dễ mất dữ liệu nhất là reset Count trong ChecklistTask.Normalize(day). Bảo toàn tiến độ trước khi đổi ngày ở mọi đường vào, kể cả load, import, tray, Today và Quick Add. Lưu lịch sử theo ID và ngày địa phương, giữ mục tiêu cũ theo ngày. Không bịa lịch sử trước nâng cấp. Không thay đổi OneTimeTasks. Xem kỹ quy tắc rollback và restore trong brief.

Tách commit theo ba bước có thể kiểm tra độc lập.

1. Mô hình dữ liệu, tương thích thư viện cũ, rollover, phép tính và test logic.
2. Kết nối Daily, Today, Quick Add, backup và giao diện theo concept đã duyệt.
3. Kiểm thử hồi quy, ảnh thật và cập nhật HANDOFF.md.

Dùng dữ liệu giả. Chạy Release và cả bốn suite theo runbook khi có Windows. Chỉ chạy WPF trên desktop thử nghiệm riêng. Không nới assertion, không báo đạt khi chưa chạy. Nếu môi trường chỉ có Linux, thực hiện phần khả dụng và ghi rõ các bước chờ Windows.

Báo cáo bằng tiếng Việt, gồm nhánh, SHA, file thay đổi, kết quả từng suite, ảnh UI và vấn đề còn lại. Chỉ push nhánh riêng nếu đã được chủ dự án cho phép. Không merge main, triển khai lên máy người dùng hay đụng dữ liệu thật. Không mở rộng sang Focus Mode.
