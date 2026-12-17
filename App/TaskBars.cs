using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace WinKit;

// One status bar per queued task: a rounded bar with the task name, its state and a spinner. While the task
// runs, the border is a multicolour gradient that slowly turns; waiting bars are plain, finished bars turn
// green or red. The bars are rebuilt for each Scan, Run or WinGet setup, so they always show the latest queue.
internal sealed class TaskBar
{
    internal enum State { Waiting, Running, Done, Skipped, Failed }

    static readonly uint[] Glow = [0x3FB950, 0x58A6FF, 0xA371F7, 0xF778BA, 0xE3B341, 0x3FB950];

    internal Border Root { get; }
    internal State Current { get; private set; } = State.Waiting;
    readonly TextBlock glyph = new() { FontFamily = new FontFamily("Consolas"), Width = 14, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock detail = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 };
    readonly LinearGradientBrush glow = new();
    double angle;
    Palette palette;

    internal readonly record struct Palette(uint Panel, uint Line, uint Ink, uint Muted, uint Good, uint Bad);

    internal TaskBar(string title, Palette colors)
    {
        palette = colors;
        name.Text = title;
        for (int i = 0; i < Glow.Length; i++)
            glow.GradientStops.Add(new GradientStop { Color = Ink(Glow[i]), Offset = i / (double)(Glow.Length - 1) });
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(glyph);
        grid.Children.Add(name);
        grid.Children.Add(detail);
        Grid.SetColumn(name, 1);
        Grid.SetColumn(detail, 2);
        detail.MaxWidth = 420;
        Root = new Border
        {
            Child = grid, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5),
            Padding = new Thickness(14, 9, 14, 9)
        };
        Set(State.Waiting, "Waiting");
    }

    internal void Set(State state, string? text = null)
    {
        Current = state;
        if (text != null) detail.Text = text;
        glyph.Text = state switch { State.Done => "+", State.Failed => "x", State.Skipped => "~", State.Waiting => "·", _ => glyph.Text };
        Restyle(palette);
    }

    internal void Restyle(Palette colors)
    {
        palette = colors;
        Root.Background = Paint(colors.Panel);
        name.Foreground = Paint(colors.Ink);
        Root.BorderBrush = Current switch
        {
            State.Running => glow,
            State.Done => Paint(colors.Good),
            State.Failed => Paint(colors.Bad),
            _ => Paint(colors.Line)
        };
        var accent = Current switch { State.Done => colors.Good, State.Failed => colors.Bad, _ => colors.Muted };
        detail.Foreground = glyph.Foreground = Paint(accent);
    }

    // Called on every spinner frame: advance the glyph and turn the gradient a little.
    internal void Tick(string frame)
    {
        if (Current != State.Running) return;
        glyph.Text = frame;
        angle = (angle + 9) % 360;
        double r = angle * Math.PI / 180;
        glow.StartPoint = new Windows.Foundation.Point(0.5 - Math.Cos(r) / 2, 0.5 - Math.Sin(r) / 2);
        glow.EndPoint = new Windows.Foundation.Point(0.5 + Math.Cos(r) / 2, 0.5 + Math.Sin(r) / 2);
    }

    static Windows.UI.Color Ink(uint rgb) => Windows.UI.Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    static SolidColorBrush Paint(uint rgb) => new(Ink(rgb));
}

internal sealed partial class Dashboard
{
    readonly StackPanel taskBars = new() { Spacing = 8 };
    TaskBar.Palette barColors = new(0x161B22, 0x30363D, 0xE6EDF3, 0x8B949E, 0x3FB950, 0xF85149);

    // Starts a fresh set of bars for one Scan, Run or setup.
    void ResetBars() { taskBars.Children.Clear(); bars.Clear(); }

    TaskBar AddBar(string title)
    {
        var bar = new TaskBar(title, barColors);
        taskBars.Children.Add(bar.Root);
        bars.Add(bar);
        return bar;
    }

    readonly List<TaskBar> bars = [];

    void RestyleBars(TaskBar.Palette colors)
    {
        barColors = colors;
        foreach (var bar in bars) bar.Restyle(colors);
    }

    void TickBars(string frame)
    {
        foreach (var bar in bars) bar.Tick(frame);
    }

    // Any bar still waiting or running when a queue stops early was not reached.
    void CloseBars(string reason)
    {
        foreach (var bar in bars)
        {
            if (bar.Current == TaskBar.State.Running) bar.Set(TaskBar.State.Failed, "Stopped");
            else if (bar.Current == TaskBar.State.Waiting) bar.Set(TaskBar.State.Skipped, reason);
        }
    }
}
