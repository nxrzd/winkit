using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace WinKit;

// Things that run in the terminal at the bottom of the dashboard: accpatch's policy switch, the activation
// check, Talon, plus the terminal's own "Resizable" option.
internal sealed partial class Dashboard
{
    // ---- Resizable terminal ----------------------------------------------------------------------------------
    const double TerminalMin = 120, TerminalDefault = 160;
    readonly CheckBox resizable = new() { Content = "Resizable?" };
    readonly Thumb grip = new() { Height = 8, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };

    UIElement TerminalPanel()
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(output);
        panel.Children.Add(grip);
        panel.Children.Add(resizable);
        ToolTipService.SetToolTip(grip, "Drag to resize the terminal");
        ToolTipService.SetToolTip(resizable, "Drag the bar under the terminal to resize it. It stays inside the WinKit window.");
        resizable.Checked += (_, _) => grip.Visibility = Visibility.Visible;
        resizable.Unchecked += (_, _) => { grip.Visibility = Visibility.Collapsed; output.Height = TerminalDefault; };
        grip.DragDelta += (_, e) => output.Height = ClampTerminal(output.Height + e.VerticalChange);
        // Shrinking the window keeps the terminal inside it.
        SizeChanged += (_, _) => { if (resizable.IsChecked == true) output.Height = ClampTerminal(output.Height); };
        return panel;
    }

    // At most the window's content height minus room for the status line and the grip, so it never leaves the window.
    double ClampTerminal(double height)
    {
        double window = (Content as FrameworkElement)?.ActualHeight ?? 600;
        double max = Math.Max(TerminalMin, window - 140);
        return Math.Clamp(height, TerminalMin, max);
    }

    // ---- accpatch in the terminal ----------------------------------------------------------------------------
    readonly TextBlock adobeStatus = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
    readonly Button adobeEnable = new() { Content = "Enable" };
    readonly Button adobeDisable = new() { Content = "Disable" };

    UIElement AdobePanel(StackPanel tools)
    {
        var panel = new StackPanel { Spacing = 6 };
        adobeStatus.Text = $"Adobe policy (accpatch): {AdobePolicyStatus()}";
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(adobeEnable);
        row.Children.Add(adobeDisable);
        panel.Children.Add(adobeStatus);
        panel.Children.Add(row);
        ToolTipService.SetToolTip(adobeEnable, "Sets AllowAllTrustedApps = 1 (administrator). Same as accpatch option 1.");
        ToolTipService.SetToolTip(adobeDisable, "Removes AllowAllTrustedApps (administrator). Same as accpatch option 2.");
        adobeEnable.Click += async (_, _) => await RunAdobe(true, tools);
        adobeDisable.Click += async (_, _) => await RunAdobe(false, tools);
        return panel;
    }

    async Task RunAdobe(bool enable, StackPanel tools)
    {
        LockForAppTask(tools, true);
        ResetBars();
        BeginAction();
        var bar = AddBar(enable ? "Enable Adobe policy" : "Disable Adobe policy");
        try
        {
            bar.Set(TaskBar.State.Running, "Running in the administrator console");
            status.Text = enable ? "Enabling the Adobe policy…" : "Disabling the Adobe policy…";
            int code = await Launch(worker, enable ? "adobe-enable" : "adobe-disable", true);
            bar.Set(code == 0 ? TaskBar.State.Done : TaskBar.State.Failed, code == 0 ? "Done" : code == 5 ? "Administrator approval needed" : $"Returned {code}");
            status.Text = $"Adobe policy: {AdobePolicyStatus()}";
        }
        catch (Exception e) { bar.Set(TaskBar.State.Failed, "Not started"); status.Text = e.Message; }
        finally
        {
            adobeStatus.Text = $"Adobe policy (accpatch): {AdobePolicyStatus()}";
            Log(status.Text);
            LockForAppTask(tools, false);
        }
    }

    // ---- Activation ------------------------------------------------------------------------------------------
    // Shows the licence state in the terminal (slmgr, no administrator needed) and opens Settings > Activation,
    // where a product key or digital licence is managed.
    async Task ShowActivation(StackPanel tools)
    {
        LockForAppTask(tools, true);
        ResetBars();
        var bar = AddBar("Windows activation status");
        try
        {
            bar.Set(TaskBar.State.Running, "Running");
            string cscript = Path.Combine(Environment.SystemDirectory, "cscript.exe");
            string slmgr = Path.Combine(Environment.SystemDirectory, "slmgr.vbs");
            int a = await Launch(cscript, $"//nologo \"{slmgr}\" /xpr");
            int b = await Launch(cscript, $"//nologo \"{slmgr}\" /dli");
            bar.Set(a == 0 && b == 0 ? TaskBar.State.Done : TaskBar.State.Failed, a == 0 && b == 0 ? "Shown in the terminal" : "slmgr returned an error");
            Process.Start(new ProcessStartInfo("ms-settings:activation") { UseShellExecute = true });
            status.Text = "Activation status is in the terminal. Settings > Activation is open to enter a product key if needed.";
        }
        catch (Exception e) { bar.Set(TaskBar.State.Failed, "Failed"); status.Text = e.Message; }
        finally { Log(status.Text); LockForAppTask(tools, false); }
    }

    // ---- Talon (Debloat Windows) -----------------------------------------------------------------------------
    readonly CheckBox talon = new() { Content = "Debloat Windows (Talon)" };

    // Two confirmations: what Talon is, then the fresh-install warning. False unticks the box.
    async Task<bool> ConfirmTalon()
    {
        var root = Content.XamlRoot;
        var theme = ((FrameworkElement)Content).RequestedTheme;
        var first = new ContentDialog
        {
            Title = "Debloat Windows with Talon?",
            Content = "Talon by Raven removes preinstalled apps and changes Windows settings in one pass. "
                + "WinKit runs Raven's official installer command, irm https://debloat.win | iex, as administrator in a separate window, "
                + "after every other selected task. It downloads Raven's current script, which WinKit does not pin or check.",
            PrimaryButtonText = "Continue", CloseButtonText = "Cancel", XamlRoot = root, RequestedTheme = theme
        };
        if (await first.ShowAsync() != ContentDialogResult.Primary) { talon.IsChecked = false; return false; }
        var second = new ContentDialog
        {
            Title = "Only use Talon on a fresh Windows install",
            Content = "Talon makes broad changes that are hard to undo. On a computer that is already in use it can remove apps, "
                + "settings and data that people rely on. Only continue on a freshly installed Windows that holds no personal files, "
                + "and make sure anything important is backed up. Talon may restart the computer when it finishes.",
            PrimaryButtonText = "I understand, debloat", CloseButtonText = "Cancel", XamlRoot = root, RequestedTheme = theme
        };
        if (await second.ShowAsync() != ContentDialogResult.Primary) { talon.IsChecked = false; return false; }
        Log("Talon confirmed (fresh install warning accepted).");
        return true;
    }

    async Task<bool> RunTalon(TaskBar bar)
    {
        string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string transcript = Path.Combine(logDir, $"talon-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        Directory.CreateDirectory(logDir);
        bar.Set(TaskBar.State.Running, "Running in the administrator console");
        status.Text = "Running Talon in the administrator console…";
        string command = $"Start-Transcript -LiteralPath '{transcript.Replace("'", "''")}' | Out-Null; "
            + "try { irm https://debloat.win | iex } finally { Stop-Transcript | Out-Null }";
        int code = await Launch(ps, $"-NoProfile -Command \"{command}\"", true);
        if (File.Exists(transcript)) foreach (var line in File.ReadLines(transcript).TakeLast(250)) Log(line);
        else Log("Talon's transcript is in the administrator account's WinKit Logs folder.");
        bool ok = code == 0;
        bar.Set(ok ? TaskBar.State.Done : TaskBar.State.Failed, ok ? "Finished" : $"Returned {code}");
        return ok;
    }
}
