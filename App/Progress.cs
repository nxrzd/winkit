using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;

namespace WinKit;

// Progress, output streaming and the small extra actions (Exit, Suggest changes, Adobe policy status).
internal sealed partial class Dashboard
{
    // ---- Spinner ---------------------------------------------------------------------------------------------
    // The same four frames WinGet uses. One glyph is redrawn in place next to the status line while any task
    // runs, and it is cleared when the task ends. This is the dashboard's only progress indicator.
    static readonly string[] Frames = ["-", "\\", "|", "/"];
    readonly TextBlock spinner = new()
    {
        FontFamily = new FontFamily("Consolas"), Width = 14, Text = "",
        VerticalAlignment = VerticalAlignment.Top
    };
    Microsoft.UI.Dispatching.DispatcherQueueTimer? spin;
    int frame, busyCount;

    StackPanel StatusRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(spinner);
        row.Children.Add(status);
        return row;
    }

    void Busy(bool on)
    {
        busyCount = Math.Max(0, busyCount + (on ? 1 : -1));
        exit.IsEnabled = busyCount == 0;
        if (busyCount == (on ? 1 : 0)) ShowCancel(on);
        if (busyCount > 0)
        {
            if (spin != null) return;
            spin = DispatcherQueue.CreateTimer();
            spin.Interval = TimeSpan.FromMilliseconds(100);
            spin.IsRepeating = true;
            spin.Tick += (_, _) =>
            {
                string f = Frames[frame++ % Frames.Length];
                spinner.Text = f;
                TickBars(f);
            };
            spinner.Text = Frames[frame++ % Frames.Length];
            spin.Start();
        }
        else
        {
            spin?.Stop();
            spin = null;
            spinner.Text = "";
        }
    }

    // ---- Output box ------------------------------------------------------------------------------------------
    // Finished lines are kept in `committed` and written to the log file. `live` is the one line a tool is still
    // redrawing with carriage returns (WinGet's spinner and download bar). It is shown under the finished lines,
    // replaced in place on every redraw, and never written to the log.
    string committed = "";
    string live = "";
    static readonly Regex Escapes = new(@"\x1B(\[[0-9;?]*[ -/]*[@-~]|\][^\x07\x1B]*(\x07|\x1B\\)|[@-Z\\-_])", RegexOptions.Compiled);

    void RenderOutput()
    {
        if (committed.Length > 16000) committed = committed[^16000..];
        output.Text = live.Length > 0 ? committed + live : committed;
        ScrollLog();
    }

    void SetLive(string text)
    {
        text = Escapes.Replace(text, "").TrimEnd();
        if (text.Trim().Length == 0) text = "";
        if (text == live) return;
        live = text;
        RenderOutput();
    }

    // Reads a child's output the way a console would show it. '\n' ends a line. A bare '\r' returns to the start
    // of the line, so whatever follows redraws it instead of starting a new one.
    async Task Stream(StreamReader reader)
    {
        var line = new StringBuilder();
        var buffer = new char[1024];
        bool carriage = false;
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory())) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                char c = buffer[i];
                if (carriage && c != '\n') line.Clear();
                carriage = false;
                if (c == '\r') carriage = true;
                else if (c == '\n')
                {
                    string done = Escapes.Replace(line.ToString(), "");
                    line.Clear();
                    SetLive("");
                    if (done.Trim().Length > 1) { Log(done); WatchForTechMismatch(done); }
                }
                else line.Append(c);
            }
            SetLive(line.ToString());
        }
        string rest = Escapes.Replace(line.ToString(), "");
        SetLive("");
        if (rest.Trim().Length > 1) Log(rest);
    }

    // ---- Extra actions ---------------------------------------------------------------------------------------
    readonly Button exit = new() { Content = "Exit" };
    readonly Button suggest = new() { Content = "Suggest changes" };

    void WireExtraActions()
    {
        // 0 exits, as in the other nxrzd console tools. It is disabled while a task runs.
        exit.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = Windows.System.VirtualKey.Number0 });
        exit.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = Windows.System.VirtualKey.NumberPad0 });
        ToolTipService.SetToolTip(exit, "Close WinKit (0)");
        exit.Click += (_, _) => Close();

        ToolTipService.SetToolTip(suggest, "Open a new GitHub issue for WinKit in your browser. Nothing is sent until you submit it there.");
        suggest.Click += (_, _) =>
        {
            try
            {
                string version = typeof(App).Assembly.GetName().Version?.ToString() ?? "";
                string body = $"WinKit {version}, Windows build {Environment.OSVersion.Version.Build}\n\n**What would you change?**\n\n";
                string url = "https://github.com/nxrzd/winkit/issues/new?title=" + Uri.EscapeDataString("Suggestion: ")
                    + "&body=" + Uri.EscapeDataString(body);
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception e) { Log(e.Message); }
        };
    }

    // ---- Adobe policy status ---------------------------------------------------------------------------------
    // The registry value accpatch manages. Read only; WinKit never changes it.
    const string AppxPolicy = @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Appx";

    static string AdobePolicyStatus()
    {
        try
        {
            object? value = Registry.GetValue(AppxPolicy, "AllowAllTrustedApps", null);
            return value == null ? "Disabled (AllowAllTrustedApps not set)" : $"Enabled (AllowAllTrustedApps = {value})";
        }
        catch (Exception e) { return "Unknown (" + e.Message + ")"; }
    }
}
