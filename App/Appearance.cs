using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace WinKit;

internal sealed partial class Dashboard
{
    readonly string preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinKit","theme.txt");
    static Color Ink(uint rgb) => Color.FromArgb(255,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    static SolidColorBrush Paint(uint rgb) => new(Ink(rgb));
    static Border Card(UIElement body) => new() { Child=body, BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(8), Padding=new Thickness(18,14,18,16) };

    void Theme(ScrollViewer root, ToggleSwitch toggle, Border left, Border right, TextBlock device, Button logs, Button report)
    {
        bool dark = true;
        try { dark = !File.Exists(preference) || !File.ReadAllText(preference).Trim().Equals("light",StringComparison.OrdinalIgnoreCase); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        toggle.IsOn = dark;
        void Apply(bool night)
        {
            root.RequestedTheme = night ? ElementTheme.Dark : ElementTheme.Light;
            if (new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return;
            uint canvas = night ? 0x0D1117u : 0xFFFFFFu, panel = night ? 0x161B22u : 0xF6F8FAu;
            uint line = night ? 0x30363Du : 0xD1D9E0u, ink = night ? 0xE6EDF3u : 0x1F2328u;
            uint blue = night ? 0x58A6FFu : 0x0969DAu;
            root.Background = Paint(canvas);
            root.Foreground = Paint(ink);
            foreach (var card in new[] {left,right}) { card.Background=Paint(panel); card.BorderBrush=Paint(line); }
            device.Foreground=Paint(night ? 0xA5B1BEu : 0x59636Eu);
            output.Background=Paint(night ? 0x010409u : 0xF6F8FAu);
            output.Foreground=Paint(ink);
            output.BorderBrush=Paint(line);
            spinner.Foreground=Paint(blue);
            RestyleBars(new TaskBar.Palette(panel, line, ink, night ? 0x8B949Eu : 0x59636Eu, night ? 0x3FB950u : 0x1A7F37u, night ? 0xF85149u : 0xCF222Eu));
            foreach (var link in references.Children.OfType<HyperlinkButton>()) link.Foreground=Paint(blue);
            foreach (var b in new[]{scan, logs, report, repair, suggest, exit, appTool, appUninstall, appReinstall, cancel, settings, adobeEnable, adobeDisable})
            {
                b.Background=Paint(night ? 0x21262Du : 0xF6F8FAu);
                b.BorderBrush=Paint(line);
                b.Foreground=Paint(ink);
            }
            run.Background=Paint(0x1F883D);
            run.Foreground=Paint(0xFFFFFF);
            run.BorderBrush=Paint(0x29903B);
            if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
            {
                var title = AppWindow.TitleBar;
                title.BackgroundColor=title.ButtonBackgroundColor=Ink(canvas);
                title.ForegroundColor=title.ButtonForegroundColor=Ink(ink);
                title.ButtonHoverBackgroundColor=Ink(line);
                title.ButtonHoverForegroundColor=Ink(ink);
            }
        }
        Apply(dark);
        // A property callback, not Toggled: the switch lives in the Settings flyout and is not loaded until it opens.
        toggle.RegisterPropertyChangedCallback(ToggleSwitch.IsOnProperty, (_,_) => {
            Apply(toggle.IsOn);
            try { Directory.CreateDirectory(Path.GetDirectoryName(preference)!); File.WriteAllText(preference,toggle.IsOn ? "dark" : "light"); }
            catch (Exception e) { Log(e.Message); }
        });
    }
}
