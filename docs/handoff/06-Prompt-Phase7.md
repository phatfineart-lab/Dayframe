# Hoplite · Sửa lỗi Phase 7 sau vòng QA Windows

Tiếp tục trên nhánh `hoplite/abdera-6534bf52` của [Dayframe](https://github.com/phatfineart-lab/Dayframe). Đồng bộ bản mới nhất của nhánh trước khi sửa. Commit `75ccd2c` là mốc đối chiếu lỗi. Giữ các commit tiếp theo, gồm cả tài liệu bàn giao này.

Đọc [báo cáo QA](05-QA-Phase7.md), [các quyết định đã duyệt](04-Proposal-Phase7.md) và [runbook](03-Runbook.md). Dùng [ảnh và log Windows](evidence/phase7/Windows.md) cùng [mã tái hiện](evidence/phase7/Probe.md). Thiết kế đã được duyệt, hãy tiến hành sửa trong phạm vi dưới đây.

## Ưu tiên hai lỗi P1

1. **Hủy gói.** Đồng bộ trạng thái giữa Reminders, Today, Calendar, Subscriptions và bộ phát cảnh báo. Với Studio hủy từ 18/12, không hiện gia hạn 20/12. Kiểm tra cả trường hợp hủy có hiệu lực đúng ngày của hạn hủy cố định. Khi đã hủy, không phát cảnh báo hủy cho mốc đó. Khi chỉ quá hạn hủy, hết ngày phải bỏ cảnh báo cũ và giữ trạng thái tính phí thực tế. Giữ lịch sử và nợ hợp lệ trước ngày hiệu lực.
2. **Tạm dừng nhắc.** Tạo Subscription qua Quick Add, tắt rồi bật lại nhắc và mở lại app. Trạng thái tính phí cùng tổng tháng và năm phải giữ nguyên. Kiểm tra thêm gói cũ đang hoạt động chưa khai báo BillingStatus. Giữ quy tắc D3 cho dữ liệu cũ đã tắt nhắc từ trước và chưa rõ trạng thái tính phí.

## Hoàn tất các lỗi P2

3. **Quick Add.** Nhập `45/45/2026`, bấm Add reminder rồi More options. Cả hai phải chặn cho đến khi người dùng sửa ngày. Thử thêm từng nút riêng, ngày rỗng, giờ sai, nửa đêm và giờ hợp lệ. Trong các callback thử lỗi ghi, thực sự gọi Save sau FillAdvanced. Kiểm tra bản nháp, thử lại, hủy và mở lại dữ liệu. Lỗi ghi tạo 0 bản ghi, thử lại thành công tạo đúng 1 bản ghi đầy đủ.
4. **Upcoming.** Kiểm tra gói 100 USD/ngày với 410 kỳ quá hạn và 3.000 USD trong 30 ngày tới. Gói tuần trong báo cáo phải có 4 kỳ gia hạn và 5 mốc hủy như Calendar, kể cả mốc hủy nằm trước kỳ đầu tiên ngoài cửa sổ 30 ngày. Không cộng tiền cho mốc hủy.
5. **Giao diện.** Giữ 420 × 440 DIP, Overview có ScrollableHeight tối đa 1 DIP với bộ mẫu. Sửa dòng History và Needs confirmation bị cắt, tránh thông báo che nội dung. Chụp cả phần xem trước cảnh báo sau khi cuộn.

## Điều kiện bàn giao

- Thêm kiểm thử hồi quy cho từng lỗi, ưu tiên tái hiện lỗi trước khi sửa. Giữ các assertion hiện có, không nới ngưỡng hoặc bỏ qua lỗi để bộ test qua.
- Chạy Release và bốn bộ DayframeSmoke gồm mặc định, `--visual`, `--gallery`, `--timer-alarm` theo runbook trên desktop riêng, dùng dữ liệu giả lập. Không đụng thư viện thật, không mở app trên desktop làm việc.
- Nếu môi trường thiếu Windows/WPF, chạy phần kiểm tra khả dụng và ghi rõ phần nào còn chờ. Chỉ báo đạt cho những kiểm tra đã thực sự chạy thành công.
- Commit và push lên chính nhánh Hoplite. Trả về SHA, tóm tắt nguyên nhân và cách sửa từng mục, kết quả từng bộ kiểm thử, ảnh UI sau sửa nếu có và phần chưa xác minh. Giữ nguyên `main`, không force-push, không merge, không triển khai.
