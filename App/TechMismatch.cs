using System.Diagnostics;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// WinGet will not upgrade a package whose newer version uses a different install technology (for example an
// MSI install whose new release is an EXE or MSIX). `upgrade --all` only prints a count:
//   "N package(s) have upgrades blocked because newer versions use a different install technology ..."
// When WinKit sees that, it shows a notice with a Retry. Retry finds the apps that still have an upgrade,
// retries each one on its own in a separate WinGet process, and collects the ones that fail with
// APPINSTALLER_CLI_ERROR_UPDATE_INSTALL_TECHNOLOGY_MISMATCH. After a confirmation listing them, each of those
// is uninstalled and the latest version installed, again one WinGet process per step, with status bars,
// logging and Cancel like every other task.
internal sealed partial class Dashboard
{
    const int TechnologyMismatch = unchecked((int)0x8A15008E);
    const string UpgradeFlags = " --silent --include-unknown --accept-package-agreements --accept-source-agreements --disable-interactivity";
    readonly InfoBar techNotice = new()
    {
        Severity = InfoBarSeverity.Warning, IsOpen = false, Title = "Some apps need a reinstall to upgrade",
        Message = "WinGet skipped upgrades whose newer version uses a different install technology. "
            + "Retry upgrades each app in its own process and offers to uninstall and reinstall the ones that still need it."
    };
    readonly Button techRetry = new() { Content = "Retry these apps" };
    bool sawTechMismatch;

    UIElement TechNotice(StackPanel tools)
    {
        techNotice.ActionButton = techRetry;
        techRetry.Click += async (_, _) => { techNotice.IsOpen = false; await RetryTechnologyMismatch(tools); };
        return techNotice;
    }

    // Called for every finished output line.
    void WatchForTechMismatch(string line)
    {
        if (line.Contains("install technology", StringComparison.OrdinalIgnoreCase)) sawTechMismatch = true;
    }

    async Task RetryTechnologyMismatch(StackPanel tools)
    {
        string? winget = Winget();
        if (winget == null) { status.Text = "WinGet is missing. Select Set up WinGet first."; Log(status.Text); return; }

        LockForAppTask(tools, true);
        ResetBars();
        BeginAction();
        var find = AddBar("Find apps with a pending upgrade");
        var mismatched = new List<(string Name, string Id)>();
        bool proceed = false;
        try
        {
            // 1. Which apps still have an upgrade after the --all run.
            find.Set(TaskBar.State.Running, "Running");
            var pending = await PendingUpgrades(winget);
            find.Set(TaskBar.State.Done, $"{pending.Count} app(s)");
            if (pending.Count == 0) { status.Text = "No app still has an upgrade pending."; return; }

            // 2. Retry each one on its own, in its own process.
            var retries = pending.Select(a => (App: a, Bar: AddBar($"Upgrade {a.Name}"))).ToList();
            foreach (var (app, bar) in retries)
            {
                if (cancelRequested) break;
                status.Text = $"Retrying the upgrade of {app.Id}…";
                bar.Set(TaskBar.State.Running, "Running");
                int code = await Launch(winget, $"upgrade -e --id {app.Id} --source winget" + UpgradeFlags);
                if (cancelRequested) { bar.Set(TaskBar.State.Skipped, "Cancelled"); break; }
                if (code == 0) bar.Set(TaskBar.State.Done, "Upgraded");
                else if (code == TechnologyMismatch) { bar.Set(TaskBar.State.Skipped, "Needs reinstall"); mismatched.Add(app); }
                else bar.Set(TaskBar.State.Failed, $"Failed, exit 0x{code:X8}");
            }
            if (cancelRequested) { status.Text = "Cancelled."; return; }
            if (mismatched.Count == 0) { status.Text = "Retry finished. No app needs a reinstall."; return; }
            proceed = true;
        }
        catch (Exception e) { status.Text = e.Message; return; }
        finally
        {
            if (!proceed)
            {
                CloseBars(cancelRequested ? "Cancelled" : "Not run");
                Log(status.Text);
                Report("app-reinstall", bars.Any(b => b.Current == TaskBar.State.Failed), "tech-mismatch retry: " + status.Text);
                LockForAppTask(tools, false);
            }
        }

        // 3. Uninstall and reinstall the ones WinGet refuses to upgrade in place, after a confirmation.
        bool go;
        try
        {
            var confirm = new ContentDialog
            {
                Title = $"Reinstall {mismatched.Count} app(s)?",
                Content = "WinGet can only upgrade these by removing the current version first:\n\n"
                    + string.Join("\n", mismatched.Select(a => $"• {a.Name} ({a.Id})"))
                    + "\n\nEach one is uninstalled, then the latest version is installed. Close them first and save any work. Settings may not be kept.",
                PrimaryButtonText = "Reinstall", CloseButtonText = "Not now",
                XamlRoot = Content.XamlRoot, RequestedTheme = ((FrameworkElement)Content).RequestedTheme
            };
            go = await confirm.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (Exception e) { Log(e.Message); go = false; }

        int failures = 0;
        try
        {
            if (!go) { status.Text = $"{mismatched.Count} app(s) still need a reinstall to upgrade. Use Uninstall / reinstall an app when ready."; return; }
            foreach (var app in mismatched)
            {
                if (cancelRequested) break;
                var remove = AddBar($"Uninstall {app.Name}");
                var install = AddBar($"Install latest {app.Name}");
                string target = $" -e --id {app.Id} --source winget";
                status.Text = $"Uninstalling {app.Id}…";
                remove.Set(TaskBar.State.Running, "Running");
                int removed = await Launch(winget, "uninstall" + target + " --silent --accept-source-agreements --disable-interactivity");
                if (cancelRequested) { remove.Set(TaskBar.State.Skipped, "Cancelled"); break; }
                if (removed != 0 && removed != NoInstalledPackage)
                {
                    remove.Set(TaskBar.State.Failed, $"Failed, exit 0x{removed:X8}");
                    install.Set(TaskBar.State.Skipped, "Not run: uninstall failed");
                    failures++;
                    continue;
                }
                remove.Set(TaskBar.State.Done, "Removed");
                status.Text = $"Installing the latest {app.Id}…";
                install.Set(TaskBar.State.Running, "Running");
                int installed = await Launch(winget, "install" + target + " --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
                if (cancelRequested) { install.Set(TaskBar.State.Skipped, "Cancelled"); break; }
                if (installed == 0) install.Set(TaskBar.State.Done, "Installed");
                else { install.Set(TaskBar.State.Failed, $"Failed, exit 0x{installed:X8}. {app.Id} is uninstalled."); failures++; }
            }
            status.Text = cancelRequested ? "Cancelled. Check the bars for any app left uninstalled."
                : failures == 0 ? $"Reinstalled {mismatched.Count} app(s) at their latest version."
                : $"{failures} app(s) could not be reinstalled. Check the log.";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            CloseBars(cancelRequested ? "Cancelled" : "Not run");
            Log(status.Text);
            Report("app-reinstall", bars.Any(b => b.Current == TaskBar.State.Failed), "tech-mismatch retry: " + status.Text);
            LockForAppTask(tools, false);
        }
    }

    // `winget upgrade` with no package lists what still has an upgrade. Rows whose ID is cut off are skipped.
    async Task<List<(string Name, string Id)>> PendingUpgrades(string winget)
    {
        string args = "upgrade --include-unknown --source winget --accept-source-agreements --disable-interactivity";
        Log($"{Path.GetFileName(winget)} {args}");
        var start = new ProcessStartInfo(winget, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        using var p = Process.Start(start) ?? throw new InvalidOperationException("Could not start WinGet.");
        string text = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        Log($"Exit {p.ExitCode} (0x{p.ExitCode:X8})");
        var found = new List<(string, string)>();
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
        int header = lines.FindIndex(l => l.StartsWith("Name") && l.Contains(" Id ") && l.Contains("Available"));
        if (header < 0) return found;
        int idAt = lines[header].IndexOf(" Id ") + 1, versionAt = lines[header].IndexOf("Version");
        foreach (var row in lines.Skip(header + 2))
        {
            if (row.Length <= versionAt) continue;
            string name = row[..idAt].Trim(), id = row[idAt..versionAt].Trim();
            if (name.Length == 0 || id.Length == 0 || id.Contains(' ')) continue;
            if (id.EndsWith('…')) { Log($"Skipped {name}: its ID is cut off in WinGet's table."); continue; }
            found.Add((name, id));
            Log($"Pending upgrade: {name} ({id})");
        }
        return found;
    }
}
