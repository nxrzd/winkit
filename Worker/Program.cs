using WinKit;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

internal static class Program
{
    static dynamic Com(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name, true)!)!;
    static bool Admin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[1] == "--log" && Admin)
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinKit","Logs");
                Directory.CreateDirectory(folder);
                var writer = new StreamWriter(Path.Combine(folder,$"worker-{Environment.ProcessId}.log")) { AutoFlush=true };
                Console.SetOut(writer);
                Console.SetError(writer);
                Console.WriteLine($"{DateTime.Now:O} | {args[0]}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            args = [args[0]];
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
            if (args[0] == "scan") return Update(Plan.All, true);
            if (args[0].StartsWith("preview-") && int.TryParse(args[0][8..], out int mask) && mask is >= 0 and <= 31)
                return Update((Plan)mask,true);
            if (!Admin) return 5;
            if (args[0].StartsWith("apply-") && int.TryParse(args[0][6..], out int bits) && bits is > 0 and <= 31)
                return Update((Plan)bits,false);
            if (args[0] == Hardware.Current && args[0].Length > 0 && Com("Microsoft.Update.SystemInfo").RebootRequired) return 3010;
            return args[0] switch
            {
                "software" => Update(Plan.Software,false),
                "drivers" => Update(Plan.All & ~Plan.Software,false),
                "both" => Update(Plan.All,false),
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
        Console.WriteLine("Searching the configured Windows Update service...");
        dynamic results = searcher.Search("IsInstalled=0 and IsHidden=0");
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
                Console.WriteLine($"{(eligible ? "Eligible" : "Review")} | {category} {cls} | {title}");
                if (preview || !eligible) continue;

                dynamic collection = Com("Microsoft.Update.UpdateColl");
                collection.Add(u);
                if (!u.IsDownloaded)
                {
                    dynamic download = session.CreateUpdateDownloader();
                    download.Updates = collection;
                    dynamic result = download.Download().GetUpdateResult(0);
                    Console.WriteLine($"Download HRESULT 0x{(int)result.HResult:X8}");
                    if ((int)result.ResultCode != 2 || !u.IsDownloaded) { failures++; continue; }
                }
                dynamic installer = session.CreateUpdateInstaller();
                if (installer.IsBusy) return 21;
                if (installer.RebootRequiredBeforeInstallation) return failures == 0 ? 3010 : 41;
                installer.Updates = collection;
                installer.AllowSourcePrompts = false;
                installer.ForceQuiet = true;
                dynamic installed = installer.Install();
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
