namespace Tallfred;

/// <summary>
/// One program, two roles. Started normally it is the resident: a small Win32 process with the desktop
/// puppet, tray icon, timers and camera. Started with --ui it is the WinUI window, which the resident
/// opens on demand and which takes all of its memory with it when closed.
/// </summary>
static class Program
{
    public static string DataDir { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tallfred");

    /// <summary>TALLFRED_TEST can hold "awake" (ignore how long the keyboard has been idle), "light" or "dark".</summary>
    public static bool Testing(string what) => Environment.GetEnvironmentVariable("TALLFRED_TEST")?.Contains(what) == true;

    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        if (Arg("--data") is { } dir) DataDir = Path.GetFullPath(dir);      // a separate profile, for testing
        if (args.Contains("--ui")) return App.Run(Arg("--route") ?? "now");

        string pipe = Link.Name(DataDir);
        using var only = new Mutex(true, pipe, out bool first);
        if (!first || args.Contains("--quit"))
        {
            if (!first) Ask(pipe, args.Contains("--quit") ? "quit" : "now");
            return 0;
        }
        return new Host(Arg("--frames")).Run(hidden: args.Contains("--hidden"));
    }

    /// <summary>Tell the Tallfred that is already running what to do.</summary>
    static void Ask(string pipe, string what) => Task.Run(async () =>
    {
        if (await Link.Connect(pipe, 2000) is not { } p) return;
        Native.AllowSetForegroundWindow(-1);
        var wire = new Wire<ToWindow, ToHost>(p, Json.Default.ToWindow, Json.Default.ToHost);
        wire.Send(new ToHost { Open = what });
        await Task.WhenAny(wire.Run(_ => { }), Task.Delay(1500));
    }).Wait();
}
