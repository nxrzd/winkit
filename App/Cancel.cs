using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// Cancel for anything WinKit runs: Scan, Run (installs and "Upgrade installed apps"), WinGet setup and app
// uninstall/reinstall. It stops the WinGet command that is running now, with its installer, and skips every task
// still waiting. A task in the separate administrator console cannot be stopped from here; the queue stops
// as soon as it finishes.
internal sealed partial class Dashboard
{
    readonly Button cancel = new() { Content = "Cancel", Visibility = Visibility.Collapsed };
    Process? running;
    bool runningAdmin;
    bool cancelRequested;

    void WireCancel()
    {
        ToolTipService.SetToolTip(cancel, "Stop the running task and skip the rest of the queue.");
        cancel.Click += async (_, _) => await RequestCancel();
    }

    // Called from Busy when the first task starts and the last one ends.
    void ShowCancel(bool busy)
    {
        if (busy) cancelRequested = false;
        cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        cancel.IsEnabled = busy;
    }

    async Task RequestCancel()
    {
        if (cancelRequested) return;
        var confirm = new ContentDialog
        {
            Title = "Cancel the running task?",
            Content = "The WinGet command that is running now is stopped and the remaining tasks are skipped. "
                + "An app whose installer is stopped part-way may be left half-updated; run the same task again to finish it. "
                + "A task in the administrator console finishes first.",
            PrimaryButtonText = "Cancel task", CloseButtonText = "Keep running",
            XamlRoot = Content.XamlRoot, RequestedTheme = ((FrameworkElement)Content).RequestedTheme
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary || busyCount == 0) return;
        cancelRequested = true;
        cancel.IsEnabled = false;
        status.Text = "Cancelling…";
        Log("Cancel requested.");
        if (running is { } p && !runningAdmin)
        {
            try { if (!p.HasExited) { p.Kill(true); Log($"Stopped {p.ProcessName} and its child processes."); } }
            catch (Exception e) { Log("Could not stop the running command: " + e.Message); }
        }
        else if (running != null) Log("The administrator console task keeps running. The queue stops when it finishes.");
    }
}
