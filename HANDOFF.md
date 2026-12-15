# Dayframe · Remote developer handoff

## Current assignment · Phase 7 corrections

**Fixes ready for Windows verification · 2026-12-15** — Every confirmed P1 and P2 finding has a fix and a regression test. The [fix report](docs/handoff/07-Fixes-Phase7.md) lists cause, change and test per issue. The Release build compiled and the Phase 7 logic and QA regression checks passed on Linux. Run the four DayframeSmoke suites on Windows with the [runbook](docs/handoff/03-Runbook.md) before merge approval.

**Windows QA · 2026-12-15 12:58 +07:00** — Review branch `hoplite/abdera-6534bf52`, application baseline `75ccd2c`. Read the [fix brief](docs/handoff/06-Prompt-Phase7.md) and [reproduction steps](docs/handoff/05-QA-Phase7.md) first. The [Phase 7 design and decisions](docs/handoff/04-Proposal-Phase7.md) were approved on 15 December 2026. The original Phase 6 assignment below is historical.

The Windows Release build and default, gallery and timer-alarm suites passed. The visual suite failed on Quick Add date validation. Separate checks found billing and cancellation inconsistencies, missing periods in subscription totals and compact layout defects. See the [isolated Windows results](docs/handoff/evidence/phase7/Windows.md) for the difference between the original suites and diagnostic runs.

Fix the cancellation and pause cases first, then complete the remaining checks in the brief. Preserve the 420 × 440 DIP layout and existing user data. Return the branch commit, test results and synthetic captures for review. Do not merge or deploy.

## Historical context · Phase 6

The [Phase 6 QA report](docs/handoff/01-QA-Phase6.md), [Phase 7 product brief](docs/handoff/02-Brief-Phase7.md), [test runbook](docs/handoff/03-Runbook.md) and [concept mockups](docs/handoff/concepts/phase7-concepts.html) document the earlier handoff. The branch now includes Quick Add fixes, 7A Smart Reminders and 7B Subscription Dashboard.

- The [Phase 6 scope](docs/handoff/Phase6-Scope.md) describes the original acceptance targets. The source and smoke tests show what shipped in this snapshot. The compact size is 420 × 440 DIP. Switching tabs must preserve the user's window geometry.
- At the Phase 6 baseline, the Windows Release build and default, visual, gallery and timer-alarm suites passed in isolation. Two extra checks found defects in **Quick Add → Reminder → More options**. A failed write loses advanced fields on retry. An invalid time can become midnight. Do not treat the existing green suites as coverage for these paths.
- [Observed results and reproduction code](docs/handoff/evidence/Probe.md) and [ten UI captures](docs/handoff/evidence) use synthetic test data. Real system hotkeys, cross-app focus, audio, system notifications and multi-monitor behavior still require a separately arranged interactive check.

![Today with test data](docs/handoff/evidence/phase6-today-populated.png)
![Quick Add reminder](docs/handoff/evidence/phase6-quickadd-reminder.png)

## How to work remotely

1. Use this checkout as the complete project root. Continue on the existing Hoplite review branch. Keep the two bug fixes and regression tests separate from 7A (Smart Reminders) and 7B (Subscription Dashboard). Report the base commit and send a diff or review branch as authorized. Do not merge to main, publish builds or deploy to a user's desktop.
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
