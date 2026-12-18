using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinKit;

// Settings menu (top right): theme and anonymous usage reports. Both are saved as soon as they change.
internal sealed partial class Dashboard
{
    readonly Button settings = new() { Content = "Settings", HorizontalAlignment = HorizontalAlignment.Right };

    UIElement SettingsButton(ToggleSwitch theme)
    {
        static TextBlock Heading(string s) => new() { Text = s, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        static TextBlock Note(string s) => new() { Text = s, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };

        theme.HorizontalAlignment = HorizontalAlignment.Left;
        var panel = new StackPanel { Spacing = 8, Width = 300, Padding = new Thickness(4) };
        panel.Children.Add(Heading("Appearance"));
        panel.Children.Add(theme);
        panel.Children.Add(Note("Windows contrast themes take priority at startup."));
        panel.Children.Add(Heading("Usage reports"));
        panel.Children.Add(telemetryToggle);
        panel.Children.Add(Note(TelemetryEndpoint == null
            ? "Anonymous task results, exit codes, Windows build and basic hardware. This build has no report service, so nothing is sent."
            : "Anonymous task results, exit codes, Windows build and basic hardware. No names, IDs or addresses. The last report is in Logs\\telemetry-last.json."));
        var flyout = new Flyout { Content = panel, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        // Match the dashboard's theme, which can differ from the Windows app theme.
        flyout.Opening += (_, _) => panel.RequestedTheme = ((FrameworkElement)Content).RequestedTheme;
        settings.Flyout = flyout;
        ToolTipService.SetToolTip(settings, "Theme and usage reports");
        return settings;
    }
}
