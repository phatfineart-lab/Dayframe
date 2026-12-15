# Dayframe · Review Phase 6 và phương án Phase 7 — chờ duyệt

**15/12/2026.** Base `main` @ `7e2bc8bd6a4499e4f05ecdf0c882a3a61a869ff2` (“Add Phase 6 Today dashboard and Global Quick Add with isolated checks”). Nhánh làm việc riêng, chỉ thêm tài liệu và concept. **Chưa sửa source.** Chờ chủ dự án duyệt mục 7 trước khi code.

Concept: [phase7-concepts.html](concepts/phase7-concepts.html) (mở bằng trình duyệt, có nút 1× / 2× và bật/tắt chú thích) và ảnh kích thước thật không chú thích trong [concepts/png](concepts/png).

## 0. Đã kiểm tra

| Hạng mục | Kết quả |
|---|---|
| Đọc HANDOFF, 00–03, Phase6-Scope, Probe và source theo bảng trong HANDOFF | Xong |
| `dotnet build source/DayframeSmoke/DayframeSmoke.csproj -c Release -p:EnableWindowsTargeting=true` trên Linux, .NET SDK 8.0.428 | PASS, 0 warning, 0 error, không thiếu targeting pack |
| Bốn suite DayframeSmoke, ảnh WPF thật, Art Director | **Chưa chạy** — cần Windows có desktop. Concept là HTML render bằng font thay thế |

## 1. Review Phase 6

| # | Mức | Phát hiện | Vị trí |
|---|---|---|---|
| A | Cao | Ghi đĩa lỗi sau More options làm mất các trường nâng cao ở cả hai đường thử lại | `QuickAddWindow.xaml.cs` 484–520 |
| B | Cao | Giờ sai bị đổi thành 00:00, ngày sai thành ngày mai, khi đi qua More options | `QuickAddWindow.xaml.cs` 419–453, 488 |
| C | Trung bình | DatePicker của WPF trả ô ngày gõ sai về ngày hợp lệ trước đó mà không báo, ở Quick Add và editor. Suy ra từ hành vi chuẩn của DatePicker, **cần xác minh trên Windows** | `ReminderDatePicker`, `_due` |
| D | Thiết kế | Ba nơi tự hiểu lịch: `NeedsAttention`/`Status` (thẻ, Today), `InRange` + `CalendarRenewalStage` (Calendar), `NotificationKey`/`TakeNotifications` (gửi). Hiện khớp nhau vì cùng dùng `LeadDays`, nhưng 7A phải gom về một hàm | `Reminders.cs`, `TodayDashboard.cs` |
| E | Ghi nhận | Chế độ báo hiện tại: một `LastNotificationKey` chứa ngày, nên trong khoảng `LeadDays` app báo **mỗi ngày một lần** tới khi xong, không phải các mốc rời. Đây là chế độ “Classic” phải giữ cho dữ liệu cũ | `Reminders.cs` 125–148 |
| F | Khoảng trống test | Test More options hiện chỉ dựng editor từ draft hợp lệ, không bấm nút thật, nên không bắt được A và B | `Phase6Checks.cs` ~359–365 |

Điểm tốt cần giữ: `TodayBuilder` thuần và đã có test chống ghi; `TakeNotifications` chỉ chạy trong `TickReminders` khi tray hiện; lỗi ghi checkpoint không làm gửi lại trong phiên (`_pendingNotificationSave`); `Occurrence` luôn tính từ neo gốc (31/01 → 28/02 → 31/03, 29/02); editor không xóa checkpoint khi chỉ đổi tên, ghi chú, giá.

## 2. Lỗi A — mất trường nâng cao khi ghi lỗi

**Nguyên nhân.** `editor.Result` chỉ là biến cục bộ trong `MoreOptions_Click`. Editor đã đóng trước khi `TryAddReminder` chạy; khi hàm này trả `false` (504–508), kết quả bị bỏ. “Add reminder” dựng lại draft từ các ô Quick Add qua `BuildReminderDraft` (chỉ tên, ngày, giờ, loại cùng mặc định), còn “More options” tạo draft mới cũng từ các ô đó. Thêm nữa, nếu người dùng đổi tên/ngày/giờ trong editor, Quick Add không cập nhật, nên thử lại trực tiếp sẽ lưu giá trị cũ. Thông báo “Your draft was kept” vì vậy sai.

**Đề xuất (D1).** Quick Add giữ **một bản nháp đầy đủ** `_advancedDraft`:

1. Editor OK → lưu bản sao đầy đủ, đồng bộ tên, ngày, giờ, Type vào Quick Add, rồi gọi `TryAddReminder` đúng một lần.
2. Ghi lỗi → giữ bản nháp, hiện dòng “More options kept”, khóa Type (đổi loại phải vào More options để không âm thầm bỏ trường), banner nói rõ chưa có gì được thêm.
3. “Add reminder” → nếu có bản nháp: sao chép, ghi đè tên/ngày/giờ đã kiểm tra hợp lệ từ Quick Add, ghi. “More options” → mở editor từ chính bản đó.
4. Cancel trong editor giữ bản nháp trước đó, không ghi. Cancel/Esc của Quick Add bỏ tất cả. `_submitting` tiếp tục chặn ghi hai lần.

Phương án khác: truyền hàm ghi vào `ReminderEditorWindow` để editor tự lưu và giữ mở khi lỗi. Vẫn mất dữ liệu nếu người dùng đóng editor sau lỗi, nên vẫn cần bản nháp ở Quick Add. Vì vậy đề xuất cách trên.

**Test hồi quy** (thêm vào `Phase6Checks.Ui`, bấm `MoreOptionsButton` thật bằng `RaiseEvent(ClickEvent)`, thao tác editor qua `Dispatcher` ở `ApplicationIdle` như Probe; chặn ghi bằng thư mục `library.json.tmp` sau khi xác nhận `store.Root` là thư mục tạm):

- A1 Lỗi ghi → Add reminder: đúng 1 bản ghi; đọc lại bằng `store.Load()` và một `MainWindow` mới: Amount 123000, Currency, Notes, 10:30, Repeat/Every, mốc hủy, Notify off, Blink off, Alerts đúng.
- A2 Lỗi ghi → More options: editor hiện đủ trường → Save: đúng 1 bản ghi đủ trường.
- A3 Lỗi ghi → More options → Cancel editor → Cancel Quick Add: 0 bản ghi.
- A4 Trong lúc lỗi: số bản ghi trên đĩa và trong bộ nhớ không đổi, banner đúng; hết lỗi, Submit hai lần liên tiếp chỉ tạo 1.
- A5 Đổi tên trong editor → lỗi ghi → Quick Add hiện tên mới → thử lại lưu tên mới.

## 3. Lỗi B — giờ sai thành nửa đêm

**Nguyên nhân.** Dòng 488 gọi `BuildReminderDraft(requireTitle: false, out _, out _)` và bỏ qua lỗi. Trong hàm, `var time = new TimeOnly(9, 0)` rồi `TryParseClockTime(..., out time)`: khi parse lỗi, tham số `out` ghi đè `time` thành `default` = 00:00. Ngày trống hoặc ngoài 1900–2099 rơi về ngày mai (dòng 439). `ClearError()` xóa cảnh báo; editor mới không có lỗi nào.

**Sửa.** Đổi thành `TryBuildReminderDraft` không trả draft khi ngày/giờ lỗi, bỏ hẳn giá trị dự phòng. More options: lỗi khác ngoài thiếu tên → `ShowError` tại đúng ô, focus ô đó, **không mở editor**. Thiếu tên vẫn được vào editor. Kèm phát hiện C: bắt `DateValidationError` của DatePicker để báo lỗi thay vì quay về ngày cũ.

**Test hồi quy:** B1 “27:81”: Submit false; bấm More options: không có `ReminderEditorWindow` hiện, banner “Enter a time…”, focus ô giờ, chữ vẫn “27:81”, 0 bản ghi. B2 giờ rỗng. B3 ngày trống. B4 ngày gõ sai trong ô DatePicker. B5 “00:00” người dùng nhập và “10:30” đi qua cả hai đường nguyên vẹn, đọc lại từ đĩa đúng giờ. B6 thiếu tên: More options vẫn mở, editor đòi tên.

## 4. Phase 7A — Smart Reminders

### Dữ liệu (chỉ thêm, đọc được file cũ)

| Trường mới trên `ReminderItem` | Ý nghĩa |
|---|---|
| `AlertDays: List<int>?` | `null` = Classic (mọi dữ liệu Phase 6). `[]` = chỉ Due. 1–365, không trùng, sắp giảm dần khi normalize |
| `AlertOnDue: bool` (mặc định true) | Báo đúng hạn, dùng giờ của deadline |
| `AlertTime: string?` | Giờ báo trước “HH:mm”, `null` = 09:00 giờ Windows |
| `RepeatOverdue: bool` | Quá hạn: tối đa một lần mỗi ngày địa phương từ hôm sau, lúc `AlertTime` |
| `AlertLog: List<AlertCheckpoint>` | Sổ mốc đã xử lý, sống qua restart |

`AlertCheckpoint`: `Deadline` (Renewal / CancelBy / CancelBefore / Mileage), `DeadlineAt`, `Period` (OccurrenceIndex; `null` với CancelBy cố định), `Offset` (số ngày trước hạn; 0 = Due; −n = ngày quá hạn thứ n), `State` (Sent / Covered), `At`, `ShownAt?`, `SeenAt?`. Khóa = Id + Deadline + DeadlineAt + Period + Offset. Chỉ giữ mốc của deadline còn hiệu lực, tối đa 64 mục mỗi reminder. `AppState.AlertPresets` lưu preset theo loại. `LeadDays` và `LastNotificationKey` giữ nguyên cho Classic. Đi qua đủ `Copy()`, `Normalize`, daily backup, export/import ZIP và restore gộp theo Id.

### Một hàm lịch thuần

- `ReminderPlanner.Plan(item, now)` không ghi gì, trả về: deadline đang hiệu lực, mốc đủ điều kiện, 3 mốc kế (preview), hạn ưu tiên cho thẻ/Today, stage màu cho Calendar, `NeedsAttention`. Classic có chiến lược riêng tái tạo đúng logic hiện tại.
- `ReminderDispatcher.Take(items, now)` là **nơi duy nhất** ghi `AlertLog` (và `LastNotificationKey` cho Classic), gọi từ `TickReminders` hiện có (tick 30 giây + resume). Today, Overview, Calendar, preview chỉ gọi `Plan`. Không thêm timer cho từng gói.

### Quy tắc

- Ví dụ brief: gia hạn 30/12/2026 15:00, mốc 7·3·1·Due → 23, 27, 29/12 lúc 09:00 và 30/12 lúc 15:00; các ngày khác không gửi.
- Ngủ máy/tắt app: mỗi deadline còn hiệu lực chỉ gửi mốc đủ điều kiện **mới nhất**, mốc cũ hơn ghi Covered. Không gửi dồn.
- Hai deadline trùng lúc (Studio 17/12 09:00: còn 1 ngày tới Cancel by và 3 ngày tới Renew): một thông báo gộp, ghi hai checkpoint.
- Snooze dời thông báo đang hoãn; mốc đến trong lúc snooze gộp vào lần báo lúc hết snooze; mốc sau giữ nguyên.
- Pause reminders, Completed, Billing Paused/Cancelled (từ ngày hiệu lực): không phát; bật lại không phát bù mốc đã qua.
- Mark paid: History + kỳ kế theo neo; CancelBy cố định không dịch; Paid không đổi Billing status; Cancel by không tự chuyển Cancelled.
- Đổi tên/ghi chú/giá không đụng sổ mốc. Đổi ngày/giờ/lặp/mốc: tính lại mốc chưa gửi, không gửi lại khóa đã gửi.
- Lỗi ghi checkpoint: giữ trong bộ nhớ để không gửi lại trong phiên, thử lưu ở tick sau, hiện trạng thái lỗi trong Settings.
- “Hệ thống nhận lệnh” = `At` khi gọi `ShowBalloonTip`; `ShownAt` = sự kiện `BalloonTipShown`; `SeenAt` = bấm balloon hoặc mở reminder.
- Calendar: xanh trước mốc đầu → vàng từ mốc lớn nhất → cam giữa các mốc → cam đậm từ mốc nhỏ nhất → đỏ ngày hạn → đỏ nhấp nháy quá hạn (tĩnh khi Reduce motion). Không vẽ mốc báo trước lên lịch. Today vẫn một dòng mỗi reminder.

## 5. Phase 7B — Subscription Dashboard

**Nguồn:** chỉ `ReminderKind.Subscription` và `History` theo Id. Thêm `BillingStatus` (Active / Trial / Paused / Cancelled), `BillingStatusFrom`, `TrialEndsAt`. Dữ liệu cũ (`null`): `Enabled = true` → Active; `Enabled = false` → **Needs confirmation**, không ghi đè dữ liệu, không tự thành Cancelled (D3).

| Chu kỳ, giá P mỗi N | Monthly | Yearly |
|---|---|---|
| Tháng | P/N | 12P/N |
| Năm | P/(12N) | P/N |
| Tuần (estimated) | 52P/(12N) | 52P/N |
| Ngày (estimated) | 365P/(12N) | 365P/N |
| Một lần | không tính | không tính |

Tính bằng `decimal`, làm tròn khi hiển thị. **Next 30 days** = các kỳ gốc chưa trả rơi vào [00:00 hôm nay, 00:00 hôm nay + 30), tính từng kỳ; nợ trước hôm nay vào **Overdue** riêng; hạn hủy không cộng tiền. Trial không vào mức phí đang chạy, hiện ngày hết thử và phí đầu “projected”. Cancelled/Paused bị loại từ ngày hiệu lực, giữ History. Tách theo tiền tệ ở mọi tổng, biểu đồ, lịch sử. Thiếu giá → “Amount missing” và số gói. History theo `CompletedAt`, lưu giá/tiền tệ lúc trả.

**Bộ số mẫu tại 15/12/2026** (cửa sổ [15/12/2026, 14/01/2027)):

| Gói | Monthly | Yearly | Next 30 days |
|---|---:|---:|---:|
| Studio 300.000 VND/tháng, 20/12 | 300.000 | 3.600.000 | 300.000 |
| Storage 1.200.000 VND/năm, 25/12 | 100.000 | 1.200.000 | 1.200.000 |
| Tools 900.000 VND/3 tháng, 15/02 | 300.000 | 3.600.000 | 0 |
| **VND** | **700.000** | **8.400.000** | **1.500.000** |
| **USD** · Audio 10/tháng, 22/12 | **10** | **120** | **10** |

Hạn hủy Studio 18/12 không đổi tổng. Trả Storage ngày 16/12 (cửa sổ [16/12, 15/01)): 30 ngày VND còn 300.000, History 12/2026 thêm 1.200.000, tháng/năm không đổi, kỳ kế 25/12/2027. Khung “Cancelled” giả định Studio dừng từ 18/12: 400.000 / 4.800.000 / 1.200.000.

## 6. Thứ tự triển khai sau khi duyệt

1. Sửa A, B (và C) + test hồi quy trong `Phase6Checks.Ui`. Chạy lại 4 suite.
2. 7A: dữ liệu, `ReminderPlanner`, `ReminderDispatcher`, test logic đồng hồ giả (mốc, bỏ lỡ, Snooze, restart sau từng mốc, đổi giờ/ghi chú/kỳ, 31/01 → 28/02 → 31/03, 29/02, hủy cố định qua nhiều lần Paid, hủy trùng ngày gia hạn, đọc Today/Dashboard nhiều lần không tiêu thụ thông báo, file cũ/backup/restore).
3. 7A UI: Alerts trong editor, thẻ, gợi ý Quick Add, preset, Calendar/Today qua planner.
4. 7B: tính toán + test bộ số mẫu, trả trước, thiếu giá, đổi giá, trial, tạm dừng, hủy, một lần, nhiều tiền tệ, hai đầu cửa sổ 30 ngày, History qua restart và ZIP.
5. 7B UI + ảnh WPF ở 420 × 440 trên desktop ẩn, chữ Việt dài, theme, bàn phím, Stop alarm, Quick Add giả lập. Không thêm package.

Mỗi bước một commit riêng; không merge `main`, không publish build.

## 7. Quyết định

**Đã duyệt 15/12/2026:** D1, D2, D3 theo đề xuất; D4–D8 theo bảng; D9 push nhánh và mở draft PR, không merge `main`.

| # | Câu hỏi | Đề xuất |
|---|---|---|
| D1 | Cách sửa lỗi A | Quick Add giữ một bản nháp đầy đủ, dùng cho cả hai đường thử lại |
| D2 | Mốc mặc định cho mục mới | 7·3·1·Due lúc 09:00, nhắc quá hạn mỗi ngày, mọi loại; sửa được theo loại |
| D3 | Gói cũ đang Pause reminders | Không vào tổng, hiện riêng “Needs confirmation” kèm số tiền |
| D4 | Biểu đồ | 420 × 440: một thanh xếp chồng Top 3 + Other; cửa sổ cao từ khoảng 600: thanh ngang đầy đủ |
| D5 | Trial trong 30 ngày | Không cộng; dòng riêng “projected” |
| D6 | Mark paid | Ô xác nhận nhỏ, sửa được số tiền và ngày trả |
| D7 | Nơi lưu preset | Link “Save as default for <Type>” trong Alerts |
| D8 | Type khi đang giữ More options | Khóa, đổi trong More options |
| D9 | Push nhánh và mở draft PR | Đã duyệt, không merge `main` |

## 8. Chưa xác minh

Chưa chạy WPF, bốn suite, phím nóng thật, thông báo thật, nhiều màn hình, âm thanh. Không có Art Director độc lập trong môi trường này; ảnh WPF thật sẽ gửi duyệt sau khi chạy trên Windows. Concept dùng Liberation Sans/DejaVu Serif thay Segoe UI/Georgia (rộng hơn), nền lấy từ `Assets/GlassBokeh.png`. Render lại một khung: mở `concepts/phase7-concepts.html?only=<id>&clean` (vd `s-ov`) ở trình duyệt Chromium và chụp phần tử đó.

## 9. Trạng thái triển khai — 15/12/2026

| Phần | Trạng thái |
|---|---|
| Sửa lỗi A, B, C Quick Add + test hồi quy (`Phase6Checks.MoreOptions.cs`, gọi trong `Phase6Checks.Ui`) | Build PASS. Test UI **chưa chạy** (cần Windows) |
| 7A Smart Reminders (`SmartAlerts.cs`, Alerts trong editor, preset, thẻ “Next alert”, Today/Calendar dùng chung lịch) | Build PASS. `Phase7Checks.AlertLogic` **PASS** trên Linux (đồng hồ giả lập) |
| 7B Subscription Dashboard (`Subscriptions.cs`, `ReminderWorkspace.Subscriptions.cs`, Billing status trong editor) | Build PASS. `Phase7Checks.SubscriptionLogic` **PASS** trên Linux, gồm bộ số mẫu |
| UI Phase 7 (`Phase7Ui.cs`, chạy trong suite visual) | **Chưa chạy** (cần Windows) |

Đã chạy: `dotnet build source/DayframeSmoke/DayframeSmoke.csproj -c Release -p:EnableWindowsTargeting=true` (0 warning, 0 error) và test logic 7A/7B qua một harness console tạm ngoài repo tham chiếu `Dayframe.dll`.

Cần chạy trên Windows theo [runbook](03-Runbook.md): bốn suite. Suite mặc định nay gồm `Phase7Checks.AlertLogic` và `SubscriptionLogic`; suite visual gồm test More options và `Phase7Checks.Ui`, xuất thêm `phase6-quickadd-kept.png` và các ảnh `phase7-*.png` (reminders, editor-alerts, subscriptions-overview, -overview-tall, -upcoming, -mark-paid, -history, -cancel, -empty). Gửi các ảnh này cho Art Director so với concept.

Ghi chú hành vi: khóa mốc báo theo ngày của deadline, nên chỉ đổi giờ deadline không phát lại mốc đã gửi; đổi ngày tạo deadline mới và mốc đủ điều kiện mới nhất được báo một lần. Hạn hủy còn hiệu lực đến hết ngày địa phương của nó. Gói đặt Cancelled/Paused ra khỏi tổng tháng/năm ngay khi đặt; các kỳ trước ngày hiệu lực vẫn tính vào 30 ngày.
