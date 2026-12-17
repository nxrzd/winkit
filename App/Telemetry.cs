using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// Anonymous usage and error reports.
//
// On by default and switched off with the toggle in the header; the choice is stored in
// %LOCALAPPDATA%\WinKit\telemetry.txt. Reports go only to the endpoint baked in at build time
// (MSBuild property TelemetryEndpoint, see Directory.Build.props). With no endpoint nothing is sent at all.
// The app holds no key or token: the receiving service is responsible for its own validation.
//
// A report holds: the action (scan, run, WinGet setup, app list, uninstall or reinstall), its outcome and exit codes, how long it took,
// the WinKit version, the Windows build and basic hardware (manufacturer, model, chipset platform, graphics
// vendors). A failed action also carries the anonymous hardware report and the last output lines, with the
// user name, computer name, domain, profile paths, e-mail, IP and MAC addresses removed.
// There is no user, device or install ID, so reports cannot be linked to each other or to a person.
// A copy of the last report sent is kept in the Logs folder as telemetry-last.json.
internal sealed partial class Dashboard
{
    static readonly string? TelemetryEndpoint = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "TelemetryEndpoint")?.Value is { Length: > 0 } url
        && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;

    static readonly HttpClient TelemetryClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly string telemetryPreference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinKit", "telemetry.txt");
    readonly ToggleSwitch telemetryToggle = new() { OnContent = "Send anonymous usage reports", OffContent = "Usage reports off", HorizontalAlignment = HorizontalAlignment.Right };
    readonly List<int> exitCodes = [];
    DateTime actionStarted = DateTime.Now;

    bool TelemetryOn
    {
        get
        {
            try { return !File.Exists(telemetryPreference) || !File.ReadAllText(telemetryPreference).Trim().Equals("off", StringComparison.OrdinalIgnoreCase); }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }

    // The header switch, plus a one-time notice the first time WinKit opens.
    UIElement TelemetryControls()
    {
        bool firstRun = !File.Exists(telemetryPreference);
        telemetryToggle.IsOn = TelemetryOn;
        ToolTipService.SetToolTip(telemetryToggle, TelemetryEndpoint == null
            ? "No report service is configured in this build, so nothing is sent."
            : "Anonymous: action results, exit codes, Windows build and basic hardware. No names, IDs or addresses.");
        telemetryToggle.Toggled += (_, _) =>
        {
            SaveTelemetryChoice(telemetryToggle.IsOn);
            Log(telemetryToggle.IsOn ? "Anonymous usage reports switched on." : "Anonymous usage reports switched off. Nothing will be sent.");
        };
        var panel = new StackPanel { Spacing = 6 };
        if (firstRun)
        {
            var notice = new InfoBar
            {
                IsOpen = true, Severity = InfoBarSeverity.Informational, Title = "Anonymous usage reports are on",
                Message = "WinKit sends anonymous results of each task, with the Windows build and basic hardware, to help fix problems. "
                    + "No names, serial numbers or network addresses are included. You can switch this off at any time with the switch at the top right."
            };
            notice.Closed += (_, _) => SaveTelemetryChoice(telemetryToggle.IsOn);
            panel.Children.Add(notice);
        }
        return panel;
    }

    void SaveTelemetryChoice(bool on)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(telemetryPreference)!); File.WriteAllText(telemetryPreference, on ? "on" : "off"); }
        catch (Exception e) { Log("Cannot save the usage report setting: " + e.Message); }
    }

    void BeginAction()
    {
        exitCodes.Clear();
        actionStarted = DateTime.Now;
    }

    // Fire and forget. A report must never slow down or break the task it describes.
    void Report(string action, bool failed, string outcome)
    {
        if (!TelemetryOn) return;
        string payload;
        try { payload = BuildReport(action, failed, outcome); }
        catch (Exception e) { Startup.Write($"Usage report not built: {e.Message}"); return; }
        try { Directory.CreateDirectory(logDir); File.WriteAllText(Path.Combine(logDir, "telemetry-last.json"), payload); }
        catch (Exception e) { Startup.Write($"Usage report copy not saved: {e.Message}"); }
        if (TelemetryEndpoint == null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
                using var response = await TelemetryClient.PostAsync(TelemetryEndpoint, content);
                Startup.Write($"Usage report {action}: HTTP {(int)response.StatusCode}");
            }
            catch (Exception e) { Startup.Write($"Usage report {action} not sent: {e.Message}"); }
        });
    }

    string BuildReport(string action, bool failed, string outcome)
    {
        var system = Hardware.SystemInfo();
        object? detail = null;
        if (failed)
        {
            var tail = committed.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).TakeLast(80).Select(Scrub).ToList();
            detail = new
            {
                outputTail = tail,
                hardware = JsonSerializer.Deserialize<JsonElement>(Hardware.Report(machine, typeof(App).Assembly.GetName().Version?.ToString() ?? ""))
            };
        }
        var data = new
        {
            schema = 1,
            sentAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            winkit = typeof(App).Assembly.GetName().Version?.ToString() ?? "",
            windows = Hardware.WindowsVersion(),
            action,
            failed,
            outcome = Scrub(outcome),
            exitCodes = exitCodes.Select(c => $"0x{c:X8}").ToList(),
            seconds = Math.Round((DateTime.Now - actionStarted).TotalSeconds),
            hardware = new
            {
                manufacturer = system.GetValueOrDefault("SystemManufacturer", ""),
                model = system.GetValueOrDefault("SystemProductName", ""),
                family = system.GetValueOrDefault("SystemVersion", ""),
                platform = machine.Platform,
                graphics = machine.Gpus.Select(g => g.Vendor).Distinct().ToList(),
                oemPass = vendor
            },
            detail
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
    }

    static readonly Regex Email = new(@"[\w.+-]+@[\w-]+\.[\w.-]+", RegexOptions.Compiled);
    static readonly Regex Ipv4 = new(@"\b\d{1,3}(\.\d{1,3}){3}\b", RegexOptions.Compiled);
    static readonly Regex Mac = new(@"\b[0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}\b", RegexOptions.Compiled);
    static readonly Regex Profile = new(@"[A-Za-z]:\\Users\\[^\\\s""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Removes anything in an output line that could point to a person or a specific computer.
    internal static string Scrub(string text)
    {
        foreach (var secret in new[] { Environment.UserName, Environment.MachineName, Environment.UserDomainName })
            if (secret.Length > 2) text = Regex.Replace(text, Regex.Escape(secret), "<redacted>", RegexOptions.IgnoreCase);
        text = Profile.Replace(text, @"%USERPROFILE%");
        text = Email.Replace(text, "<email>");
        text = Mac.Replace(text, "<mac>");
        return Ipv4.Replace(text, "<ip>");
    }
}
