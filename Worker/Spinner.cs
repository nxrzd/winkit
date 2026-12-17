// Console progress indicator, drawn the way WinGet draws its own: one line that is redrawn in place with
// a carriage return ( - \ | / ) while a blocking call runs, then wiped so the next real output starts clean.
// Frames go only to the interactive console. They are never written to the worker log or to a pipe, so the
// dashboard and the log files only ever see finished lines.
internal static class Spinner
{
    static readonly char[] Frames = ['-', '\\', '|', '/'];

    // The real console writer, captured before Program swaps Console.Out for the log tee. Null means no spinner.
    internal static TextWriter? Screen { get; set; }

    internal static T Run<T>(string label, Func<T> work)
    {
        var screen = Screen;
        if (screen == null) return work();

        // A line longer than the window wraps, and a carriage return can then only redraw its last row.
        int room = 79;
        try { room = Math.Max(20, Console.WindowWidth - 1); } catch (IOException) { }
        if (label.Length + 2 > room) label = label[..(room - 3)] + "…";

        using var stop = new CancellationTokenSource();
        var drawer = new Thread(() =>
        {
            int width = 0;
            for (int i = 0; !stop.IsCancellationRequested; i++)
            {
                string frame = $"\r{Frames[i % Frames.Length]} {label}";
                width = Math.Max(width, frame.Length);
                lock (screen) { screen.Write(frame); screen.Flush(); }
                stop.Token.WaitHandle.WaitOne(100);
            }
            // Clear the line, like WinGet does once an operation finishes.
            lock (screen) { screen.Write("\r" + new string(' ', width) + "\r"); screen.Flush(); }
        }) { IsBackground = true };
        drawer.Start();
        try { return work(); }
        finally
        {
            stop.Cancel();
            drawer.Join(1000);
        }
    }

    internal static void Run(string label, Action work) => Run(label, () => { work(); return 0; });
}
