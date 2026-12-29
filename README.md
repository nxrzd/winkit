# WinKit

Native Windows 11 x64 setup assistant for technicians. This is an unsigned engineering preview. Start on a disposable VM or spare ThinkPad and follow [the pilot checklist](CHECKLIST.md). No public WinGet listing yet.

## Get the installer

1. Download [WinKit-windows-x64.zip](https://github.com/nxrzd/winkit/releases/latest/download/WinKit-windows-x64.zip). The link always serves the newest [release](https://github.com/nxrzd/winkit/releases) and needs no sign-in. Unreleased builds of main are under [Windows builds](https://github.com/nxrzd/winkit/actions/workflows/windows.yml), which needs a sign-in.
2. Extract the entire ZIP to a trusted USB drive. The installer includes the x64 .NET and Windows App SDK runtimes. No Git or SDK is required on the target.
3. Launch WinKit-Setup.exe, or run the adjacent Setup.ps1 from a normal x64 Windows PowerShell session. Approve UAC when asked. Keep the EXE, SHA-256 file and script together. The checksum detects corruption only. Verify the release source independently.
4. Select **Scan updates**. Review the offers, choose tasks and use **Run selected**. Reboot manually when requested and repeat the scan.

For a clean image without a working network adapter, add **only** approved extracted Ethernet and Wi-Fi driver packages under a Drivers subdirectory beside Setup.ps1. Run the following from the extracted folder.

~~~powershell
.\Setup.ps1 -InstallNetworkDrivers
~~~

PnPUtil stages the supplied INFs and installs applicable drivers. If no device needs one of them (PnPUtil exit 259), the script warns and carries on. Join Wi-Fi if necessary. The local installer works offline. Online tasks still need connectivity and WinGet tasks need App Installer. If scripts are blocked by policy, use the installer directly or your managed deployment channel.

## Version 0.4.0

New in 0.4.0 (full list in [CHANGELOG.md](CHANGELOG.md)):

- **Cancel** stops the running WinGet task and skips the rest of the queue.
- **Settings** menu with the theme and usage report switches.
- **Install technology notice** offers a retry when WinGet skips upgrades.
- **Adobe policy Enable / Disable**, **Activation status** and an opt-in **Debloat Windows (Talon)** task.

To publish a release, raise the version in `Directory.Build.props` and `setup.iss`, add a matching section to the changelog and merge to main. The Windows workflow builds, tests and publishes it.

## Features

WinKit starts in GitHub Dark. **Settings** (top right) holds the theme switch and the usage report switch. The theme switch selects Light and stores your preference in %LOCALAPPDATA%\WinKit\theme.txt. Windows contrast themes take priority at startup.

**Windows Sandbox.** If the dashboard shows **Set up WinGet**, review the confirmation before continuing. This installs NuGet and Microsoft.WinGet.Client from PowerShell Gallery and runs Repair-WinGetPackageManager -AllUsers with UAC. Recheck the result before selecting packages. Sandbox has no Store by default. See [Microsoft’s Sandbox instructions](https://learn.microsoft.com/windows/package-manager/winget/#install-winget-on-windows-sandbox). Test OS updates and hardware on a full VM or pilot computer.

**Driver scope.** Scan updates only previews the Windows Update Agent (WUA) pass. Matching offers are classified using driver class, hardware ID and manufacturer. Intel, AMD and NVIDIA graphics are independent groups. The AMD chipset group covers System-class PCI VEN_1022 and ACPI AMDI/AMD0 offers, and the Intel chipset group covers System-class PCI VEN_8086 and ACPI INT offers. Neither installs a complete chipset suite, RAID stack or vendor graphics control panel. Other supported device drivers include networking, Bluetooth, audio, input, camera and other display adapters. Only use the appropriate channels for your hardware.

**Hardware detection.** WinKit works on any Windows 11 x64 PC, not only Dell, HP and Lenovo. At startup it reads the processor and the PCI and ACPI devices that are present, finds every display adapter by PCI class (including one still on the Microsoft basic driver), and labels it integrated or discrete where that can be told. The matching graphics groups are preselected. On hardware without a manufacturer pass the chipset group for the detected platform is preselected too, and Intel Driver & Support Assistant is offered as an optional WinGet install. NVIDIA and AMD do not publish their driver utilities on WinGet, so WinKit links to their download pages instead. Every group stays visible, so you can override the selection. If nothing is recognised, such as on a virtual machine, all graphics groups stay selected.

**Progress and output.** While any task runs, a WinGet-style spinner ( - \ | / ) turns in place beside the status line and disappears when the task ends. WinGet's own spinner and download bar are redrawn on one line in the output box instead of adding a line per frame, and only finished lines go to the log. Each task in a Scan or Run (every WinGet install, Windows Update, the manufacturer pass, WinGet setup) also gets its own status bar: a rounded bar whose multicolour border slowly turns while that task runs, then turns green when it finishes or red when it fails. Tasks a stop leaves unrun are marked Not run. Elevated worker consoles show the same in-place spinner during Windows Update search, download and install.

**Adobe policy.** The Optional software card shows the live state of the `AllowAllTrustedApps` policy that [accpatch](https://github.com/nxrzd/accpatch) manages, read when the dashboard opens. WinKit only reads it.

**Uninstall / reinstall an app** (Optional software card) opens a search box listing every installed app that WinGet can manage (from `winget export`, with names from `winget list`). Pick one, then choose **Reinstall latest** (uninstall, then install the newest version from the same source) or **Uninstall**. Each step has a status bar and is logged with its WinGet exit code. A reinstall stops if the uninstall fails, and the result is confirmed with `winget list` afterwards. New Teams is closed first when it is the selected app. Revo Uninstaller remains a checkbox in the same card and installs with **Run selected**.

**Install technology notice.** WinGet won't upgrade an app in place when its newer version uses a different install technology, and `upgrade --all` only reports how many it skipped. When that happens WinKit shows a notice with **Retry these apps**. It lists the apps that still have an upgrade, retries each one in its own WinGet process, and collects the ones that fail with install technology mismatch (`0x8A15008E`). After a confirmation that names them, each is uninstalled and the latest version installed. Every step has a status bar and log lines, and a failed uninstall skips that app's install.

**Cancel** appears next to Run selected while any task runs, after a confirmation. It stops the WinGet command that is running (including **Upgrade installed apps**) together with its installer and skips every task still waiting. Skipped bars show Cancelled. An app whose installer was stopped part-way may be left half-updated, so run the task again to finish it. A task in the separate administrator console (Windows Update, manufacturer pass, WinGet setup) can't be stopped from WinKit. The queue stops as soon as it finishes.

**Suggest changes** opens a new WinKit issue in your browser, prefilled with the WinKit version and Windows build. Nothing is sent until you submit it. **Exit** (or the 0 key) closes WinKit when no task is running.

**Save hardware report** writes hardware-report.json to the Logs folder. It lists hardware models, driver services and the Windows build. It holds no computer or user name, serial number, UUID, MAC or IP address, and no device instance IDs. Saving it sends nothing.

**Anonymous usage reports** are on by default and can be switched off in **Settings** at the top right. A notice explains this the first time WinKit opens, and the choice is kept in %LOCALAPPDATA%\WinKit\telemetry.txt. After each Scan, Run, WinGet setup, installed-app list or app uninstall/reinstall, WinKit reports the action, its outcome and exit codes, how long it took, the WinKit version, the Windows build and basic hardware (manufacturer, model, chipset platform, graphics vendors). A failed action also includes the anonymous hardware report above and the last 80 output lines, with the user name, computer name, domain, profile paths, e-mail, IP and MAC addresses removed. There is no user, device or install ID. The last report is saved as telemetry-last.json in the Logs folder so you can see exactly what was sent. Reports go only to the HTTPS address set at build time with `-p:TelemetryEndpoint=...`. Builds without one send nothing. The app holds no key or token. CI reads the address from the `WINKIT_TELEMETRY_ENDPOINT` repository variable; the receiving Worker lives in the private winkit-stats repository.

Manufacturer passes run separately, last, and are opt-in. They can include components you excluded from WUA. To run the manufacturer alone, clear WUA selections first. A pending restart defers the manufacturer task. Check vendor support for the specific model.

| System | Driver source | Behaviour |
| --- | --- | --- |
| Dell | Dell Command Update | Installs Dell.CommandUpdate.Universal through WinGet if needed, then invokes the installed CLI for driver updates with automatic restart disabled. |
| HP | [HP Image Assistant](https://ftp.hp.com/pub/caps-softpaq/cmit/HPIA.html) | Downloads HP 5.3.6, checks both [manifest hashes](https://github.com/microsoft/winget-pkgs/blob/master/manifests/h/HP/ImageAssistant/5.3.6/HP.ImageAssistant.installer.yaml), extracts temporarily and runs driver-only analysis and installation. Reports go to the administrator profile under WinKit/HP in local app data. |
| Lenovo | Commercial Vantage / SU Helper | Requires the enterprise components described below. |

## What runs

- The dashboard reads manufacturer and model from Windows. On Lenovo, select one Vantage edition. Store installs target the current user and use the msstore source silently. Store restrictions, licensing or a missing App Installer may prevent this. Avoid mixing editions. Installing Commercial Vantage alone does not deploy the separate SU Helper.
- WinGet installs selected packages, then optionally upgrades all eligible community-source apps, including ones whose installed version is unknown (`--include-unknown`). These actions accept package/source agreements. Use only with authorization and review vendor licensing. Installers can still issue UAC prompts.
- Windows Update uses the configured Windows Update Agent (WUA), including organization-managed sources. The preview scans only. Applying launches a separate administrator console. WinKit skips hidden items, unaccepted EULAs and interactive updates. Software must be automatically selected and non-browse-only. Opting into drivers includes optional matches in the [class list](Worker/Selection.cs). BIOS and firmware titles are filtered as an additional precaution. The filters cannot guarantee the contents of third-party packages.
- Lenovo SU Helper is optional. Install [Lenovo's enterprise components](https://docs.lenovocdrt.com/guides/lcv/suhelper/) separately first. WinKit requests driver packages of reboot types 0 and 3 only, last in the queue. A successful request means queued. Verify actual completion in Commercial Vantage before restarting.
- Logs are per user under %LOCALAPPDATA%\WinKit\Logs. Scan details and WinGet output are saved. Elevated GUI tasks print to their own console window and mirror the same output to worker-PID.log under the administrator profile. WinKit copies the last 250 lines to the session log when both accounts match. If elevation uses a different account, inspect that account’s logs. Logs may identify installed software. Review before sharing.
- **Activation status** prints the licence state (`slmgr /xpr` and `/dli`) in the terminal and opens Settings > Activation for a product key or digital licence. WinKit has no activation bypass.
- **Adobe policy** Enable and Disable do what accpatch options 1 and 2 do (set or remove `AllowAllTrustedApps`). They run in an administrator console, and the output is copied into the terminal.
- **Debloat Windows (Talon)** is opt-in under Optional software and runs last. Two confirmations come first, the second warning that it is only for fresh Windows installs because it can remove apps, settings and data. It runs Raven's official `irm https://debloat.win | iex` as administrator in its own window, and the transcript is copied into the terminal. That script comes from Raven at run time and is not pinned. Nothing else debloats, and WinKit never schedules a restart.
- The terminal at the bottom has a **Resizable** checkbox. When it's ticked, drag the bar under the terminal to resize it. It stays within the WinKit window, and unticking restores the default height.

## Standalone diagnostics

Run from the installed worker directory. Apply modes require an elevated terminal. Use the console to retain per-update HRESULTs when troubleshooting.

~~~powershell
Set-Location "$env:ProgramFiles\WinKit\worker"
.\WinKit.Worker.exe scan
.\WinKit.Worker.exe software
$LASTEXITCODE
~~~

Other modes are drivers (every driver group, including both chipset groups), both, auto (Windows updates plus the driver groups detected for this PC), lenovo, hp, dell, detect, report, probe and test. Detect prints the processor, chipset platform, display adapters and recommended groups. Report prints the same anonymous JSON the dashboard saves. Neither needs elevation. Scan lines include the offer's hardware ID. Probe initializes the WUA objects without installing anything. WUA exit codes are 0 for completed (possibly no eligible updates), 70 for exception, 5 for missing elevation, 20 for incomplete search, 21 for busy, 40 for item failures, 41 for failures plus pending restart, 64 for unsupported mode/platform (checked before elevation, so a mistyped mode never reports 5) and 3010 for restart required. Lenovo mode returns 66 for missing helper or the helper's own exit code.

## Develop

On Windows 11 x64 install .NET 10 SDK, the Visual Studio WinUI workload and Inno Setup 6. Run from the repository root.

~~~powershell
.\build.ps1
~~~

The script recreates out/, publishes the UI and worker, runs offline eligibility tests, parses the USB script and packages out/delivery. A failing eligibility test names the rule that regressed. GitHub Actions follows the same path. No CI job installs drivers or Windows updates. Use Settings > Apps to uninstall. Separately installed programs and user logs remain.

The existing [windate](https://github.com/nxrzd/windate), [WinPatch](https://github.com/nxrzd/WinPatch) and [accpatch](https://github.com/nxrzd/accpatch) projects stay independent. This preview implements Windows Update and WinGet operations directly. It does not fetch or run scripts from mutable Git branches.

## ThinkPad fleet shortcut

On trusted technician media, stage the complete extracted [Commercial Vantage enterprise package](https://docs.lenovocdrt.com/guides/lcv/) (July 2025 or newer) under Lenovo next to Setup.ps1. Validate the entire vendor bundle before staging. The optional bootstrap checks the installer signature, not the companion files. Do not use untrusted writable media. Keep one VantageInstaller.exe in that tree.

~~~powershell
.\Setup.ps1 -InstallNetworkDrivers -CommercialVantage
~~~

Omit -InstallNetworkDrivers if already online. This installs WinKit locally and requests both Commercial Vantage and SU Helper through Lenovo's installer without opening Store. Leave the GUI Vantage dropdown on Skip, then select the Lenovo driver task. Windows policies, certificates, UAC and vendor prerequisites still apply.
