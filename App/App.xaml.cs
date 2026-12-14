using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using System.Diagnostics;

namespace WinKit;

public partial class App : Application
{
    Window? window;
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Startup.Write($"CLR failure: {e.ExceptionObject}");
        UnhandledException += (_, e) => Startup.Write($"XAML failure: {e.Message} {e.Exception}");
        Startup.Write($"Starting {typeof(App).Assembly.GetName().Version} on {Environment.OSVersion.Version}");
        if (Environment.GetEnvironmentVariable("WINUI_DIAGNOSTICS") == "1")
            DebugSettings.XamlResourceReferenceFailed += (_, e) => Startup.Write(e.Message);
        try { InitializeComponent(); }
        catch (Exception e) { Startup.Write($"Resources: {e}"); throw; }
        Startup.Write("Resources loaded");
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Startup.Write("Creating window");
            window = new Dashboard();
            window.Activate();
            Startup.Write("Activated");
        }
        catch (Exception e) { Startup.Write($"Launch failed: {e}"); throw; }
    }
}

internal sealed class Dashboard : Window
{
    const string Bios = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";
    static string Field(string key) => Registry.GetValue(Bios, key, "")?.ToString() ?? "";
    readonly bool lenovo = Field("SystemManufacturer").Contains("Lenovo", StringComparison.OrdinalIgnoreCase);
    readonly string worker = Path.Combine(AppContext.BaseDirectory, "worker", "WinKit.Worker.exe");
    readonly string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinKit", "Logs");
    readonly string logName = DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log";
    readonly StackPanel tasks = new() { Spacing = 6 };
    readonly TextBlock output = new() { IsTextSelectionEnabled = true, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
    readonly ScrollViewer history = new() { Height = 195 };
    readonly ProgressBar bar = new() { Height = 4 };
    readonly TextBlock status = new() { Text = "Ready", TextWrapping = TextWrapping.Wrap };
    readonly Button run = new() { Content = "Run selected" };
    readonly Button scan = new() { Content = "Scan updates" };
    readonly CheckBox software = Choice("Windows updates", true), drivers = Choice("Hardware drivers via Windows Update", true);
    readonly CheckBox apps = Choice("Upgrade installed apps via WinGet");
    readonly CheckBox oem = Choice("Request Lenovo driver updates via SU Helper");
    readonly ComboBox vantage = new() { MinWidth = 265 };
    readonly Dictionary<CheckBox,string> packages = new();
    static CheckBox Choice(string label, bool on = false) => new() { Content = label, IsChecked = on };
    static TextBlock Label(string s, double size = 14) => new() { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap };
    static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    public Dashboard()
    {
        Title = "WinKit   /   PC setup";
        Startup.Write("Creating dashboard controls");
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 940));
        var page = new StackPanel { Margin = new Thickness(32,20,32,24), Spacing = 12, MaxWidth = 1000 };

        page.Children.Add(Label("WinKit", 32));
        page.Children.Add(Label($"{Field("SystemManufacturer")}  {Field("SystemVersion")}  {Field("SystemProductName")}   /   Windows build {Environment.OSVersion.Version.Build}   /   x64", 16));
        var columns = new Grid { ColumnSpacing = 24 };
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var tools = new StackPanel { Spacing = 6 };
        Grid.SetColumn(tools, 1);
        columns.Children.Add(tasks);
        columns.Children.Add(tools);
        page.Children.Add(columns);
        tasks.Children.Add(Label("Maintenance", 21));
        foreach (var c in new[] {software, drivers, apps}) tasks.Children.Add(c);
        tasks.Children.Add(Label("Lenovo", 18));
        foreach (string name in new[] {"Skip Vantage","Commercial Vantage","Lenovo Vantage"}) vantage.Items.Add(name);
        vantage.SelectedIndex = 0;
        vantage.IsEnabled = oem.IsEnabled = lenovo;
        tasks.Children.Add(vantage);
        tasks.Children.Add(oem);
        tasks.Children.Add(Label(lenovo ? "SU Helper requires a separate enterprise installation." : "Unavailable on this manufacturer."));
        tools.Children.Add(Label("Optional software", 21));
        foreach (var (name,id) in new[] { ("Revo Uninstaller","RevoUninstaller.RevoUninstaller"), ("DiskGenius","Eassos.DiskGenius"), ("7-Zip","7zip.7zip"), ("Git","Git.Git"), ("PowerToys","Microsoft.PowerToys") })
        {
            var check = Choice(name);
            packages.Add(check,id);
            tools.Children.Add(check);
        }
        var links = Row();
        foreach (var (name,uri) in new[] { ("Activation","ms-settings:activation"), ("Talon docs","https://github.com/ravendevteam/talon"), ("Adobe repair","https://github.com/nxrzd/accpatch") })
            links.Children.Add(new HyperlinkButton { Content = name, NavigateUri = new Uri(uri) });
        tools.Children.Add(links);
        page.Children.Add(Label("WinGet tasks accept source and package agreements. Only select software and upgrades you’re authorized to install. WinKit never schedules a restart."));
        var actions = Row();

        var logs = new Button { Content = "Open logs" };
        actions.Children.Add(run); actions.Children.Add(scan); actions.Children.Add(logs);
        history.Content = output;
        page.Children.Add(actions); page.Children.Add(bar); page.Children.Add(status); page.Children.Add(history);
        logs.Click += (_,_) => { try { Directory.CreateDirectory(logDir); Process.Start(new ProcessStartInfo(logDir){UseShellExecute=true}); } catch(Exception e){ Log(e.Message); } };
        scan.Click += async (_,_) => await Execute(true, tools);
        run.Click += async (_,_) => await Execute(false, tools);

        Startup.Write("Attaching dashboard");
        var root = new StackPanel { MaxWidth = 1000, Spacing = 12, Margin = page.Margin };
        var pending = new Queue<UIElement>();
        while (page.Children.Count > 0) {
            pending.Enqueue(page.Children[0]);
            page.Children.RemoveAt(0);
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_,_) => {
            if (pending.Count == 0) {
                timer.Stop();
                Startup.Write("Dashboard loaded");
                return;
            }
            var child = pending.Dequeue();
            Startup.Write("Loading " + child.GetType().Name);
            root.Children.Add(child);
        };
        Content = new ScrollViewer { Content = root };
        timer.Start();
        status.Text = "Ready. Scan first to review Windows Update offers.";
    }

    void Log(string line)
    {
        string entry = $"[{DateTime.Now:T}] {line}\r\n";
        string content = output.Text + entry;
        output.Text = content.Length > 16000 ? content[^16000..] : content;

        history.ChangeView(null,history.ScrollableHeight,null,true);
        try { Directory.CreateDirectory(logDir); File.AppendAllText(Path.Combine(logDir,logName),entry); }
        catch (Exception e) { output.Text += "Cannot write log: " + e.Message; }
    }

    async Task<int> Launch(string file, string arguments, bool admin = false)
    {
        Log($"{Path.GetFileName(file)} {arguments}");
        var start = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = admin, CreateNoWindow = !admin,
            RedirectStandardOutput = !admin, RedirectStandardError = !admin
        };
        if (admin) start.Verb = "runas";
        using var p = Process.Start(start) ?? throw new Exception("Could not start process.");
        async Task Pump(StreamReader reader)
        {
            while (await reader.ReadLineAsync() is string line) if (line.Trim().Length > 1) Log(line);
        }
        if (!admin) await Task.WhenAll(Pump(p.StandardOutput),Pump(p.StandardError));
        await p.WaitForExitAsync();
        Log($"Exit {p.ExitCode} (0x{p.ExitCode:X8})");
        return p.ExitCode;
    }

    async Task Execute(bool preview, StackPanel tools)
    {
        run.IsEnabled = scan.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = false;
        bar.IsIndeterminate = true;
        try
        {
            bool sw = software.IsChecked == true, hw = drivers.IsChecked == true;
            bool request = lenovo && oem.IsChecked == true;
            var queue = new List<string>();
            if (lenovo && vantage.SelectedIndex > 0)
                queue.Add("install -e --source msstore --id " + (vantage.SelectedIndex == 1 ? "9NR5B8GVVM13" : "9WZDNCRFJ4MV"));
            foreach (var (check,id) in packages)
                if (check.IsChecked == true) queue.Add("install -e --source winget --id " + id);
            if (apps.IsChecked == true) queue.Add("upgrade --all --source winget");
            if (!preview && !sw && !hw && !request && queue.Count == 0) { status.Text = "Select a task first."; return; }
            int failed = 0;
            if (!preview) foreach (var cmd in queue)
            {
                status.Text = cmd;
                try
                {
                    int result = await Launch("winget.exe",cmd + " --silent --disable-interactivity --accept-source-agreements --accept-package-agreements");
                    if (result == unchecked((int)0x8A15002B)) Log("No applicable upgrade.");
                    else if (result != 0) failed++;
                }
                catch (Exception e) { Log(e.Message); failed++; }
            }
            if (preview || sw || hw)
            {
                status.Text = preview ? "Scanning Windows Update…" : "Applying eligible updates. See the administrator console for individual results.";
                int code = await Launch(worker, preview ? "scan" : sw && hw ? "both" : sw ? "software" : "drivers", !preview);
                if (code is 3010 or 41)
                {
                    status.Text = $"Restart required. Run again after restart. Earlier errors: {failed + (code == 41 ? 1 : 0)}. Remaining tasks deferred.";
                    return;
                }
                if (code != 0) { status.Text = $"Windows Update returned {code}. Check the log. Remaining tasks deferred."; return; }
            }
            string extra = "";
            if (!preview && request)
            {
                status.Text = "Requesting Lenovo drivers…";
                int code = await Launch(worker,"lenovo",true);
                if (code != 0) { failed++; extra = code == 66 ? " SU Helper missing." : $" SU Helper returned {code}."; }
                else extra = " Lenovo job requested. Check Vantage for completion.";
            }
            status.Text = (preview ? "Scan complete." : $"Queue finished. Failed tasks: {failed}.") + extra;
        }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            Log(status.Text);
            run.IsEnabled = scan.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = true;
            bar.IsIndeterminate = false;
        }
    }
}
