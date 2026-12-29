using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using static Tallfred.Native;

namespace Tallfred;

/// <summary>
/// The Tallfred that lives on the desktop. A layered window: Windows passes clicks straight through every
/// transparent pixel, and nothing is redrawn while Tallfred stands still.
/// </summary>
sealed unsafe class Overlay : IDisposable
{
    const int W = 460, H = 250, Figure = 220, Animate = 1, Blinker = 2;
    static readonly PrivateFontCollection fonts = LoadFonts();

    readonly WndProc proc;
    readonly nint hwnd, dc;
    readonly Puppet puppet = new();
    Sitter? person;             // takes the giraffe's place when someone prefers a 3D person
    View? last;
    readonly Action<string> act;
    readonly Stopwatch clock = Stopwatch.StartNew();
    nint bitmapHandle, oldBitmap;
    Bitmap? canvas;
    double scale;
    int ox, oy;
    bool moving, dark, bubbleLeft;
    long prev;
    Bubble? bubble;
    readonly List<(RectangleF Box, string Act)> buttons = [];
    RectangleF bubbleBox;
    string? held; POINT grab, from; bool dragged; int hot = -1;

    /// <summary>Top left of the figure on screen, in physical pixels.</summary>
    public Spot? Anchor { get; private set; }
    double size; bool hidden;
    /// <summary>1 is the usual size.</summary>
    double Size { set { value = Math.Clamp(value, 0.5, 2); if (value == size) return; size = value; Place(); } }
    public bool Hidden { set { if (value == hidden) return; hidden = value; ShowWindow(hwnd, value ? 0 : 4); } }

    public Overlay(Spot? anchor, bool dark, Settings settings, Action<string> act)
    {
        this.act = act; size = Math.Clamp(settings.Size, 0.5, 2); Cast(settings); Anchor = anchor; this.dark = dark;
        puppet.Look = dark ? Palette.Dark : Palette.Light; puppet.Calm = AnimationsOff();
        proc = Handle;
        hwnd = Native.Window("TallfredOverlay", WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, WS_POPUP, proc);
        dc = CreateCompatibleDC(0);
        Place();
        ShowWindow(hwnd, 4);
        Wake(); NextBlink();
    }

    void Cast(Settings s)
    {
        if (s.Buddy != "person") { person?.Dispose(); person = null; return; }
        person ??= new Sitter(); person.Person = s; person.Calm = puppet.Calm; person.Look = puppet.Look;
        if (last != null) person.Set(last);
    }
    /// <summary>New settings: who to show, how they look and how large.</summary>
    public void Dress(Settings s) { Cast(s); Size = s.Size; Paint(); Wake(); }

    static PrivateFontCollection LoadFonts()
    {
        var f = new PrivateFontCollection();
        foreach (var n in new[] { "TallfredText.ttf", "TallfredStrong.ttf" }) f.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Assets", n));
        return f;
    }
    static Font Font(string family, float size) => new(fonts.Families.First(f => f.Name == family), size, FontStyle.Regular, GraphicsUnit.Pixel);

    /// <summary>Keep the figure on a screen, and open the bubble towards the middle of it.</summary>
    public void Place()
    {
        var (work, s) = Screen((int)((Anchor?.X ?? 0) + Figure / 2), (int)((Anchor?.Y ?? 0) + H / 2)); s *= size;
        int fw = (int)(Figure * s), fh = (int)(H * s);
        double x = Anchor?.X ?? work.R - fw, y = Anchor?.Y ?? work.B - fh;
        x = Math.Clamp(x, work.L, Math.Max(work.L, work.R - fw)); y = Math.Clamp(y, work.T, Math.Max(work.T, work.B - fh));
        Anchor = new(x, y);
        bubbleLeft = x + fw / 2.0 > (work.L + work.R) / 2.0;
        ox = (int)(bubbleLeft ? x + fw - W * s : x); oy = (int)y;
        if (s != scale) { scale = s; Resize(); }
        Paint();
    }

    void Resize()
    {
        canvas?.Dispose();
        if (bitmapHandle != 0) { SelectObject(dc, oldBitmap); DeleteObject(bitmapHandle); }
        int w = (int)(W * scale), h = (int)(H * scale);
        var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        void* bits; bitmapHandle = CreateDIBSection(dc, &info, 0, &bits, 0, 0);
        oldBitmap = SelectObject(dc, bitmapHandle);
        canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, (nint)bits);
    }

    /* ---- what it shows ---- */

    public void Theme(bool dark) { this.dark = dark; puppet.Look = dark ? Palette.Dark : Palette.Light; puppet.Calm = AnimationsOff(); if (person != null) { person.Look = puppet.Look; person.Calm = puppet.Calm; } Paint(); }

    public void Show(View v)
    {
        bool asleep = v.Status is "away" or "paused";
        var b = asleep ? null : v.Bubble;
        // Never flop onto the speech bubble.
        double side = b != null ? (bubbleLeft ? 1 : -1) : -v.Side;
        last = v; bool moved = person?.Set(v) ?? puppet.Set(asleep ? 0.12 : v.Tension, side);
        if (b != bubble) { bubble = b; hot = -1; Paint(); }
        if (moved) Wake();
    }
    public void Cheer() { puppet.Cheer(); person?.Cheer(); Wake(); }

    void Wake()
    {
        if (moving) return;
        moving = true; prev = clock.ElapsedMilliseconds;
        SetTimer(hwnd, Animate, person != null ? 45u : 16u, 0);
    }
    void NextBlink() => SetCoalescableTimer(hwnd, Blinker, (uint)(puppet.NextBlink() * 1000), 0, 500);

    void Frame()
    {
        long now = clock.ElapsedMilliseconds;
        double dt = (now - prev) / 1000.0; prev = now; bool more = person?.Advance(dt) ?? false;
        if (person == null) { puppet.Advance(dt); more = puppet.Alive; }
        Paint();
        if (!more) { moving = false; KillTimer(hwnd, Animate); }
    }

    void Paint()
    {
        if (canvas == null) return;
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.Transparent);
            g.ScaleTransform((float)scale, (float)scale);
            if (person == null) puppet.Draw(g, bubbleLeft ? W - Figure : 0, 0, Figure, H);
            else { var st = g.Save(); g.TranslateTransform(bubbleLeft ? W - Figure : 0, 0); person.Draw(g, Figure, H); g.Restore(st); }
            buttons.Clear();
            if (bubble != null) DrawBubble(g, bubble);
        }
        var pos = new POINT { X = ox, Y = oy }; var size = new SIZE { W = canvas.Width, H = canvas.Height }; POINT zero = default;
        var blend = new BLEND { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(hwnd, 0, &pos, &size, dc, &zero, 0, &blend, 2);
    }

    void DrawBubble(Graphics g, Bubble b)
    {
        var card = Palette.Dark;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var text = Font("Tallfred Text", 14.5f); using var strong = Font("Tallfred Strong", 14);
        const float w = 262, pad = 16;
        using var wrap = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.None };
        float th = g.MeasureString(b.Text, text, new SizeF(w - pad * 2, 400), wrap).Height, h = th + 28 + (b.Actions.Count > 0 ? 43 : 0);
        float x = bubbleLeft ? W - 182 - w : 182, y = H - 96 - h;
        bubbleBox = new(x, y, w, h);
        void Card(Color c, RectangleF r, float rad) { using var br = new SolidBrush(c); g.FillRoundedRectangle(br, r, new SizeF(rad * 2, rad * 2)); }
        Card(card.Line, RectangleF.Inflate(bubbleBox, 1.5f, 1.5f), 17); Card(card.Sky, bubbleBox, 16);
        using var ink = new SolidBrush(card.Ink); using var dim = new SolidBrush(Palette.InkFixed);
        g.DrawString(b.Text, text, ink, new RectangleF(x + pad, y + 13, w - pad * 2 + 1, th + 4), wrap);
        float bx = x + pad, by = y + 13 + th + 12;
        for (int i = 0; i < b.Actions.Count; i++)
        {
            var a = b.Actions[i];
            float bw = g.MeasureString(a.Label, strong, 400, wrap).Width + 24;
            var r = new RectangleF(bx, by, bw, 31);
            Card(i == 0 ? (hot == 0 ? Color.FromArgb(255, 0xFF, 0xC2, 0x45) : card.Gold) : hot == i ? Color.FromArgb(255, 0x3D, 0x4A, 0x85) : Color.FromArgb(255, 0x2F, 0x3A, 0x6B), r, 9);
            g.DrawString(a.Label, strong, i == 0 ? dim : ink, bx + 12, by + 6.5f, wrap);
            buttons.Add((r, a.Act)); bx += bw + 6;
        }
    }

    /* ---- the mouse ---- */

    (float X, float Y) At(nint l) => ((short)(l & 0xFFFF) / (float)scale, (short)(l >> 16 & 0xFFFF) / (float)scale);
    int ButtonAt(float x, float y) => bubble == null ? -1 : buttons.FindIndex(b => b.Box.Contains(x, y));
    string? HitAt(float x, float y) => bubble != null && bubbleBox.Contains(x, y) ? "say" : person != null ? "body" : puppet.Hit(x, y);         // Windows only sends clicks that land on something drawn

    nint Handle(nint h, uint m, nint w, nint l)
    {
        switch (m)
        {
            case WM_TIMER when w == Animate: Frame(); return 0;
            case WM_TIMER when w == Blinker: if (person == null) { puppet.Blink(); Wake(); } NextBlink(); return 0;
            case WM_LBUTTONDOWN:
                {
                    var (x, y) = At(l);
                    int b = ButtonAt(x, y);
                    if (b >= 0) { act(buttons[b].Act); return 0; }
                    held = HitAt(x, y); if (held == "say") held = null;
                    if (held == null) return 0;
                    from = Cursor(); grab = new POINT { X = from.X - (int)Anchor!.X, Y = from.Y - (int)Anchor.Y }; dragged = false;
                    SetCapture(hwnd);
                    if (held == "base") { puppet.Press(true); Wake(); }
                    return 0;
                }
            case WM_MOUSEMOVE:
                {
                    if (held == null)
                    {
                        var (x, y) = At(l); int b = ButtonAt(x, y);
                        if (b != hot) { hot = b; Paint(); }
                        return 0;
                    }
                    var c = Cursor();
                    if (!dragged && Math.Abs(c.X - from.X) + Math.Abs(c.Y - from.Y) < 6) return 0;
                    if (!dragged) { dragged = true; puppet.Press(false); Wake(); }
                    Anchor = new(c.X - grab.X, c.Y - grab.Y); Place();
                    return 0;
                }
            case WM_LBUTTONUP:
                {
                    var was = held; held = null; ReleaseCapture(); puppet.Press(false); Wake();
                    if (was != null) act(dragged ? "moved" : was == "body" ? "open" : "");
                    return 0;
                }
            case WM_CAPTURECHANGED: if (held != null) { held = null; puppet.Press(false); Wake(); } return 0;
            case WM_RBUTTONUP: act("menu"); return 0;
            case WM_SETCURSOR: SetCursor(LoadCursor(0, hot >= 0 ? 32649 : 32512)); return 1;
            case WM_DPICHANGED: return 0;       // Place() reads the monitor itself
        }
        return DefWindowProc(h, m, w, l);
    }

    public void Dispose()
    {
        KillTimer(hwnd, Animate); KillTimer(hwnd, Blinker);
        DestroyWindow(hwnd); canvas?.Dispose(); person?.Dispose();
        SelectObject(dc, oldBitmap); DeleteObject(bitmapHandle); DeleteDC(dc);
    }
}
