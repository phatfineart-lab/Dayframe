# Phase 7 · Bằng chứng trên Windows của 75ccd2c

[Báo cáo và cách tái hiện](../../05-QA-Phase7.md) · [Nhiệm vụ tiếp theo](../../06-Prompt-Phase7.md) · [Mã tính toán độc lập](Probe.md)

Các ảnh dùng dữ liệu giả lập. Đường dẫn máy đã được thay bằng ký hiệu `<QA>` trong kết quả bên dưới.

## Ảnh WPF

| Trạng thái | Ảnh |
|---|---|
| Thẻ sau khi xác nhận hủy | [after-cancel.png](after-cancel.png) |
| Gói mới sau khi tạm dừng nhắc | [after-pause.png](after-pause.png) |
| Quick Add giữ bản nháp khi ghi lỗi | [phase6-quickadd-kept.png](phase6-quickadd-kept.png) |
| Editor và các mốc nhắc | [phase7-editor-alerts.png](phase7-editor-alerts.png) |
| Xem trước cảnh báo sau khi cuộn | [phase7-preview-extra.png](phase7-preview-extra.png) |
| Danh sách nhắc | [phase7-reminders.png](phase7-reminders.png) |
| Xác nhận hủy | [phase7-subscriptions-cancel.png](phase7-subscriptions-cancel.png) |
| Danh sách trống | [phase7-subscriptions-empty.png](phase7-subscriptions-empty.png) |
| Lịch sử thanh toán | [phase7-subscriptions-history.png](phase7-subscriptions-history.png) |
| Đánh dấu đã trả | [phase7-subscriptions-mark-paid.png](phase7-subscriptions-mark-paid.png) |
| Tổng quan ở cửa sổ cao | [phase7-subscriptions-overview-tall.png](phase7-subscriptions-overview-tall.png) |
| Tổng quan 420 × 440 DIP | [phase7-subscriptions-overview.png](phase7-subscriptions-overview.png) |
| Các kỳ sắp tới | [phase7-subscriptions-upcoming.png](phase7-subscriptions-upcoming.png) |

## Bộ kiểm thử gốc

Build Release bằng .NET 8 với tùy chọn `-p:NuGetAudit=false`. Visual dừng ở lỗi Quick Add. Mỗi bộ được chạy riêng.

### results

```text
exit default = 0
exit visual = 1
exit gallery = 0
exit timer-alarm = 0
```

### build

```text
  Determining projects to restore...
  Restored <QA>\source\Dayframe\Dayframe.csproj (in 62 ms).
  Restored <QA>\source\DayframeSmoke\DayframeSmoke.csproj (in 68 ms).
  Dayframe -> <QA>\source\Dayframe\bin\Release\net8.0-windows\Dayframe.dll
  DayframeSmoke -> <QA>\source\DayframeSmoke\bin\Release\net8.0-windows\DayframeSmoke.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:05.73
```

### default

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Recovery: locked save, decline, corrupt/missing primary, rolling/daily fallback, no viable copy, cancellation and restart passed.
Phase 6 logic: Today progress, overnight/midnight boundaries, reminders 7d/cancel/month-end/purity, StartPage, and shortcut validation passed.
Phase 7A logic: alert moments, catch-up, snooze, overdue, month-end/leap, fixed cancel, merge, read-only views, pause/billing, Classic and persistence passed.
Phase 7B logic: sample totals, cancel-by, early payment, history, price change, missing amount, trial, cancel/pause, legacy, one-time, weekly, window edges and top shares passed.
Timer alarm logic: 180-second boundary, shared deadline, dismissal, re-arm, audio failure, background timeout and disposal passed.
Timer logic: running/paused/completed restart, deadline deduplication, phase/round recovery, long absence and legacy defaults passed.
Music queue: next, previous, repeat off/all/one, shuffle and removal passed.
Lyrics sources: LRC offsets/repeats, encrypted connection, loopback multipart upload and transcript passed.
Timer restart UI: separate processes preserved active deadlines, paused remaining time, long-rest round, immediate saves and overdue checkpoints.
Reminder logic: recurrence, leap years, cancellation, mileage, snooze, restart deduplication, backlog, history, legacy data and backup passed.
ShowInTaskbar before Loaded: False
Compact layout: identical geometry on all nine tabs, shared resizing and saved size passed at three image sizes.
ShowInTaskbar after Loaded: False; tray present: True
Photo loaded: True; animated scale: 1.025003
Animated property: True
Reminder tiles: two-column layout, click-to-edit and immediate persistence for completion, reopen, pause/resume and snooze passed.
Reminder UI: tab routing, compact layout, calendar, validation, create/edit, oil log and image alert passed.
Background work: idle clock off, active deadlines on, stopped after removal, page changes coalesced.
Windows notification shown event: False
Pinned window recovery and unpin, isolated library, headless import and errors, photo recovery, backup round-trip, quote editor, photo motion, tray, parallel timers, Pomodoro presets, persistence, and side panel checks passed.
```

### gallery

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Gallery passed: six tiles at 420x440, crop, cancellation, persistence, albums, order, duration, cut, crossfade, backup and quotes.
Visual review captures saved to <QA>\gallery
```

### timer-alarm

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Timer alarm logic: 180-second boundary, shared deadline, dismissal, re-arm, audio failure, background timeout and disposal passed.
Timer alarm UI: hidden countdown, silent playback callbacks, app-open/page-switch persistence, overlap, accessible dismissal, Pomodoro, accelerated 3-minute auto-stop and close passed.
```

### visual

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Compact layout: identical geometry on all nine tabs, shared resizing and saved size passed at three image sizes.
Task calendar: move, both resize edges, cancel, outside drop, cross-midnight and all-day gestures passed.
Unscheduled tray: listing, expanding and drag-to-schedule passed.
Priority box 108px wide, label "Medium" wants 44.2px and got 44.0px.
Urgent job: name ink sits 0.6px below its own chip top and ends 1.2px above the chip in front.
Ổn định gấp at 56px an hour: name ink sits 0.7px below its own chip top and ends 0.2px above the chip in front.
Calendar zoom: anchored Ctrl+wheel steps, both stops, saved level and priority colours passed.
Task colours passed: pick, cancel, automatic, override, palette cap, removal, restart and High markers on all three surfaces.
Lyrics: sidecar, synced playback, song selection, persistent lyrics, Back and tab navigation passed.
Music page: folder add, duplicate guard, shuffle, repeat cycle, removal and reload passed.
Test connection UI: authenticated metadata request, pending state, success and 401 passed.
Glass opacity passed. Physical screen sampling skipped on private desktop.
Gallery passed: six tiles at 420x440, crop, cancellation, persistence, albums, order, duration, cut, crossfade, backup and quotes.
System.Exception: Phase 6 check failed: More options used the previous date for unparsable date text.
   at VisualReview.Run(String dataDir, String output, Boolean galleryOnly) in <QA>\source\DayframeSmoke\VisualReview.cs:line 296
   at Program.RunSuite(String[] args) in <QA>\source\DayframeSmoke\Program.cs:line 56
   at QuietDesktop.Run(String[] args, Action`1 run) in <QA>\source\DayframeSmoke\QuietDesktop.cs:line 58
```

## Các lần chạy chẩn đoán

Chỉ sửa mã kiểm thử trong bản sao chẩn đoán. Lần đầu chạy riêng các màn hình Phase 7 xác nhận lỗi tràn 4 DIP. Lần kế tiếp ghi nhận lỗi rồi chạy tiếp để chụp ảnh. Với Quick Add, lần đầu ghi lại lỗi ngày và phát hiện callback thiếu thao tác lưu. Lần sau bổ sung thao tác lưu trong bản kiểm tra riêng. Không tính các kết quả này là visual đạt.

### first-panels

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
System.Exception: Phase 7 check failed: Overview overflowed at 420 × 440 (4).
   at VisualReview.Run(String dataDir, String output, Boolean galleryOnly) in <QA>\diagnostics\source\DayframeSmoke\VisualReview.cs:line 296
   at Program.RunSuite(String[] args) in <QA>\diagnostics\source\DayframeSmoke\Program.cs:line 55
   at QuietDesktop.Run(String[] args, Action`1 run) in <QA>\diagnostics\source\DayframeSmoke\QuietDesktop.cs:line 58
```

### extra

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
DIAGNOSTIC CHECK FAILED: Overview overflowed at 420 × 440 (4).
After mark cancelled: Thẻ tín dụng · kỳ tháng 12 | 14 Dec · 09:00 | Overdue | 2,500,000 VND | ⋯ | Mark paid | Audio | 22 Dec · 09:00 | Due in 7 days | 10 USD | ⋯ | Studio | Cancel by 18 Dec | Renews 20 Dec 26 | 300,000 VND | ⋯ | Tools | 15 Feb 27 · 09:00 | Next alert 08 Feb | 900,000 VND | ⋯ | Storage | 25 Dec 27 · 09:00 | Next alert 18 Dec | 1,200,000 VND | ⋯
Quick Add submitted=True
Fresh subscription: BillingStatus=, state=Active
After Pause reminders: Enabled=False, state=NeedsConfirmation
Diagnostic run reached end, see failures above: Reminders/Subscriptions switch at 420 × 440, Overview, Upcoming, Mark paid, History, cancel, backup, Alerts editor, Classic switch and empty state.
Visual review captures saved to <QA>\diagnostics\extra-panels
```

### first-drafts

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Before submit text=45/45/2026, selected=12/17/2026 12:00:00 AM
After submit text=12/17/2026, selected=12/17/2026 12:00:00 AM, banner=Choose a valid due date (1900–2099).
EDITOR opened with 2026-12-17 10:30
bad date: opened=True, text=12/17/2026, banner=
System.Exception: Phase 6 check failed: Failed write closed Quick Add or showed a misleading message.
   at VisualReview.Run(String dataDir, String output, Boolean galleryOnly) in <QA>\diagnostics\source\DayframeSmoke\VisualReview.cs:line 296
   at Program.RunSuite(String[] args) in <QA>\diagnostics\source\DayframeSmoke\Program.cs:line 55
   at QuietDesktop.Run(String[] args, Action`1 run) in <QA>\diagnostics\source\DayframeSmoke\QuietDesktop.cs:line 58
```

### drafts

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Before submit text=45/45/2026, selected=12/17/2026 12:00:00 AM
After submit text=12/17/2026, selected=12/17/2026 12:00:00 AM, banner=Choose a valid due date (1900–2099).
EDITOR opened with 2026-12-17 10:30
bad date: opened=True, text=12/17/2026, banner=
Advanced editor saved=True, error=
Advanced editor saved=True, error=
Advanced editor saved=True, error=
Diagnostic: retry checks reached the end with explicit Save. See date results above.
Visual review captures saved to <QA>\diagnostics\drafts
```

## Kiểm tra tính toán

Mốc giả lập là 11 giờ ngày 15/12/2026. Đây là kết quả của chương trình trong [Probe.md](Probe.md). Chỉ các ca đã phân tích trong báo cáo QA thuộc yêu cầu sửa hiện tại.

### logic-results

```text
Past cancel date: status=Cancellation deadline reached | attention=True | Today=Cancel deadline (14 Dec) · Renews 10 Jan | notification= | upcoming charges=1 | overdue=0 | monthly=100 | calendar=
Already cancelled today: status=Cancelled | attention=False | Today=Cancel deadline (15 Dec) · Renews 20 Dec | notification=Cancel by 15 Dec 09:00 — deadline now | upcoming charges=0 | overdue=0 | monthly=0 | calendar=Cancel by · QA
Cancelled today / renewal yesterday: status=Cancelled | attention=True | Today=Renewal overdue · 14 Dec | notification=Overdue since 14 Dec | upcoming charges=0 | overdue=1 | monthly=0 | calendar=
Phase 6 active: status=In 4 days | attention=False | Today=Renews 19 Dec | notification= | upcoming charges=1 | overdue=0 | monthly=100 | calendar=QA
Phase 6 after Pause reminders: status=Paused | attention=False | Today= | notification= | upcoming charges=0 | overdue=0 | monthly=0 | calendar=
Trial date different from renewal: status=Coming up · reminder active | attention=True | Today=Renews 18 Dec | notification=Renews in 3 days · Fri 18 Dec 09:00 | upcoming charges=0 | overdue=0 | monthly=0 | calendar=QA
Trial after payment: status=In 34 days | attention=False | Today= | notification= | upcoming charges=0 | overdue=0 | monthly=0 | calendar=Completed · QA
70 offsets tick 0: 1 alert(s), 64 log entries
70 offsets tick 1: 0 alert(s), 64 log entries
70 offsets tick 2: 0 alert(s), 64 log entries
70 offsets tick 3: 0 alert(s), 64 log entries
Daily plan, 410 periods past: counted overdue=400 next30=0 due=0
Weekly renewal, cancel 1d before: 4 renewals, 1 cancellations. Calendar contains 5 cancellations.
One-time charge, unknown price: missing=0 rows=1.
Large valid decimal as amount: OverflowException
Snooze today to 15:00 => next alert preview 19 Dec 09:00, at 15:00 dispatch=0
```
