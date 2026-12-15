# Dayframe · Phase 8 · Habit Tracker

**Concept đã được chủ dự án duyệt ngày 15/12/2026.** Khi nhận [yêu cầu triển khai](09-Prompt-Hoplite.md), Hoplite có thể bắt đầu trên nhánh riêng từ bản mới nhất của main.

- Repo https://github.com/phatfineart-lab/Dayframe · Mốc mã nguồn trước khi bàn giao `58a13e74ad00f2233d46ce217b0e413776a01d5d` trên `main`. Đọc `HANDOFF.md` và `docs/handoff/03-Runbook.md` từ checkout hiện tại.
- [Prototype tương tác](concepts/phase8/Habit-Tracker.html) chạy offline. [Luồng chính](concepts/phase8/overview.png) và [các trạng thái phụ](concepts/phase8/progress.png) là chuẩn bố cục đã duyệt. [Ảnh định hướng](concepts/phase8/Habit-detail-art.png) tham khảo màu và phân cấp. Khi có chênh lệch, lấy bản 420 × 440 và các quy tắc trong brief làm chuẩn.
- UI tiếng Anh, báo cáo cho chủ dự án bằng tiếng Việt. Dữ liệu minh họa trong prototype là dữ liệu giả. Các nút điều khiển cửa sổ, thanh bên và biểu tượng chỉnh sửa trong hình chỉ minh họa phần đã có.

## 1. Người dùng cần thấy gì?

Ngay tại Daily, người dùng biết hôm nay hoàn thành bao nhiêu thói quen, chuỗi nào đang duy trì và ngày nào còn thiếu. Họ có thể theo dõi cả “15-minute workout” với mục tiêu 1 và “Create accounts” với mục tiêu 2. Tên, thứ tự, tiến độ và mục tiêu lấy trực tiếp từ Daily Tasks. Không phải nhập lại hay đánh dấu hai lần.

## 2. Luồng đã duyệt

![Thống kê bảy ngày, biểu đồ tháng và lịch chi tiết](concepts/phase8/overview.png)

| Màn hình | Hành vi |
|---|---|
| Daily → Checklist | Mặc định khi vào Daily. Giữ nguyên + Add, kéo thả, sửa, xóa, checkbox, +1 và tổng hôm nay. Thêm lựa chọn Checklist / Habits đúng vị trí chuyển chế độ của Phase 7. |
| Daily → Habits | Vòng tiến độ hiển thị số thói quen đạt mục tiêu trên số thói quen đang theo dõi. Bên dưới là 7 ngày liên tiếp kết thúc hôm nay, từ trái qua phải. Cột cuối đánh dấu hôm nay. Mỗi hàng có tên, chuỗi hiện tại, tiến độ nếu mục tiêu lớn hơn 1 và 7 trạng thái. Bấm Check in trở về Checklist. |
| Month | Biểu đồ thanh ngang so sánh từng thói quen trong tháng đang chọn. Mỗi dòng ghi số ngày hoàn thành / số ngày được tính và phần trăm. Giữ thứ tự Daily. Mũi tên đổi tháng, bấm tên tháng trở về tháng hiện tại. Last 7 days quay lại bảng tuần. |
| Chi tiết | Bấm vào hàng từ bảng tuần hoặc biểu đồ. Hiện Streak, Best và kết quả tháng. Lịch bắt đầu thứ Hai, tự vừa 4–6 hàng. Bấm ngày để xem ngày và kết quả, ví dụ Partial · 2/3. Bấm ‹ Habits trở về đúng màn hình, tháng và vị trí cuộn trước đó. |

![Checklist, mục tiêu nhiều lần và tháng sáu hàng](concepts/phase8/progress.png)

**Chi tiết tương tác**

- Bảng tuần biểu diễn 7 ngày gần nhất kể cả lúc giao tháng hoặc năm. Hiển thị đủ ngày tháng trong tooltip và tên trợ năng. Lịch tháng cho phép đi lùi tới tháng bắt đầu theo dõi, khóa tháng tương lai. Khi mở tháng cũ, ô thứ ba ghi tên tháng được chọn. Streak và Best vẫn tính tới hôm nay, có tooltip giải thích.
- Done là hình tròn đặc, Partial là nửa hình tròn, Missed là vòng rỗng và Not yet là vòng nét đứt. Đánh dấu hôm nay và ngày đang chọn riêng biệt. Trước ngày bắt đầu dùng dấu gạch hoặc ô mờ có nhãn “Not tracked”. Ngày tương lai chỉ hiện số mờ. Không suy luận kết quả từ màu sắc đơn lẻ.
- Chỉ Checklist và Today thay đổi tiến độ. Lịch xem lại ở chế độ chỉ đọc. Mỗi ngày thể hiện số đạt/mục tiêu của chính ngày ấy. Không có sửa bù, mục tiêu theo thứ trong tuần, streak freeze, phần thưởng, thêm thông báo hay thay đổi Pomodoro trong Phase 8.
- Daily rỗng hiển thị “Add a daily task to start tracking.” và nút mở form Daily có sẵn. Ngày đầu có dữ liệu chỉ tính một ngày. Không có mẫu số thì hiện “—”. Không vẽ 0% cho ngày chưa theo dõi.
- Giữ 9 tab, kích thước, vị trí, trạng thái pin, hành vi thu về tray và phím tắt hiện có. Ở 420 × 440 DIP, mật độ mặc định phải thấy 6 hàng Habits và 6 thanh Month cùng tiêu đề, không cuộn ngang. Danh sách dài cuộn dọc bên trong, giữ tiêu đề. Lịch 6 hàng phải thấy cả kết quả ngày đã chọn. Dùng style, accent, độ trong suốt và reduced motion của Dayframe. Hỗ trợ bàn phím, focus rõ, tên dài có ellipsis và tooltip, chữ Việt có dấu, DPI 100/125/150%.

## 3. Quy tắc tính

| Trường hợp | Kết quả |
|---|---|
| Count đạt Target | Done, đóng góp tối đa một ngày vào chuỗi dù tích nhiều lần. |
| 0 < Count < Target | Partial, giữ số thực. Không cộng một phần ngày vào tỷ lệ. Hết ngày vẫn thiếu thì ngắt chuỗi. |
| Hôm nay chưa đủ | Chưa cộng ngày hôm nay, giữ chuỗi kết thúc hôm qua tới hết hôm nay. Bỏ tích phải tính lại ngay cả Streak và Best. |
| Quá ngày mà Count bằng 0 | Missed, ngắt chuỗi. Kể từ khi bắt đầu theo dõi, ngày bỏ trống do app tắt cũng tính là chưa hoàn thành. |
| Streak / Best | Đếm số ngày lịch địa phương liên tiếp đã đạt, xuyên tháng, năm và năm nhuận. Best lấy chuỗi dài nhất trong toàn lịch sử tới hôm nay. |
| Tỷ lệ tháng | Mỗi thói quen có mẫu số riêng. Từ ngày muộn hơn giữa đầu tháng và ngày bắt đầu theo dõi tới ngày sớm hơn giữa cuối tháng và hôm nay, gồm hai đầu. Chỉ Done vào tử số. Làm tròn đến phần trăm nguyên gần nhất, 0,5 làm tròn lên. |
| Đổi tên, đổi mục tiêu, đổi thứ tự | Giữ cùng ID. Sửa mục tiêu áp dụng từ hôm nay, giữ quy tắc giới hạn Count hiện có. Mục tiêu và kết quả ngày trước không đổi. Hai thói quen trùng tên vẫn tách biệt. |
| Xóa | Giữ thao tác xóa hiện có. Nếu có lịch sử, cảnh báo rõ xóa cả lịch sử của riêng thói quen đó. Cancel và lỗi lưu phải giữ nguyên. Tạo lại cùng tên dùng ID mới. |

**Ví dụ nghiệm thu.** Cố định đồng hồ tại 15/12/2026. Workout đạt các ngày 1, 2, 4, 6 và 8–15/12. Trước đó có chuỗi 12 ngày trong tháng 11. Kỳ vọng Streak 8, Best 12, tháng 12 đạt 12/15 = 80%. Drink water đã đạt 10–14/12, hôm nay 2/3 nên vẫn giữ 5 ngày. Bấm +1 chuyển thành 3/3 và chuỗi 6. Bỏ tích trong hôm nay trở về chuỗi 5. Thói quen bắt đầu 12/12, đạt 3 ngày, phải hiện 3/4 = 75%.

## 4. Lưu trữ và tương thích

1. Theo dõi mọi phần tử của `AppState.DailyTasks`. `OneTimeTasks` dùng chung kiểu `ChecklistTask` nhưng không tham gia. Dùng ID ổn định và ngày địa phương dạng date-only. Mỗi cặp ID/ngày có tối đa một kết quả. Lưu Count và Target của ngày cùng mốc bắt đầu theo dõi. Có thể suy ra ngày trống, không cần tạo hàng nghìn bản ghi khi mở lại sau thời gian dài.
2. Giữ `Count` và `ProgressDate` hiện có làm nguồn tiến độ hôm nay cho Checklist và Today. Chỉ dùng một luồng cập nhật cho thao tác trực tiếp, Today, Quick Add và rollover. Tính tổng và chuỗi bằng truy vấn chỉ đọc. Không ghi file khi chỉ xem lịch, chuyển tháng hoặc render.
3. **Trước khi reset**, bảo toàn kết quả ngày cũ đúng một lần. Kiểm tra `ChecklistTask.Normalize(day)` ở `MainWindow.Daily.cs`, `LibraryStore.ReadState / Normalize / ImportBackup`, `MainWindow.Today.cs`, `MainWindow.Workspace.cs` và timer trong `MainWindow.xaml.cs`. Xử lý mở lại, tray, sleep/resume, qua đêm, đổi ngày hệ thống. Dùng ngày lịch địa phương, không chia số giờ cho 24. Nếu đồng hồ lùi, không xóa kết quả đã lưu ở ngày sau hoặc nhân đôi ngày hiện tại.
4. Dữ liệu Phase 7 chỉ giữ tiến độ của một ngày. Khi nâng cấp, bảo toàn lần ghi có ngày hợp lệ gần nhất nếu thực sự có trong JSON, gồm ngày hôm nay hoặc một ngày trước. Không suy ngược lịch sử, không biến thời gian trước lần theo dõi đầu tiên thành Missed. Với thư viện cũ có mốc trước hôm nay, giữ riêng kết quả chứng minh được và bắt đầu chuỗi ngày theo dõi liên tục từ hôm nay. Khoảng trống trước nâng cấp là Not tracked. Ngày không xác định hoặc ở tương lai không được tạo thành tích giả.
5. Lưu qua `LibraryStore` hiện tại ngay sau thao tác. Nếu ghi lỗi, hoàn tác đồng bộ ngày, Count, Target, lịch sử, thứ tự và biểu đồ. Không báo thành công giả. Lặp lại thao tác phải an toàn. Không ghi đè thư viện hỏng bằng dữ liệu rỗng.
6. Giữ cơ chế backup/restore hiện tại. `MainWindow.RestoreBackup` đang bỏ qua Daily trùng ID. Bổ sung hợp nhất lịch sử theo ID/ngày, ưu tiên bản đang có nếu xung đột, thêm ngày còn thiếu và giữ nguyên thứ tự. Với ngày thuộc giai đoạn đã theo dõi, kết quả 0 hoặc đã bỏ tích cũng là dữ liệu hợp lệ. Import hai lần không cộng dồn. Không sửa dữ liệu không liên quan.

## 5. Kiểm thử và bàn giao

- Tách logic thuần dễ kiểm thử với ngày tham chiếu truyền vào. Thêm test hồi quy cho mọi quy tắc ở mục 3 và 4. Bao gồm 31/12 → 01/01, 29/02, 23 giờ 59 → 0 giờ, tháng bắt đầu giữa tuần, bỏ lỡ 3 ngày, cùng ngày mở lại, đổi mục tiêu, checkbox và +1 qua hai màn hình, lỗi ghi, restore lặp lại, dữ liệu cũ và one-time task.
- Windows .NET 8, chạy theo [runbook](03-Runbook.md). Build Release và chạy DayframeSmoke mặc định, `--visual`, `--gallery`, `--timer-alarm`. Chỉ dùng desktop riêng, dữ liệu thử, tắt âm thanh và hotkey thật. Nếu không có Windows, chạy phần khả dụng và ghi rõ phần WPF còn chờ.
- Xuất ảnh thực tế cho Checklist, tuần, biểu đồ, lịch Workout, 2/3, tháng 6 hàng, trạng thái rỗng và tên dài. Chụp cùng dữ liệu, kích thước và DPI với concept khi so sánh. Không đưa dữ liệu thật, log có đường dẫn cá nhân, API key, backup hoặc binary vào Git.
- Trả nhánh làm việc, SHA từng commit, kết quả kiểm thử, ảnh trước/sau, khác biệt với concept và rủi ro còn lại. Không tự merge, cài bản mới hoặc sửa dữ liệu thật. Việc gửi thay đổi lên remote cần đúng quyền được chủ dự án giao.
