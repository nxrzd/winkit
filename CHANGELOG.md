# Changelog

All notable changes to WinKit. Versions match `Directory.Build.props` and the installer.

## 0.4.0 (2026-12-29)

### Fixed
- The **Activation** link did nothing. It's now an **Activation status** button that prints the licence state with `slmgr` in the terminal and opens Settings > Activation.

### Added
- **Cancel** while any task runs. It stops the running WinGet command, including **Upgrade installed apps**, with its installer, and skips the rest of the queue. Administrator console tasks finish first.
- **Upgrade installed apps** now passes `--include-unknown`, so apps whose installed version WinGet can't read are upgraded too.
- **Install technology notice.** When WinGet skips upgrades because the newer version uses a different install technology, a notice offers **Retry these apps**. It retries each pending upgrade in its own WinGet process, then, after a confirmation listing them, uninstalls and reinstalls the latest version of the ones WinGet still refuses (`0x8A15008E`). Each step gets a status bar and is logged, and Cancel works.
- **Adobe policy Enable / Disable** buttons. They run accpatch's options in an administrator console and copy the result into the terminal. New worker modes: `adobe-status`, `adobe-enable`, `adobe-disable`.
- **Debloat Windows (Talon)** under Optional software. It's opt-in, runs last, comes after two confirmations including a fresh-install-only data-loss warning, and runs Raven's official installer command as administrator with a transcript copied to the terminal.
- **Resizable** checkbox under the terminal. Dragging resizes it within the window bounds.
- **Settings** menu (top right) with the theme and usage report switches, moved out of the header.
- **GitHub Releases.** A push to main whose version has no release yet publishes one with `WinKit-windows-x64.zip`.

## 0.3.0 (2026-12-17)

### Added
- **Uninstall / reinstall an app.** Search every installed app that WinGet can manage (winget and Microsoft Store sources), then **Reinstall latest** (uninstall, install the newest version from the same source, confirm with `winget list`) or **Uninstall** (confirm it's gone). Each run asks for confirmation first and stops before installing if the uninstall fails. Every command and exit code is logged. New Teams is closed first when it's the selected app. (#4)
- **Per-task status bars.** Each task in a Scan, Run, WinGet setup or app change gets its own rounded bar. While the task runs, the bar's multicolour border turns. It goes green when the task finishes, red when it fails, and shows "Not run" when an earlier step stopped the queue. (#3)
- **Anonymous usage and error reports.** On by default, with an off switch in the header and a notice on first launch. Each report holds the action, outcome, exit codes, duration, version, Windows build and basic hardware. Failures add the anonymous hardware report and the last 80 output lines, with user and computer names, profile paths, e-mail, IP and MAC addresses scrubbed. Reports carry no IDs, and the last one sent is saved as `Logs\telemetry-last.json`. Reports are only sent when the build has an endpoint (`WINKIT_TELEMETRY_ENDPOINT`). Without one, nothing is sent. (#5)
- **Suggest changes** button. It opens a new GitHub issue prefilled with the WinKit version and Windows build. (#3)
- **Exit** button, also on the `0` key. It's disabled while a task runs. (#3)
- **Adobe policy status.** The dashboard shows the state of `AllowAllTrustedApps`, the policy [accpatch](https://github.com/nxrzd/accpatch) manages. Read only. (#3)

### Changed
- A WinGet-style `- \ | /` spinner beside the status line replaces the progress bar. The elevated worker console shows the same spinner during Windows Update search, download and install, and during the HP download. (#3)
- WinGet's own spinner and download bar now redraw on one line in the output box, instead of adding a new line per frame. Only finished lines go to the log. (#3)

### Fixed
- Worker: Windows Update download results are bound late again, so `GetUpdateResult` works through the spinner wrapper. (#3)

## 0.2.0

- Hardware detection on any Windows 11 x64 PC: processor, chipset platform and every display adapter. Matching driver groups are preselected. (#2)
- Separate Intel, AMD and NVIDIA graphics groups, plus Intel and AMD chipset groups. (#2)
- Anonymous **Save hardware report** (`hardware-report.json`). (#2)
- Intel Driver & Support Assistant offered on hardware without a manufacturer pass. NVIDIA and AMD driver page links. (#2)
- GitHub Dark and Light themes, Dell Command Update and HP Image Assistant driver passes, **Set up WinGet** for Windows Sandbox, and worker diagnostics. (#1)
- The output box follows the newest line. CLI output is read as UTF-8, elevated worker logs are mirrored, and PnPUtil exit 259 is tolerated. (#1)

## 0.1.x

- First desktop preview: Windows Update worker, WinGet tasks, Lenovo Vantage and SU Helper, USB setup script and Inno Setup installer.
