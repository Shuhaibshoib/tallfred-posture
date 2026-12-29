using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Tallfred;

/* The person in the guides: real proportions, about 1.7 m tall, facing +Z with their left at +X.
   Angles are in degrees and lengths in metres. */

/// <summary>Raise: 0 hanging, 90 level, 180 overhead. Front: 0 out to the side, 90 straight ahead.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct ArmPose(float Raise, float Front, float Bend, float Twist = 0, float Shrug = 0, float Back = 0, float Palm = 0, float Grip = 0.18f);

/// <summary>Where the ankle is, sideways from the middle, above its place on the floor, and ahead.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct FootPose(float Out, float Up, float Ahead, float Toe = 0);

/// <summary>Every field is a number, so any two poses can be blended.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct BodyPose
{
    public float X, Y, Z;                       // middle of the pelvis
    public float Tilt, Roll, Yaw;               // pelvis: forward, towards the left, turned left
    public float Bend, Side, Twist, Hunch;      // spine: forward, to the left, turned left, and the upper back alone
    public float Neck, Glide, Nod, Turn, Tip;   // neck bent forward, head pushed ahead, face down, face left, ear to the left shoulder
    public float Keys, Reach, High;             // 1: hands rest this far ahead and this high (keyboard or lap), wherever the shoulders are
    public ArmPose L, R;
    public FootPose FootL, FootR;

    public static readonly BodyPose Stand = new()
    {
        Y = 0.93f, L = new(9, 12, 14), R = new(9, 12, 14), FootL = new(0.105f, 0, 0), FootR = new(0.105f, 0, 0),
    };
    public static readonly BodyPose Sit = new()
    {
        Y = 0.525f, Keys = 1, Reach = 0.345f, High = 0.738f, L = new(20, 78, 76, Palm: 80), R = new(20, 78, 76, Palm: 80), FootL = new(0.11f, 0, 0.44f), FootR = new(0.11f, 0, 0.44f),
    };
    public static readonly BodyPose Rest = Sit with { Reach = 0.20f, High = 0.622f };

    static Span<float> Numbers(ref BodyPose p) => MemoryMarshal.Cast<BodyPose, float>(MemoryMarshal.CreateSpan(ref p, 1));

    public static BodyPose Mix(BodyPose a, BodyPose b, float t)
    {
        var x = Numbers(ref a); var y = Numbers(ref b);
        for (int i = 0; i < x.Length; i++) x[i] += (y[i] - x[i]) * t;
        return a;
    }
    /// <summary>Moves p by part of the way that leads from one pose to another.</summary>
    public static BodyPose Add(BodyPose p, BodyPose from, BodyPose to, float k)
    {
        var x = Numbers(ref p); var a = Numbers(ref from); var b = Numbers(ref to);
        for (int i = 0; i < x.Length; i++) x[i] += (b[i] - a[i]) * k;
        return p;
    }
    /// <summary>The largest difference in any one number.</summary>
    public static float Apart(BodyPose a, BodyPose b)
    {
        var x = Numbers(ref a); var y = Numbers(ref b); float most = 0;
        for (int i = 0; i < x.Length; i++) most = Math.Max(most, Math.Abs(x[i] - y[i]));
        return most;
    }
    /// <summary>The same pose with left and right swapped.</summary>
    public BodyPose Mirror() => this with { X = -X, Roll = -Roll, Yaw = -Yaw, Side = -Side, Twist = -Twist, Turn = -Turn, Tip = -Tip, L = R, R = L, FootL = FootR, FootR = FootL };
    /// <summary>The same arm on both sides.</summary>
    public BodyPose Arms(ArmPose a) => this with { L = a, R = a };
}

public enum Joint { Head, Nose, Crown, Ear, Neck, Chest, Back, Pelvis, ShoulderL, ShoulderR, ElbowL, ElbowR, HandL, HandR, KneeL, KneeR, FootL, FootR, BladeL, BladeR, SideL, SideR }

public enum Part { Trunk, Neck, Head, Arm, Leg }

public sealed class Figure
{
    const int Bones = 8;
    const float Vertebra = 0.062f, Upper = 0.285f, Fore = 0.245f, Thigh = 0.415f, Shin = 0.405f, Ankle = 0.085f;
    static readonly float[] Curve = [-4, -3, 0, 3, 4, 4, 1, -3];       // the spine's own gentle S

    public readonly Vector3[] J = new Vector3[Enum.GetValues<Joint>().Length];
    readonly Vector3[] spine = new Vector3[Bones + 1]; readonly Quaternion[] turn = new Quaternion[Bones + 1];
    Quaternion pelvis, head; Vector3 skull;
    readonly (Vector3 S, Vector3 E, Vector3 W, Vector3 Hinge, Vector3 Dir, Vector3 Palm)[] arm = new (Vector3, Vector3, Vector3, Vector3, Vector3, Vector3)[2];
    readonly (Vector3 H, Vector3 K, Vector3 A, Vector3 Hinge, float Toe)[] leg = new (Vector3, Vector3, Vector3, Vector3, float)[2];
    readonly float[] back = new float[2], shrug = new float[2];

    static float Rad(float d) => d * MathF.PI / 180;
    static Quaternion Pitch(float d) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, Rad(d));
    static Quaternion Left(float d) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Rad(d));
    static Quaternion Yaw(float d) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Rad(d));
    static Vector3 By(Quaternion q, float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), q);
    public Vector3 this[Joint j] => J[(int)j];

    /// <summary>Works out where every joint is.</summary>
    public void Set(in BodyPose p)
    {
        float keys = p.Keys, reach = p.Reach, high = p.High; pelvis = Yaw(p.Yaw) * Left(p.Roll) * Pitch(p.Tilt);
        var at = new Vector3(p.X, p.Y, p.Z); spine[0] = at; var q = turn[0] = pelvis;
        for (int i = 0; i < Bones; i++)
        {
            q *= Left(p.Side / Bones) * Yaw(p.Twist / Bones) * Pitch(p.Bend / Bones + (i >= 4 ? p.Hunch / 4 : 0) + Curve[i] * 0.55f);
            turn[i + 1] = q; spine[i + 1] = at += By(q, 0, Vertebra, 0);
        }
        var chest = turn[6]; var ahead = By(chest, 0, 0, 1); ahead.Y = 0; ahead = Vector3.Normalize(ahead);

        // The head keeps its own angle to the floor, as people's do.
        head = Yaw(p.Yaw + p.Twist) * Left(p.Roll + p.Side + p.Tip) * Yaw(p.Turn) * Pitch(p.Nod);
        skull = spine[Bones] + By(turn[Bones] * Left(p.Tip * 0.5f) * Pitch(p.Neck), 0, 0.082f, 0.004f) + ahead * p.Glide;

        Arm(0, p.L, 1); Arm(1, p.R, -1); Leg(0, p.FootL, 1); Leg(1, p.FootR, -1);
        void Arm(int i, ArmPose a, int s)
        {
            float lift = a.Shrug + Math.Max(0, a.Raise - 60) / 120 * 0.75f; back[i] = a.Back; shrug[i] = lift;
            var S = spine[7] + By(chest, s * (0.178f - 0.028f * Math.Abs(a.Back) - 0.022f * lift), 0.006f + 0.062f * lift, 0.012f - 0.052f * a.Back);
            var (sf, cf) = MathF.SinCos(Rad(a.Front)); var axis = Vector3.Normalize(Vector3.Cross(-Vector3.UnitY, new(s * cf, 0, sf)));
            var r = Quaternion.CreateFromAxisAngle(axis, Rad(a.Raise)); var u = Vector3.Transform(-Vector3.UnitY, r);
            r = Quaternion.CreateFromAxisAngle(u, Rad(a.Twist) * -s) * r;
            var f = Vector3.Transform(Vector3.UnitZ, r); f = Vector3.Normalize(f - u * Vector3.Dot(f, u));
            var d = u * MathF.Cos(Rad(a.Bend)) + f * MathF.Sin(Rad(a.Bend));
            var hinge = Vector3.Normalize(Vector3.Cross(u, f)); Grips[i] = a.Grip;
            var palm = Vector3.Transform(hinge * s, Quaternion.CreateFromAxisAngle(d, Rad(a.Palm) * s));
            Vector3 T(Vector3 v) => Vector3.Transform(v, chest);
            var E = S + T(u) * Upper; arm[i] = (S, E, E + T(d) * Fore, T(hinge), T(d), T(palm));
            if (keys < 0.01f) return;
            // Two bones to a known hand: find the elbow, hanging down and a little out.
            var W = Vector3.Lerp(arm[i].W, new(s * 0.125f, high, reach), keys); var line = W - S; float len = Math.Clamp(line.Length(), 0.12f, Upper + Fore - 0.002f); var dir = Vector3.Normalize(line); W = S + dir * len;
            var pole = Vector3.Normalize(new Vector3(s * 0.34f, -1, -0.45f)); pole = Vector3.Normalize(pole - dir * Vector3.Dot(pole, dir));
            float x = (Upper * Upper - Fore * Fore + len * len) / (2 * len); E = S + dir * x + pole * MathF.Sqrt(Math.Max(0, Upper * Upper - x * x));
            var fore = Vector3.Normalize(W - E); var along = Vector3.Normalize(new Vector3(-s * 0.05f, -0.04f, 1)); var down = -Vector3.UnitY;
            arm[i] = (S, E, W, Vector3.Normalize(Vector3.Cross(E - S, W - E)), Vector3.Normalize(Vector3.Lerp(fore, along, keys * 0.8f)), default);
            arm[i].Palm = Vector3.Normalize(down - arm[i].Dir * Vector3.Dot(down, arm[i].Dir));
        }
        void Leg(int i, FootPose f, int s)
        {
            var H = spine[0] + By(pelvis, s * 0.092f, -0.035f, 0); var A = new Vector3(s * f.Out, Ankle + f.Up, f.Ahead);
            var line = A - H; float len = Math.Min(line.Length(), Thigh + Shin - 0.001f); var dir = Vector3.Normalize(line); A = H + dir * len;
            var pole = Vector3.Normalize(new Vector3(s * 0.12f, 0.35f, 1)); var side = Vector3.Normalize(pole - dir * Vector3.Dot(pole, dir));
            float x = (Thigh * Thigh - Shin * Shin + len * len) / (2 * len), y = MathF.Sqrt(Math.Max(0, Thigh * Thigh - x * x));
            leg[i] = (H, H + dir * x + side * y, A, Vector3.Normalize(Vector3.Cross(side, dir)), f.Toe);
        }

        void Put(Joint j, Vector3 v) => J[(int)j] = v;
        var c = skull + By(head, 0, 0.088f, 0.010f);
        Put(Joint.Head, c); Put(Joint.Nose, c + By(head, 0, -0.015f, 0.12f)); Put(Joint.Crown, c + By(head, 0, 0.13f, -0.01f)); Put(Joint.Ear, c + By(head, -0.08f, -0.01f, 0));
        Put(Joint.Neck, (skull + spine[Bones]) / 2); Put(Joint.Chest, spine[5] + By(chest, 0, 0, 0.1f)); Put(Joint.Back, spine[5] + By(chest, 0, 0, -0.1f)); Put(Joint.Pelvis, spine[0]);
        for (int i = 0; i < 2; i++)
        {
            int s = i == 0 ? 1 : -1;
            J[(int)Joint.ShoulderL + i] = arm[i].S; J[(int)Joint.ElbowL + i] = arm[i].E; J[(int)Joint.HandL + i] = arm[i].W + arm[i].Dir * 0.09f; J[(int)Joint.KneeL + i] = leg[i].K; J[(int)Joint.FootL + i] = leg[i].A;
            J[(int)Joint.BladeL + i] = spine[5] + By(turn[5], s * (0.088f - 0.034f * back[i]), 0.035f + 0.045f * shrug[i], -0.086f - 0.004f * back[i]);
            J[(int)Joint.SideL + i] = spine[3] + By(turn[3], s * 0.14f, 0, 0);
        }
    }

    /* ---- skin and clothes ---- */

    public sealed record Dress(Vector3 Skin, Vector3 Hair, Vector3 Shirt, Vector3 Trousers, Vector3 Shoes, Vector3 Ink, string Style = "short", float Build = 1)
    {
        public static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);
        public static readonly Color[] Skins = [Color.FromArgb(247, 214, 184), Color.FromArgb(237, 176, 120), Color.FromArgb(204, 146, 98), Color.FromArgb(160, 106, 70), Color.FromArgb(114, 73, 48), Color.FromArgb(76, 49, 35)];
        public static readonly Color[] Hairs = [Color.FromArgb(51, 41, 69), Color.FromArgb(92, 57, 34), Color.FromArgb(158, 96, 46), Color.FromArgb(214, 178, 112), Color.FromArgb(160, 160, 170), Color.FromArgb(70, 110, 160)];
        public static Dress For(Palette p, Settings? s = null)
        {
            s ??= new(); T Pick<T>(T[] from, int i) => from[Math.Clamp(i, 0, from.Length - 1)];
            return new(Rgb(Pick(Skins, s.Skin)), Rgb(Pick(Hairs, s.HairColor)), Rgb(p.Cobalt) * 0.98f, new(0.24f, 0.28f, 0.48f), new(0.94f, 0.92f, 0.88f), new(0.13f, 0.11f, 0.20f), s.Hair, (float)Math.Clamp(s.Build, 0.8, 1.4));
        }
    }

    static readonly (float Y, float Rx, float Rz, float Z)[] Hips = [(-0.118f, 0.050f, 0.052f, -0.004f), (-0.100f, 0.112f, 0.086f, -0.008f), (-0.066f, 0.150f, 0.108f, -0.012f), (-0.028f, 0.163f, 0.114f, -0.013f)];
    static readonly (float Rx, float Rz, float Z)[] Trunk = [(0.160f, 0.109f, -0.010f), (0.148f, 0.100f, -0.004f), (0.137f, 0.093f, 0.002f), (0.137f, 0.093f, 0.004f), (0.147f, 0.099f, 0.004f), (0.158f, 0.106f, 0.003f), (0.164f, 0.103f, 0), (0.146f, 0.086f, 0), (0.090f, 0.066f, -0.002f)];
    static readonly (float Y, float Rx, float Rz, float Z)[] Face =
        [(-0.112f, 0.016f, 0.016f, 0.052f), (-0.104f, 0.033f, 0.033f, 0.045f), (-0.085f, 0.048f, 0.052f, 0.034f), (-0.052f, 0.060f, 0.072f, 0.018f), (-0.015f, 0.068f, 0.086f, 0.007f), (0.025f, 0.073f, 0.094f, 0), (0.060f, 0.070f, 0.090f, -0.004f), (0.090f, 0.054f, 0.070f, -0.006f), (0.110f, 0.026f, 0.036f, -0.006f)];
    static readonly (float Y, float Rx, float Rz, float Z)[] Hair =
        [(-0.066f, 0.036f, 0.034f, -0.048f), (-0.050f, 0.060f, 0.058f, -0.036f), (-0.010f, 0.0735f, 0.078f, -0.030f), (0.030f, 0.0785f, 0.088f, -0.023f), (0.062f, 0.0765f, 0.095f, -0.011f), (0.092f, 0.062f, 0.081f, -0.006f), (0.114f, 0.038f, 0.050f, -0.006f), (0.123f, 0.014f, 0.018f, -0.006f)];
    static readonly (float Y, float Rx, float Rz, float Z)[] FaceFine = Fine(Face), HairFine = Fine(Hair),
        LongFine = Fine([(0.035f, 0.060f, 0.050f, -0.050f), (-0.02f, 0.077f, 0.056f, -0.056f), (-0.08f, 0.082f, 0.050f, -0.066f), (-0.14f, 0.080f, 0.040f, -0.080f), (-0.195f, 0.070f, 0.030f, -0.090f), (-0.225f, 0.040f, 0.016f, -0.092f)]),
        ScarfFine = Fine([(-0.150f, 0.052f, 0.056f, 0.004f), (-0.115f, 0.066f, 0.074f, 0.004f), (-0.060f, 0.078f, 0.088f, -0.006f), (0, 0.084f, 0.097f, -0.016f), (0.040f, 0.085f, 0.100f, -0.017f), (0.075f, 0.079f, 0.099f, -0.010f), (0.102f, 0.062f, 0.080f, -0.006f), (0.120f, 0.036f, 0.048f, -0.006f), (0.128f, 0.014f, 0.018f, -0.006f)]);
    /// <summary>Two more rings between each pair, along a smooth curve, for the parts seen close up.</summary>
    static (float, float, float, float)[] Fine((float Y, float Rx, float Rz, float Z)[] a)
    {
        Vector4 At(int i) { var (y, rx, rz, z) = a[Math.Clamp(i, 0, a.Length - 1)]; return new(y, rx, rz, z); }
        var made = new List<(float, float, float, float)>();
        for (int i = 0; i < a.Length; i++)
            for (int k = 0; k < (i == a.Length - 1 ? 1 : 3); k++)
            {
                float t = k / 3f, t2 = t * t, t3 = t2 * t; Vector4 p = At(i - 1), q = At(i), r = At(i + 1), s = At(i + 2);
                var v = 0.5f * (2 * q + (r - p) * t + (2 * p - 5 * q + 4 * r - s) * t2 + (3 * q - p - 3 * r + s) * t3); made.Add((v.X, v.Y, v.Z, v.W));
            }
        return [.. made];
    }
    static readonly (float S, float Rx, float Rz)[] ArmShape =
        [(-0.17f, 0.024f, 0.024f), (-0.13f, 0.044f, 0.044f), (-0.04f, 0.057f, 0.058f), (0.10f, 0.056f, 0.058f), (0.30f, 0.051f, 0.054f), (0.599f, 0.050f, 0.053f), (0.60f, 0.0425f, 0.045f), (0.78f, 0.040f, 0.042f), (0.90f, 0.039f, 0.040f), (1f, 0.038f, 0.040f), (1.10f, 0.040f, 0.042f), (1.25f, 0.041f, 0.042f), (1.50f, 0.036f, 0.035f), (1.80f, 0.028f, 0.025f), (2f, 0.026f, 0.021f)];
    static readonly (float S, float Rx, float Rz)[] LegShape =
        [(-0.10f, 0.034f, 0.038f), (-0.055f, 0.064f, 0.074f), (0.02f, 0.083f, 0.091f), (0.18f, 0.083f, 0.090f), (0.42f, 0.073f, 0.079f), (0.70f, 0.060f, 0.064f), (0.88f, 0.054f, 0.057f), (1f, 0.052f, 0.055f), (1.12f, 0.050f, 0.053f), (1.30f, 0.054f, 0.059f), (1.52f, 0.050f, 0.053f), (1.80f, 0.040f, 0.041f), (2f, 0.037f, 0.037f)];
    static readonly (float Z, float Wide, float High, float Y)[] Shoe =
        [(-0.074f, 0.012f, 0.014f, -0.052f), (-0.062f, 0.030f, 0.030f, -0.050f), (-0.02f, 0.037f, 0.046f, -0.039f), (0.03f, 0.038f, 0.044f, -0.041f), (0.08f, 0.043f, 0.031f, -0.054f), (0.13f, 0.045f, 0.024f, -0.061f), (0.165f, 0.036f, 0.019f, -0.066f), (0.185f, 0.016f, 0.010f, -0.071f)];

    /// <summary>Adds the whole figure to a mesh. Glow paints the parts of the body a guide is about.</summary>
    public void Build(Mesh m, Dress d, Func<Part, Vector3, Vector3, Vector3> glow)
    {
        Span<Ring> r = stackalloc Ring[32]; int n = 0;
        Vector3 X(Quaternion q) => By(q, 1, 0, 0); Vector3 Z(Quaternion q) => By(q, 0, 0, 1);
        float big = d.Build, limb = 1 + (big - 1) * 0.55f; bool scarf = d.Style == "scarf";
        int from = m.At.Count;
        void Done(Part part) { for (int i = from; i < m.At.Count; i++) m.Paint[i] = glow(part, m.At[i], m.Paint[i]); from = m.At.Count; }

        foreach (var (y, rx, rz, z) in Hips) r[n++] = new(spine[0] + By(pelvis, 0, y, z), X(pelvis), Z(pelvis), rx * big, rz * big, d.Trousers);
        r[n++] = new(spine[0] + By(turn[0], 0, 0.004f, -0.010f), X(turn[0]), Z(turn[0]), 0.162f * big, 0.111f * big, d.Trousers); r[n++] = new(spine[0] + By(turn[0], 0, 0.004f, -0.010f), X(turn[0]), Z(turn[0]), 0.169f * big, 0.117f * big, d.Shirt);
        for (int i = 1; i <= Bones; i++) { var (rx, rz, z) = Trunk[i]; float k = 1 + (big - 1) * (i < 6 ? 1 : 0.4f); r[n++] = new(spine[i] + By(turn[i], 0, 0, z + (k - 1) * 0.02f), X(turn[i]), Z(turn[i]), rx * k, rz * k, d.Shirt); }
        r[n++] = new(spine[Bones] + By(turn[Bones], 0, 0.022f, 0), X(turn[Bones]), Z(turn[Bones]), 0.055f, 0.052f, d.Shirt);
        m.Loft(r[..n], 26); Done(Part.Trunk);

        // Neck: a curve from the top of the spine into the skull.
        n = 0; Vector3 a = spine[Bones] + By(turn[Bones], 0, -0.02f, -0.004f), e = skull + By(head, 0, 0.035f, -0.006f), ta = By(turn[Bones], 0, 0.09f, 0.012f), te = By(head, 0, 0.09f, 0);
        for (int i = 0; i <= 7; i++)
        {
            float t = i / 7f, t2 = t * t, t3 = t2 * t; var q = Quaternion.Slerp(turn[Bones], head, t);
            r[n++] = new(a * (2 * t3 - 3 * t2 + 1) + ta * (t3 - 2 * t2 + t) + e * (3 * t2 - 2 * t3) + te * (t3 - t2), X(q), Z(q), (0.053f - 0.006f * MathF.Sin(t * 3)) * limb + (scarf ? 0.012f + 0.030f * (1 - t) * (1 - t) : 0), (0.056f - 0.004f * MathF.Sin(t * 3)) * limb + (scarf ? 0.012f + 0.022f * (1 - t) * (1 - t) : 0), scarf ? d.Hair : d.Skin);
        }
        m.Loft(r[..n], 18); Done(Part.Neck);

        var c = skull + By(head, 0, 0.088f, 0.010f); Vector3 hx = X(head), hz = Z(head);
        n = 0; foreach (var (y, rx, rz, z) in FaceFine) r[n++] = new(c + By(head, 0, y, z), hx, hz, rx, rz, d.Skin); m.Loft(r[..n], 36);
        if (d.Style != "none")
        {
            n = 0; foreach (var (y, rx, rz, z) in scarf ? ScarfFine : HairFine) r[n++] = new(c + By(head, 0, y, z), hx, hz, rx, rz, d.Hair); m.Loft(r[..n], 36);
            if (d.Style == "long") { n = 0; foreach (var (y, rx, rz, z) in LongFine) r[n++] = new(c + By(head, 0, y, z), hx, hz, rx, rz, d.Hair); m.Loft(r[..n], 24); }
        }
        m.Ball(c + By(head, 0, -0.020f, 0.094f), head * Pitch(-14), new(0.0115f, 0.023f, 0.014f), d.Skin * 0.97f, 10, 7);
        m.Ball(c + By(head, 0, -0.062f, 0.0845f), head, new(0.019f, 0.0034f, 0.006f), d.Skin * new Vector3(0.62f, 0.42f, 0.42f), 10, 6);
        for (int s = -1; s <= 1; s += 2)
        {
            m.Ball(c + By(head, s * 0.027f, 0.006f, 0.0855f), head, new(0.0082f, 0.0105f, 0.006f), d.Ink, 10, 7);
            m.Ball(c + By(head, s * 0.028f, 0.031f, 0.0855f), head * Left(s * 8), new(0.0145f, 0.0032f, 0.005f), d.Hair, 8, 6);
            if (!scarf) m.Ball(c + By(head, s * 0.0735f, -0.010f, -0.002f), head * Yaw(s * 18), new(0.009f, 0.025f, 0.016f), d.Skin * 0.95f, 10, 7);
        }

        Done(Part.Head);

        for (int i = 0; i < 2; i++)
        {
            var (S, E, W, hinge, dir, palm) = arm[i]; int s = i == 0 ? 1 : -1;
            // From the base of the neck out to the shoulder, so a shrug can be seen to lift it.
            var inner = spine[Bones] + By(turn[Bones], s * 0.028f, -0.022f, -0.006f); var bone = S - inner; var bx = Vector3.Normalize(Vector3.Cross(bone, By(turn[6], 0, 0, 1))); var bz = Vector3.Normalize(Vector3.Cross(bx, bone));
            n = 0; foreach (var (t, rx, rz) in stackalloc[] { (0f, 0.036f, 0.046f), (0.3f, 0.040f, 0.052f), (0.65f, 0.046f, 0.054f), (0.95f, 0.051f, 0.053f), (1.10f, 0.034f, 0.036f) }) r[n++] = new(inner + bone * t, bx, bz, rx, rz, d.Shirt);
            m.Loft(r[..n], 14);
            m.Ball(J[(int)Joint.BladeL + i] + By(turn[5], 0, 0, 0.012f * (1 - Blades) - (big - 1) * 0.09f), turn[5] * Left(s * -9), new(0.047f, 0.080f, 0.017f), d.Shirt, 18, 11); Done(Part.Trunk);

            Limb(m, r, S, E, W, hinge, 0.060f, ArmShape, t => t < 0.6f ? d.Shirt : d.Skin, 16, limb);
            Hand(m, r, W, dir, palm, s, d.Skin, Grips[i]); Done(Part.Arm);

            var (H, K, A, h, toe) = leg[i];
            Limb(m, r, H, K, A, h, 0.055f, LegShape, _ => d.Trousers, 18, limb);
            var fq = Quaternion.CreateFromAxisAngle(Vector3.UnitY, s * 0.13f) * Pitch(-toe);
            n = 0; foreach (var (z, wide, high, y) in Shoe) r[n++] = new(A + By(fq, 0, y, z), By(fq, 1, 0, 0), By(fq, 0, 1, 0), wide, high, d.Shoes); m.Loft(r[..n], 14); Done(Part.Leg);
        }
    }

    /// <summary>How plainly the shoulder blades stand out, 0 to 1.</summary>
    public float Blades = 1;
    readonly float[] Grips = [0.18f, 0.18f];

    static void Limb(Mesh m, Span<Ring> r, Vector3 a, Vector3 b, Vector3 c, Vector3 hinge, float round, (float S, float Rx, float Rz)[] shape, Func<float, Vector3> paint, int sides, float thick)
    {
        float l1 = Vector3.Distance(a, b), l2 = Vector3.Distance(b, c); Vector3 u = (b - a) / l1, v = (c - b) / l2;
        Vector3 At(float s)
        {
            float d = s < 1 ? (s - 1) * l1 : (s - 1) * l2;          // signed distance from the bend
            if (d <= -round) return b + u * d; if (d >= round) return b + v * d;
            float t = (d + round) / (2 * round); return (b - u * round) * ((1 - t) * (1 - t)) + b * (2 * t * (1 - t)) + (b + v * round) * (t * t);
        }
        int n = 0;
        foreach (var (s, rx, rz) in shape)
        {
            var p = At(s); var dir = Vector3.Normalize(At(s + 0.03f) - At(s - 0.03f));
            r[n++] = new(p, hinge, Vector3.Normalize(Vector3.Cross(hinge, dir)), rx * thick, rz * thick, paint(s));
        }
        m.Loft(r[..n], sides);
    }

    static void Hand(Mesh m, Span<Ring> r, Vector3 w, Vector3 d, Vector3 palm, int s, Vector3 skin, float grip)
    {
        var thumb = Vector3.Normalize(Vector3.Cross(palm, d)) * s;
        int n = 0; foreach (var (t, wide, thick) in stackalloc[] { (-0.012f, 0.024f, 0.019f), (0.012f, 0.029f, 0.018f), (0.04f, 0.038f, 0.0165f), (0.07f, 0.041f, 0.015f), (0.09f, 0.038f, 0.012f), (0.098f, 0.026f, 0.007f) }) r[n++] = new(w + d * t, thumb, palm, wide, thick, skin);
        m.Loft(r[..n], 14);
        void Finger(Vector3 from, Vector3 along, float len, float thick, float curl)
        {
            Span<Ring> f = stackalloc Ring[6]; var p = from; var hinge = Vector3.Normalize(Vector3.Cross(along, palm));
            for (int k = 0; k < 6; k++)
            {
                var dir = Vector3.Transform(along, Quaternion.CreateFromAxisAngle(hinge, Rad(curl * k / 5f)));
                f[k] = new(p, hinge, Vector3.Normalize(Vector3.Cross(hinge, dir)), thick * (k == 5 ? 0.55f : 1 - 0.05f * k), thick * (k == 5 ? 0.55f : 1 - 0.05f * k), skin);
                p += dir * (len / 5);
            }
            m.Loft(f, 8);
        }
        for (int k = 0; k < 4; k++) Finger(w + d * 0.084f + thumb * (0.029f - 0.0195f * k), Vector3.Normalize(d + thumb * (0.07f - 0.05f * k)), k switch { 0 => 0.072f, 1 => 0.082f, 2 => 0.076f, _ => 0.060f }, 0.0096f, 22 + grip * 215);
        Finger(w + d * 0.022f + thumb * 0.026f, Vector3.Normalize(d * 0.72f + thumb * 0.62f + palm * 0.25f), 0.070f, 0.0115f, 12 + grip * 60);
    }
}
