using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tallfred;

/// <summary>Joint angles in degrees and amounts from 0 to 1; everything at rest is zero.</summary>
public struct PuppetPose()
{
    public double Squat, Sway, Body, Neck, Short, Turn, Nod, Lift, BendL, BendR, Shrug;
    public double ArmL = 15, ArmR = 15;
}

/// <summary>
/// A push puppet: beads on a string. Taut, it holds its pose; slack, gravity wins.
/// Units are arbitrary. The top of the base is y = 0 and up is negative.
/// </summary>
public sealed class Puppet
{
    const double G = 1500, Step = 1.0 / 120, Leg = 46, Torso = 48, NeckSeg = 13, ArmSeg = 12;
    const int NeckN = 5, ArmN = 4;
    const float BaseW = 104, BaseH = 30, Plate = 9;
    public const float Below = BaseH + Plate, Height = 262, Width = 148;

    sealed class P { public double X, Y, Px, Py, Vx, Vy, R; public bool Pin; }
    readonly record struct Rod(int A, int B, double Len, bool Slackable);

    readonly List<P> p = [];
    readonly List<Rod> rods = [];
    readonly int[] legL, legR, neck, armL, armR;
    readonly int hipL, hipR, shL, shR, nb, top;
    readonly Random dice = new();

    public Palette Look { get; set; } = Palette.Light;
    public bool Label { get; init; }
    public bool Calm { get; set; }          // honour "show animations" being off
    public double Side { get; private set; } = 1;
    public bool Pressed { get; private set; }

    double tension = 1, t = 1, plate, clock, acc, happy, blink, still;
    PuppetPose now = new();
    bool settled;
    /// <summary>Seconds since anything disturbed it. A slack heap of beads would twitch for ever, so it stiffens and then sleeps.</summary>
    double quiet;

    public Puppet()
    {
        int Add(double r, bool pin = false) { p.Add(new P { R = r, Pin = pin }); return p.Count - 1; }
        legL = [Add(5, true), Add(6), Add(6)]; legR = [Add(5, true), Add(6), Add(6)];
        hipL = Add(11); hipR = Add(11); shL = Add(9); shR = Add(9); nb = Add(8);
        neck = [.. Enumerable.Range(0, NeckN).Select(_ => Add(7))];
        top = Add(23);                      // crown and horns, so the head falls as a solid thing
        armL = [.. Enumerable.Range(0, ArmN).Select(_ => Add(5))]; armR = [.. Enumerable.Range(0, ArmN).Select(_ => Add(5))];

        var rest = Target(new());
        for (int i = 0; i < p.Count; i++) { p[i].X = p[i].Px = rest[i].X; p[i].Y = p[i].Py = rest[i].Y; }
        void Link(int a, int b, bool slackable = true) => rods.Add(new(a, b, Math.Sqrt(Sq(rest[a].X - rest[b].X) + Sq(rest[a].Y - rest[b].Y)), slackable));
        void Chain(params int[] c) { for (int i = 1; i < c.Length; i++) Link(c[i - 1], c[i]); }
        Chain([.. legL, hipL]); Chain([.. legR, hipR]);
        int[] box = [hipL, hipR, shL, shR, nb];
        for (int a = 0; a < box.Length; a++) for (int b = a + 1; b < box.Length; b++) Link(box[a], box[b], false);
        Chain([nb, .. neck]); Link(neck[^1], top, false);
        Chain([shL, .. armL]); Chain([shR, .. armR]);
    }

    static double Sq(double v) => v * v;
    static double Mix(double a, double b, double t) => a + (b - a) * t;
    static double Rad(double d) => d * Math.PI / 180;
    static double Smooth(double a, double b, double v) { var u = Math.Clamp((v - a) / (b - a), 0, 1); return u * u * (3 - 2 * u); }

    /// <summary>Where every bead belongs for a pose.</summary>
    (double X, double Y)[] Target(PuppetPose o)
    {
        var T = new (double X, double Y)[p.Count];
        double hipY = -Leg * (1 - 0.42 * o.Squat), a = Rad(o.Body);
        (double, double) Up(double x, double y) => (o.Sway + x * Math.Cos(a) - y * Math.Sin(a), hipY + x * Math.Sin(a) + y * Math.Cos(a));
        void DoLeg(int s, int[] leg, int hip)
        {
            T[hip] = Up(s * 12, 0);
            double lifted = Math.Max(0, s * o.Lift), bow = s * (13 * o.Squat + 9 * lifted);
            for (int k = 0; k < leg.Length; k++)
            {
                double u = k / 3.0;
                T[leg[k]] = (Mix(s * 15, T[hip].X, u) + bow * Math.Sin(u * Math.PI), Mix(-5, T[hip].Y, u) - (k > 0 ? lifted * 9 : 0));
            }
        }
        DoLeg(-1, legL, hipL); DoLeg(1, legR, hipR);
        T[shL] = Up(-18, -Torso - o.Shrug * 7); T[shR] = Up(18, -Torso - o.Shrug * 7); T[nb] = Up(0, -Torso - 5);
        var (x, y) = T[nb];
        double ang = o.Body, seg = NeckSeg * (1 - 0.3 * o.Short);
        for (int k = 0; k < NeckN; k++)
        {
            ang = o.Body * 0.5 + o.Neck * (k + 1) / NeckN;
            x += Math.Sin(Rad(ang)) * seg; y -= Math.Cos(Rad(ang)) * seg;
            T[neck[k]] = (x, y);
        }
        double ha = Rad(ang + o.Neck * 0.25);
        T[top] = (x + Math.Sin(ha) * 34, y - Math.Cos(ha) * 34);
        void DoArm(int s, int[] arm, int sh, double deg, double bend)
        {
            var (qx, qy) = T[sh];
            for (int k = 0; k < arm.Length; k++)
            {
                double d = Rad(deg + (k >= 2 ? bend : 0));
                T[arm[k]] = (qx += s * Math.Sin(d) * ArmSeg, qy += Math.Cos(d) * ArmSeg);
            }
        }
        DoArm(-1, armL, shL, o.ArmL, o.BendL); DoArm(1, armR, shR, o.ArmR, o.BendR);
        return T;
    }

    /* ---- controls ---- */

    /// <summary>Tighten or loosen the string. Returns true if there is something to animate.</summary>
    public bool Set(double tension, double side = 0)
    {
        // Commit to a side while leaning; only change it when upright or when it is clear.
        if (Math.Abs(side) > (t > 0.9 ? 0.05 : 0.35)) Side = side < 0 ? -1 : 1;
        if (Math.Abs(tension - this.tension) <= 0.012) return false;     // too small to see
        if (this.tension < 0.5 && tension > 0.75) happy = 1.4;
        this.tension = tension; still = quiet = 0;
        return true;
    }
    public void Press(bool on) { if (Pressed == on) return; Pressed = on; if (!on && tension > 0.5) happy = 1.2; still = quiet = 0; }
    public void Cheer() { happy = 1.6; p[neck[^1]].Vy -= 260; still = quiet = 0; }
    public void Blink() => blink = 0.14;
    /// <summary>Seconds until the next blink; ask once each time.</summary>
    public double NextBlink() => 3.5 + dice.NextDouble() * 4.5;

    /// <summary>False when nothing moves, so the caller can stop drawing entirely.</summary>
    public bool Alive => still < 0.3 || happy > 0 || blink > 0 || Pressed && !settled;

    PuppetPose Pose()
    {
        var o = new PuppetPose();
        double s = 1 - t, d = Side;
        o.Neck += d * 78 * s; o.Body += d * 13 * s; o.Squat += 0.45 * s; o.Nod += s; o.Sway += d * 5 * s;
        o.ArmL = Mix(o.ArmL, 4, s); o.ArmR = Mix(o.ArmR, 4, s);
        return o;
    }

    /* ---- simulation ---- */

    public void Advance(double dt)
    {
        dt = Math.Min(0.05, dt);
        clock += dt; acc += dt; quiet += dt;
        happy = Math.Max(0, happy - dt); blink = Math.Max(0, blink - dt);
        while (acc >= Step) { Simulate(Step); acc -= Step; }
        still = settled ? still + dt : 0;
    }

    void Simulate(double dt)
    {
        t += (tension - t) * (1 - Math.Exp(-dt * 9));
        double taut = Pressed ? 0 : Smooth(0.08, 0.42, t);
        now = Pose();
        var T = Target(now);
        double k = 1100 * taut * taut, c = Mix(2.2, Calm ? 60 : 17, taut) + 45 * (1 - taut) * Smooth(1.6, 3.4, quiet);
        plate = Mix(plate, Pressed ? 1 : 0, 1 - Math.Exp(-dt * 30));
        for (int n = 0; n < p.Count; n++)
        {
            var q = p[n]; q.Px = q.X; q.Py = q.Y;
            if (q.Pin) { (q.X, q.Y) = T[n]; continue; }
            q.Vx += (k * (T[n].X - q.X) - c * q.Vx) * dt;
            q.Vy += (k * (T[n].Y - q.Y) + G * (1 - taut) - c * q.Vy) * dt;
            q.X += q.Vx * dt; q.Y += q.Vy * dt;
        }
        for (int it = 0; it < 10; it++)
        {
            foreach (var l in rods)
            {
                P a = p[l.A], b = p[l.B];
                double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Max(0.001, Math.Sqrt(dx * dx + dy * dy));
                double wa = a.Pin ? 0 : 1, wb = b.Pin ? 0 : 1;
                if (wa + wb == 0) continue;
                // A pose may squash a chain a little; the string only stops it stretching.
                if (l.Slackable && d < l.Len && (taut > 0.5 || d > l.Len * 0.82)) continue;
                double f = (d - l.Len) / d / (wa + wb) * (l.Slackable && taut > 0.5 ? 0.35 : 1);
                a.X += dx * f * wa; a.Y += dy * f * wa; b.X -= dx * f * wb; b.Y -= dy * f * wb;
            }
            if (taut >= 0.9) continue;
            foreach (var q in p)
            {
                if (q.Pin) continue;
                bool onBase = Math.Abs(q.X) < BaseW / 2 + q.R * 0.4;
                double ground = (onBase ? 0 : Below) - q.R;
                if (q.Y <= ground) continue;
                if (!onBase || q.Py < 6) q.Y = ground; else q.X = Math.Sign(q.X) * (BaseW / 2 + q.R * 0.4);
                q.X = Mix(q.X, q.Px, 0.12);
            }
        }
        double speed = 0;
        foreach (var q in p)
        {
            q.Vx = Math.Clamp((q.X - q.Px) / dt, -1600, 1600); q.Vy = Math.Clamp((q.Y - q.Py) / dt, -1600, 1600);
            speed = Math.Max(speed, Math.Max(Math.Abs(q.Vx), Math.Abs(q.Vy)));
        }
        settled = quiet > 4 || speed < 5 && Math.Abs(tension - t) < 0.004 && Math.Abs(plate - (Pressed ? 1 : 0)) < 0.01;
    }

    /* ---- drawing ---- */

    float scale = 1, ox, oy;

    static float Deg(double rad) => (float)(rad * 180 / Math.PI);

    static void Rounded(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        using var b = new SolidBrush(c);
        r = Math.Min(r, Math.Min(w, h) / 2);
        g.FillRoundedRectangle(b, new RectangleF(x, y, w, h), new SizeF(r * 2, r * 2));
    }
    static void Turned(Graphics g, double x, double y, double ang, Action draw)
    {
        var s = g.Save(); g.TranslateTransform((float)x, (float)y); g.RotateTransform(Deg(ang)); draw(); g.Restore(s);
    }
    static void Oval(Graphics g, Color c, double x, double y, double rx, double ry)
    {
        using var b = new SolidBrush(c); g.FillEllipse(b, (float)(x - rx), (float)(y - ry), (float)rx * 2, (float)ry * 2);
    }
    static Pen Round(Color c, float w) => new(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    void Bead(Graphics g, double x, double y, double ang, float w, float h, Color c) => Turned(g, x, y, ang, () => Rounded(g, c, -w / 2, -h / 2, w, h, Math.Min(w, h) / 2.1f));
    void Thread(Graphics g, ReadOnlySpan<int> ids)
    {
        var pts = new PointF[ids.Length];
        for (int i = 0; i < pts.Length; i++) pts[i] = new((float)p[ids[i]].X, (float)p[ids[i]].Y);
        using var pen = Round(Look.String, 2); g.DrawLines(pen, pts);
    }
    void Strand(Graphics g, int[] ids, Func<int, float> w, float h, Func<int, Color> fill)
    {
        for (int n = 1; n < ids.Length; n++)
        {
            P a = p[ids[n - 1]], b = p[ids[n]];
            Bead(g, b.X, b.Y, Math.Atan2(b.Y - a.Y, b.X - a.X) + Math.PI / 2, w(n), h, fill(n));
        }
    }

    /// <summary>Draws into a w by h area with the base at the bottom centre.</summary>
    public void Draw(Graphics g, float x0, float y0, float w, float h)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        scale = Math.Min(w / Width, h / Height); ox = x0 + w / 2; oy = y0 + h - Below * scale;
        g.TranslateTransform(ox, oy); g.ScaleTransform(scale, scale);
        var k = Look;

        Rounded(g, k.CobaltDeep, -BaseW * 0.4f, BaseH - 4 - (float)plate * 6, BaseW * 0.8f, Plate + 4, 4);   // the plate is the button
        Rounded(g, k.Cobalt, -BaseW / 2, 0, BaseW, BaseH, 7);
        if (Label) Letters.Draw(g, "tallfred", 0.5, 13.5f, -Letters.Width("tallfred", 0.5) * 13.5f / 2, BaseH / 2 + 4.6f, Color.White);


        int[] ll = [.. legL, hipL], lr = [.. legR, hipR], al = [shL, .. armL], ar = [shR, .. armR], nk = [nb, .. neck];
        foreach (var c in new[] { ll, lr, al, ar, nk }) Thread(g, c);
        foreach (var leg in new[] { legL, legR })
        {
            Bead(g, p[leg[0]].X, p[leg[0]].Y, 0, 17, 10, k.Hoof);
            Strand(g, leg, _ => 13, 12.5f, _ => k.Gold);
        }

        P[] b = [p[hipL], p[hipR], p[shR], p[shL]];
        PointF[] hull = [.. b.Select(q => new PointF((float)q.X, (float)q.Y))];
        using (var pen = Round(k.Gold, 20)) using (var fill = new SolidBrush(k.Gold)) { g.DrawPolygon(pen, hull); g.FillPolygon(fill, hull); }
        double lean = Math.Atan2(b[1].Y - b[0].Y, b[1].X - b[0].X);
        foreach (var (u, v, sw, sh, r) in new[] { (0.02, 0.86, 15f, 12f, 0.3), (0.86, 0.62, 13f, 16f, -0.2), (0.18, 0.34, 12f, 14f, 0.5), (0.88, 0.06, 14f, 11f, 0.1), (0.52, 0.05, 9f, 9f, 0.0) })
        {
            double sx = Mix(Mix(b[0].X, b[1].X, u), Mix(b[3].X, b[2].X, u), v), sy = Mix(Mix(b[0].Y, b[1].Y, u), Mix(b[3].Y, b[2].Y, u), v);
            Turned(g, sx, sy, lean + r, () => Rounded(g, k.Coral, -sw / 2, -sh / 2, sw, sh, 4));
        }

        foreach (var arm in new[] { al, ar }) Strand(g, arm, _ => 11, 11, n => n == ArmN ? k.Hoof : k.GoldDeep);
        Strand(g, nk, n => 23 - n * 1.1f, 11.6f, n => n % 2 == 1 ? k.Coral : k.Gold);
        Head(g);
        g.Restore(state);
    }

    void Head(Graphics g)
    {
        P a = p[neck[^1]], c = p[top];
        double turn = Math.Clamp(now.Turn, -1, 1), nod = Math.Clamp(now.Nod, -1, 1);
        float s = (float)(1 - 0.1 * now.Short);
        var k = Look; var ink = Palette.InkFixed;
        Turned(g, a.X, a.Y, Math.Atan2(c.Y - a.Y, c.X - a.X) + Math.PI / 2, () =>
        {
            g.ScaleTransform(s, s); g.TranslateTransform(0, 4);
            float tu = (float)turn, no = (float)nod;
            foreach (int d in new[] { -1, 1 })
            {
                using (var horn = Round(k.Gold, 4.5f)) g.DrawLine(horn, d * 7 + tu * 2, -38, d * 8 + tu * 2, -49);
                Oval(g, k.Coral, d * 8 + tu * 2, -51, 4.2, 4.2);
                Turned(g, d * 16 - tu * 3, -33, d * (0.5 + 0.7 * Math.Max(0, nod)), () => Oval(g, k.GoldDeep, d * 8, 0, 9, 4.6));
            }
            Rounded(g, k.Gold, -17, -42, 34, 40, 15);
            Oval(g, k.GoldPale, tu * 5, -9 + no * 2, 18.5, 11.5);
            foreach (int d in new[] { -1, 1 }) Oval(g, ink, d * 5.5 + tu * 7, -12 + no * 2.5, 1.5, 2);
            double droop = Pressed ? 1 : Math.Clamp((0.55 - t) * 3, 0, 1);
            using var line = Round(ink, 2.4f);
            void Arc(Pen pen, float x, float y, float r, float from, float to) => g.DrawArc(pen, x - r, y - r, r * 2, r * 2, from * 180, (to - from) * 180);
            foreach (int d in new[] { -1, 1 })
            {
                float x = d * 9.5f + tu * 6, y = -26 + no * 3;
                if (blink > 0) g.DrawLine(line, x - 3, y, x + 3, y);
                else if (happy > 0 && droop < 0.3) Arc(line, x, y + 1.5f, 3.4f, 1.1f, 1.9f);
                else if (droop > 0.6) Arc(line, x, y - 1.5f, 3.2f, 0.12f, 0.88f);
                else Oval(g, ink, x, y, 3.1, 3.1);
            }
            using var lip = Round(ink, 1.8f);
            float mx = tu * 6, my = -5.5f + no * 2;
            if (droop > 0.5) g.DrawLine(lip, mx - 3, my + 1, mx + 3, my + 1); else Arc(lip, mx, my - 3, 4.4f, 0.2f, 0.8f);
        });
    }

    /// <summary>What is under a point, in the same units as the last Draw: "base", "body" or null.</summary>
    public string? Hit(float px, float py)
    {
        double x = (px - ox) / scale, y = (py - oy) / scale;
        if (Math.Abs(x) < BaseW / 2 && y > -1 && y < Below + 2) return "base";
        // The torso is one solid piece, so measure from its spine as well as from the joints.
        double ax = (p[hipL].X + p[hipR].X) / 2, ay = (p[hipL].Y + p[hipR].Y) / 2, bx = (p[shL].X + p[shR].X) / 2 - ax, by = (p[shL].Y + p[shR].Y) / 2 - ay;
        double u = Math.Clamp(((x - ax) * bx + (y - ay) * by) / (bx * bx + by * by), 0, 1);
        if (Sq(ax + bx * u - x) + Sq(ay + by * u - y) < Sq(27)) return "body";
        return p.Any(q => Sq(q.X - x) + Sq(q.Y - y) < Sq(Math.Min(q.R, 15) + 9)) ? "body" : null;
    }

    public (double X, double Y) HeadTop => (p[top].X, p[top].Y);
    public bool Finite => p.All(q => double.IsFinite(q.X) && double.IsFinite(q.Y));
}
