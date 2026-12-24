# Dayframe

A small Windows widget for family photos, quotes, focus timers, reminders, tasks and music. Browse the gallery, drag slides into order and frame each photo independently. The local tools fit inside one widget. Google Calendar appears in the widget.

## Development snapshot

Phase 7 adds scheduled alerts and a subscription dashboard to Today and Global Quick Add. See the [handoff](HANDOFF.md) for billing rules and verification results, and the [Windows QA runbook](docs/handoff/03-Runbook.md) for isolated tests.

## Build on Windows

Install the .NET 8 SDK with Windows desktop support. From the repository root, run the following commands in PowerShell.

```powershell
dotnet build source/Dayframe/Dayframe.csproj -c Release
dotnet publish source/Dayframe/Dayframe.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -o dist
```

Launch `dist/Dayframe.exe` on Windows with the .NET 8 Desktop Runtime installed. To use the local import helper, place `Import-DayframePhoto.ps1` next to that executable or run the helper while Dayframe is already running.

## Checks

Run the following from a Windows desktop session. Tests create temporary libraries and an isolated desktop. They do not play sounds, send live notifications or switch your active desktop.

```powershell
dotnet run --project source/DayframeSmoke -c Release --no-launch-profile
dotnet run --project source/DayframeSmoke -c Release --no-launch-profile -- --gallery "$PWD/review/gallery"
dotnet run --project source/DayframeSmoke -c Release --no-launch-profile -- --visual "$PWD/review/ui"
dotnet run --project source/DayframeSmoke -c Release --no-launch-profile -- --calendar "$PWD/review/calendar"
dotnet run --project source/DayframeSmoke -c Release --no-launch-profile -- --timer-alarm "$PWD/review/alarms"
```

## Google Calendar and local planning

Open **Calendar** (Alt+4). The month and four-day views run inside the widget. **Google Tasks** remains a separate web link in Calendar connection settings.

1. In a dedicated Google Cloud project with no billing account, enable only the Google Calendar API, using its Standard tier. Configure Google Auth Platform for personal testing, add your account as a test user and create a Desktop app OAuth client. Download its JSON outside this repository. Never share the file or upload it to an issue.
2. Select **Connect → Choose desktop client JSON**. Sign in with Google in your default browser and return to the widget. External OAuth apps in Testing may require sign-in again after seven days. See [Google OAuth](https://developers.google.com/identity/protocols/oauth2#expiration) and [Calendar permissions](https://developers.google.com/workspace/calendar/api/auth).
3. Choose a date to see its events. Select **+ Event** or click an event to edit. In **4 days**, select a time range or drag a block or either edge, then review and save. The end date displayed for an all-day event is inclusive. Times use this PC's time zone. Recurring edits apply to one instance. Guest, locked and special events are view only.
4. This version requests calendar.events.owned and uses the primary calendar only. The widget refreshes while visible every five minutes or on demand. A stale edit is refused if the remote version changed. Google handles phone sync for the same account. No local tasks are uploaded.
5. Credentials are protected for the current Windows user, outside the repo and exported backups. The downloaded JSON is a separate file. **Account → Forget connection on this PC** clears the widget connection. To revoke access on Google, remove the app from [Google Account connections](https://myaccount.google.com/connections).

Under **Calendar → Local**, choose **Calendar** for reminder dates, activity logs and monthly stats or **Tasks** for the list, archive and four-day planner. Use the back button or Alt+4 to return. Today, Quick Add and the task transition banner use local records. Local items stay on the PC.

## Using the widget

- Use **+ Add photos** to import JPG, PNG, BMP, GIF, or TIFF images. You can also drop image files onto the widget. Quote images work like any other image.
- Open **Library** to manage photos, quotes and albums in the widget. Set the default slide interval in **Settings → Photos**. It starts at one minute.
- Move the pointer away to leave only the photo or quote visible. Hover over the widget to reveal the controls and a subtle border. Photos have a gentle pan and zoom motion.
- Use the arrows to change slides and the center button to pause or resume. **PIN** toggles always-on-top. Drag the revealed header to move the widget; drag its lower-right corner to resize it. The image filename is never shown on the widget.
- When PIN is on, Dayframe stays above ordinary windows and restores its Windows topmost state if it is lost. Other apps that are also set to stay on top can still appear above it.
- **Today** summarizes scheduled tasks, daily progress and upcoming reminders. Check off daily items or open the original record directly.
- **Daily → Habits** shows the last seven days and a monthly comparison for your existing checklist. Select a row to inspect a date, streak and personal best. Check in on Checklist or Today. An unfinished day today keeps yesterday’s streak until midnight. Changing a goal doesn’t rewrite past days; deleting the task also removes its history.
- **Quick Add** opens from Today, the tray or **Ctrl+Alt+Space** while Dayframe is running. Enter a Task, Reminder or Daily item. Change or disable the shortcut in Settings → Productivity.
- Use the left tabs to switch between **Today**, **Image**, **Music**, **Focus**, **Reminder**, **Calendar**, **Daily**, and **Settings** inside the widget. All eight tabs share the same saved window size, down to 420 × 440. Timers and music continue running across tabs. The tabs stay reachable in Image mode: moving the pointer to the left edge brings them back immediately, however quickly you move.
- With the widget active, use **Alt+1** Image, **Alt+2** Focus, **Alt+3** Reminder, **Alt+4** Calendar, **Alt+5** Daily, **Alt+6** Settings, **Alt+7** Local tasks, **Alt+8** Music, **Alt+9** Today, **F** to toggle Focus, **Esc** to return to Image, or **L** to open the library. When focus is on the image rather than a control, **Left/Right** change slides and **Space** pauses or resumes. Focus outlines and field-level error messages help with keyboard use.
- **Music** plays your own files. Choose **+ Folder** to add everything in a folder and the folders inside it, **+ Files** for single tracks, or drop music onto the widget from anywhere. Click a track to play it; use previous, play/pause, next, the seek bar and the volume slider. **Shuffle** reorders what comes after the track playing, and **Repeat** cycles off → all → one track. Playback continues on other tabs and while Dayframe is hidden in the notification area, and never starts by itself when Dayframe launches. Music files are played where they already are and are never copied into the library, so a file you move or delete is marked **File not found** and skipped.
- In **Calendar → Local → Tasks**, select **4-day view** for the planner. A task saved without a date or time waits in the **unscheduled** bar at the bottom: open it and drag a task onto a day to give it a time, or onto the all-day row to make it an all-day task. Click a task there to edit it instead.
- **Ctrl+scroll** over the four-day grid zooms it, from a compressed day to a stretched hour, holding the time under the pointer still. The level is remembered. How much of the day you can see at once also depends on how tall the widget is.
- In a task editor, choose **Colour** to pick one of ten presets or **+** to mix up to ten custom colours. **Remove** deletes a saved swatch. Tasks that already use that colour keep it. Choose **Automatic** to use the calendar default or the **Colour tasks by priority** setting. Choose **Save** to apply your choice to the task. High-priority tasks carry a red caret and pulsing outline on the calendar. With Windows animations off, the outline stays steady.
- In **Focus**, click 5m, 10m, 15m, 30m or 60m to start a new timer. **+ Timer** opens a form for 1–999 minutes and an optional name. In the form the shortcuts fill the duration. Choose **Start** to confirm. Each row has independent play/pause, reset and remove controls. Timers and Pomodoro keep their deadlines or paused state across restarts.
- In **Reminder**, use the magnifier or **Ctrl+F** to search and **Esc** to clear. The Attention badge counts reminders requiring action. Use **Mark paid** or **Submitted** on an actionable card, or the menu for history and other actions.
- In the four-day **Tasks** calendar, **+2** means two other tasks overlap the displayed one. Open the badge to edit a task or choose **Show separately** to drag and resize individual blocks. Choose **Group** to collapse them again.
- **Pomodoro** defaults to 25 minutes of focus, 5 minute short rests, and a 15 minute long rest after every fourth focus round. Edit all three lengths and choose **Apply lengths** to start a fresh focus round. Enter a name and choose **Save preset** to keep those lengths for later. Selecting a preset loads it and starts a fresh focus round; **Delete** removes a selected preset when another remains. Pomodoro starts each next phase automatically and shows a notification when phases change. Timers keep running while another tab is selected or the widget is in the notification area.
- Countdown and Pomodoro progress saves automatically when you start, pause, reset, skip or change a phase. After an exit, restart or sleep, running clocks include the elapsed time; paused clocks keep their exact remaining time. Pomodoro preserves its phase and round and catches up to the current phase. Timers that expired while closed report completion once when Dayframe reopens. Notifications require Dayframe to be running. Libraries from older versions without runtime state start ready on their first upgraded launch.
- To launch Dayframe when you sign in, enable **Settings → General → Start with Windows**. This setting applies only to your Windows account and is off until you enable it.
- The **−** and **×** controls hide Dayframe to the Windows notification area. Double-click its icon to restore the widget, or right-click the icon for Show/Hide, Next image, Pause/Resume, Timer & Pomodoro, Library, and Exit. Windows decides whether a notification icon appears directly on the taskbar or in its overflow menu.
- Use **Settings → Appearance** to turn animations off. When enabled, Dayframe follows Windows' animation setting. When client-area animations are disabled, the photo pan/zoom and panel/hover fades are disabled too.
- The library and settings are saved locally in `%LOCALAPPDATA%\Dayframe`. Imported photos are copied there, so moving or deleting the originals will not break the widget. Removing a photo from Dayframe removes its copy, not the original.
- Dayframe saves edits locally. Slider and window changes save after a brief pause. Settings shows the current save status. Dayframe also keeps a daily copy of its settings in `%LOCALAPPDATA%\Dayframe\Backups` (up to 14 dated copies). If a photo is still in the library folder but missing from the list, Dayframe adds it back on launch.
- To add an image without using the mouse, run `pwsh -NoProfile -File ".\Import-DayframePhoto.ps1" -Path "C:\path\to\image.png"`. The command starts Dayframe if needed, asks the running app to import the image, and returns a success response only after the library has been saved. If it reports a timeout after sending the request, check the library before retrying.
- In **Settings → Data & Backup**, choose **Create backup…** to save all photos and settings to one `.zip` file. **Restore backup…** adds the photos, quotes, timers, presets, and missing reminders from a backup and applies its settings. It never removes anything already in your library.
- Only one copy of Dayframe runs at a time. Launching it again brings the existing widget forward.

This portable build targets 64-bit Windows and uses the .NET 8 Desktop Runtime, available from Microsoft. The widget works offline. Online lyrics and optional transcription services require a network connection.

## Photo gallery

Choose **Image → Library** or press **L**. The slideshow pauses while the gallery is open. Use the arrow at the top left or **Esc** to go back.

- Choose **+ Add** for photos, a text quote or a new album. Use **Move to** to assign the selected slide to an album. **All** contains every slide. Deleting a custom album keeps its slides in **All**.
- Select an album to browse it. Choose **••• → Play this album** to restrict playback to that album, or **All → ••• → Play all** to resume the full library. This choice persists across restarts.
- Drag a thumbnail to the insertion line. **Ctrl+Left** and **Ctrl+Right** move the focused slide one place. Reordering an album keeps unrelated slides in place.
- Double-click a thumbnail or choose **Edit photo**. Drag to position it, scroll or use the slider to zoom and select **Save**. The crop follows the frame aspect ratio. The reset arrow restores the default framing. Manually framed photos stay still so the edges remain as composed.
- Choose a duration for each slide or leave **Default** to follow Settings. Choose **Crossfade** for a short blend into that slide or **Cut** for an immediate switch. Disabling animations in Windows or Dayframe disables fades.
- Choose **••• → Remove from library** to remove a slide after confirmation. The original imported file stays untouched.
- Online lyric lookup uses the song title and artist. Transcription with an API sends the selected audio after confirmation. Offline transcription requires an existing compatible Whisper model and an FFmpeg build with the Whisper filter.

## Reminder and calendar

Track subscriptions, oil changes, credit card payments, invoice deadlines, birthdays, anniversaries, ceremonies and bills. Each reminder can repeat, notify in advance, show a red indicator, snooze and retain completion history. The local calendar marks due dates and cancellation deadlines.

Reminders appear as compact two-column tiles. Click a tile to view or edit all its details; use **⋯** for Done/Mark paid, snooze, edit, pause/resume, history and delete. Long labels show their full text on hover. The editor saves when you choose **Save**; completion, snooze, delete and other changes save immediately to `library.json`, using a temporary file followed by replacement. Notifications also save their checkpoint so reopening does not repeat the same alert. Closing the app is not required to save reminder changes.

Keep Dayframe running (including in the tray) for alerts. Mileage is updated manually. Reminder data is included in local saves and backups.

New reminders alert at separate moments: by default 7, 3 and 1 days before at 09:00, then at the deadline's own time, and once a day while overdue. Open **Alerts** in the editor to add or remove days (1–365), change the advance time, and preview the next three alerts. **Save as default for <type>** applies to new reminders only. Reminders created before this version keep their original daily alerts until you choose to switch. If Dayframe was closed or asleep, it sends only the newest missed alert for each deadline.

In **Reminder**, switch to **Subscriptions** for monthly and yearly cost, the amount due in the next 30 days, upcoming renewals and cancellation deadlines, and confirmed payments. Totals are kept separate per currency. **Mark paid** records the amount you paid; **Mark cancelled** stops counting a plan from the date you choose and keeps its history. Pausing reminders never marks a plan cancelled.

## Settings

Choose the gear in the left rail or press **Alt+6**. The back arrow or **Esc** returns to the six groups.

- **General** controls Windows startup, the start page (last used by default) and keeping Dayframe on top.
- **Appearance** sets local calendar transparency (0–85%), animations and five accent colours. Compact is the default. Comfortable adds space to countdown rows, reminders and task lists without resizing the widget. Reminder warnings and task priority colours keep their meanings.
- **Photos** sets the rotation interval and crop mode and opens the library.
- **Productivity** controls the Global Quick Add shortcut, task priority colours and Pomodoro durations and presets.
- **Music & Lyrics** provides volume and the API connection editor and test.
- **Data & Backup** creates and restores a library ZIP. Restore merges items and applies preferences. Keep backups private.

## Pastel glass interface

Dayframe uses a blue/lavender glass theme with a configurable accent and a soft bokeh background. Image keeps your own photo untouched. Focus, Reminder, Calendar, the Library and editing forms share the theme. Focus uses compact countdown rows, a Pomodoro progress ring and a **Lengths & presets** shortcut to Settings. Reminder templates use two columns, and Calendar scrolls the month and agenda together when space is limited.
