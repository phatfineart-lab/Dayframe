# Dayframe · Remote developer handoff

## Inline Google Calendar

**2026-12-24 23:43 +07:00** · Calendar now renders the primary Google calendar inside the widget. The shared four-day grid can propose moves and resizes for review before saving. The month agenda, editor and delete confirmation use conditional writes. Guest and special events stay read only. The Local calendar and tasks remain separate. See README for desktop OAuth setup and the separate Google Tasks link.

Using the existing WPF planner, Windows DPAPI and .NET HTTP client avoids adding the Google .NET client packages for four REST operations. Desktop OAuth uses the system browser, PKCE, random state and a loopback listener. Keep credentials outside the checkout and never put account data in test fixtures.

Release built with no warnings. Isolated default, --calendar, --window, --visual, --gallery and --timer-alarm passed. Art Director approved five 420 × 440 captures. The calendar suite uses mock HTTP and a real loopback callback. Live account consent, phone sync and physical drag remain separate checks.

## Google Calendar and Tasks

**2026-12-24 22:22 +07:00** · Open Calendar (Alt+4) for Google Calendar, Google Tasks or account selection. Only explicit clicks launch the browser. Browser sessions avoid the OAuth client setup and token storage of a direct Google API integration. No new packages. The Tasks link uses Google account slot 0. Check the active account if several are signed in.

Calendar → Local preserves the reminder calendar, activity log, tasks (Alt+7) and four-day planner. Last used restores the local page. Today and Quick Add still handle local items. No automatic upload or import.

Windows Release and isolated DayframeSmoke default, --calendar, --window, --gallery, --timer-alarm and --visual passed. Art Director approved the compact layout. The calendar suite checked Chrome discovery, launch arguments, error recovery and routes using a simulated launch. Personal sessions and phone sync were not exercised.

## Window and task transitions

**2026-12-23 09:32 +07:00** · The 45-second task transition banner and Windows tray notification are ready for review. A timed unfinished task ending during another open slot triggers a notice. A same-day gap waits for the next slot. Activity Log, completed, unscheduled and all-day entries are excluded. Old boundaries are skipped at startup and after a delay over two minutes. Calendar opens the four-day Tasks view at today without marking either task complete. A simultaneous reminder retains the Windows balloon. The in-app task notice remains available.

Windows Release built cleanly. Isolated DayframeSmoke --window, default, --visual, --gallery and --timer-alarm passed with disposable data. Art Director approved five captures at 420 × 440 and 1920 × 1032. The test desktop suppresses OS balloons. Actual Windows delivery and moving between physical monitors were not tested. Local branch only. Back up the app and library before an authorized deployment.

**2026-12-23 09:29 +07:00** · On feature/window-task-transitions from 770b9d0, both headers toggle native maximize and restore on the current monitor. Windows Release and isolated DayframeSmoke --window passed the widget bounds, saved geometry, tab changes and tray restore checks. The test desktop stays off the input desktop. Existing WPF, Win32 and NotifyIcon cover these two small shell additions without introducing a new UI stack or a second notification host. Next, add timed task handoff notices.

## Activity Log

**2026-12-21 10:24 +07:00** · Activity Log is ready for owner review on feature/activity-log. Calendar and the four-day Tasks planner offer + Log with quick names, recent names, time presets, optional feeling and editable intervals. Teal entries stay out of task lists, Today, reminders and archives. Calendar → Stats groups names ignoring case and shows sessions, with minutes clipped to the month. Overlapping activities count independently. All times use local wall-clock minutes.

The Windows Release build was clean. Default, visual, gallery and timer-alarm DayframeSmoke suites passed with disposable data on private desktops. ActivityUi checks failed saves, edits, overnight logs, simulated moving and resizing, monthly drill-down and confirmed deletion. Art Director approved all seven revised 420 × 440 captures. Physical pointer capture was not exercised. No push or deployment. Back up the app and real library before an approved release.

**2026-12-21 10:15 +07:00** · On feature/activity-log from 429712d, activity entries use local wall-clock intervals and an optional feeling. The archive and task lists remain separate. Windows Release and isolated default smoke passed, including year boundaries, import, edits and failed writes. Next, connect both calendars. The existing .NET date types and atomic library save cover the required minute precision. Timewarrior (MIT) would add a separate native CLI and database. Noda Time (Apache 2.0) would add a package for time zone features outside this local log.

## Tasks · Completion and archive

**2026-12-17 08:29 +07:00** · On feature/phase-8-habit-tracker, mark done or reopen from the four-day calendar menu, unscheduled tray, editor or list. Open items precede completed items. Archive uses 72 elapsed hours from CompletedAt. Legacy completed tasks get a grace period starting on first load. Reopening keeps the schedule and clears the timestamp. Daily remains independent.

Windows Release and all four isolated DayframeSmoke suites passed. TaskArchiveChecks.cs covers the exact cutoff, ordering, backup, failed writes, reopen and the calendar controls. Art Director approved the revised 420 × 440 captures. Tests used disposable data and a simulated clock. No push or installation. Await owner approval before release.

## Phase 8 · Habit Tracker

**2026-12-15 18:27 +07:00** · Windows verification complete on `feature/phase-8-habit-tracker`. Calendar markers fit six rows. Dashes distinguish untracked days from future dates. Arrow keys keep focus across months and stop at today. Release build had zero warnings or errors. Default, visual, gallery and timer-alarm suites passed on private desktops. All nine states rendered at 96, 120 and 144 DPI. Independent visual review passed after the revisions. Rendered DPI checks do not cover physical monitor changes. Next step is owner review before any push, merge or installation.

**2026-12-15 18:23 +07:00** · Resumed from dea352b. Daily now rejects duplicate IDs, missing history and conflicting live dates before loading or importing. A damaged primary stays intact. Windows Release build and isolated default smoke passed, including five damaged fixtures.

**Implementation · 2026-12-15** · Branch `feature/phase-8-habit-tracker` starts at the [approved design](docs/handoff/08-Brief-Phase8.md) (`5db0933`). Daily opens on Checklist. Habits, Month and the day inspector are read-only. Check in on Checklist or Today.

The optional Daily-only history stores local dates, counts and goals. The live day stays in Count/ProgressDate. A Phase 7 observation before the upgrade is preserved separately; gaps before continuous tracking are not misses. During restore, local results (including zero) win. Keep the previous library and backup until verification is complete.

The Linux Release cross-build and isolated logic checks passed. The [Windows verification](https://github.com/phatfineart-lab/Dayframe/actions/runs/49526403206) passed all four suites on private desktops. Default includes migration and restart checks. Visual covers both check-in surfaces, rollover from the tray, failed writes, repeated restore and navigation. The branch-only workflow also runs the original visual suite at the approved baseline for comparison. It enables client-area animations on the disposable runner for the existing photo test, not on user machines.

To repeat, use the [Windows runbook](docs/handoff/03-Runbook.md). Compare `phase8-{checklist,week,month,workout,partial,six-rows,empty,long-name,untracked}.png` with the references below. Check physical 125/150% DPI, keyboard focus and the native deletion prompt on a dedicated test desktop. The automated deletion test supplies the confirmation response.

Open the [offline prototype](docs/handoff/concepts/phase8/Habit-Tracker.html) from the checkout. Use the [main flow](docs/handoff/concepts/phase8/overview.png) and [additional states](docs/handoff/concepts/phase8/progress.png) for visual comparison. Report test results and any pending Windows checks before review. Leave merging and deployment to the owner.

## Phase 7 · Windows verification

**2026-12-15 15:32 +07:00** · The Hoplite branch added Smart Reminders and the Subscription Dashboard. The [approved design](docs/handoff/04-Proposal-Phase7.md), [original QA](docs/handoff/05-QA-Phase7.md), [first fix brief](docs/handoff/06-Prompt-Phase7.md) and [Hoplite report](docs/handoff/07-Fixes-Phase7.md) document the review history.

The follow-up fixes a second payment path. Choosing **Done** on a cancelled reminder could record a payment after the stop date. Both completion and payment now check the due date against the effective stop. Test that a debt before the stop can be paid exactly once and the next period cannot be recorded, including after reloading. Existing history stays intact.

Payment failures roll back and show a warning. Retry clears stale errors. Invalid legacy amounts are excluded from totals without modifying stored records. The visual tests wait for the date picker to restore rejected text, resume paused plans under All and scroll to the full alert preview.

Windows .NET 8 Release build and all four [DayframeSmoke suites](docs/handoff/03-Runbook.md) passed on an isolated desktop with synthetic data. The 420 × 440 DIP layout is unchanged. Physical sound, OS notification delivery, real global hotkeys and multi-monitor behavior remain outside automated coverage. Source verification only. No installation or data migration.

## Historical context · Phase 6

The [Phase 6 QA report](docs/handoff/01-QA-Phase6.md), [Phase 7 product brief](docs/handoff/02-Brief-Phase7.md), [test runbook](docs/handoff/03-Runbook.md) and [concept mockups](docs/handoff/concepts/phase7-concepts.html) document the earlier handoff. The branch now includes Quick Add fixes, 7A Smart Reminders and 7B Subscription Dashboard.

- The [Phase 6 scope](docs/handoff/Phase6-Scope.md) describes the original acceptance targets. The source and smoke tests show what shipped in this snapshot. The compact size is 420 × 440 DIP. Switching tabs must preserve the user's window geometry.
- At the Phase 6 baseline, the Windows Release build and default, visual, gallery and timer-alarm suites passed in isolation. Two extra checks found defects in **Quick Add → Reminder → More options**. A failed write loses advanced fields on retry. An invalid time can become midnight. Do not treat the existing green suites as coverage for these paths.
- [Observed results and reproduction code](docs/handoff/evidence/Probe.md) and [ten UI captures](docs/handoff/evidence) use synthetic test data. Real system hotkeys, cross-app focus, audio, system notifications and multi-monitor behavior still require a separately arranged interactive check.

![Today with test data](docs/handoff/evidence/phase6-today-populated.png)
![Quick Add reminder](docs/handoff/evidence/phase6-quickadd-reminder.png)

## How to work remotely

1. Use this checkout as the complete project root. Start new assignments from the latest approved baseline. Report the base commit and send a diff or review branch as authorized. Do not merge to main, publish builds or deploy to a user's desktop.
2. On Linux or macOS, inspect C#, XAML and tests and make standalone SVG/HTML mockups with synthetic content. With .NET 8 and Windows targeting packs available, an optional compile check is `dotnet build source/DayframeSmoke/DayframeSmoke.csproj -c Release -p:EnableWindowsTargeting=true`. Report any missing targeting packs. WPF runtime and isolated desktop checks require Windows. Label those pending until run there.
3. On Windows, follow the [runbook](docs/handoff/03-Runbook.md). Do not launch the widget on an active user desktop or let tests touch real data. Use DayframeSmoke with its temporary storage and simulated hotkey service. Keep the import helper at repository root.
4. Share the test results and screenshots for UI review. Identify untested behavior explicitly. Keep generated builds, local paths, credentials, private photos and state out of Git.

## Source guide

| Concern | Files under source/Dayframe |
|---|---|
| Shell, tab switching and reminder dispatch | MainWindow.xaml, MainWindow.Workspace.cs, MainWindow.xaml.cs |
| Today, shortcuts and preferences | TodayDashboard.cs, MainWindow.Today.cs, GlobalHotkey.cs, MainWindow.Settings.cs |
| Quick Add and full editor | QuickAddWindow.xaml.cs, ReminderEditorWindow.cs |
| Scheduling, calendar and reminder cards | Reminders.cs, ReminderWorkspace.xaml.cs |
| State and backup compatibility | LibraryStore.cs |
| Existing tests under source/DayframeSmoke | Phase6Checks.cs, ReminderChecks.cs, RecoveryChecks.cs, VisualReview.cs, QuietDesktop.cs |

In particular, keep dashboard queries read-only. ReminderSchedule.TakeNotifications mutates delivery checkpoints. Preserve fixed cancellation dates independently of recurring renewal payments.
