using System.Runtime.InteropServices;

namespace Tallfred;

/// <summary>The handful of Win32 calls the resident Tallfred needs.</summary>
static unsafe partial class Native
{
    public const uint WM_DESTROY = 2, WM_CLOSE = 0x10, WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_DEVICECHANGE = 0x219, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201,
        WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_CAPTURECHANGED = 0x215, WM_POWERBROADCAST = 0x218, WM_WTSSESSION = 0x2B1, WM_DPICHANGED = 0x2E0, WM_SETCURSOR = 0x20,
        WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16, WM_APP = 0x8000;
    public const int WS_POPUP = unchecked((int)0x80000000), WS_EX_TOPMOST = 8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint Hwnd; public uint Id; public nint W, L; public uint Time; public POINT Pt; }
    [StructLayout(LayoutKind.Sequential)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUT { public uint Size, Time; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASS { public int Size; public uint Style; public nint Proc; public int ClsExtra, WndExtra; public nint Instance, Icon, Cursor, Background; public char* Menu, Name; public nint SmallIcon; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPels, YPels, Used, Important; public int Color; }
    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICON
    {
        public int Size; public nint Hwnd; public uint Id, Flags, Message; public nint Icon; public fixed char Tip[128]; public uint State, StateMask;
        public fixed char Info[256]; public uint Version; public fixed char Title[64]; public uint InfoFlags; public Guid Guid; public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DISPLAY { public int Size; public fixed char Name[32], Text[128]; public uint Flags; public fixed char Id[128], Key[128]; }

    [LibraryImport("user32", EntryPoint = "EnumDisplayDevicesW")] private static partial int EnumDisplayDevices(char* device, uint i, DISPLAY* d, uint flags);

    /// <summary>The screens in use, each by an id that survives unplugging.</summary>
    public static List<string> Screens()
    {
        var found = new List<string>();
        DISPLAY card, screen; card.Size = screen.Size = sizeof(DISPLAY);
        for (uint c = 0; EnumDisplayDevices(null, c, &card, 0) != 0; c++)
            for (uint s = 0; (card.Flags & 1) != 0 && EnumDisplayDevices(card.Name, s, &screen, 1) != 0; s++)
                if ((screen.Flags & 1) != 0) found.Add(new string(screen.Id));
        if (Program.Testing("three")) while (found.Count < 3) found.Add("pretend " + found.Count);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    [LibraryImport("user32", EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClassEx(WNDCLASS* c);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint h, uint m, nint w, nint l);
    [LibraryImport("user32")] public static partial int DestroyWindow(nint h);
    [LibraryImport("user32", EntryPoint = "GetMessageW")] public static partial int GetMessage(MSG* m, nint h, uint a, uint b);
    [LibraryImport("user32")] public static partial int TranslateMessage(MSG* m);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(MSG* m);
    [LibraryImport("user32", EntryPoint = "PostMessageW")] public static partial int PostMessage(nint h, uint m, nint w, nint l);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessage(string s);
    [LibraryImport("user32")] public static partial nint SetCoalescableTimer(nint h, nint id, uint ms, nint proc, uint slack);
    [LibraryImport("user32")] public static partial nint SetTimer(nint h, nint id, uint ms, nint proc);
    [LibraryImport("user32")] public static partial int KillTimer(nint h, nint id);
    [LibraryImport("user32")] public static partial int ShowWindow(nint h, int cmd);
    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint h);
    [LibraryImport("user32")] public static partial int AllowSetForegroundWindow(int pid);
    [LibraryImport("user32")] public static partial int GetCursorPos(POINT* p);
    [LibraryImport("user32")] public static partial nint SetCapture(nint h);
    [LibraryImport("user32")] public static partial int ReleaseCapture();
    [LibraryImport("user32")] public static partial nint SetCursor(nint c);
    [LibraryImport("user32", EntryPoint = "LoadCursorW")] public static partial nint LoadCursor(nint inst, nint id);
    [LibraryImport("user32", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint LoadImage(nint inst, string name, uint type, int w, int h, uint flags);
    [LibraryImport("user32")] public static partial int GetSystemMetrics(int i);
    [LibraryImport("user32")] public static partial int GetLastInputInfo(LASTINPUT* p);
    [LibraryImport("user32")] public static partial nint MonitorFromPoint(POINT p, uint flags);
    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")] public static partial int GetMonitorInfo(nint m, MONITORINFO* i);
    [LibraryImport("shcore")] public static partial int GetDpiForMonitor(nint m, int type, uint* x, uint* y);
    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW")] public static partial int SystemParametersInfo(uint a, uint b, void* p, uint f);
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32")] public static partial int DestroyMenu(nint m);
    [LibraryImport("user32", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)] public static partial int AppendMenu(nint m, uint flags, nint id, string? text);
    [LibraryImport("user32")] public static partial int TrackPopupMenu(nint m, uint flags, int x, int y, int r, nint h, nint rect);
    [LibraryImport("user32")] public static partial int UpdateLayeredWindow(nint h, nint dst, POINT* pos, SIZE* size, nint src, POINT* at, int key, BLEND* b, int flags);
    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] public static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, BITMAPINFO* i, uint use, void** bits, nint sec, uint off);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint dc, nint o);
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint o);
    [LibraryImport("shell32", EntryPoint = "Shell_NotifyIconW")] public static partial int Shell_NotifyIcon(uint op, NOTIFYICON* d);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetCurrentProcessExplicitAppUserModelID(string id);
    [LibraryImport("wtsapi32")] public static partial int WTSRegisterSessionNotification(nint h, uint flags);
    [LibraryImport("winmm", EntryPoint = "PlaySoundW")] public static partial int PlaySound(byte* data, nint mod, uint flags);
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(nint name);

    public delegate nint WndProc(nint h, uint m, nint w, nint l);

    /// <summary>Creates a window whose messages go to a delegate; the caller must keep the delegate alive.</summary>
    public static nint Window(string name, int ex, int style, WndProc proc)
    {
        fixed (char* n = name)
        {
            var c = new WNDCLASS { Size = sizeof(WNDCLASS), Proc = Marshal.GetFunctionPointerForDelegate(proc), Instance = GetModuleHandle(0), Name = n };
            RegisterClassEx(&c);
        }
        return CreateWindowEx(ex, name, "Tallfred", style, 0, 0, 0, 0, 0, 0, GetModuleHandle(0), 0);
    }

    public static POINT Cursor() { POINT p; GetCursorPos(&p); return p; }

    /// <summary>Work area and scale of the monitor nearest a point.</summary>
    public static (RECT Work, double Scale) Screen(int x, int y)
    {
        var m = MonitorFromPoint(new POINT { X = x, Y = y }, 2);
        var i = new MONITORINFO { Size = sizeof(MONITORINFO) }; GetMonitorInfo(m, &i);
        uint dx = 96, dy = 96; GetDpiForMonitor(m, 0, &dx, &dy);
        return (i.Work, dx / 96.0);
    }

    public static double IdleSeconds()
    {
        var i = new LASTINPUT { Size = (uint)sizeof(LASTINPUT) };
        return GetLastInputInfo(&i) == 0 ? 0 : unchecked((uint)Environment.TickCount - i.Time) / 1000.0;
    }

    [LibraryImport("shell32")] private static partial int SHQueryUserNotificationState(int* state);

    /// <summary>A presentation, a film or a game fills the screen.</summary>
    public static bool ScreenFilled() { int s = 0; return SHQueryUserNotificationState(&s) == 0 && s is 2 or 3 or 4; }

    public static bool AnimationsOff() { int on = 1; SystemParametersInfo(0x1042, 0, &on, 0); return on == 0; }

    public static bool DarkMode() =>
        Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
}
