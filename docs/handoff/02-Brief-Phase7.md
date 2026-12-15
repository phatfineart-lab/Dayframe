# Dayframe · Phase 7 | Smart Reminders & Subscription Dashboard

**Mục tiêu** — Nhắc đúng thời điểm cho từng hạn và cho người dùng thấy rõ chi phí định kỳ, số tiền thực sự sắp phải trả, cùng những dịch vụ cần quyết định hủy. Làm trên source Phase 6 hiện có. Giữ tên Dayframe, giao diện tiếng Anh, báo cáo bằng tiếng Việt.

## 0. Phạm vi và điểm duyệt

1. Đọc [HANDOFF](../../HANDOFF.md), [báo cáo QA](01-QA-Phase6.md) và source trong checkout này. Xác minh nhánh và commit trước khi làm.
2. Lượt đầu chỉ đọc, đề xuất cách xử lý hai lỗi QA và render concept bên ngoài project. Dùng dữ liệu giả. Trình bày cả màn hình ở kích thước thật và phóng lớn nếu cần. **Dừng chờ duyệt trước khi sửa code.**
3. Sau khi được duyệt, làm việc trên nhánh riêng từ commit đã xác minh. Sửa hai lỗi Phase 6 và thêm test hồi quy, tiếp theo làm 7A rồi 7B. Ghi nhận các mốc trong handoff. Chỉ dùng thư viện giả lập và kiểm tra tính tương thích ngược. Việc nâng cấp dữ liệu thật thuộc quy trình cài đặt riêng.
4. Không thay bản cài, tự mở lại app thật, push hay tạo repo nếu chưa được phép. Không làm Habit Tracker, Focus Mode, giao dịch ngân hàng, chuyển đổi ngoại tệ tự động, hủy dịch vụ hộ người dùng hay dịch vụ chạy khi app đã thoát.

## 1. Các màn hình cần duyệt

- Trong **Reminder** thêm bộ chuyển “Reminders / Subscriptions”. Không thêm tab thứ mười. Giữ đủ 9 nút vuông, thao tác Alt+1…9 và hàng PIN, Minimize, Close. Không tăng kích thước 420 × 440 DIP khi đổi trang, tôn trọng kích thước người dùng đã lưu. Giữ Liquid Glass, màu nhấn, list density và Reduce motion đang có.
- **Reminders** giữ bố cục thẻ hai cột, tìm kiếm, bộ lọc và thao tác nhanh. Trên thẻ chỉ hiện mốc gần nhất hoặc trạng thái cần chú ý. Không tạo một thẻ cho từng mốc.
- **Edit reminder** giữ Notes đầu tiên trong phần nội dung. Nhóm Alerts thu gọn, có tóm tắt “7d · 3d · 1d · Due”. Khi mở cho chọn mốc, giờ báo trước, thông báo, đèn và lặp quá hạn. Có preview ba lần báo kế kèm ngày giờ cụ thể. Giữ nút Save và Cancel dễ chạm. Quick Add → More options đi vào đúng editor này.
- **Subscriptions** có Overview, Upcoming, History. Overview ưu tiên hai tổng tháng/năm và một dòng “Due in the next 30 days”, tiếp theo là danh sách gia hạn. Đề xuất một biểu đồ thanh ngang Top 3 + Other theo chi phí tháng. Đừng dùng biểu đồ nếu làm mất danh sách ở khung nhỏ. Xem thêm bên trong cùng tab.
- Concept cần đủ các trạng thái có dữ liệu, trống, nhiều tiền tệ và một gói có cả hạn hủy lẫn hạn gia hạn. Cho thấy cách thêm gói, đánh dấu đã trả, sửa giá và chuyển sang Cancelled.

## 2. Phase 7A — Smart Reminders

### Hành vi

- Giữ chế độ nhắc cũ cho reminder đã tồn tại. Mở thư viện hoặc sửa tên không tự bật nhiều mốc, không làm mất lịch sử hoặc phát lại thông báo cũ. Mục mới có thể chọn preset 7, 3, 1 ngày trước hạn và đúng hạn. Cho thêm/bỏ từng mốc 1–365 ngày, không trùng, sắp theo thời gian. Có thể chỉ chọn đúng hạn.
- Đề xuất giờ báo trước mặc định 09:00 theo giờ Windows. Báo đúng hạn dùng **giờ của chính deadline**, kể cả khi giờ báo trước khác. Ví dụ gia hạn 30/12/2026 lúc 15:00 sẽ báo 23, 27, 29/12 lúc 09:00 và 30/12 lúc 15:00. Các ngày xen giữa không gửi thêm. Nếu bật nhắc quá hạn, tối đa một lần mỗi ngày địa phương từ ngày hôm sau.
- Cho lưu preset theo loại. Áp dụng cho mục mới qua cả Quick Add và form đầy đủ. Sửa preset không tự ghi đè mục đã lưu. Giữ riêng Windows notification, đèn cảnh báo và Snooze.
- Phân biệt Renewal, Cancel by cố định, Cancel before theo từng kỳ, Mileage. Một hạn hủy sau ba tháng không dịch theo lần trả tháng thứ nhất. Nếu có hai hạn đồng thời, gộp nội dung hiển thị nhưng ghi nhận từng mốc. “Paid” không có nghĩa đã hủy đăng ký. “Cancel by” không tự chuyển trạng thái thành Cancelled.
- Khi ngủ máy, tắt app hoặc mất nhiều mốc, lúc chạy lại chỉ báo mốc đủ điều kiện mới nhất mỗi loại hạn còn hiệu lực, đánh dấu các mốc cũ hơn đã được bao phủ. Không gửi dồn. Snooze dời cảnh báo đang hoãn và giữ mốc sau. Gộp nếu trùng. Tạm dừng, đã hủy, đã xong không phát nhắc không còn hiệu lực.
- Vẫn nhắc khi nằm ở tray. Khi thoát hẳn, chỉ kiểm tra bù lúc mở lại. Giữ lịch gốc cuối tháng và năm nhuận. Today, Reminder, Calendar, preset preview và luồng gửi phải cùng hiểu một lịch. Giữ màu xanh → vàng → cam → đỏ → đỏ nhấp nháy quá hạn cho Calendar, có trạng thái tĩnh khi giảm chuyển động.
- Không đưa các mốc báo trước thành các giao dịch hoặc nhiều ngày gia hạn trên Calendar. Today hiển thị tối đa một dòng mỗi reminder với hạn ưu tiên và mốc phụ nếu cần.

### Kỹ thuật

- Đọc source/Dayframe/Reminders.cs, ReminderEditorWindow.cs, ReminderWorkspace.xaml.cs, MainWindow.Workspace.cs, TodayDashboard.cs, QuickAddWindow.xaml.cs, MainWindow.Today.cs và LibraryStore.cs. Hiện có LeadDays, LastNotificationKey, OccurrenceIndex, History, FixedCancelAt, CancelBeforeDays. Hành vi cũ dùng một khoảng báo trước với khóa theo ngày. Không chỉ thay LeadDays bằng mốc lớn nhất.
- Tách hàm tính lịch thuần nhận now khỏi thao tác ghi nhận đã phát. Định danh tối thiểu gồm ID reminder, loại hạn, hạn cụ thể, kỳ liên quan và mốc. Với FixedCancelAt dùng chính hạn cố định, không phụ thuộc kỳ gia hạn đã chuyển. Lưu đủ trạng thái qua restart, dọn mốc vô hiệu có giới hạn. Không đặt lại mốc đã gửi khi chỉ đổi tên, note hay giá.
- Chỉ luồng gửi được quyền đánh dấu. Không gọi TakeNotifications khi xem dashboard. Dùng lại tick 30 giây và luồng wake, không tạo timer riêng cho từng subscription. Phân biệt hệ thống nhận lệnh gửi với người dùng đã nhìn thấy. Nếu lỗi ghi checkpoint, tránh gửi dồn trong phiên, báo lỗi và thử lưu lại.
- Bổ sung dữ liệu theo hướng tương thích ngược. Kiểm tra đọc file cũ, copy, normalize, backup và restore. Không ghi đè dữ liệu thật khi test.

## 3. Phase 7B — Subscription Dashboard

### Quy tắc tính và hành động

- Lấy dữ liệu từ ReminderKind.Subscription và lịch sử theo ID. Không tạo danh sách subscription độc lập. Đưa toàn bộ luồng tạo, chỉnh sửa, trả tiền, tạm dừng và hủy về cùng nguồn.
- Trạng thái Active, Trial, Paused, Cancelled. Tách **tắt thông báo** khỏi **ngừng tính phí**. Dữ liệu Enabled cũ có nghĩa tạm dừng nhắc, không đủ kết luận đã hủy dịch vụ. Không tự biến các gói cũ thành Cancelled. Nếu chưa rõ trạng thái tính phí, ghi rõ cần xác nhận và thể hiện riêng.
- Trial chưa trả tiền không tính vào mức phí đang chạy. Hiện ngày hết thử và phí đầu tiên nếu có, ghi nhãn dự kiến. Hủy hoặc ngừng tính phí loại khỏi dự báo kể từ ngày hiệu lực, giữ History. Không xóa lịch sử khi người dùng chỉ muốn ngừng theo dõi.
- **Monthly / Yearly** là chi phí quy đổi theo chu kỳ đang hoạt động. Giá P mỗi N tháng cho P/N mỗi tháng và 12P/N mỗi năm. Giá P mỗi N năm cho P/N mỗi năm. Đề xuất chu kỳ tuần và ngày dùng 52 tuần hoặc 365 ngày/năm, ghi “estimated”. Khoản một lần không vào tổng định kỳ. Tính decimal, chỉ làm tròn ở bước hiển thị.
- **Due in the next 30 days** cộng các kỳ thực sự rơi vào [00:00 hôm nay, 00:00 ngày thứ 30), gồm hôm nay và 29 ngày kế. Dùng ngày gia hạn gốc, không cộng hạn hủy hoặc kỳ đã trả. Đưa nợ trước hôm nay vào Overdue riêng. Nếu một gói đến hạn nhiều lần, tính từng kỳ một lần.
- **History** lấy các khoản đánh dấu đã thanh toán theo CompletedAt, lưu giá và tiền tệ tại thời điểm đó. Đổi giá không tính lại các lần đã trả. Phân biệt dự kiến với khoản người dùng xác nhận. Không suy diễn giao dịch ngân hàng.
- Tách tổng, biểu đồ, lịch sử theo currency. Không cộng VND với USD. Khoản chưa nhập giá hiển thị “Amount missing” và số gói thiếu giá, không coi là miễn phí. Dòng Upcoming cho biết số tiền, Renew / Cancel by, thời điểm và thao tác Edit / Mark paid. Khi trả tiền sớm vẫn giữ ngày neo chu kỳ gốc.

### Bộ số mẫu bắt buộc

Tại 15/12/2026, tạo bốn gói Active, chưa thanh toán kỳ tới.

| Gói | Giá mỗi kỳ | Kỳ kế tiếp |
|---|---:|---|
| Studio | 300.000 VND mỗi tháng | 20/12/2026 |
| Storage | 1.200.000 VND mỗi năm | 25/12/2026 |
| Tools | 900.000 VND mỗi 3 tháng | 15/02/2027 |
| Audio | 10 USD mỗi tháng | 22/12/2026 |

Kết quả VND phải là **700.000/tháng**, **8.400.000/năm**, **1.500.000 trong 30 ngày**. USD riêng tương ứng **10, 120, 10**. Đặt hạn hủy Studio ngày 18/12 không thay tổng. Xác nhận trả Storage ngày 16/12 thì khoản VND sắp trả còn 300.000, lịch sử tháng 12 thêm 1.200.000, mức phí định kỳ không đổi.

## 4. Nghiệm thu trước khi giao

1. Hai ca lỗi QA Phase 6 được chuyển thành test hồi quy thật cho More options. Chạy lại 4 suite chuẩn trong 03-Runbook.md và bổ sung test cho Phase 7. Test logic dùng đồng hồ giả lập, không đổi đồng hồ Windows.
2. Kiểm đúng các ngày báo, mốc bị bỏ lỡ, Snooze, tắt app, khởi động lại sau từng mốc, đổi giờ, đổi ghi chú, đổi kỳ, 31/01 → 28/02 → 31/03, 29/02, hạn hủy cố định qua nhiều lần Paid, mốc hủy cùng ngày gia hạn. Đọc Today hay Dashboard nhiều lần không tiêu thụ thông báo.
3. Kiểm đủ kết quả bộ số mẫu, trả trước, giá thiếu, đổi giá, trial, tạm dừng, hủy, khoản một lần, nhiều tiền tệ, đầu và cuối khoảng 30 ngày. Lịch sử không mất khi mở lại hoặc restore ZIP.
4. Kiểm 420 × 440, chín tab, chữ tiếng Việt dài, theme, bàn phím, Stop alarm, phím Quick Add giả lập và không giật cửa sổ. Test UI trên desktop ẩn, dữ liệu tạm và thông báo im lặng.
5. Gửi hình WPF thực tế cho Art Director độc lập xem theo concept, sửa và tái duyệt nếu có thay đổi. Nếu môi trường không có reviewer, ghi rõ và giao ảnh để duyệt. Báo từng phần PASS, FAIL, chưa xác minh, đường dẫn ảnh, cách phục hồi và trạng thái cài đặt.

## 5. Lựa chọn triển khai

Ưu tiên mở rộng ReminderSchedule và dùng các thanh WPF đơn giản để giữ cùng nguồn dữ liệu với Today, giảm chi phí đóng gói và bảo trì. Đã đối chiếu [Quartz.NET](https://github.com/quartznet/quartznet) ([NuGet](https://www.nuget.org/packages/Quartz/), Apache-2.0) cho lập lịch job và [LiveCharts2](https://github.com/Live-Charts/LiveCharts2) ([NuGet WPF](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.WPF), MIT) cho biểu đồ tương tác. Hai dự án hữu ích khi có nhiều job độc lập hoặc biểu đồ tương tác phức tạp. Phạm vi này chỉ cần lịch đã có và vài thanh tỷ lệ. Không thêm package hoặc dịch vụ mới. Nếu cần đổi quyết định, trước tiên báo lý do, tình trạng bảo trì, rủi ro bảo mật và dependency cần đưa vào.
