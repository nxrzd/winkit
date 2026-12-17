using System.Diagnostics;
using System.Security.Cryptography;
using WinKit;

internal static class Vendors
{
    static int Run(string exe, params string[] arguments)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)! };
        foreach (var arg in arguments) info.ArgumentList.Add(arg);
        using var p = Process.Start(info) ?? throw new IOException("Vendor tool did not start.");
        p.WaitForExit();
        return p.ExitCode;
    }

    public static int Dell()
    {
        var exe = Hardware.DellTool;
        if (exe == null) return 66;
        return Run(exe, "/applyUpdates", "-updateType=driver", "-silent", "-reboot=disable");
    }

    // HP.ImageAssistant 5.3.6, hashes from microsoft/winget-pkgs. Never run a copy from a user-writable download folder.
    public static int Hp()
    {
        const string url = "https://hpia.hpcloud.hp.com/downloads/hpia/hp-hpia-5.3.6.exe";
        const string bundle = "5E205A0300C1DC4F59D8A08CAA5FB1DAF434F1DC6CB05DF4E4D3F9EC83CD9CB7";
        const string app = "CEA0461C03337BB503A08612D834BFC06BE9912BB575B431FD3EE6C2BDB00095";
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "WinKit-HP-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var installer = Path.Combine(dir,"hpia.exe");
            var extracted = Path.Combine(dir,"assistant");
            Console.WriteLine("Downloading HP Image Assistant 5.3.6 from HP…");
            using var client = new HttpClient { Timeout=TimeSpan.FromMinutes(5) };
            Spinner.Run("Downloading HP Image Assistant", () =>
            {
                using var response = client.GetStreamAsync(url).GetAwaiter().GetResult();
                using var dest = File.Create(installer);
                response.CopyTo(dest);
            });
            if (!Matches(installer,bundle)) return 67;
            int unpack = Run(installer,"/s","/e","/f",extracted);
            if (unpack is not (0 or 1168)) return 68;
            var exe = Path.Combine(extracted,"HPImageAssistant.exe");
            if (!Matches(exe,app)) return 67;
            var reports = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinKit","HP");
            Directory.CreateDirectory(reports);
            return Run(exe,"/Operation:Analyze","/Category:Drivers","/Action:Install","/Selection:All","/Silent",
                "/ReportFolder:" + reports, "/SoftpaqDownloadFolder:" + Path.Combine(dir,"SoftPaqs"));
        }
        finally
        {
            try { Directory.Delete(dir,true); }
            catch (Exception e) { Console.Error.WriteLine(e.Message); }
        }
    }

    static bool Matches(string path, string expected)
    {
        if (!File.Exists(path)) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)) == expected;
    }
}
