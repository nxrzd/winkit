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

internal sealed partial class Dashboard : Window
{
    const string Bios = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";
    static string Field(string key) => Registry.GetValue(Bios, key, "")?.ToString() ?? "";
    readonly string vendor = Hardware.Current;
    readonly StackPanel references = new() { Spacing=0 };
    readonly Machine machine = Detected();
    readonly CheckBox intel = Choice("Intel graphics"), amd = Choice("AMD Radeon graphics"), nvidia = Choice("NVIDIA graphics");
    readonly CheckBox chipset = Choice("AMD chipset devices"), intelChipset = Choice("Intel chipset devices");
    readonly CheckBox factory = Choice("Manufacturer drivers");
    readonly string worker = Path.Combine(AppContext.BaseDirectory, "worker", "WinKit.Worker.exe");
    readonly string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinKit", "Logs");
    readonly string logName = DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log";
    readonly StackPanel tasks = new() { Spacing = 6 };
    readonly TextBox output = new() { IsReadOnly = true, AcceptsReturn = true, Height = 160, PlaceholderText = "Task output will appear here.", FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
    readonly TextBlock status = new() { Text = "Ready", TextWrapping = TextWrapping.Wrap };
    readonly Button run = new() { Content = "Run selected" };
    readonly Button scan = new() { Content = "Scan updates" };
    readonly CheckBox software = Choice("Windows updates", true), drivers = Choice("Other supported device drivers", true);
    readonly CheckBox apps = Choice("Upgrade installed apps via WinGet");
    readonly CheckBox oem = Choice("Request Lenovo driver updates via SU Helper");
    readonly ComboBox vantage = new() { MinWidth = 265 };
    readonly Dictionary<CheckBox,string> packages = new();
    static CheckBox Choice(string label, bool on = false) => new() { Content = label, IsChecked = on };
    static TextBlock Label(string s, double size = 14) => new() { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap };
    static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    // Detection must never stop the dashboard from opening. An empty result keeps every driver group available.
    static Machine Detected()
    {
        try { return Hardware.Detect(); }
        catch (Exception e) { Startup.Write($"Hardware detection failed: {e}"); return Hardware.Analyze([],"",""); }
    }
    public Dashboard()
    {
        Title = "WinKit   /   PC setup";
        Startup.Write("Creating dashboard controls");
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 940));
        var page = new StackPanel { Margin = new Thickness(32,20,32,24), Spacing = 12, MaxWidth = 1000 };

        var heading = new Grid();
        var toggle = new ToggleSwitch { OnContent="GitHub Dark", OffContent="Light", HorizontalAlignment=HorizontalAlignment.Right };
        heading.Children.Add(Label("WinKit", 30));
        heading.Children.Add(SettingsButton(toggle));
        page.Children.Add(heading);
        page.Children.Add(TelemetryControls());
        bool lenovo = vendor=="lenovo";
        var device = Label($"{Field("SystemManufacturer")}  {Field("SystemVersion")}  {Field("SystemProductName")}   /   Windows build {Environment.OSVersion.Version.Build}   /   x64", 14);
        device.Text += "\n" + string.Join("   /   ", Hardware.Summary(machine));
        Startup.Write("Detected " + string.Join("; ", Hardware.Summary(machine)));
        page.Children.Add(device);
        var columns = new Grid { ColumnSpacing = 16, RowSpacing=12 };
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var tools = new StackPanel { Spacing = 6 };
        var left=Card(tasks);
        var right=Card(tools);
        columns.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        columns.Children.Add(left); columns.Children.Add(right);
        Grid.SetColumn(right,1);
        columns.SizeChanged += (_,e) => {
            bool narrow=e.NewSize.Width < 740;
            Grid.SetColumn(right,narrow ? 0 : 1);
            Grid.SetRow(right,narrow ? 1 : 0);
            Grid.SetColumnSpan(left,narrow ? 2 : 1);
            Grid.SetColumnSpan(right,narrow ? 2 : 1);
        };
        page.Children.Add(columns);
        tasks.Children.Add(Label("Windows Update", 20));
        // Preselect the groups that match the detected chipset and graphics adapters. Every group stays available.
        Plan recommended = Hardware.Recommended(machine,vendor);
        foreach (var (box,group,maker,name) in new[] { (intel,Plan.IntelGraphics,"intel","Intel graphics"),
            (amd,Plan.AmdGraphics,"amd","AMD Radeon graphics"), (nvidia,Plan.NvidiaGraphics,"nvidia","NVIDIA graphics") })
        {
            box.IsChecked = (recommended & group) != 0;
            var found = machine.Gpus.Where(g => g.Vendor == maker).Select(Hardware.Describe).ToList();
            if (found.Count > 0) box.Content = Label($"{name}: {string.Join(", ",found)}");
        }
        chipset.IsChecked = (recommended & Plan.AmdChipset) != 0;
        intelChipset.IsChecked = (recommended & Plan.IntelChipset) != 0;
        if (machine.Platform == "amd") chipset.Content = "AMD chipset devices (AMD platform detected)";
        if (machine.Platform == "intel") intelChipset.Content = "Intel chipset devices (Intel platform detected)";
        foreach (var c in new[] {software, drivers, intel, amd, nvidia, intelChipset, chipset}) tasks.Children.Add(c);
        tasks.Children.Add(Label("Groups are preselected from the hardware found in this PC. Only applicable offers from Windows Update are eligible.",13));
        if (lenovo)
        {
            tasks.Children.Add(Label("Lenovo",18));
            foreach (string name in new[] {"Skip Vantage","Commercial Vantage","Lenovo Vantage"}) vantage.Items.Add(name);
            vantage.SelectedIndex = 0;
            tasks.Children.Add(vantage);
            tasks.Children.Add(oem);
            tasks.Children.Add(Label("SU Helper requires a separate enterprise installation.",13));
        }
        if (vendor is "dell" or "hp")
        {
            factory.Content = vendor=="hp" ? "HP Image Assistant drivers" : "Dell Command Update drivers";
            tasks.Children.Add(Label("Manufacturer updates",18));
            tasks.Children.Add(factory);
            tasks.Children.Add(Label("Downloads the vendor utility if needed. This separate pass can include graphics and chipset drivers.",13));
        }
        tools.Children.Add(Label("Optional software", 20));
        tools.Children.Add(apps);
        foreach (var (name,id) in new[] { ("Revo Uninstaller","RevoUninstaller.RevoUninstaller"), ("DiskGenius","Eassos.DiskGenius"), ("7-Zip","7zip.7zip"), ("Git","Git.Git"), ("PowerToys","Microsoft.PowerToys") })
        {
            var check = Choice(name);
            packages.Add(check,id);
            tools.Children.Add(check);
        }
        // Vendor utilities for hardware without a Dell, HP or Lenovo pass. Only Intel publishes its updater on WinGet.
        if (vendor.Length == 0 && (machine.Platform == "intel" || machine.Gpus.Any(g => g.Vendor == "intel")))
        {
            var assistant = Choice("Intel Driver & Support Assistant");
            packages.Add(assistant,"Intel.IntelDriverAndSupportAssistant");
            tools.Children.Add(assistant);
        }
        tools.Children.Add(Label("Installed apps", 18));
        tools.Children.Add(AppToolPanel(tools));
        tools.Children.Add(talon);
        ToolTipService.SetToolTip(talon, "Runs Talon by Raven after all other tasks. Fresh Windows installs only.");
        var activation = new Button { Content = "Activation status" };
        ToolTipService.SetToolTip(activation, "Shows the Windows licence state in the terminal and opens Settings > Activation.");
        activation.Click += async (_,_) => await ShowActivation(tools);
        tools.Children.Add(activation);
        var links = references;
        var pages = new List<(string,string)> { ("Talon docs","https://github.com/ravendevteam/talon"), ("accpatch","https://github.com/nxrzd/accpatch") };
        if (machine.Gpus.Any(g => g.Vendor == "nvidia")) pages.Add(("NVIDIA drivers","https://www.nvidia.com/en-us/drivers/"));
        if (machine.Platform == "amd" || machine.Gpus.Any(g => g.Vendor == "amd")) pages.Add(("AMD drivers","https://www.amd.com/en/support/download/drivers.html"));
        foreach (var (name,uri) in pages)
            links.Children.Add(new HyperlinkButton { Padding = new Thickness(0,4,0,4), Content = name, NavigateUri = new Uri(uri) });
        tools.Children.Add(links);
        // Live state of the policy accpatch manages, read once when the dashboard opens.
        string adobe = AdobePolicyStatus();
        tools.Children.Add(AdobePanel(tools));
        page.Children.Add(Label("WinGet tasks accept source and package agreements. Only select software and upgrades you’re authorized to install. WinKit never schedules a restart."));
        var actions = Row();

        var logs = new Button { Content = "Open logs" };
        var report = new Button { Content = "Save hardware report" };
        actions.Children.Add(run); actions.Children.Add(scan); actions.Children.Add(logs); actions.Children.Add(report);
        actions.Children.Add(cancel); actions.Children.Add(suggest); actions.Children.Add(exit);
        WireCancel();
        WireExtraActions();
        report.Click += (_,_) =>
        {
            try
            {
                Directory.CreateDirectory(logDir);
                string file = Path.Combine(logDir,"hardware-report.json");
                File.WriteAllText(file,Hardware.Report(machine,typeof(App).Assembly.GetName().Version?.ToString() ?? ""));
                Log($"Hardware report saved to {file}. It lists hardware models only: no names, serial numbers or network addresses. Nothing was sent.");
                Process.Start(new ProcessStartInfo(logDir){UseShellExecute=true});
            }
            catch (Exception e) { Log(e.Message); }
        };
        repair.Visibility=Winget()==null ? Visibility.Visible : Visibility.Collapsed;
        repair.Click += async (_,_) => await Repair();
        page.Children.Add(repair);
        page.Children.Add(actions); page.Children.Add(StatusRow()); page.Children.Add(TechNotice(tools)); page.Children.Add(taskBars); page.Children.Add(TerminalPanel());
        logs.Click += (_,_) => { try { Directory.CreateDirectory(logDir); Process.Start(new ProcessStartInfo(logDir){UseShellExecute=true}); } catch(Exception e){ Log(e.Message); } };
        scan.Click += async (_,_) => await Execute(true, tools);
        run.Click += async (_,_) => await Execute(false, tools);
        var scroll = new ScrollViewer { Content = page };
        page.Loaded += (_,_) =>
        {
            Startup.Write("Dashboard loaded");
            if (Environment.GetCommandLineArgs().Contains("--test-theme"))
            {
                toggle.IsOn=false;
                if (scroll.RequestedTheme != ElementTheme.Light) return;
                toggle.IsOn=true;
                if (scroll.RequestedTheme == ElementTheme.Dark) Startup.Write("Theme switch passed");
                // Fill the output box past its height and confirm it follows the newest line.
                for (int i = 1; i <= 40; i++) Log($"Smoke test line {i}");
                var timer = DispatcherQueue.CreateTimer();
                timer.Interval = TimeSpan.FromSeconds(2);
                timer.IsRepeating = false;
                timer.Tick += (_,_) =>
                {
                    var view = outputScroll;
                    if (view == null) { Startup.Write("Log scroll failed: no scroll viewer"); return; }
                    bool bottom = view.ScrollableHeight > 0 && view.VerticalOffset >= view.ScrollableHeight - 1;
                    Startup.Write($"Log scroll {(bottom ? "passed" : "failed")} at {view.VerticalOffset:0} of {view.ScrollableHeight:0}, extent {view.ExtentHeight:0}, viewport {view.ViewportHeight:0}");
                };
                timer.Start();
            }
        };
        ScrollViewer.SetVerticalScrollBarVisibility(output,ScrollBarVisibility.Auto);
        Startup.Write("Attaching dashboard");
        Theme(scroll,toggle,left,right,device,logs,report);
        Content = scroll;
        foreach (var line in Hardware.Summary(machine)) Log(line);
        Log($"Adobe policy: {adobe}");
        status.Text = "Ready. Scan first to review Windows Update offers.";
    }

    void Log(string line)
    {
        string entry = $"[{DateTime.Now:T}] {line}\r\n";
        committed += entry;
        RenderOutput();

        try { Directory.CreateDirectory(logDir); File.AppendAllText(Path.Combine(logDir,logName),entry); }
        catch (Exception e) { committed += "Cannot write log: " + e.Message + "\r\n"; RenderOutput(); }
    }

    // A TextBox stays at the top when its text is replaced, which hides the newest output of a long task.
    ScrollViewer? outputScroll;
    bool scrollQueued;
    void ScrollLog()
    {
        // Wait for the pending layout pass so the new extent is known, and coalesce bursts of lines into one scroll.
        if (scrollQueued) return;
        scrollQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            scrollQueued = false;
            try
            {
                outputScroll ??= Descendant<ScrollViewer>(output);
                if (outputScroll == null) return;
                outputScroll.UpdateLayout();
                outputScroll.ChangeView(null,outputScroll.ScrollableHeight,null,true);
            }
            catch (Exception e) { Startup.Write($"Log scroll: {e.Message}"); }
        });
    }

    static T? Descendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root,i);
            if (child is T match) return match;
            if (Descendant<T>(child) is T nested) return nested;
        }
        return null;
    }

    async Task<int> Launch(string file, string arguments, bool admin = false)
    {
        Log($"{Path.GetFileName(file)} {arguments}");
        if (admin && file == worker) arguments += " --log";
        var start = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = admin, CreateNoWindow = !admin,
            RedirectStandardOutput = !admin, RedirectStandardError = !admin
        };
        // WinGet and the worker's preview mode both write UTF-8 to a pipe. Without this the system ANSI
        // code page is assumed and non-ASCII package names and update titles are garbled.
        if (!admin) start.StandardOutputEncoding = start.StandardErrorEncoding = System.Text.Encoding.UTF8;
        if (admin) start.Verb = "runas";
        using var p = Process.Start(start) ?? throw new Exception("Could not start process.");
        running = p; runningAdmin = admin;
        try
        {
            // Stream keeps WinGet's carriage-return redraws (spinner, download bar) on one line instead of one per frame.
            if (!admin) await Task.WhenAll(Stream(p.StandardOutput),Stream(p.StandardError));
            await p.WaitForExitAsync();
        }
        finally { running = null; }
        SetLive("");
        if (admin && file==worker)
        {
            var trace = Path.Combine(logDir,$"worker-{p.Id}.log");
            if (File.Exists(trace)) {
                foreach (var line in File.ReadLines(trace).TakeLast(250)) Log(line);
            } else Log("Check the administrator account’s WinKit Logs folder for worker details.");
        }
        Log($"Exit {p.ExitCode} (0x{p.ExitCode:X8})");
        exitCodes.Add(p.ExitCode);
        return p.ExitCode;
    }

    // Readable bar title for a WinGet queue entry, using the checkbox names where there is one.
    string QueueLabel(string cmd)
    {
        if (cmd.StartsWith("upgrade")) return "Upgrade installed apps";
        if (cmd.Contains("9NR5B8GVVM13")) return "Install Commercial Vantage";
        if (cmd.Contains("9WZDNCRFJ4MV")) return "Install Lenovo Vantage";
        string id = cmd[(cmd.LastIndexOf(' ') + 1)..];
        if (id == "Dell.CommandUpdate.Universal") return "Install Dell Command Update";
        var match = packages.FirstOrDefault(p => p.Value == id).Key;
        return "Install " + (match?.Content as string ?? id);
    }

    async Task Execute(bool preview, StackPanel tools)
    {
        repair.IsEnabled = run.IsEnabled = scan.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = false;
        Busy(true);
        bool began = false;
        try
        {
            Plan plan = Plan.None;
            if (software.IsChecked==true) plan |= Plan.Software;
            if (drivers.IsChecked==true) plan |= Plan.General;
            if (intel.IsChecked==true) plan |= Plan.IntelGraphics;
            if (amd.IsChecked==true) plan |= Plan.AmdGraphics;
            if (chipset.IsChecked==true) plan |= Plan.AmdChipset;
            if (nvidia.IsChecked==true) plan |= Plan.NvidiaGraphics;
            if (intelChipset.IsChecked==true) plan |= Plan.IntelChipset;
            bool lenovo = vendor=="lenovo";
            bool request = lenovo ? oem.IsChecked==true : factory.IsChecked==true;
            var queue = new List<string>();
            if (lenovo && vantage.SelectedIndex > 0)
                queue.Add("install -e --source msstore --id " + (vantage.SelectedIndex == 1 ? "9NR5B8GVVM13" : "9WZDNCRFJ4MV"));
            foreach (var (check,id) in packages)
                if (check.IsChecked == true) queue.Add("install -e --source winget --id " + id);
            if (apps.IsChecked == true) queue.Add("upgrade --all --include-unknown --source winget");
            bool debloat = !preview && talon.IsChecked == true;
            if (!preview && plan==Plan.None && !request && queue.Count == 0 && !debloat) { status.Text = "Select a task first."; return; }
            if (debloat && !await ConfirmTalon())
            {
                debloat = false;
                if (plan==Plan.None && !request && queue.Count == 0) { status.Text = "Talon was not run. Nothing else was selected."; return; }
            }
            if (request && vendor=="dell" && Hardware.DellTool==null)
                queue.Add("install -e --source winget --id Dell.CommandUpdate.Universal");
            string? winget = Winget();
            if (!preview && queue.Count>0 && winget==null)
            {
                repair.Visibility=Visibility.Visible;
                status.Text="WinGet is missing. Select Set up WinGet or deselect WinGet tasks. Nothing was changed.";
                return;
            }
            int failed = 0;
            // One status bar per task, in the order they run.
            ResetBars();
            BeginAction();
            began = true;
            sawTechMismatch = false;
            techNotice.IsOpen = false;
            var wingetBars = preview ? new List<TaskBar>() : queue.Select(cmd => AddBar(QueueLabel(cmd))).ToList();
            TaskBar? updateBar = preview || plan!=Plan.None ? AddBar(preview ? "Scan Windows Update" : "Install Windows updates") : null;
            TaskBar? talonBar = null;
            TaskBar? vendorBar = !preview && request ? AddBar(lenovo ? "Lenovo SU Helper request" : $"{(vendor=="hp" ? "HP Image Assistant" : "Dell Command Update")} drivers") : null;
            if (debloat) talonBar = AddBar("Debloat Windows (Talon)");
            if (!preview) for (int i = 0; i < queue.Count && !cancelRequested; i++)
            {
                string cmd = queue[i];
                var bar = wingetBars[i];
                status.Text = cmd;
                bar.Set(TaskBar.State.Running, "Running");
                try
                {
                    int result = await Launch(winget!,cmd + " --silent --disable-interactivity --accept-source-agreements --accept-package-agreements");
                    if (cancelRequested) { bar.Set(TaskBar.State.Skipped, "Cancelled"); break; }
                    if (result == unchecked((int)0x8A15002B)) { Log("No applicable upgrade."); bar.Set(TaskBar.State.Done, "Nothing to upgrade"); }
                    else if (result != 0) { failed++; bar.Set(TaskBar.State.Failed, $"Failed, exit 0x{result:X8}"); }
                    else bar.Set(TaskBar.State.Done, "Done");
                }
                catch (Exception e) { Log(e.Message); failed++; bar.Set(TaskBar.State.Failed, e.Message); }
            }
            if (cancelRequested) { status.Text = $"Cancelled. Failed tasks before cancelling: {failed}."; return; }
            if (updateBar != null)
            {
                status.Text = preview ? "Scanning Windows Update…" : "Applying eligible updates. Results will appear here when the worker finishes.";
                updateBar.Set(TaskBar.State.Running, preview ? "Scanning" : "Running in the administrator console");
                int code = await Launch(worker, (preview ? "preview-" : "apply-") + (int)plan, !preview);
                if (code is 3010 or 41)
                {
                    updateBar.Set(code == 41 ? TaskBar.State.Failed : TaskBar.State.Done, "Restart required");
                    status.Text = $"Restart required. Run again after restart. Earlier errors: {failed + (code == 41 ? 1 : 0)}. Remaining tasks deferred.";
                    return;
                }
                if (code != 0)
                {
                    updateBar.Set(TaskBar.State.Failed, $"Returned {code}");
                    status.Text = $"Windows Update returned {code}. Check the log. Remaining tasks deferred.";
                    return;
                }
                updateBar.Set(TaskBar.State.Done, preview ? "Scan complete" : "Done");
            }
            string extra = "";
            if (cancelRequested) { status.Text = "Cancelled after Windows Update finished. The manufacturer pass was skipped."; return; }
            if (vendorBar != null)
            {
                status.Text = $"Running {vendor.ToUpperInvariant()} driver utility…";
                vendorBar.Set(TaskBar.State.Running, "Running in the administrator console");
                int failedBefore = failed;
                int code = await Launch(worker,vendor,true);
                if (code == 3010 || (vendor=="dell" && code is 1 or 5))
                    extra = " Restart required. Scan again after restarting.";
                else if ((vendor=="dell" && code==500) || (vendor=="hp" && code==256))
                    extra = " No manufacturer updates offered.";
                else if (code!=0)
                {
                    failed++;
                    extra = code switch {
                        66 => " Manufacturer utility missing.",
                        67 => " HP file checksum mismatch or missing file. Stopped.",
                        68 => " HP extraction failed.",
                        3020 => " One or more HP SoftPaqs failed to install. Check the HP report folder.",
                        3011 => " Some HP drivers need manual installation.",
                        _ => $" {vendor.ToUpperInvariant()} worker returned {code}. Check the logs."
                    };
                }
                else extra = lenovo ? " Lenovo job requested. Check Vantage for completion." : " Manufacturer driver pass complete.";
                vendorBar.Set(failed > failedBefore ? TaskBar.State.Failed : TaskBar.State.Done, extra.Trim());
            }
            if (talonBar != null && !cancelRequested && !await RunTalon(talonBar)) failed++;
            status.Text = (preview ? "Scan complete." : $"Queue finished. Failed tasks: {failed}.") + extra;
            if (sawTechMismatch && !cancelRequested) status.Text += " Some apps need a reinstall to upgrade.";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            CloseBars(cancelRequested ? "Cancelled" : "Not run");
            Log(status.Text);
            // WinGet skipped upgrades that need a different install technology: offer a retry.
            if (!preview && sawTechMismatch && !cancelRequested) techNotice.IsOpen = true;
            if (began) Report(preview ? "scan" : "run", bars.Any(b => b.Current == TaskBar.State.Failed), status.Text);
            repair.IsEnabled = run.IsEnabled = scan.IsEnabled = tasks.IsHitTestVisible = tools.IsHitTestVisible = true;
            Busy(false);
        }
    }
}
