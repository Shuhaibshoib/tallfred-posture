using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;

namespace Tallfred;

/// <summary>How the desk stands. Every value runs from 0, wrong, to 1, right.</summary>
public record struct DeskState(float Height, float Distance, float Centre, float Elbows, float Back, float Feet)
{
    public static readonly DeskState Right = new(1, 1, 1, 1, 1, 1);
}

/// <summary>Draws the 3D figure in its surroundings: a mat, a chair or a desk, and arrows that show the way.</summary>
public sealed class Stage3 : IDisposable
{
    readonly Figure body = new(), probe = new(); readonly Mesh mesh = new(), marks = new(); readonly Render3 render = new();
    readonly Camera cam = new();
    public Palette Look = Palette.Light;
    /// <summary>Sets how red the problem looks, 0 to 1, instead of letting the step decide. For drawing demos.</summary>
    public float? Tint;
    /// <summary>The most pixels to draw along either side.</summary>
    public float Sharp = 820;
    /// <summary>Whose settings say how the person looks.</summary>
    public Settings? Person;
    /// <summary>Degrees the viewer has turned the figure by dragging.</summary>
    public float Spin;

    /// <summary>False while a pose is held, when there is nothing new to draw.</summary>
    public static bool Same(Guide g, double t, double before, bool still) { var a = g.At(t, still); var b = g.At(before, still); return a.Step == b.Step && a.Went >= 1 && b.Went >= 1; }

    static Vector3 Rgb(Color c) => Figure.Dress.Rgb(c);
    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    public void Draw(Graphics g, float w, float h, Guide guide, double t, bool still = false)
    {
        var now = guide.At(t, still); var step = guide.Steps[now.Step]; body.Set(now.Pose);
        Aim(guide.Shot);
        // Corrections glow where it's wrong and turn green once it's right. Movements glow where you should feel them.
        bool last = now.Step == guide.Steps.Length - 1; float k = (float)now.Went;
        float wrong = !guide.Fix ? 0.72f : now.Step == 0 ? Smooth(k) * 0.9f : last ? 0.9f * (1 - Smooth(k * 1.4f)) : 0.9f, right = guide.Fix && last ? Smooth(k * 1.4f - 0.4f) * 0.75f : 0;
        body.Blades = guide.Id is "squeeze" or "rolls" ? 1 : 0.3f;
        // A side bend is felt on one side at a time.
        var zones = guide.Id == "side" ? [guide.Zones[now.Pose.R.Raise > now.Pose.L.Raise ? 1 : 0]] : guide.Zones;
        if (Tint is { } tint) (wrong, right) = (0.9f * tint, 0);
        Scene(guide.Room, DeskState.Right, zones, wrong, right, guide.Band);
        marks.Clear();
        if (step.Arrows.Length > 0 && (now.Went < 1 || still)) Arrows(guide, now.Step);
        Show(g, w, h, guide.Plumb);
    }

    /// <summary>The live figure: any pose, on a chair.</summary>
    public void Draw(Graphics g, float w, float h, in BodyPose pose, Shot shot, Zone[] zones, float wrong, float right, bool empty)
    {
        body.Blades = 0.3f; body.Set(pose); Aim(shot);
        Scene(Room.Chair, DeskState.Right, right > 0 ? Whole : zones, wrong, right, false, empty); marks.Clear(); Show(g, w, h, false);
    }
    static readonly Zone[] Whole = [new(Joint.Chest, 0.5f), new(Joint.Neck, 0.2f)];
    public (PointF At, float Size) HeadAt(float w, float h) { cam.Aim(w, h); var c = body[Joint.Head]; var a = cam.Spot(c); return (a, Math.Abs(cam.Spot(c + cam.Up * 0.13f).Y - a.Y) * 2); }

    /// <summary>The desk page: a person at a desk where anything still wrong is shown wrong.</summary>
    public void Draw(Graphics g, float w, float h, DeskState d)
    {
        float poke = (1 - d.Distance), low = 1 - d.Height;
        
        var p = BodyPose.Sit with
        {
            Z = 0.10f * (1 - d.Back), Y = 0.525f - 0.015f * (1 - d.Back), Tilt = -22 * (1 - d.Back) + 9 * poke * d.Back, Bend = 28 * (1 - d.Back), Hunch = 14 * (1 - d.Back) + 14 * low + 4 * (1 - d.Elbows),
            Neck = 22 * low + 8 * poke, Nod = 30 * low, Glide = 0.05f * poke + 0.02f * low, Turn = 38 * (1 - d.Centre), Twist = 8 * (1 - d.Centre), Reach = 0.345f + 0.20f * (1 - d.Elbows),
            FootL = new(0.11f, 0.075f * (1 - d.Feet), 0.44f - 0.10f * (1 - d.Feet), -26 * (1 - d.Feet)), FootR = new(0.11f, 0.075f * (1 - d.Feet), 0.44f - 0.10f * (1 - d.Feet), -26 * (1 - d.Feet)),
        };
        body.Blades = 0.3f; body.Set(p); Aim(new(-106, 13, 1.62f, 0, 0.68f, 0.32f)); Scene(Room.Desk, d, [], 0, 0, false); marks.Clear(); Show(g, w, h, false);
    }

    void Aim(Shot s) { cam.Yaw = s.Yaw + Spin; cam.Pitch = s.Pitch; cam.Tall = s.Tall; cam.Target = new(s.X, s.Y, s.Z); }

    void Scene(Room room, DeskState d, Zone[] zones, float wrong, float right, bool band, bool empty = false)
    {
        mesh.Clear();
        Vector3 coral = Rgb(Look.Coral), green = Rgb(Look.Check);
        if (!empty) body.Build(mesh, Figure.Dress.For(Look, Person), (part, p, paint) =>
        {
            float near = 0; foreach (var z in zones) if (Takes(z.At, part)) near = Math.Max(near, Smooth((1 - Vector3.Distance(p, body[z.At]) / z.Reach) * 1.9f));
            if (near <= 0) return paint;
            paint = Vector3.Lerp(paint, coral, near * wrong); return Vector3.Lerp(paint, green, near * right);
        });
        Vector3 chair = new(0.42f, 0.47f, 0.66f), metal = new(0.30f, 0.33f, 0.47f), wood = new(0.86f, 0.70f, 0.52f), dark = new(0.13f, 0.15f, 0.26f), glass = new(0.62f, 0.80f, 0.97f);
        var none = Quaternion.Identity;
        if (room != Room.Open)
        {
            Slab(new(0, 0.418f, 0.015f), none, new(0.235f, 0.030f, 0.225f), chair); if (room != Room.Stool) Slab(new(0, 0.79f, -0.158f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.06f), new(0.205f, 0.215f, 0.022f), chair);
            if (room != Room.Stool) mesh.Box(new(0, 0.50f, -0.176f), none, new(0.030f, 0.12f, 0.012f), metal); Pole(new(0, 0.05f, 0), new(0, 0.39f, 0), 0.026f, metal);
            for (int i = 0; i < 5; i++) { var (s, c) = MathF.SinCos(i * MathF.Tau / 5 + 0.3f); Pole(new(0, 0.075f, 0), new(s * 0.27f, 0.035f, c * 0.27f), 0.017f, metal); mesh.Ball(new(s * 0.27f, 0.025f, c * 0.27f), none, new(0.024f), dark, 10, 6); }
        }
        if (room == Room.Desk)
        {
            float front = 0.315f, top = 0.690f;
            Slab(new(0, top - 0.014f, front + 0.36f), none, new(0.60f, 0.014f, 0.36f), wood);
            foreach (var x in new[] { -0.54f, 0.54f }) { mesh.Box(new(x, 0.35f, front + 0.40f), none, new(0.018f, 0.33f, 0.022f), metal); mesh.Box(new(x, 0.014f, front + 0.36f), none, new(0.022f, 0.012f, 0.28f), metal); }
            float keys = front + 0.13f + 0.20f * (1 - d.Elbows); mesh.Box(new(0, top + 0.010f, keys), none, new(0.20f, 0.008f, 0.062f), dark);
            for (int row = 0; row < 3; row++) mesh.Box(new(0, top + 0.0195f, keys - 0.036f + row * 0.036f), none, new(0.185f, 0.002f, 0.013f), new(0.50f, 0.55f, 0.70f));
            var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.62f * (1 - d.Centre)); float x0 = 0.36f * (1 - d.Centre), z0 = front + 0.24f + 0.26f * d.Distance, y0 = 0.90f + 0.125f * d.Height;
            mesh.Box(new(x0, y0, z0), yaw, new(0.275f, 0.162f, 0.011f), dark);
            Vector3 face = Vector3.Transform(new Vector3(0, 0, -0.013f), yaw); mesh.Box(new Vector3(x0, y0, z0) + face, yaw, new(0.262f, 0.149f, 0.002f), glass);
            for (int i = 0; i < 4; i++) mesh.Box(new Vector3(x0, y0, z0) + Vector3.Transform(new Vector3(0.06f + 0.03f * (i % 2), 0.085f - i * 0.045f, -0.0165f), yaw), yaw, new(0.15f - 0.03f * (i % 2), 0.008f, 0.001f), new(0.36f, 0.52f, 0.80f));
            Pole(new Vector3(x0, top, z0) - face * 2, new Vector3(x0, y0 - 0.05f, z0) - face * 2, 0.014f, metal); mesh.Box(new Vector3(x0, top + 0.006f, z0) - face, yaw, new(0.11f, 0.006f, 0.07f), metal);
        }
        if (band) for (int i = 0; i < 2; i++) { var hand = body[Joint.HandL + i]; Pole(room is Room.Chair or Room.Stool ? new(hand.X > 0 ? 0.215f : -0.215f, 0.452f, 0.03f) : new(hand.X > 0 ? 0.10f : -0.10f, 0.016f, 0.02f), hand, 0.0075f, coral); }
        Mat(room, empty);
    }

    static bool Takes(Joint at, Part part) => at switch
    {
        Joint.SideL or Joint.SideR or Joint.BladeL or Joint.BladeR or Joint.Back => part == Part.Trunk,
        Joint.ShoulderL or Joint.ShoulderR => part is Part.Trunk or Part.Arm,
        Joint.Chest => part is Part.Trunk or Part.Arm, Joint.Neck => part is Part.Neck or Part.Trunk, Joint.Head => part == Part.Head, _ => part is Part.Leg or Part.Trunk,
    };

    void Pole(Vector3 a, Vector3 b, float r, Vector3 paint)
    {
        var d = Vector3.Normalize(b - a); var x = Vector3.Normalize(Vector3.Cross(d, Math.Abs(d.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY)); var z = Vector3.Cross(d, x);
        mesh.Loft([new(a, x, z, r, r, paint), new(Vector3.Lerp(a, b, 0.5f), x, z, r, r, paint), new(b, x, z, r, r, paint)], 10);
    }

    /// <summary>A cushion: a box with soft edges, thin along its smallest side.</summary>
    void Slab(Vector3 c, Quaternion q, Vector3 half, Vector3 paint)
    {
        Vector3 x = Vector3.Transform(Vector3.UnitX, q), y = Vector3.Transform(Vector3.UnitY, q), z = Vector3.Transform(Vector3.UnitZ, q);
        bool flat = half.Y < half.Z; var (up, u, v, hu, ha, hb) = flat ? (y, x, z, half.Y, half.X, half.Z) : (z, x, y, half.Z, half.X, half.Y);
        // Square-ish rings: a superellipse, built from the ring's own ellipse by drawing three across.
        int first = mesh.At.Count; const int n = 36; float[] at = [-1, -0.8f, 0.8f, 1], size = [0.965f, 1, 1, 0.965f];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < n; j++)
            {
                var (s, k) = MathF.SinCos(j * MathF.Tau / n); float e = 0.28f;
                mesh.At.Add(c + up * (hu * at[i]) + u * (ha * size[i] * MathF.Sign(k) * MathF.Pow(Math.Abs(k), e)) + v * (hb * size[i] * MathF.Sign(s) * MathF.Pow(Math.Abs(s), e))); mesh.Normal.Add(default); mesh.Paint.Add(paint);
            }
        mesh.Skin(first, 4, n, up);
    }

    /// <summary>A round mat, darker where the feet and chair rest on it.</summary>
    void Mat(Room room, bool empty)
    {
        float r = room == Room.Desk ? 0.92f : room == Room.Open ? 0.50f : 0.62f, cz = room == Room.Desk ? 0.34f : room == Room.Open ? 0.02f : 0.10f; var paint = room == Room.Desk ? Vector3.Lerp(Rgb(Look.Sky), Rgb(Look.Cobalt), 0.20f) * 0.94f : Rgb(Look.Cobalt) * 0.92f; int first = mesh.At.Count; const int n = 56;
        Span<(Vector2 At, float R, float K)> dark = [empty ? default : Under(Joint.FootL), empty ? default : Under(Joint.FootR), room == Room.Open ? (new(body[Joint.Pelvis].X, body[Joint.Pelvis].Z), 0.30f, 0.30f) : (new(0, 0), 0.30f, 0.62f), room == Room.Desk ? (new(0, 0.70f), 0.52f, 0.38f) : (default, 1, 0)];
        (Vector2, float, float) Under(Joint j) { var f = body[j]; float up = Math.Max(0, f.Y - 0.085f); return (new(f.X, f.Z + 0.05f), 0.13f + up * 0.4f, 0.62f / (1 + up * 6)); }
        float[] ring = [0.02f, 0.12f, 0.2f, 0.28f, 0.36f, 0.44f, 0.52f, 0.6f, 0.68f, 0.76f, 0.84f, 0.92f, 0.985f, 1, 1];
        for (int i = ring.Length - 1; i >= 0; i--)
            for (int j = 0; j < n; j++)
            {
                var (s, c) = MathF.SinCos(j * MathF.Tau / n); var p = new Vector2(c, s) * (r * ring[i]) + new Vector2(0, cz); float shade = 1;
                foreach (var (a, size, k) in dark) if (k > 0) shade *= 1 - k * MathF.Exp(-Vector2.DistanceSquared(p, a) / (size * size) * 1.6f);
                mesh.At.Add(new(p.X, i == ring.Length - 1 ? -0.045f : i == ring.Length - 2 ? -0.008f : 0, p.Y)); mesh.Normal.Add(default); mesh.Paint.Add(paint * shade);
            }
        mesh.Skin(first, ring.Length, n, Vector3.UnitY);
    }

    /* ---- arrows ---- */

    readonly Dictionary<(Guide, int), Vector3[][]> paths = [];
    void Arrows(Guide g, int n)
    {
        if (!paths.TryGetValue((g, n), out var all))
        {
            Step a = g.Steps[(n + g.Steps.Length - 1) % g.Steps.Length], b = g.Steps[n]; const int points = 15;
            all = [.. b.Arrows.Select(j => Enumerable.Range(0, points).Select(i =>
            {
                probe.Set(BodyPose.Mix(a.Pose, b.Pose, i / (points - 1f))); var p = probe[j];
                return j == Joint.Nose ? p + (p - probe[Joint.Head]) * 0.55f : p;
            }).ToArray())];
            foreach (var p in all) Stretch(p);
            paths[(g, n)] = all;
        }
        float unit = cam.Tall / 2.4f; cam.Aim(100, 100); var paint = Rgb(Look.Check) * 1.12f;
        foreach (var p in all)
        {
            // In front of the body, so the way is always in plain sight.
            var q = p.Select(v => v + cam.Back * 0.30f).ToArray(); int m = q.Length; float head = 0.10f * unit, len = 0; var cut = new List<Vector3> { q[^1] }; int k = m - 1;
            while (k > 1 && len < head) { len += Vector3.Distance(q[k], q[k - 1]); k--; }
            var tip = q[^1]; var neck = q[k]; var d = Vector3.Normalize(tip - neck);
            Vector3 x = Vector3.Normalize(Vector3.Cross(d, cam.Back)), z = Vector3.Cross(d, x); neck = tip - d * head;
            var line = new List<Ring>();
            for (int i = 0; i <= k; i++) { var dir = Vector3.Normalize((i < k ? q[i + 1] : neck) - (i > 0 ? q[i - 1] : q[i])); var u = Vector3.Normalize(Vector3.Cross(dir, cam.Back)); line.Add(new(q[i], u, Vector3.Cross(dir, u), 0.016f * unit * (0.35f + 0.65f * i / k), 0.016f * unit, paint)); }
            line.Add(new(neck, x, z, 0.016f * unit, 0.016f * unit, paint));
            marks.Loft(line.ToArray(), 10); marks.Loft([new(neck, x, z, 0.046f * unit, 0.046f * unit, paint), new(tip - d * head * 0.06f, x, z, 0.004f, 0.004f, paint)], 16);
        }
        void Stretch(Vector3[] p)
        {
            float len = 0; for (int i = 1; i < p.Length; i++) len += Vector3.Distance(p[i], p[i - 1]);
            float want = 0.20f * g.Shot.Tall / 1.2f; if (len >= want || len < 1e-4f) return;
            var end = p[^1]; for (int i = 0; i < p.Length; i++) p[i] = end + (p[i] - end) * (want / len);
        }
    }

    /* ---- onto the page ---- */

    void Show(Graphics g, float w, float h, bool plumb)
    {
        // Never more than about a megapixel: beyond that nobody can see the difference, but the processor can.
        float scale = g.Transform.Elements[0]; scale = Math.Min(scale, Math.Min(Sharp / h, Sharp / w));
        int pw = Math.Max(1, (int)(w * scale)), ph = Math.Max(1, (int)(h * scale));
        render.Begin(pw, ph); render.Draw(mesh, cam);
        var st = g.Save(); g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (marks.Tri.Count > 0) render.Draw(marks, cam, true);
        var picture = render.End((int)(Math.Min(pw, ph) * 0.07f)); var part = render.Used;
        if (pw == (int)(w * g.Transform.Elements[0])) { g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; }
        g.DrawImage(picture, new RectangleF(part.X / scale, part.Y / scale, part.Width / scale, part.Height / scale), part, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (plumb && Math.Abs(Spin) < 30)
        {
            cam.Aim(w, h); int side = MathF.Sin(cam.Yaw * MathF.PI / 180) < 0 ? 1 : 0; var s = body[Joint.ShoulderL + side]; var head = body[Joint.Head];
            using var pen = new Pen(Look.Ink, Math.Max(1.6f, h / 260)) { DashStyle = DashStyle.Custom, DashPattern = [0.1f, 2.6f], DashCap = DashCap.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, cam.Spot(s with { X = 0 }), cam.Spot(new(0, head.Y + 0.24f, s.Z)));
            var ear = cam.Spot(body[Joint.Ear] with { X = 0 }); float r = Math.Max(3.5f, h / 110); using var fill = new SolidBrush(Look.Ink); g.FillEllipse(fill, ear.X - r, ear.Y - r, r * 2, r * 2);
        }
        g.Restore(st);
    }

    public void Dispose() => render.Dispose();
}
