using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

internal sealed partial class Dashboard
{
    readonly Button repair = new() { Content = "Set up WinGet" };
    static string? Winget()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Microsoft\WindowsApps\winget.exe");
        if (File.Exists(alias)) return alias;
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var file = Path.Combine(folder.Trim('"'),"winget.exe");
            if (Path.IsPathFullyQualified(file) && File.Exists(file)) return file;
        }
        return null;
    }

    async Task Repair()
    {
        var d = new ContentDialog {
            Title="Set up WinGet for all users?",
            Content="This uses administrator access to install the NuGet provider and Microsoft.WinGet.Client from PowerShell Gallery, then runs Microsoft’s WinGet repair. Internet access is required.",
            PrimaryButtonText="Continue", CloseButtonText="Cancel", XamlRoot=Content.XamlRoot,
            RequestedTheme=((FrameworkElement)Content).RequestedTheme
        };
        if (await d.ShowAsync()!=ContentDialogResult.Primary) return;
        repair.IsEnabled=scan.IsEnabled=run.IsEnabled=appTool.IsEnabled=false;
        Busy(true);
        BeginAction();
        ResetBars();
        var bar = AddBar("Set up WinGet");
        try
        {
            status.Text="Setting up WinGet…";
            bar.Set(TaskBar.State.Running, "Running in the administrator console");
            var ps = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            const string script = "$ErrorActionPreference='Stop'; [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; Install-PackageProvider -Name NuGet -Force | Out-Null; Install-Module -Name Microsoft.WinGet.Client -Scope AllUsers -Force -Repository PSGallery; Repair-WinGetPackageManager -AllUsers";
            int exit = await Launch(ps,"-NoProfile -NonInteractive -Command \""+script+"\"",true);
            string? exe = Winget();
            bool ok = exit==0 && exe!=null && await Launch(exe,"--version")==0;
            repair.Visibility=ok ? Visibility.Collapsed : Visibility.Visible;
            status.Text=ok ? "WinGet is ready. Run your selection again." : "WinGet unavailable. Check network access and App Installer policy, then reopen WinKit.";
            bar.Set(ok ? TaskBar.State.Done : TaskBar.State.Failed, ok ? "Ready" : "Unavailable");
        }
        catch (Exception e) { status.Text=e.Message; bar.Set(TaskBar.State.Failed, e.Message); }
        finally
        {
            Log(status.Text);
            Report("winget-setup", repair.Visibility == Visibility.Visible, status.Text);
            repair.IsEnabled=scan.IsEnabled=run.IsEnabled=appTool.IsEnabled=true; Busy(false);
        }
    }
}
