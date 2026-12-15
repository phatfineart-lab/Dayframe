# Prompt giao cho agent online

Bạn phụ trách Dayframe, widget Windows dùng .NET 8 WPF. Đọc [HANDOFF](../../HANDOFF.md), [QA Phase 6](01-QA-Phase6.md), [brief Phase 7](02-Brief-Phase7.md) và [hướng dẫn kiểm thử](03-Runbook.md) trong checkout này. Xác nhận commit bạn đang đọc. Giao diện dùng tiếng Anh, báo cáo bằng tiếng Việt.

**Lượt đầu chỉ làm phương án và concept.** Xác định nguyên nhân cùng cách kiểm thử hai lỗi trong Quick Add → Reminder → More options. Dựng concept Smart Reminders và Subscription Dashboard ở 420 × 440 theo brief, sử dụng [ảnh giao diện Phase 6](evidence) và dữ liệu giả. Nếu không có Windows hoặc công cụ render ảnh, tạo SVG hay HTML độc lập có thể mở xem được. Nêu các quyết định cần duyệt. Dừng và chờ tôi duyệt trước khi sửa code.

Sau khi được duyệt, làm việc trên nhánh riêng. Sửa và thêm test hồi quy cho hai lỗi trước, sau đó triển khai 7A và 7B. Dùng DayframeSmoke trên Windows với desktop ẩn và dữ liệu tạm. Nếu môi trường không chạy WPF, báo rõ phần chưa chạy và bàn giao lệnh kiểm thử cho Windows. Gửi ảnh thực tế cho Art Director độc lập review nếu có. Không tự merge, triển khai, dùng dữ liệu cá nhân, thêm dependency hay thực hiện Phase 8.
