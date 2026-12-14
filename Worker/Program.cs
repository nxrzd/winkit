using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

internal static class Program
{
    static dynamic Com(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name, true)!)!;
    static bool Admin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    static bool Lenovo => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS",
        "SystemManufacturer", "")?.ToString()?.Contains("Lenovo", StringComparison.OrdinalIgnoreCase) == true;

    static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1) return 64;
            if (args[0] == "test") return Selection.Test();
            if (args[0] == "scan") return Update("scan");
            if (!Admin) return 5;
            return args[0] switch
            {
                "software" or "drivers" or "both" => Update(args[0]),
                "lenovo" when Lenovo => RequestLenovo(),
                _ => 64
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"0x{ex.HResult:X8} {ex.Message}");
            return 1;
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

    static int Update(string mode)
    {
        dynamic info = Com("Microsoft.Update.SystemInfo");
        if (mode != "scan" && info.RebootRequired) return 3010;
        dynamic session = Com("Microsoft.Update.Session");
        session.ClientApplicationID = "WinKit";
        dynamic searcher = session.CreateUpdateSearcher();
        Console.WriteLine("Searching the configured Windows Update service...");
        dynamic results = searcher.Search("IsInstalled=0 and IsHidden=0");
        if ((int)results.ResultCode != 2) return 20;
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
                bool eligible = Selection.Allowed(mode, driver, cls, optional, interactive, accepted, title);
                Console.WriteLine($"{(eligible ? "Eligible" : "Review")} | {(driver ? cls : "Software")} | {title}");
                if (mode == "scan" || !eligible) continue;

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
                Console.Error.WriteLine($"Item {i + 1} | 0x{ex.HResult:X8} {ex.Message}");
            }
        }
        if (failures > 0) return 40;
        return info.RebootRequired ? 3010 : 0;
    }
}
