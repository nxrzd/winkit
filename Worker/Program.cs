using WinKit;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

internal static class Program
{
    static dynamic Com(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name, true)!)!;
    static bool Admin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    static int Main(string[] args)
    {
        // An interactive console gets an in-place progress spinner. Pipes (the dashboard's preview) never do.
        if (!Console.IsOutputRedirected) Spinner.Screen = Console.Out;
        if (args.Length == 2 && args[1] == "--log" && Admin)
        {
            // Elevated GUI tasks run in their own console. Mirror everything to a per-process log the dashboard can
            // read back, and keep writing to the console so the technician can watch progress.
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinKit","Logs");
                Directory.CreateDirectory(folder);
                var writer = new StreamWriter(Path.Combine(folder,$"worker-{Environment.ProcessId}.log")) { AutoFlush=true };
                Console.SetOut(new Tee(Console.Out,writer));
                Console.SetError(new Tee(Console.Error,writer));
                writer.WriteLine($"{DateTime.Now:O} | {args[0]}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            args = [args[0]];
        }
        else if (args.Length == 1 && args[0].StartsWith("preview-") && Console.IsOutputRedirected)
        {
            // Only the dashboard uses preview-N, and it reads the pipe as UTF-8. The default OEM code page
            // would mangle the non-ASCII characters in update titles.
            var utf8 = new UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),utf8) { AutoFlush=true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(),utf8) { AutoFlush=true });
        }
        try
        {
            if (args.Length != 1) return 64;
            if (args[0] == "test") return Selection.Test();
            if (args[0] == "probe")
            {
                dynamic session = Com("Microsoft.Update.Session");
                session.ClientApplicationID = "WinKit";
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic info = Com("Microsoft.Update.SystemInfo");
                dynamic collection = Com("Microsoft.Update.UpdateColl");
                Console.WriteLine($"Windows Update objects ready. Collection count: {collection.Count}");
                return 0;
            }
            if (args[0] == "detect")
            {
                var machine = Hardware.Detect();
                foreach (var line in Hardware.Summary(machine)) Console.WriteLine(line);
                string oem = Hardware.Current;
                Console.WriteLine("Manufacturer pass: " + (oem.Length > 0 ? oem : "none, unlisted hardware"));
                Console.WriteLine($"Recommended groups: {Hardware.Recommended(machine,oem)}");
                Console.WriteLine($"Present devices read: {machine.Devices.Count}");
                return 0;
            }
            if (args[0] == "adobe-status") return Adobe(args[0]);
            if (args[0] == "report")
            {
                Console.WriteLine(Hardware.Report(Hardware.Detect(), typeof(Program).Assembly.GetName().Version?.ToString() ?? ""));
                return 0;
            }
            if (args[0] == "scan") return Update(Plan.All, true);
            if (args[0].StartsWith("preview-") && int.TryParse(args[0][8..], out int mask) && mask is >= 0 and <= (int)Plan.All)
                return Update((Plan)mask,true);
            // Reject unknown modes before the elevation check, so a typo reports 64 instead of 5.
            int bits = 0;
            bool apply = args[0].StartsWith("apply-") && int.TryParse(args[0][6..], out bits) && bits is > 0 and <= (int)Plan.All;
            if (!apply && args[0] is not ("software" or "drivers" or "both" or "auto" or "hp" or "dell" or "lenovo" or "adobe-enable" or "adobe-disable")) return 64;
            if (!Admin) return 5;
            if (apply) return Update((Plan)bits,false);
            if (args[0].StartsWith("adobe-")) return Adobe(args[0]);
            if (args[0] == Hardware.Current && args[0].Length > 0 && Com("Microsoft.Update.SystemInfo").RebootRequired) return 3010;
            return args[0] switch
            {
                "software" => Update(Plan.Software,false),
                "drivers" => Update(Plan.All & ~Plan.Software,false),
                "both" => Update(Plan.All,false),
                "auto" => Update(Hardware.Recommended(Hardware.Detect(),Hardware.Current),false),
                "hp" when Hardware.Current == "hp" => Vendors.Hp(),
                "dell" when Hardware.Current == "dell" => Vendors.Dell(),
                "lenovo" when Hardware.Current == "lenovo" => RequestLenovo(),
                _ => 64
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"0x{ex.HResult:X8} {ex}");
            return 70;
        }
    }

    // The accpatch policy (HKLM\SOFTWARE\Policies\Microsoft\Windows\Appx\AllowAllTrustedApps), with the same
    // meaning and messages as adobe_patch.ps1: enable sets it to 1, disable removes the value.
    static int Adobe(string mode)
    {
        const string key = @"SOFTWARE\Policies\Microsoft\Windows\Appx", name = "AllowAllTrustedApps";
        if (mode == "adobe-enable")
        {
            using var k = Registry.LocalMachine.CreateSubKey(key, true);
            k.SetValue(name, 1, RegistryValueKind.DWord);
            Console.WriteLine("[ OK ] Policy ENABLED: AllowAllTrustedApps = 1");
        }
        else if (mode == "adobe-disable")
        {
            using var k = Registry.LocalMachine.OpenSubKey(key, true);
            if (k?.GetValue(name) == null) Console.WriteLine("[ INFO ] Nothing to disable: AllowAllTrustedApps is not set.");
            else { k.DeleteValue(name); Console.WriteLine("[ OK ] Policy DISABLED (value removed)"); }
        }
        using (var k = Registry.LocalMachine.OpenSubKey(key))
        {
            var value = k?.GetValue(name);
            Console.WriteLine(value == null ? "Status: DISABLED (AllowAllTrustedApps not set)" : $"Status: ENABLED (AllowAllTrustedApps = {value})");
        }
        return 0;
    }

    static int RequestLenovo()
    {
        var helper = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            @"Lenovo\SUHelper\suhelper.exe");
        if (!File.Exists(helper)) return 66;
        using var p = Process.Start(new ProcessStartInfo(helper, "-autoupdate -packagetype 2 -reboottype 0,3")
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(helper)! })!;
        p.WaitForExit();
        return p.ExitCode;
    }

    static int Update(Plan plan, bool preview)
    {
        Console.WriteLine("Opening the Windows Update Agent…");
        dynamic info = Com("Microsoft.Update.SystemInfo");
        if (!preview && info.RebootRequired) return 3010;
        dynamic session = Com("Microsoft.Update.Session");
        session.ClientApplicationID = "WinKit";
        dynamic searcher = session.CreateUpdateSearcher();
        Console.WriteLine("Searching the configured Windows Update service…");
        dynamic results = Spinner.Run<dynamic>("Searching for updates", () => searcher.Search("IsInstalled=0 and IsHidden=0"));
        if ((int)results.ResultCode != 2)
        {
            Console.Error.WriteLine($"Incomplete Windows Update search: status {results.ResultCode}");
            return 20;
        }
        int failures = 0;
        int offered = results.Updates.Count;
        Console.WriteLine($"{offered} visible update(s)");
        for (int i = 0; i < offered; i++)
        {
            dynamic u = results.Updates.Item(i);
            try
            {
                bool driver = (int)u.Type == 2;
                string cls = driver ? Convert.ToString(u.DriverClass) ?? "" : "";
                string title = u.Title;
                bool optional = u.BrowseOnly || !u.AutoSelectOnWebSites;
                bool interactive = u.InstallationBehavior.CanRequestUserInput;
                bool accepted = u.EulaAccepted;
                string hardware = driver ? Convert.ToString(u.DriverHardwareID) ?? "" : "";
                string vendor = driver ? Convert.ToString(u.DriverManufacturer) ?? "" : "";
                var category = driver ? Selection.Category(cls,hardware,vendor) : Plan.Software;
                bool eligible = Selection.Allowed(plan,category,optional,interactive,accepted,title);
                Console.WriteLine($"{(eligible ? "Eligible" : "Review")} | {category} {cls} {Hardware.Model(hardware)} | {title}");
                if (preview || !eligible) continue;

                dynamic collection = Com("Microsoft.Update.UpdateColl");
                collection.Add(u);
                if (!u.IsDownloaded)
                {
                    dynamic download = session.CreateUpdateDownloader();
                    download.Updates = collection;
                    dynamic result = Spinner.Run<dynamic>($"Downloading {title}", () => download.Download()).GetUpdateResult(0);
                    Console.WriteLine($"Download HRESULT 0x{(int)result.HResult:X8}");
                    if ((int)result.ResultCode != 2 || !u.IsDownloaded) { failures++; continue; }
                }
                dynamic installer = session.CreateUpdateInstaller();
                if (installer.IsBusy) return 21;
                if (installer.RebootRequiredBeforeInstallation) return failures == 0 ? 3010 : 41;
                installer.Updates = collection;
                installer.AllowSourcePrompts = false;
                installer.ForceQuiet = true;
                dynamic installed = Spinner.Run<dynamic>($"Installing {title}", () => installer.Install());
                dynamic item = installed.GetUpdateResult(0);
                Console.WriteLine($"Install HRESULT 0x{(int)item.HResult:X8}");
                if ((int)item.ResultCode != 2) failures++;
                if (installed.RebootRequired || info.RebootRequired) return failures == 0 ? 3010 : 41;
            }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine($"Item {i + 1} | 0x{ex.HResult:X8} {ex}");
            }
        }
        if (failures > 0) return 40;
        return info.RebootRequired ? 3010 : 0;
    }
}

// Writes to two destinations. Used to keep console output visible while it is also captured in a log file.
internal sealed class Tee(TextWriter first, TextWriter second) : TextWriter
{
    public override Encoding Encoding => first.Encoding;
    public override void Write(char value) { first.Write(value); second.Write(value); }
    public override void Write(string? value) { first.Write(value); second.Write(value); }
    public override void WriteLine(string? value) { first.WriteLine(value); second.WriteLine(value); }
    public override void Flush() { first.Flush(); second.Flush(); }
}
