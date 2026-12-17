# WinKit rollout checklist

## Research and upstream fixes

- [x] Search Microsoft's GitHub for open-source examples. [WinGet CI](https://github.com/microsoft/winget-cli/blob/8605cb3b715965f0634659cf73a1ed6da89794e4/templates/prime-windows-update.yml) creates a WUA session for searching. [WSL](https://github.com/microsoft/WSL/blob/3b2480020b8f77039024fd2ca9cd153cc4831df5/src/windows/common/WindowsUpdateIntegration.cpp) uses search, download and install for a targeted update. These are examples, not general Windows patch managers. WUA itself ships with Windows. See [Microsoft's SDK sample](https://learn.microsoft.com/windows/win32/wua_sdk/searching--downloading--and-installing-updates).
- [x] Inspect [windate 2.1](https://github.com/nxrzd/windate/blob/4c6dc08befa48e1b315ed1a571310fc07d79ea11/windate_2.1.ps1). The Hardware option exists. The menu defaults optional and hardware on. Run captures the Windows child status but waits for input and returns without passing that status to its parent. The menu prints a child status without propagating it either. This can mask failure. The installation failure itself needs reproduction.
- [ ] Compare windate and worker results from equivalent VM snapshots. Record search result, per-item HRESULT, effective update source, pending restart and WindowsUpdateClient Operational events. Patch upstream separately with explicit exit propagation, no prompts in automation mode and updated CLI docs.
- [ ] Add WinPatch reboot and uptime diagnostics. Keep RDP snapshot export opt-in. Add Adobe detection and reversible policy handling for authorized unmanaged devices only.
- [ ] Evaluate selective cleanup and vendor licensing. Keep Talon manual until reviewed.

## Pilot before distribution

- [ ] Clean Windows 11 x64 VM with no SDK. Install, start, scan, close, upgrade and uninstall. Validate standard-user login, UAC refusal and managed policies.
- [ ] Test USB offline on a T14 Gen 6. Check actual hardware IDs and Device Manager before/after. Confirm no unrelated INF packages in the network folder.
- [ ] Test each Vantage edition separately. Verify Store-restricted behaviour. Validate staged Lenovo enterprise companion deployment and check Lenovo_Updates results after SU Helper.
- [ ] Exercise zero updates, one software update, one driver, EULA skipped, offline, failed download, partial install, busy service, restart and repeat scan. Confirm no forced restart.
- [ ] Add durable elevated per-item logs, resumption, single-instance enforcement and an interactive GUI smoke test. Validate multi-monitor and display scaling.
- [ ] Sign binaries and installer, verify publisher and publish a versioned release. Validate the manifest with WinGet, submit to microsoft/winget-pkgs and verify a clean install before using Setup.ps1 -UsePublishedPackage. Future ID is nxrzd.WinKit.

## 0.3.0 pilots

- [ ] Uninstall / reinstall: on a pilot PC, reinstall 7-Zip, uninstall a Store app, and reinstall Teams while it's open. Confirm each status bar, the log lines and the final `winget list` check. Make one uninstall fail (for example an app that needs a reboot) and confirm the reinstall stops.
- [ ] Watch a WinGet install in the output box: one redrawn progress line, no per-frame lines, and only finished lines in the log file.
- [ ] Run `WinKit.Worker.exe scan` in a console and confirm the spinner stays on one line and clears.
- [ ] First launch: the usage report notice appears. The switch persists across restarts, and with it off no telemetry-last.json is written.
- [ ] Press 0 to exit, and confirm it's ignored while a task runs.

## 0.2.0 pilots

- [ ] Verify WinGet repair on a fresh Windows Sandbox session, install 7-Zip alone, then check Windows Update separately.
- [ ] Confirm contrast and layout at 125% and 150% scaling, then restart and verify theme persistence.
- [ ] On supported Dell and HP business PCs, compare results with the vendor UI, including no updates, offline, pending restart and unsupported model handling.
- [ ] On Intel/AMD hybrid graphics and Ryzen devices, confirm actual WUA IDs, vendor classification and skipped firmware before installing.
- [ ] On unlisted hardware (custom desktops, ASUS, Acer, MSI and similar), run `WinKit.Worker.exe detect` and compare with Device Manager: every display adapter found, integrated/discrete label, chipset platform and preselected groups. Repeat on a clean install with no graphics driver.
- [ ] Review a saved hardware-report.json from each pilot machine and confirm it holds nothing that identifies the unit or its user.
