using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Tallfred;

/* A very small 3D renderer. It draws a few thousand triangles on the processor, only while a guide is
   on screen, so Tallfred needs no graphics library and no memory for one. */

/// <summary>One cross-section of a rounded shape: an ellipse around C, spanned by X and Z.</summary>
public readonly record struct Ring(Vector3 C, Vector3 X, Vector3 Z, float Rx, float Rz, Vector3 Paint);

public sealed class Mesh
{
    public readonly List<Vector3> At = [], Normal = [], Paint = [];
    public readonly List<int> Tri = [];

    public void Clear() { At.Clear(); Normal.Clear(); Paint.Clear(); Tri.Clear(); }

    int Add(Vector3 p, Vector3 paint) { At.Add(p); Normal.Add(default); Paint.Add(paint); return At.Count - 1; }

    void Face(int a, int b, int c)
    {
        Tri.Add(a); Tri.Add(b); Tri.Add(c);
        var n = Vector3.Cross(At[b] - At[a], At[c] - At[a]);        // longer for bigger faces, which weights the average
        Normal[a] += n; Normal[b] += n; Normal[c] += n;
    }

    /// <summary>Skins a row of rings and closes both ends.</summary>
    public void Loft(ReadOnlySpan<Ring> r, int sides)
    {
        int first = At.Count;
        foreach (ref readonly var q in r)
            for (int j = 0; j < sides; j++)
            {
                var (s, c) = MathF.SinCos(j * MathF.Tau / sides);
                Add(q.C + q.X * (q.Rx * c) + q.Z * (q.Rz * s), q.Paint);
            }
        bool flip = Vector3.Dot(Vector3.Cross(r[0].X, r[0].Z), r[1].C - r[0].C) < 0;
        void F(int a, int b, int c) { if (flip) Face(a, c, b); else Face(a, b, c); }
        for (int i = 0; i + 1 < r.Length; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = first + i * sides + j, b = first + i * sides + (j + 1) % sides;
                F(a, b, a + sides); F(b, b + sides, a + sides);
            }
        int lo = Add(r[0].C, r[0].Paint), hi = Add(r[^1].C, r[^1].Paint), end = first + (r.Length - 1) * sides;
        for (int j = 0; j < sides; j++) { F(lo, first + (j + 1) % sides, first + j); F(hi, end + j, end + (j + 1) % sides); }
    }

    /// <summary>Skins rows of points added by hand, all around the axis given, and closes the ends.</summary>
    public void Skin(int first, int rows, int sides, Vector3 axis)
    {
        Vector3 Mid(int row) { Vector3 v = default; for (int j = 0; j < sides; j++) v += At[first + row * sides + j]; return v / sides; }
        Vector3 lo = Mid(0), hi = Mid(rows - 1), x = At[first] - lo, y = At[first + sides / 4] - lo;
        bool flip = Vector3.Dot(Vector3.Cross(x, y), axis) < 0;
        void F(int a, int b, int c) { if (flip) Face(a, c, b); else Face(a, b, c); }
        for (int i = 0; i + 1 < rows; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = first + i * sides + j, b = first + i * sides + (j + 1) % sides;
                F(a, b, a + sides); F(b, b + sides, a + sides);
            }
        int p = Add(lo, Paint[first]), q = Add(hi, Paint[first + (rows - 1) * sides]), end = first + (rows - 1) * sides;
        for (int j = 0; j < sides; j++) { F(p, first + (j + 1) % sides, first + j); F(q, end + j, end + (j + 1) % sides); }
    }

    public void Ball(Vector3 c, Quaternion q, Vector3 radius, Vector3 paint, int sides = 14, int rows = 9)
    {
        Span<Ring> r = stackalloc Ring[rows];
        Vector3 x = Vector3.Transform(Vector3.UnitX, q), y = Vector3.Transform(Vector3.UnitY, q), z = Vector3.Transform(Vector3.UnitZ, q);
        for (int i = 0; i < rows; i++)
        {
            var (s, k) = MathF.SinCos((i + 0.35f) / (rows - 0.3f) * MathF.PI);
            r[i] = new(c - y * (radius.Y * k), x, z, radius.X * s, radius.Z * s, paint);
        }
        Loft(r, sides);
    }

    /// <summary>A box with flat faces. Half sizes.</summary>
    public void Box(Vector3 c, Quaternion q, Vector3 half, Vector3 paint)
    {
        Vector3 x = Vector3.Transform(Vector3.UnitX, q) * half.X, y = Vector3.Transform(Vector3.UnitY, q) * half.Y, z = Vector3.Transform(Vector3.UnitZ, q) * half.Z;
        void Side(Vector3 o, Vector3 u, Vector3 v)
        {
            int a = Add(c + o - u - v, paint), b = Add(c + o + u - v, paint), d = Add(c + o + u + v, paint), e = Add(c + o - u + v, paint);
            Face(a, b, d); Face(a, d, e);
        }
        Side(x, y, z); Side(-x, z, y); Side(y, z, x); Side(-y, x, z); Side(z, x, y); Side(-z, y, x);
    }
}

public sealed class Camera
{
    public Vector3 Target = new(0, 0.9f, 0);
    /// <summary>Degrees around the figure: 0 in front, -90 on its right side, 180 behind.</summary>
    public float Yaw, Pitch = 6;
    /// <summary>How many metres fit in the height of the picture.</summary>
    public float Tall = 2;
    const float Away = 4.2f;

    public Vector3 Right { get; private set; } public Vector3 Up { get; private set; } public Vector3 Back { get; private set; }
    Vector3 eye; float k, cx, cy;

    public void Aim(float w, float h)
    {
        var q = Quaternion.CreateFromYawPitchRoll(Yaw * MathF.PI / 180, -Pitch * MathF.PI / 180, 0);
        Right = Vector3.Transform(Vector3.UnitX, q); Up = Vector3.Transform(Vector3.UnitY, q); Back = Vector3.Transform(Vector3.UnitZ, q);
        eye = Target + Back * Away; k = Math.Min(h, w * 1.35f) / Tall * Away; cx = w / 2; cy = h / 2;
    }

    /// <summary>Screen x and y, and nearness (larger is nearer).</summary>
    public Vector3 Project(Vector3 p)
    {
        var d = p - eye; float near = 1 / Math.Max(0.2f, -Vector3.Dot(d, Back));
        return new(cx + Vector3.Dot(d, Right) * k * near, cy - Vector3.Dot(d, Up) * k * near, near);
    }
    public PointF Spot(Vector3 p) { var s = Project(p); return new(s.X, s.Y); }
}

/// <summary>Draws meshes into a transparent picture, smoothed by drawing at twice the size.</summary>
public sealed unsafe class Render3 : IDisposable
{
    const int Over = 2;
    /// <summary>The part of the picture that has something in it.</summary>
    public Rectangle Used { get; private set; }
    int x0, y0, x1, y1;
    int w, h; uint[] color = []; float[] depth = []; byte[] small = []; Bitmap? picture;
    Vector3[] at = []; Vector3[] lit = [];

    public void Begin(int width, int height)
    {
        if (picture == null || width != w || height != h)
        {
            picture?.Dispose(); w = width; h = height;
            color = GC.AllocateUninitializedArray<uint>(w * h * Over * Over); depth = GC.AllocateUninitializedArray<float>(color.Length);
            small = GC.AllocateUninitializedArray<byte>(w * h * 4, pinned: true);
            picture = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, Marshal.UnsafeAddrOfPinnedArrayElement(small, 0));
            Array.Clear(color); Array.Clear(depth); Array.Clear(small);
        }
        else
            for (int y = Used.Top * Over; y < Used.Bottom * Over; y++)
            {
                Array.Clear(color, y * w * Over + Used.Left * Over, Used.Width * Over); Array.Clear(depth, y * w * Over + Used.Left * Over, Used.Width * Over);
            }
        x0 = y0 = int.MaxValue; x1 = y1 = 0;
    }

    /// <param name="flat">Drawn in its own colour, without light: arrows and marks.</param>
    public void Draw(Mesh m, Camera c, bool flat = false)
    {
        int n = m.At.Count;
        if (at.Length < n) { at = new Vector3[n * 5 / 4]; lit = new Vector3[at.Length]; }
        c.Aim(w * Over, h * Over);
        var key = Vector3.Normalize(c.Right * -0.55f + c.Up * 0.75f + c.Back * 0.65f);
        for (int i = 0; i < n; i++)
        {
            at[i] = c.Project(m.At[i]);
            var p = m.Paint[i];
            if (!flat)
            {
                var nn = m.Normal[i]; float len = nn.Length(); nn = len > 1e-12f ? nn / len : c.Up;
                float d = Vector3.Dot(nn, key), sun = Math.Max(0, d * 0.8f + 0.2f), sky = nn.Y * 0.5f + 0.5f, edge = 1 - Math.Max(0, Vector3.Dot(nn, c.Back));
                p = p * (0.40f + 0.16f * sky + 0.56f * sun) + new Vector3(0.10f * edge * edge * edge + 0.10f * MathF.Pow(Math.Max(0, d), 14));
            }
            lit[i] = Vector3.Clamp(p, Vector3.Zero, Vector3.One) * 253 + Vector3.One;
        }
        float l = w * Over, top = h * Over, r = 0, b = 0;
        for (int i = 0; i < n; i++) { l = Math.Min(l, at[i].X); r = Math.Max(r, at[i].X); top = Math.Min(top, at[i].Y); b = Math.Max(b, at[i].Y); }
        x0 = Math.Min(x0, Math.Clamp((int)l / Over, 0, w)); y0 = Math.Min(y0, Math.Clamp((int)top / Over, 0, h)); x1 = Math.Max(x1, Math.Clamp((int)r / Over + 1, 0, w)); y1 = Math.Max(y1, Math.Clamp((int)b / Over + 1, 0, h));
        var t = CollectionsMarshal.AsSpan(m.Tri);
        fixed (uint* px = color) fixed (float* z = depth)
            for (int i = 0; i < t.Length; i += 3) Fill(px, z, t[i], t[i + 2], t[i + 1]);
    }

    void Fill(uint* px, float* zb, int ia, int ib, int ic)
    {
        Vector3 a = at[ia], b = at[ib], c = at[ic];
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (area <= 0.01f) return;                                  // facing away
        int W = w * Over, H = h * Over;
        int x0 = Math.Max(0, (int)MathF.Ceiling(Math.Min(a.X, Math.Min(b.X, c.X)) - 0.5f)), x1 = Math.Min(W - 1, (int)MathF.Floor(Math.Max(a.X, Math.Max(b.X, c.X)) - 0.5f));
        int y0 = Math.Max(0, (int)MathF.Ceiling(Math.Min(a.Y, Math.Min(b.Y, c.Y)) - 0.5f)), y1 = Math.Min(H - 1, (int)MathF.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y)) - 0.5f));
        if (x1 < x0 || y1 < y0) return;
        float inv = 1 / area;
        float ax = -(c.Y - b.Y) * inv, ay = (c.X - b.X) * inv, bx = -(a.Y - c.Y) * inv, by = (a.X - c.X) * inv;
        float sx = x0 + 0.5f, sy = y0 + 0.5f;
        float ra = ((c.X - b.X) * (sy - b.Y) - (c.Y - b.Y) * (sx - b.X)) * inv, rb = ((a.X - c.X) * (sy - c.Y) - (a.Y - c.Y) * (sx - c.X)) * inv;
        Vector3 ca = lit[ia], cb = lit[ib], cc = lit[ic], dc = (ca - cc) * ax + (cb - cc) * bx;
        float dz = (a.Z - c.Z) * ax + (b.Z - c.Z) * bx;
        // Along a row each weight changes by a fixed step, so the ends of the row can be worked out instead of tested.
        float ccx = -(ax + bx), lo, hi; int row = x1 - x0; const float One16 = 65536;
        int dr = (int)(dc.X * One16), dg = (int)(dc.Y * One16), db = (int)(dc.Z * One16);
        for (int y = y0; y <= y1; y++, ra += ay, rb += by)
        {
            lo = 0; hi = row; float rc = 1 - ra - rb;
            if (!Cut(ra, ax) || !Cut(rb, bx) || !Cut(rc, ccx)) continue;
            int from = (int)MathF.Ceiling(lo - 1e-3f), to = (int)MathF.Floor(hi + 1e-3f); if (to < from) continue;
            float u = ra + ax * from, v = rb + bx * from, z = c.Z + (a.Z - c.Z) * u + (b.Z - c.Z) * v; var q = Vector3.Clamp(cc + (ca - cc) * u + (cb - cc) * v, Vector3.Zero, new(254.9f)) * One16;
            int r = (int)q.X, g = (int)q.Y, bl = (int)q.Z; uint* p = px + y * W + x0; float* d = zb + y * W + x0;
            for (int x = from; x <= to; x++, z += dz, r += dr, g += dg, bl += db)
            {
                if (z <= d[x]) continue;
                d[x] = z; p[x] = 0xFF000000u | (uint)(r & 0xFF0000) | (uint)(g >> 8 & 0xFF00) | (uint)(bl >> 16 & 0xFF);
            }
        }
        bool Cut(float at0, float step)
        {
            if (step > 1e-9f) lo = Math.Max(lo, -at0 / step); else if (step < -1e-9f) hi = Math.Min(hi, -at0 / step); else return at0 >= 0;
            return hi >= lo - 0.002f;
        }
    }

    /// <param name="fade">Pixels over which anything cut off by the edge fades away, except at the top.</param>
    public Bitmap End(int fade = 0)
    {
        int W = w * Over; Used = x1 > x0 && y1 > y0 ? Rectangle.FromLTRB(x0, y0, x1, y1) : new(0, 0, 1, 1);
        fixed (uint* src = color) fixed (byte* dst = small)
            for (int y = Used.Top; y < Used.Bottom; y++)
            {
                uint* a = src + y * 2 * W + Used.Left * 2, b = a + W; uint* o = (uint*)dst + y * w;
                for (int x = Used.Left; x < Used.Right; x++, a += 2, b += 2)
                {
                    uint p = a[0], q = a[1], r = b[0], s = b[1];
                    if ((p | q | r | s) == 0) { o[x] = 0; continue; }
                    uint lo = (p & 0xFF00FF) + (q & 0xFF00FF) + (r & 0xFF00FF) + (s & 0xFF00FF) + 0x20002, hi = (p >> 8 & 0xFF00FF) + (q >> 8 & 0xFF00FF) + (r >> 8 & 0xFF00FF) + (s >> 8 & 0xFF00FF) + 0x20002;
                    o[x] = lo >> 2 & 0xFF00FF | (hi >> 2 & 0xFF00FF) << 8;
                }
            }
        if (fade > 0)
            fixed (byte* dst = small)
                for (int y = Used.Top; y < Used.Bottom; y++)
                {
                    uint* o = (uint*)dst + y * w; int up = h - 1 - y;
                    void Dim(int x, int d) { uint p = o[x]; if (p == 0 || d >= fade) return; float u = (d + 0.5f) / fade; uint k = (uint)(u * u * (3 - 2 * u) * 256); o[x] = (p & 0xFF00FF) * k >> 8 & 0xFF00FF | (p >> 8 & 0xFF00FF) * k & 0xFF00FF00; }
                    for (int x = Used.Left; x < Math.Min(Used.Right, fade); x++) Dim(x, x);
                    for (int x = Math.Max(Used.Left, w - fade); x < Used.Right; x++) Dim(x, w - 1 - x);
                    if (up < fade) for (int x = Used.Left; x < Used.Right; x++) Dim(x, up);
                }
        return picture!;
    }

    public void Dispose() { picture?.Dispose(); picture = null; color = []; depth = []; small = []; }
}
