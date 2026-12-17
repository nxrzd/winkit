using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// One-click repair for the new Microsoft Teams (MSIX package MSTeams, WinGet ID Microsoft.Teams):
// close it, uninstall it, then install the current release from the WinGet community source.
internal sealed partial class Dashboard
{
    const string TeamsId = "Microsoft.Teams";
    const int NoInstalledPackage = unchecked((int)0x8A150014);
    readonly Button teams = new() { Content = "Reinstall Microsoft Teams" };

    void WireTeams(StackPanel tools)
    {
        ToolTipService.SetToolTip(teams, "Closes Teams, uninstalls it and installs the current release with WinGet.");
        teams.Click += async (_, _) => await ReinstallTeams(tools);
    }

    async Task ReinstallTeams(StackPanel tools)
    {
        var confirm = new ContentDialog
        {
            Title = "Reinstall Microsoft Teams?",
            Content = "Teams will be closed, uninstalled for this user and installed again from WinGet. Unsaved drafts in Teams may be lost. Signing in again may be needed. Internet access is required.",
            PrimaryButtonText = "Reinstall", CloseButtonText = "Cancel", XamlRoot = Content.XamlRoot,
            RequestedTheme = ((FrameworkElement)Content).RequestedTheme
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

        repair.IsEnabled = run.IsEnabled = scan.IsEnabled = teams.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = false;
        Busy(true);
        ResetBars();
        var close = AddBar("Close Microsoft Teams");
        var remove = AddBar("Uninstall Microsoft Teams");
        var install = AddBar("Install Microsoft Teams");
        const string quiet = " --silent --disable-interactivity --accept-source-agreements";
        try
        {
            status.Text = "Closing Microsoft Teams…";
            close.Set(TaskBar.State.Running, "Running");
            int closed = 0;
            foreach (var p in Process.GetProcessesByName("ms-teams"))
            {
                using (p)
                {
                    try { p.Kill(true); p.WaitForExit(5000); closed++; }
                    catch (Exception e) { Log($"Could not close Teams process {p.Id}: {e.Message}"); }
                }
            }
            close.Set(TaskBar.State.Done, closed > 0 ? $"Closed {closed} process(es)" : "Not running");

            status.Text = "Uninstalling Microsoft Teams…";
            remove.Set(TaskBar.State.Running, "Running");
            int removed = await Launch(winget, $"uninstall -e --id {TeamsId}" + quiet);
            if (removed == NoInstalledPackage) remove.Set(TaskBar.State.Done, "Was not installed");
            else if (removed != 0)
            {
                remove.Set(TaskBar.State.Failed, $"Failed, exit 0x{removed:X8}");
                status.Text = "Teams could not be uninstalled, so it was not reinstalled. Check the log.";
                return;
            }
            else remove.Set(TaskBar.State.Done, "Removed");

            status.Text = "Installing Microsoft Teams…";
            install.Set(TaskBar.State.Running, "Running");
            int installed = await Launch(winget, $"install -e --source winget --id {TeamsId}" + quiet + " --accept-package-agreements");
            bool ok = installed == 0;
            install.Set(ok ? TaskBar.State.Done : TaskBar.State.Failed, ok ? "Installed" : $"Failed, exit 0x{installed:X8}");
            status.Text = ok ? "Microsoft Teams reinstalled. Open it from Start and sign in." : "Teams was removed but the install failed. Check the log and try again.";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            CloseBars("Not run");
            Log(status.Text);
            repair.IsEnabled = run.IsEnabled = scan.IsEnabled = teams.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = true;
            Busy(false);
        }
    }
}
