using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// "Uninstall / reinstall an app": pick any installed app that WinGet can manage, then uninstall it or
// uninstall it and install the latest version from the same source. Every step has a status bar, every
// WinGet call is logged with its exit code, and a reinstall stops before installing if the uninstall failed.
internal sealed record InstalledApp(string Id, string Name, string Source)
{
    public override string ToString() => Name.Length > 0 && Name != Id ? $"{Name}  ({Id})" : Id;
}

internal sealed partial class Dashboard
{
    const int NoInstalledPackage = unchecked((int)0x8A150014);
    const string AgreeSources = " --accept-source-agreements --disable-interactivity";

    readonly Button appTool = new() { Content = "Uninstall / reinstall an app" };
    readonly Button appUninstall = new() { Content = "Uninstall" };
    readonly Button appReinstall = new() { Content = "Reinstall latest" };
    readonly AutoSuggestBox appSearch = new() { PlaceholderText = "Search installed apps", MinWidth = 265, QueryIcon = new SymbolIcon(Symbol.Find) };
    readonly TextBlock appHint = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel appPanel = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    List<InstalledApp> installedApps = [];
    InstalledApp? chosenApp;

    UIElement AppToolPanel(StackPanel tools)
    {
        var box = new StackPanel { Spacing = 8 };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(appReinstall);
        actions.Children.Add(appUninstall);
        appPanel.Children.Add(appSearch);
        appPanel.Children.Add(actions);
        appPanel.Children.Add(appHint);
        box.Children.Add(appTool);
        box.Children.Add(appPanel);
        SetAppChoice(null);

        ToolTipService.SetToolTip(appTool, "List the installed apps WinGet can manage, then uninstall or reinstall one.");
        appTool.Click += async (_, _) =>
        {
            bool open = appPanel.Visibility != Visibility.Visible;
            appPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open && installedApps.Count == 0) await LoadInstalledApps(tools);
        };
        appSearch.TextChanged += (sender, e) =>
        {
            if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            string q = sender.Text.Trim();
            sender.ItemsSource = installedApps
                .Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(40).ToList();
            if (chosenApp != null && sender.Text != chosenApp.ToString()) SetAppChoice(null);
        };
        appSearch.GotFocus += (_, _) =>
        {
            if (appSearch.Text.Length == 0) { appSearch.ItemsSource = installedApps.Take(40).ToList(); appSearch.IsSuggestionListOpen = installedApps.Count > 0; }
        };
        appSearch.SuggestionChosen += (_, e) => SetAppChoice(e.SelectedItem as InstalledApp);
        appSearch.QuerySubmitted += (_, e) =>
        {
            var pick = e.ChosenSuggestion as InstalledApp
                ?? installedApps.FirstOrDefault(a => a.Id.Equals(e.QueryText.Trim(), StringComparison.OrdinalIgnoreCase)
                    || a.Name.Equals(e.QueryText.Trim(), StringComparison.OrdinalIgnoreCase));
            SetAppChoice(pick);
        };
        appUninstall.Click += async (_, _) => { if (chosenApp != null) await ChangeApp(chosenApp, false, tools); };
        appReinstall.Click += async (_, _) => { if (chosenApp != null) await ChangeApp(chosenApp, true, tools); };
        return box;
    }

    void SetAppChoice(InstalledApp? app)
    {
        chosenApp = app;
        appUninstall.IsEnabled = appReinstall.IsEnabled = app != null;
        appHint.Text = app == null
            ? (installedApps.Count > 0 ? $"{installedApps.Count} installed apps can be managed by WinGet. Type to search." : "")
            : $"Selected {app.Id} from the {app.Source} source.";
    }

    void LockForAppTask(StackPanel tools, bool locked)
    {
        repair.IsEnabled = run.IsEnabled = scan.IsEnabled = appTool.IsEnabled = !locked;
        tasks.IsHitTestVisible = tools.IsHitTestVisible = !locked;
        Busy(locked);
    }

    // `winget export` lists every installed package that a configured source can match, with exact IDs.
    // `winget list` only adds display names; its table can truncate, so it is used for names alone.
    async Task LoadInstalledApps(StackPanel tools)
    {
        string? winget = Winget();
        if (winget == null)
        {
            repair.Visibility = Visibility.Visible;
            appHint.Text = status.Text = "WinGet is missing. Select Set up WinGet first.";
            Log(status.Text);
            return;
        }
        LockForAppTask(tools, true);
        ResetBars();
        BeginAction();
        var bar = AddBar("Read installed apps");
        bar.Set(TaskBar.State.Running, "Running");
        status.Text = "Reading the apps WinGet can manage…";
        string file = Path.Combine(Path.GetTempPath(), $"winkit-export-{Guid.NewGuid():N}.json");
        try
        {
            int code = await Launch(winget, $"export -o \"{file}\"" + AgreeSources);
            // Export returns a non-zero code when some installed packages have no source match, but still writes the file.
            if (!File.Exists(file)) throw new InvalidOperationException($"WinGet export failed (exit 0x{code:X8}), no list was written.");
            var apps = new List<InstalledApp>();
            using (var json = JsonDocument.Parse(await File.ReadAllTextAsync(file)))
            {
                foreach (var source in json.RootElement.GetProperty("Sources").EnumerateArray())
                {
                    string name = source.GetProperty("SourceDetails").GetProperty("Name").GetString() ?? "winget";
                    foreach (var package in source.GetProperty("Packages").EnumerateArray())
                        if (package.GetProperty("PackageIdentifier").GetString() is string id && id.Length > 0)
                            apps.Add(new InstalledApp(id, id, name));
                }
            }
            var names = await ReadDisplayNames(winget);
            installedApps = apps
                .Select(a => names.TryGetValue(a.Id, out var n) ? a with { Name = n } : a)
                .DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Log($"WinGet can manage {installedApps.Count} installed app(s).");
            bar.Set(TaskBar.State.Done, $"{installedApps.Count} apps");
            status.Text = "Search for an app, then choose Reinstall latest or Uninstall.";
        }
        catch (Exception e)
        {
            bar.Set(TaskBar.State.Failed, "Failed");
            status.Text = "Could not read installed apps: " + e.Message;
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            CloseBars(cancelRequested ? "Cancelled" : "Not run");
            Log(status.Text);
            Report("app-list", bar.Current == TaskBar.State.Failed, status.Text);
            LockForAppTask(tools, false);
            SetAppChoice(null);
        }
    }

    // Best effort: maps package IDs to the names shown in `winget list`. Any parsing problem just leaves IDs.
    async Task<Dictionary<string, string>> ReadDisplayNames(string winget)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var start = new ProcessStartInfo(winget, "list" + AgreeSources)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var p = Process.Start(start)!;
            string text = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            // Keep only what a console would show after each carriage return.
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
            int header = lines.FindIndex(l => l.StartsWith("Name") && l.Contains(" Id ") && l.Contains("Version"));
            if (header < 0) return names;
            int idAt = lines[header].IndexOf(" Id ") + 1, versionAt = lines[header].IndexOf("Version");
            foreach (var row in lines.Skip(header + 2))
            {
                if (row.Length <= versionAt) continue;
                string name = row[..idAt].Trim(), id = row[idAt..versionAt].Trim();
                if (name.Length > 0 && id.Length > 0 && !id.EndsWith('…')) names.TryAdd(id, name);
            }
        }
        catch (Exception e) { Log("Could not read app names: " + e.Message); }
        return names;
    }

    async Task ChangeApp(InstalledApp app, bool reinstall, StackPanel tools)
    {
        var confirm = new ContentDialog
        {
            Title = reinstall ? $"Reinstall {app.Name}?" : $"Uninstall {app.Name}?",
            Content = (reinstall
                    ? $"{app.Id} will be uninstalled, then the latest version will be installed from the {app.Source} source. "
                    : $"{app.Id} will be uninstalled. ")
                + "Close the app first and save any open work. Its settings may not be kept. The installer may ask for administrator approval.",
            PrimaryButtonText = reinstall ? "Reinstall" : "Uninstall", CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot, RequestedTheme = ((FrameworkElement)Content).RequestedTheme
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        string? winget = Winget();
        if (winget == null)
        {
            repair.Visibility = Visibility.Visible;
            status.Text = "WinGet is missing. Select Set up WinGet first. Nothing was changed.";
            Log(status.Text);
            return;
        }

        LockForAppTask(tools, true);
        ResetBars();
        BeginAction();
        var remove = AddBar($"Uninstall {app.Name}");
        var install = reinstall ? AddBar($"Install latest {app.Name}") : null;
        var verify = AddBar(reinstall ? "Check it is installed" : "Check it is removed");
        string target = $" -e --id {app.Id} --source {app.Source}";
        try
        {
            // New Teams keeps running in the background and blocks its own removal.
            if (app.Id.Equals("Microsoft.Teams", StringComparison.OrdinalIgnoreCase))
                foreach (var p in Process.GetProcessesByName("ms-teams"))
                    using (p) { try { p.Kill(true); p.WaitForExit(5000); Log($"Closed Teams process {p.Id}."); } catch (Exception e) { Log($"Could not close Teams: {e.Message}"); } }

            status.Text = $"Uninstalling {app.Id}…";
            remove.Set(TaskBar.State.Running, "Running");
            int removed = await Launch(winget, "uninstall" + target + " --silent" + AgreeSources);
            if (cancelRequested)
            {
                remove.Set(TaskBar.State.Skipped, "Cancelled");
                status.Text = $"Cancelled while uninstalling {app.Id}. Check whether it is still installed before trying again.";
                return;
            }
            if (removed == NoInstalledPackage) remove.Set(TaskBar.State.Done, "Was not installed");
            else if (removed != 0)
            {
                remove.Set(TaskBar.State.Failed, $"Failed, exit 0x{removed:X8}");
                status.Text = $"{app.Id} could not be uninstalled{(reinstall ? ", so it was not reinstalled" : "")}. Check the log.";
                return;
            }
            else remove.Set(TaskBar.State.Done, "Removed");

            if (install != null)
            {
                status.Text = $"Installing the latest {app.Id}…";
                install.Set(TaskBar.State.Running, "Running");
                int installed = await Launch(winget, "install" + target + " --silent --accept-package-agreements" + AgreeSources);
                if (cancelRequested)
                {
                    install.Set(TaskBar.State.Skipped, "Cancelled");
                    status.Text = $"Cancelled while installing {app.Id}. It may not be installed now; choose Reinstall latest again to finish.";
                    return;
                }
                if (installed != 0)
                {
                    install.Set(TaskBar.State.Failed, $"Failed, exit 0x{installed:X8}");
                    status.Text = $"{app.Id} was removed but the install failed. Check the log, then try Reinstall again.";
                    return;
                }
                install.Set(TaskBar.State.Done, "Installed");
            }

            // Confirm the end state with WinGet itself rather than trusting the exit codes alone.
            verify.Set(TaskBar.State.Running, "Running");
            int found = await Launch(winget, "list" + target + AgreeSources);
            bool present = found == 0;
            bool ok = reinstall ? present : !present;
            verify.Set(ok ? TaskBar.State.Done : TaskBar.State.Failed, present ? "Installed" : "Not installed");
            status.Text = ok
                ? (reinstall ? $"{app.Id} reinstalled at the latest version." : $"{app.Id} uninstalled.")
                : (reinstall ? $"WinGet does not list {app.Id} after installing. Check the log." : $"WinGet still lists {app.Id}. It may need a restart or a manual uninstall.");
            if (ok && !reinstall) { installedApps.Remove(app); appSearch.Text = ""; SetAppChoice(null); }
        }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            CloseBars(cancelRequested ? "Cancelled" : "Not run");
            Log(status.Text);
            // The package ID is a public WinGet catalog name, kept so failures can be grouped by app.
            Report(reinstall ? "app-reinstall" : "app-uninstall", bars.Any(b => b.Current == TaskBar.State.Failed), $"{app.Id}: {status.Text}");
            LockForAppTask(tools, false);
            if (chosenApp != null) SetAppChoice(chosenApp);
        }
    }
}
