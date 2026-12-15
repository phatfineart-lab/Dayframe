# Dayframe · Sửa lỗi Phase 7 sau QA Windows

Nhánh `hoplite/abdera-6534bf52`, sửa trên [báo cáo QA](05-QA-Phase7.md) tại mốc `0202481`. Giữ nguyên thiết kế đã duyệt, cỡ 420 × 440 DIP và định dạng dữ liệu. Không đổi `main`, không merge, không triển khai.

## Từng lỗi

| Mức | Lỗi | Nguyên nhân | Cách sửa | Kiểm thử hồi quy |
|---|---|---|---|---|
| P1 | Đã hủy vẫn nhắc hủy và hiện kỳ gia hạn | Thẻ, Today, Calendar, NeedsAttention và bộ phát cảnh báo mỗi nơi tự đọc `CancelAt`; nhánh hạn cố định kiểm tra ngày trước ngày hủy | Một quy tắc chung `ReminderSchedule.ActiveCancelAt`: hạn hủy còn hiệu lực đến hết ngày địa phương; không còn khi gói đã hủy hoặc tính phí đã dừng từ chính ngày hạn (hay trước kỳ mà hạn tương đối bảo vệ). Thẻ hiện “Cancels dd MMM” / “No more renewals”, Today bỏ gói đã dừng, Calendar bỏ mốc hủy của gói đã hủy. Kỳ nợ trước ngày dừng và lịch sử giữ nguyên. Hạn hủy trôi qua không đổi trạng thái tính phí | `Phase7Checks.QaRegressions` (hạn hủy đã qua, hủy cùng ngày hạn cố định, Studio 18/20 Dec, tạm dừng tính phí đúng ngày hạn và sau ngày hạn, hạn tương đối, nợ trước ngày hủy rồi trả hết); `Phase7Ui`: thẻ Studio sau Mark cancelled |
| P1 | Pause reminders loại gói đang hoạt động khỏi tổng | Gói mới để trống `BillingStatus`; khi tắt nhắc, D3 suy ra NeedsConfirmation | Gói Subscription mới ghi `Active` khi tạo (Quick Add và editor). `ReminderSchedule.SetEnabled` chỉ đổi nhắc; nếu gói đang bật nhắc mà chưa ghi trạng thái thì ghi `Active` trước khi tắt. Dữ liệu cũ đã tắt nhắc và chưa rõ trạng thái giữ D3 | `QaRegressions` (tắt, lưu và mở lại, bật lại; D3 không đổi); `Phase7Ui`: Quick Add → Pause → Resume, đọc lại từ đĩa, tổng tháng/năm không đổi |
| P2 | Quick Add mở lại ngày cũ sau `45/45/2026` | DatePicker của WPF tự khôi phục ngày trước khi không đọc được chữ đã gõ | `DateEntryGuard` xóa ngày ngay trong sự kiện lỗi, trước khi picker khôi phục, rồi hiện lại chữ đã gõ. Gắn vào hai picker Quick Add, ngày hạn/hủy/trạng thái tính phí của editor, Mark paid và Mark cancelled | `Phase6Checks.MoreOptions`: từng nút trên cửa sổ mới, chuỗi Add → More options → Add, ngày rỗng, rồi chọn lại ngày hợp lệ; giữ ca giờ `27:81`, 00:00 và 10:30 |
| P2 | Kịch bản lỗi ghi không bấm Save | Ba callback chỉ gọi `FillAdvanced` | Gọi `Save(e)` sau mỗi lần điền. Giữ nguyên các điều kiện số bản ghi và dữ liệu khi mở lại | Chính ba ca A1, A2, A3 |
| P2 | Thiếu kỳ trong Upcoming và tổng 30 ngày | Vòng lặp dừng ở 400 kỳ; hạn hủy tương đối chỉ thêm một lần | Tìm kỳ bằng tìm kiếm nhị phân; nợ cũ gộp một dòng cho mỗi gói kèm số kỳ; mỗi kỳ có hạn hủy trong cửa sổ được liệt kê như Calendar, không cộng tiền. Gói one-time thiếu giá được đánh dấu. Số tiền quá lớn không làm hỏng dashboard | `QaRegressions`: 410 kỳ = 41.000 USD, 30 kỳ = 3.000 USD; gói tuần 4 lần gia hạn và 5 hạn hủy 16, 23, 30/12, 6, 13/01 khớp Calendar |
| P2 | Bố cục 420 × 440 | Khoảng cách dọc thừa, chữ một dòng, thông báo nằm đè danh sách | Overview bớt 7 DIP (khoảng trên đường kẻ “Due in the next 30 days” và tiêu đề Renewals). Dòng History, Needs confirmation và “Cancelled or paused” xuống dòng thay vì bị cắt. Thông báo nằm ở hàng riêng dưới danh sách | `Phase7Ui`: ngưỡng `ScrollableHeight ≤ 1` giữ nguyên; kiểm tra chữ bị cắt ở History và Needs confirmation; vị trí thông báo; preview Alerts sau khi cuộn, chụp `phase7-preview-extra.png` |

## Kết quả kiểm tra trên Linux

- `dotnet build source/DayframeSmoke/DayframeSmoke.csproj -c Release -p:EnableWindowsTargeting=true -p:NuGetAudit=false`: thành công, 0 cảnh báo, 0 lỗi.
- Chạy các kiểm tra logic không cần WPF bằng mã nguồn của DayframeSmoke trên đúng `Dayframe.dll` vừa build: Phase 7A, Phase 7B, hồi quy QA Phase 7 và phần logic nhắc Classic Phase 6 đều đạt.

## Chờ chạy trên Windows

Chưa chạy được bốn bộ DayframeSmoke (mặc định, `--visual`, `--gallery`, `--timer-alarm`) vì cần WPF và desktop riêng. Các kiểm tra sau chỉ có trong các bộ đó: Quick Add và DatePicker, toàn bộ `Phase7Ui`, `Phase6Checks.Logic`, `ReminderChecks`, bố cục 420 × 440 và ảnh chụp. Cần chạy theo [runbook](03-Runbook.md) và gửi lại ảnh UI cho Art Director.
