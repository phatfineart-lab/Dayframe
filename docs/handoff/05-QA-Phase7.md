# Dayframe · Kiểm tra bản Hoplite Phase 7 trên Windows

**Đề xuất chờ sửa trước khi merge.** [Mở yêu cầu sửa lỗi cho Hoplite](06-Prompt-Phase7.md). Hai lỗi ưu tiên cao liên quan đến chi phí và cảnh báo. Bộ kiểm thử giao diện cũng chưa qua.

Đã kiểm tra nhánh `hoplite/abdera-6534bf52` tại [75ccd2c](https://github.com/phatfineart-lab/Dayframe/commit/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0), gồm 5 commit sau `main` ở `7e2bc8b`. Tiêu chí lấy từ [đề xuất Phase 7 đã duyệt](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/docs/handoff/04-Proposal-Phase7.md). Dữ liệu trong [13 ảnh WPF và nhật ký kiểm tra](evidence/phase7/Windows.md) đều là dữ liệu thử.

## P1 · Đã xác nhận hủy nhưng vẫn nhắc hủy và hiện kỳ gia hạn

1. Trong Subscriptions, chọn Studio có hạn hủy 18/12 và gia hạn 20/12. Chọn **Mark cancelled**, hiệu lực 18/12. Quay lại Reminders.
2. Tổng chi phí đã loại Studio. [Thẻ Studio](evidence/phase7/after-cancel.png) vẫn ghi “Cancel by 18 Dec” và “Renews 20 Dec 26”.
3. Ca riêng dùng đồng hồ giả lập 11 giờ ngày 15/12/2026, hạn hủy cố định 09 giờ cùng ngày, hủy có hiệu lực từ ngày đó và gia hạn 20/12. Trạng thái là Cancelled, chi phí bằng 0. Tuy vậy, bộ phát cảnh báo vẫn trả về “Cancel by 15 Dec 09:00 — deadline now”, Today còn ghi “Renews 20 Dec”. Đã xác nhận nội dung do ứng dụng tạo, chưa thử hiển thị thông báo Windows thật.
4. Khi hạn hủy đã qua một ngày mà người dùng chưa xác nhận hủy, kỳ gia hạn còn 26 ngày, danh sách cảnh báo đã bỏ mốc nhưng NeedsAttention và Today vẫn báo hạn cũ. Xem hai dòng đầu của [log tính toán](evidence/phase7/Windows.md#logic-results).

**Đề nghị sửa** Dùng cùng quy tắc xác định mốc còn hiệu lực cho cảnh báo, Today, Calendar và thẻ. Kiểm tra chính ngày hủy thay vì ngày trước đó ở nhánh hạn cố định. Hiển thị ngày dự kiến ngừng khi đã lên lịch hủy, bỏ kỳ gia hạn từ ngày hiệu lực trở đi. Giữ lịch sử thanh toán và các khoản nợ hợp lệ trước đó. Hạn hủy trôi qua không tự hủy gói.

[SmartAlerts.cs dòng 100–122](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/SmartAlerts.cs#L100-L122) · [Reminders.cs dòng 110–136](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/Reminders.cs#L110-L136) · [Reminders.cs dòng 176–198](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/Reminders.cs#L176-L198) · [ReminderWorkspace.xaml.cs dòng 148–175](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/ReminderWorkspace.xaml.cs#L148-L175)

## P1 · Pause reminders làm gói đang hoạt động bị loại khỏi tổng

1. Mở Quick Add → Reminder → Subscription, tạo trực tiếp một gói. Thao tác này để trống BillingStatus. Khi đang bật nhắc, ứng dụng suy ra Active.
2. Chọn **Pause reminders** từ menu thẻ. [Ảnh sau khi tạm dừng](evidence/phase7/after-pause.png) và [log WPF](evidence/phase7/Windows.md#extra) cho thấy gói mới chuyển sang NeedsConfirmation.
3. Với bản ghi giả lập cùng trạng thái chưa khai báo, 100 USD/tháng, chỉ thay Enabled từ true sang false khiến tổng tháng từ 100 xuống 0. Đây là ca tính toán độc lập với gói tạo trên UI. Xem [log](evidence/phase7/Windows.md#logic-results).

**Đề nghị sửa** Ghi Active rõ ràng cho gói mới. Khi tắt nhắc cho bản ghi cũ đang hoạt động, giữ trạng thái tính phí đã biết. Duy trì NeedsConfirmation cho dữ liệu cũ vốn đã tắt nhắc và chưa rõ trạng thái theo quyết định D3. Kiểm tra lại sau khi lưu, mở lại, bật và tắt nhắc. Chỉ thao tác thay đổi trạng thái tính phí mới được làm đổi tổng.

[QuickAddWindow.xaml.cs dòng 466–489](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/QuickAddWindow.xaml.cs#L466-L489) · [ReminderWorkspace.xaml.cs dòng 264–268](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/ReminderWorkspace.xaml.cs#L264-L268) · [Subscriptions.cs dòng 36–44](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/Subscriptions.cs#L36-L44) · [Subscriptions.cs dòng 81–85](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/Subscriptions.cs#L81-L85)

## P2 · Quick Add mở lại ngày cũ sau lỗi nhập ngày

Trong lần chạy ngày 15/12/2026, chọn ngày 17/12/2026 và giờ 10 giờ 30. Khi tái hiện vào ngày khác, chọn ngày hợp lệ trong tương lai. Nhập `45/45/2026`, bấm **Add reminder**. Ứng dụng báo lỗi nhưng trường ngày trở về 17/12. Bấm **More options** ngay, editor mở với ngày cũ. Chưa thấy bằng chứng app tự lưu sai ngày. [Bộ visual gốc](evidence/phase7/Windows.md#visual) dừng ở đây. [Trace từng bước](evidence/phase7/Windows.md#drafts) ghi lại cả nội dung trước và sau khi nhấn.

**Đề nghị sửa** Giữ trạng thái nhập sai cho đến khi người dùng sửa hoặc chọn lại ngày hợp lệ. Thử riêng hai nút trên từng cửa sổ mới và thử cả chuỗi thao tác trên. Giữ kiểm thử giờ sai `27:81` và các giờ hợp lệ gồm nửa đêm.

[QuickAddWindow.xaml.cs dòng 427–458](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/QuickAddWindow.xaml.cs#L427-L458) · [QuickAddWindow.xaml.cs dòng 550–560](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/QuickAddWindow.xaml.cs#L550-L560) · [Phase6Checks.MoreOptions.cs dòng 110–115](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/DayframeSmoke/Phase6Checks.MoreOptions.cs#L110-L115)

### Lỗi riêng trong kiểm thử bản nháp

Sau khi đi qua bước ngày sai, ba chỗ gọi FillAdvanced để mô phỏng lỗi ghi chỉ điền dữ liệu. WithEditor đóng editor khi callback kết thúc, nên ca này chưa thực sự bấm Save. [Kết quả khi chưa bấm Save](evidence/phase7/Windows.md#first-drafts) dễ bị hiểu nhầm là lỗi mất dữ liệu. Trong bản kiểm tra riêng, gọi Save(e) sau mỗi lần điền để thực sự kích hoạt lỗi ghi giả lập. [Lần chạy này](evidence/phase7/Windows.md#drafts) đã qua kiểm tra giữ số tiền, ghi chú, thử lưu lại và hủy. [Ảnh bản nháp](evidence/phase7/phase6-quickadd-kept.png).

Sửa kịch bản tại ba lời gọi ở dòng 135, 149 và 159. Giữ nguyên các điều kiện kiểm tra số bản ghi và dữ liệu sau khi mở lại.

[Phase6Checks.MoreOptions.cs dòng 42–77](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/DayframeSmoke/Phase6Checks.MoreOptions.cs#L42-L77) · [Phase6Checks.MoreOptions.cs dòng 133–162](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/DayframeSmoke/Phase6Checks.MoreOptions.cs#L133-L162)

## P2 · Thiếu kỳ trong Upcoming và tổng 30 ngày

| Ca giả lập ngày 15/12/2026 | Thực tế | Kỳ vọng |
|---|---|---|
| 100 USD mỗi ngày, chưa thanh toán từ 410 ngày trước | Chỉ 400 kỳ quá hạn và 0 USD trong 30 ngày tới | 410 kỳ quá hạn và 3.000 USD trong 30 ngày tới |
| Gia hạn hằng tuần từ 17/12, hạn hủy trước 1 ngày | Upcoming có 4 lần gia hạn nhưng chỉ 1 hạn hủy | Hạn hủy ngày 16, 23, 30/12 và 6, 13/01 như Calendar |

Khoảng xét từ đầu ngày 15/12 đến trước 14/01. Hạn hủy ngày 13/01 vẫn nằm trong khoảng dù kỳ gia hạn ngày 14/01 nằm ngoài. Vòng lặp dừng ở 400 kỳ, còn hạn hủy tương đối chỉ được thêm một lần. Tìm trực tiếp các kỳ giao với khoảng thời gian, tính nợ cũ riêng, tránh dựng danh sách quá dài trên giao diện. Không cộng tiền cho mốc hủy. [Kết quả](evidence/phase7/Windows.md#logic-results) · [Subscriptions.cs dòng 99–124](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/Subscriptions.cs#L99-L124)

## P2 · Bố cục 420 × 440

Art Director đã xem ảnh WPF thực tế và đối chiếu concept.

- [Overview](evidence/phase7/phase7-subscriptions-overview.png) có vùng cuộn thừa 4 DIP, vượt ngưỡng 1 DIP của [kiểm thử chạy riêng](evidence/phase7/Windows.md#first-panels). Thu gọn khoảng cách dọc khoảng 5–8 DIP, giữ cỡ cửa sổ và ngưỡng kiểm thử.
- [History](evidence/phase7/phase7-subscriptions-history.png) cắt cuối câu “Projected charges stay in Upcoming.”. Cho phép xuống dòng hoặc rút gọn câu. [Sau khi tạm dừng](evidence/phase7/after-pause.png) cũng có dòng giải thích bị cắt và thông báo che nội dung.
- [Editor sau khi cuộn](evidence/phase7/phase7-preview-extra.png) có đủ ba mốc, ngày đến hạn và nút lưu preset. Bổ sung góc chụp này vào bộ ảnh QA.

[Phase7Ui.cs dòng 96–104](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/DayframeSmoke/Phase7Ui.cs#L96-L104) · [ReminderWorkspace.Subscriptions.cs dòng 400–406](https://github.com/phatfineart-lab/Dayframe/blob/75ccd2c4eb5c0857aaf3c5375c07d0e794d3f5d0/source/Dayframe/ReminderWorkspace.Subscriptions.cs#L400-L406)

## Phạm vi xác minh

| Kiểm tra đúng commit | Kết quả |
|---|---|
| [Build Release](evidence/phase7/Windows.md#build) | Thành công, 0 cảnh báo, 0 lỗi |
| [Smoke mặc định](evidence/phase7/Windows.md#default) | Đạt, gồm logic Phase 7A và 7B với dữ liệu mẫu |
| [Gallery](evidence/phase7/Windows.md#gallery) và [Timer Alarm](evidence/phase7/Windows.md#timer-alarm) | Đạt |
| [Visual](evidence/phase7/Windows.md#visual) | Dừng tại Quick Add, mã thoát 1 |

Các [mã thoát](evidence/phase7/Windows.md#results) trên là của bộ gốc. Các log first-panels, extra, first-drafts và drafts đến từ bản sao có sửa mã kiểm thử để cô lập ca lỗi, chụp thêm ảnh và chạy tiếp. Các lần chạy bổ sung không thay thế kết quả visual gốc. SHA-256 của 53 file ứng dụng ở cả hai bản trùng bản lưu từ commit. Dùng thư mục dữ liệu thử và desktop riêng. Chưa xác minh popup Windows thật, loa thật, phím tắt toàn hệ thống hay đa màn hình.

### Cách kiểm tra lại

Trên Windows, dùng [runbook](03-Runbook.md) cho cả bốn bộ kiểm thử. Chỉ chạy DayframeSmoke trên desktop riêng với thư viện tạm. Nếu máy chỉ có Linux, ghi rõ phần WPF còn chờ Windows.

Dùng [mã thăm dò C#](evidence/phase7/Probe.md) để tái hiện riêng các ca tính toán. So sánh với [kết quả của 75ccd2c](evidence/phase7/Windows.md#logic-results). Các dòng thăm dò khác trong log chưa được kết luận là lỗi sản phẩm.
