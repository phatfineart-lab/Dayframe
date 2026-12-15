# Dayframe · Remote developer handoff

**Base** — Phase 6 source for Windows, including Today, Global Quick Add, preferences and smoke tests. This is a development snapshot. Phase 7 is a proposal. No installed app, external account, API key or personal library is required.

**First assignment** — Read the [Phase 6 QA report](docs/handoff/01-QA-Phase6.md), [Phase 7 product brief](docs/handoff/02-Brief-Phase7.md) and [test runbook](docs/handoff/03-Runbook.md). Report how you would handle both Quick Add defects and submit mockups for review. Wait for the owner's approval before implementation. The Vietnamese [starter prompt](docs/handoff/00-Prompt.md) is ready to paste into a new agent session.

**Status** — The [Phase 6 review and Phase 7 proposal](docs/handoff/04-Proposal-Phase7.md) with [concept mockups](docs/handoff/concepts/phase7-concepts.html) was approved on 15 Dec 2026. The review branch now contains the Quick Add fixes with regression tests, 7A Smart Reminders and 7B Subscription Dashboard. A Linux compile and the 7A/7B logic checks pass; the four DayframeSmoke suites and WPF screenshots still need a Windows run (see section 9 of the proposal).

## Current behavior and evidence

- The [Phase 6 scope](docs/handoff/Phase6-Scope.md) describes the original acceptance targets. The source and smoke tests show what shipped in this snapshot. The compact size is 420 × 440 DIP. Switching tabs must preserve the user's window geometry.
- The Windows Release build and default, visual, gallery and timer-alarm suites passed in isolation. Two extra checks found defects in **Quick Add → Reminder → More options**. A failed write loses advanced fields on retry. An invalid time can become midnight. Do not treat the existing green suites as coverage for these paths.
- [Observed results and reproduction code](docs/handoff/evidence/Probe.md) and [ten UI captures](docs/handoff/evidence) use synthetic test data. Real system hotkeys, cross-app focus, audio, system notifications and multi-monitor behavior still require a separately arranged interactive check.

![Today with test data](docs/handoff/evidence/phase6-today-populated.png)
![Quick Add reminder](docs/handoff/evidence/phase6-quickadd-reminder.png)

## How to work remotely

1. Use this checkout as the complete project root. Work on a separate branch after approval. Keep the two bug fixes and regression tests separate from 7A (Smart Reminders) and 7B (Subscription Dashboard). Report the base commit and send a diff or review branch as authorized. Do not merge to main, publish builds or deploy to a user's desktop.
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
