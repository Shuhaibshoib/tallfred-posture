using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static Tallfred.Native;

namespace Tallfred;

/// <summary>The resident: owns the day, the desktop puppet, the tray icon, the camera and the disk.</summary>
sealed class Host(string? framesFile)
{
    const uint TrayMessage = WM_APP + 1, Work = WM_APP + 2;
    const int Ticker = 1, Retry = 2, Plugged = 3;

    readonly ConcurrentQueue<Action> work = new();
    WndProc proc = null!;
    nint hwnd, icon;
    uint taskbarCreated;
    Store store = null!;
    Session day = null!;
    Overlay? overlay;
    Watcher? watcher;
    Wire<ToHost, ToWindow>? window;
    int windowPid;
    bool locked, quitting;
    List<Features?>? learning;
    long saved;
    string? cameraInUse, setup;
    Dictionary<string, List<Baseline>> setups = [];
    Baseline? old;

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>Run something on the main thread.</summary>
    void Post(Action a) { work.Enqueue(a); PostMessage(hwnd, Work, 0, 0); }

    public unsafe int Run(bool hidden)
    {
        SetCurrentProcessExplicitAppUserModelID("Tallfred.Desktop");
        store = new Store(Program.DataDir);
        var s = store.Load();
        day = new Session(Now, s.Settings, null, s.Days, s.Desk) { Screens = Screens().Count };
        setups = s.Setups; old = s.Baseline?.Engine == Posture.Engine ? s.Baseline : null;
        saved = Now;
        Log.Write($"started {typeof(Host).Assembly.GetName().Version?.ToString(3)}, {s.Settings.Mode ?? "new"}");

        proc = Handle;
        hwnd = Native.Window("TallfredHost", WS_EX_TOOLWINDOW, WS_POPUP, proc);
        taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        WTSRegisterSessionNotification(hwnd, 0);
        icon = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", "tallfred.ico"), 1, GetSystemMetrics(49), GetSystemMetrics(50), 0x10);
        Tray(0);
        _ = Listen();
        anchor = s.Anchor;
        SyncOverlay(); SyncCamera();
        SetCoalescableTimer(hwnd, Ticker, 1000, 0, 100);
        if (!hidden || day.Settings.Mode == null) OpenWindow("now");

        MSG m;
        while (GetMessage(&m, 0, 0, 0) > 0) { TranslateMessage(&m); DispatchMessage(&m); }
        return 0;
    }

    void Quit()
    {
        if (quitting) return;
        quitting = true;
        Save(); Log.Write("quit");
        window?.Send(new ToWindow { Go = "quit" }); window?.Finish();
        watcher?.Dispose(); overlay?.Dispose(); Tray(2);
        // A moment for the window to hear about it.
        Task.Delay(window == null ? 0 : 250).ContinueWith(_ => PostMessage(hwnd, WM_DESTROY, 0, 0));
    }

    Spot? anchor;
    void Save()
    {
        saved = Now; anchor = overlay?.Anchor ?? anchor;
        try { store.Save(new SavedState { Settings = day.Settings, Baseline = old, Setups = setups, Days = day.Days, Desk = day.Desk, Anchor = anchor }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
    }

    nint Handle(nint h, uint m, nint w, nint l)
    {
        try
        {
            switch (m)
            {
                case Work: while (work.TryDequeue(out var a)) a(); return 0;
                case WM_TIMER when w == Ticker: Tick(); return 0;
                case WM_TIMER when w == Retry: KillTimer(hwnd, Retry); SyncCamera(); return 0;
                case WM_TIMER when w == Plugged: KillTimer(hwnd, Plugged); Replugged(); return 0;
                case WM_DEVICECHANGE: SetTimer(hwnd, Plugged, 2500, 0); return 1;        // Windows sends a burst of these
                case TrayMessage:
                    if ((uint)l == WM_LBUTTONUP) OpenWindow("now");
                    else if ((uint)l == WM_RBUTTONUP) Menu();
                    else if ((uint)l == 0x405) OpenWindow(day.Bubble?.Kind == "break" ? "move" : "now");     // notification clicked
                    return 0;
                case WM_WTSSESSION:
                    if (w is 7 or 8) { locked = w == 7; SyncCamera(); }
                    return 0;
                case WM_POWERBROADCAST:
                    if (w == 4) { Save(); locked = true; SyncCamera(); } else if (w is 7 or 18) { locked = false; SyncCamera(); }
                    return 1;
                case WM_SETTINGCHANGE: overlay?.Theme(DarkMode()); overlay?.Place(); return 0;
                case WM_DISPLAYCHANGE: overlay?.Place(); SetTimer(hwnd, Plugged, 2500, 0); return 0;
                case WM_QUERYENDSESSION: return 1;
                case WM_ENDSESSION: if (w != 0) { Save(); Log.Write("Windows is closing"); } return 0;
                case WM_CLOSE: Quit(); return 0;
                case WM_DESTROY: PostQuitMessage(0); return 0;
            }
            if (m == taskbarCreated && m != 0) Tray(0);
        }
        catch (Exception e) { Log.Write(e); }     // an exception must not cross into Windows
        return DefWindowProc(h, m, w, l);
    }

    void Tick()
    {
        long now = Now;
        if (day.PausedUntil != 0 && !day.Paused(now)) { day.Act("resume", now); SyncCamera(); }
        day.Hushed = day.Settings.HushFullScreen && ScreenFilled(); if (overlay != null) overlay.Hidden = day.Hushed;
        day.Tick(now, locked ? 9999 : Program.Testing("awake") ? 0 : IdleSeconds());
        if (now - saved > 60_000) Save();
        Tell();
    }

    string tip = ""; Bubble? announced;
    void Tell()
    {
        long now = Now;
        var v = day.View(now);
        overlay?.Show(v);
        window?.Send(new ToWindow { View = v });
        while (day.Events.TryDequeue(out var e))
        {
            if (e is "bead" or "recovered") overlay?.Cheer();
            window?.Send(new ToWindow { Event = e });
            if (day.Settings.Sounds) { if (e == "say") Tock.Play(420); else if (e == "recovered") Tock.Play(660); else Tock.Play(560, 760); }
        }
        if (v.Bubble != announced)
        {
            announced = v.Bubble;
            if (v.Bubble != null && overlay == null && window == null) Tray(1, v.Bubble.Text);
        }
        if (watcher != null) watcher.Steady = v.Status == "tall" && !day.Tracker.Settling;
        var t = v.Status == "paused" ? "Tallfred is resting" : v.Settings.Mode == null ? "Tallfred" : $"Tallfred. Next break in {Math.Max(1, Math.Ceiling(v.NextBreakMs / 60000))} min";
        if (t != tip) { tip = t; Tray(1); }
    }

    /* ---- camera ---- */

    void SyncCamera()
    {
        bool want = day.CameraOn && !day.Paused(Now) && !locked && !quitting;
        if (watcher != null && (!want || cameraInUse != day.Settings.Camera)) { watcher.Dispose(); watcher = null; day.SetSensor("off", Now); Log.Write("camera released" + (locked ? ", PC locked" : day.Paused(Now) ? ", resting" : "")); }
        if (want && watcher == null)
        {
            KillTimer(hwnd, Retry);
            day.SetSensor("starting", Now);
            var id = cameraInUse = day.Settings.Camera;
            Watcher? me = null;
            me = watcher = new Watcher(
                () => framesFile != null ? Task.FromResult<IFrames>(new FileFrames(framesFile)) : CameraFrames.Open(id),
                s => Post(() => { if (me == watcher) CameraSays(s); }),
                p => Post(() => { if (me == watcher) Saw(p); }))
            { Eager = watching || learning != null, Mirrored = Mirrored };
        }
        Tell();
    }

    void CameraSays(string state)
    {
        if (state == "ok") SyncSetup();
        day.SetSensor(state, Now);
        Log.Write("camera " + state);
        if (state != "ok") { watcher?.Dispose(); watcher = null; SetTimer(hwnd, Retry, 30_000, 0); }
        Tell();
    }

    /// <summary>Uprights belong to one arrangement of camera and screens: docked, undocked, at home.</summary>
    void SyncSetup()
    {
        var screens = Screens();
        day.Screens = Math.Max(1, screens.Count);
        if (watcher?.Camera is not { } camera) return;
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(camera + "|" + string.Join("|", screens))))[..12];
        if (key == setup) return;
        setup = key;
        if (old != null) { setups.TryAdd(key, [old]); old = null; }
        day.UseSetup(setups.GetValueOrDefault(key) ?? [], Now);
        Log.Write($"setup {key}, {screens.Count} screens, {day.Uprights.Count} uprights");
        if (day.Uprights.Count == 0 && setups.Count > 0) day.AskForSetup(Now);
        Save();
    }

    /// <summary>A screen or camera came or went. Use the best camera there is now.</summary>
    void Replugged()
    {
        SyncSetup();
        if (watcher == null) { SyncCamera(); return; }
        if (framesFile != null) { Tell(); return; }
        string? wanted = day.Settings.Camera; var me = watcher;
        _ = Task.Run(async () =>
        {
            var best = await CameraFrames.Best(wanted);
            Post(() =>
            {
                if (watcher != me || learning != null || best == null || me.Camera == null || best == me.Camera) return;
                me.Dispose(); watcher = null; SyncCamera();
            });
        });
        Tell();
    }

    bool watching;
    static float Sure(Point3[] p) => Math.Min(p[0].V, (p[3].V + p[4].V) / 2);
    bool Mirrored => day.Settings is { Buddy: "person", Companion: true };
    void Saw(Point3[]? p)
    {
        var f = p == null ? null : Posture.Read(p);
        learning?.Add(f);
        day.OnSample(f, Now, p == null ? 0 : Sure(p));
        if (watching) window?.Send(new ToWindow { Pose = p == null ? [] : [.. p.SelectMany(q => new[] { q.X, q.Y })], Sure = p == null ? null : Sure(p) });
        Tell();
    }

    async Task Learn(bool another, bool again, bool slouch)
    {
        if (learning != null) return;
        learning = [];
        if (watcher != null) watcher.Eager = true;
        await Task.Delay(3500).ConfigureAwait(false);
        Post(() =>
        {
            string? missed;
            if (slouch)
            {
                missed = "unseen"; var own = day.Uprights.Count > 0 ? Posture.LearnSlouch(day.Uprights[0], learning!, out missed) : null;
                learning = null; if (watcher != null) watcher.Eager = watching;
                if (own != null) { day.LearnSlouch(own, Now); if (setup != null) setups[setup] = [.. day.Uprights]; Save(); }
                Log.Write(own == null ? "slouch not learned: " + missed : "slouch learned");
                window?.Send(new ToWindow { Calibrated = own != null, Missed = missed }); Tell(); return;
            }
            var b = Posture.MakeBaseline(learning!, out missed); learning = null;
            if (watcher != null) watcher.Eager = watching;
            if (b != null) { day.Learn(b, another, Now, again); if (setup != null) setups[setup] = [.. day.Uprights]; Save(); }
            Log.Write(b == null ? "upright not learned: " + missed : b.Shoulders ? "upright learned" : "upright learned without shoulders");
            window?.Send(new ToWindow { Calibrated = b != null, Partial = b is { Shoulders: false }, Missed = missed });
            Tell();
        });
    }

    /* ---- the window ---- */

    void OpenWindow(string route)
    {
        if (window != null) { AllowSetForegroundWindow(windowPid); window.Send(new ToWindow { Go = route }); return; }
        if (windowPid != 0) try { using var old = Process.GetProcessById(windowPid); if (!old.HasExited && old.ProcessName == "Tallfred") return; } catch (ArgumentException) { }
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        foreach (var a in new[] { "--ui", "--route", route, "--data", Program.DataDir }) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        windowPid = p.Id; AllowSetForegroundWindow(p.Id);
    }

    async Task Listen()
    {
        while (!quitting)
        {
            var pipe = Link.Serve(Link.Name(Program.DataDir));
            try { await pipe.WaitForConnectionAsync().ConfigureAwait(false); }
            catch (IOException) { pipe.Dispose(); continue; }
            var wire = new Wire<ToHost, ToWindow>(pipe, Json.Default.ToHost, Json.Default.ToWindow);
            _ = Task.Run(async () =>
            {
                await wire.Run(m => Post(() => Got(wire, m))).ConfigureAwait(false);
                Post(() => Gone(wire));
            });
        }
    }

    void Got(Wire<ToHost, ToWindow> from, ToHost m)
    {
        if (m.Open == "quit") { Quit(); return; }
        if (m.Open == "hello") { window = from; Tell(); return; }        // the window introduces itself
        if (m.Open != null) { from.Finish(); OpenWindow(m.Open); return; }
        if (m.Act != null) Act(m.Act);
        if (m.Settings != null) Apply(m.Settings);
        if (m.Desk != null) { day.Desk[m.Desk] = m.On; Save(); }
        if (m.WatchPose is { } on) { watching = on; if (watcher != null) watcher.Eager = on || learning != null; }
        if (m.Calibrate) _ = Learn(m.Another, m.Again, m.Slouch);
        if (m.Ask == "week") from.Send(new ToWindow { Week = day.Week(Now) });
        if (m.Ask == "cameras") _ = Task.Run(async () => from.Send(new ToWindow { Cameras = await CameraFrames.List() }));
    }

    void Gone(Wire<ToHost, ToWindow> w)
    {
        if (w != window) return;
        window = null; windowPid = 0; watching = false;
        if (watcher != null) watcher.Eager = learning != null;
        if (day.OnBreak) day.Act("break:cancel", Now);
        Save();
        if (day.Settings.Mode == null) Quit();         // closed before choosing anything
    }

    /* ---- actions ---- */

    void Act(string name)
    {
        if (!day.Act(name, Now)) return;
        if (name == "break:start") OpenWindow("break");
        if (name is "calibrate" or "fix") OpenWindow(name);
        if (name is "pause" or "resume") SyncCamera();
        if (name.EndsWith("done") || name.StartsWith("check")) Save();
        Tell();
    }

    void Apply(Settings s)
    {
        bool autostart = s.Autostart != day.Settings.Autostart;
        day.Update(s);
        if (autostart) using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            if (s.Autostart) run.SetValue("Tallfred", $"\"{Environment.ProcessPath}\" --hidden"); else run.DeleteValue("Tallfred", false);
        Save(); SyncOverlay(); SyncCamera();
    }

    void SyncOverlay()
    {
        bool want = day.Settings is { Companion: true, Mode: not null };
        if (want && overlay == null) overlay = new Overlay(anchor, DarkMode(), day.Settings, OverlaySays);
        else if (!want && overlay != null) { anchor = overlay.Anchor; overlay.Dispose(); overlay = null; }
        else overlay?.Dress(day.Settings);
        if (watcher != null) watcher.Mirrored = Mirrored;
    }

    void OverlaySays(string what)
    {
        switch (what)
        {
            case "": break;
            case "open": OpenWindow("now"); break;
            case "moved": Save(); break;
            case "menu": Menu(); break;
            default: Act(what); break;
        }
    }

    /* ---- tray ---- */

    unsafe void Tray(uint op, string? note = null)
    {
        var d = new NOTIFYICON { Size = sizeof(NOTIFYICON), Hwnd = hwnd, Id = 1, Flags = 1 | 2 | 4 | 0x80, Message = TrayMessage, Icon = icon };
        Copy(tip == "" ? "Tallfred" : tip, d.Tip, 128);
        if (note != null) { d.Flags |= 0x10; Copy(note, d.Info, 256); Copy("Tallfred", d.Title, 64); d.InfoFlags = 4 | 0x10u; d.BalloonIcon = icon; }
        Shell_NotifyIcon(op, &d);
        static void Copy(string s, char* to, int max) { int n = Math.Min(s.Length, max - 1); for (int i = 0; i < n; i++) to[i] = s[i]; to[n] = '\0'; }
    }

    void Menu()
    {
        bool ready = day.Settings.Mode != null, resting = day.Paused(Now);
        uint If(bool on) => on ? 0u : 1u;
        var m = CreatePopupMenu();
        AppendMenu(m, 0, 1, "Open Tallfred"); AppendMenu(m, If(ready), 2, "Take a break"); AppendMenu(m, If(ready), 3, resting ? "Wake up" : "Rest for 1 hour");
        AppendMenu(m, 0x800, 0, null);
        AppendMenu(m, If(ready) | (day.Settings.Companion ? 8u : 0), 4, "Keep Tallfred on the desktop"); AppendMenu(m, 0, 5, "Quit");
        var c = Cursor();
        SetForegroundWindow(hwnd);              // so a click elsewhere closes the menu
        int pick = TrackPopupMenu(m, 0x100 | 0x80, c.X, c.Y, 0, hwnd, 0);
        DestroyMenu(m);
        switch (pick)
        {
            case 1: OpenWindow("now"); break;
            case 2: Act("break:start"); break;
            case 3: Act(resting ? "resume" : "pause"); break;
            case 4: Apply(day.Settings with { Companion = !day.Settings.Companion }); break;
            case 5: Quit(); break;
        }
    }
}

/// <summary>A wooden tock: a short, pitched knock.</summary>
static unsafe class Tock
{
    static GCHandle pinned;
    public static void Play(params double[] notes)
    {
        const int rate = 22050; int each = rate * 11 / 100, n = each * notes.Length;
        var wav = new byte[44 + n * 2];
        using (var w = new BinaryWriter(new MemoryStream(wav)))
        {
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i % each / (double)rate;
                phase += notes[i / each] * Math.Pow(0.6, Math.Min(1, t / 0.07)) / rate;
                w.Write((short)(5500 * Math.Exp(-t * 42) * (4 * Math.Abs(phase % 1 - 0.5) - 1)));
            }
        }
        PlaySound(null, 0, 0);                  // stop the last one before letting go of its memory
        if (pinned.IsAllocated) pinned.Free();
        pinned = GCHandle.Alloc(wav, GCHandleType.Pinned);
        PlaySound((byte*)pinned.AddrOfPinnedObject(), 0, 0x4 | 0x1 | 0x2);
    }
}
