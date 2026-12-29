using System.Drawing;
using System.Drawing.Imaging;
using Xunit;

namespace Tallfred.Tests;

public class PuppetTests
{
    static void Run(Puppet p, double sec) { for (double t = 0; t < sec; t += 1 / 60.0) p.Advance(1 / 60.0); }

    [Fact]
    public void Stands_slumps_and_stands_again()
    {
        var p = new Puppet(); Run(p, 1); double up = p.HeadTop.Y;
        Assert.InRange(up, -215, -180);
        p.Set(0.05, 1); Run(p, 3); Assert.True(p.HeadTop.Y > -90, $"still up at {p.HeadTop.Y}");
        p.Set(1); Run(p, 3); Assert.InRange(p.HeadTop.Y, up - 4, up + 4);
    }
    [Fact]
    public void Goes_quiet_when_nothing_moves()
    {
        var p = new Puppet(); Run(p, 3); Assert.False(p.Alive);
        Assert.True(p.Set(0.5)); Assert.True(p.Alive);
    }
    [Fact]
    public void Survives_rough_handling()
    {
        var p = new Puppet(); var r = new Random(1);
        for (int i = 0; i < 400; i++) { p.Press(r.Next(3) == 0); p.Set(r.NextDouble(), r.NextDouble() * 2 - 1); if (r.Next(9) == 0) p.Cheer(); Run(p, 0.1); Assert.True(p.Finite); }
    }
    [Fact]
    public void All_of_Tallfred_can_be_clicked_and_nothing_around_it()
    {
        using var bmp = new Bitmap(220, 250, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(bmp);
        var p = new Puppet(); Run(p, 2);
        foreach (var tension in new[] { 1, 0.4 })
        {
            p.Set(tension); Run(p, 3); g.Clear(Color.Transparent); p.Draw(g, 0, 0, 220, 250);
            int missed = 0, solid = 0;
            for (int y = 0; y < 250; y += 2) for (int x = 0; x < 220; x += 2) if (bmp.GetPixel(x, y).A == 255) { solid++; if (p.Hit(x, y) == null) missed++; }
            Assert.True(missed < solid * 0.03, $"{missed} of {solid} drawn points ignore a click");
        }
        Assert.Null(p.Hit(4, 4)); Assert.Equal("base", p.Hit(110, 230));
    }
    static View Seen(Live l, string status = "tall", double tension = 1, string? reason = null) => new() { Status = status, Tension = tension, Live = l, Reason = reason };
    static Figure After(View v) { using var s = new Sitter(); s.Set(v); double t = 0; for (; t < 6 && s.Advance(0.03); t += 0.03) { } Assert.True(t < 4, "never still"); var f = new Figure(); f.Set(Sitter.Pose(v.Live ?? default)); return f; }
    [Fact]
    public void The_person_sits_as_you_sit_and_then_stays_still()
    {
        var up = After(Seen(default));
        Assert.True(After(Seen(new(1, 0, 0, 0, 0, 0)))[Joint.Crown].Y < up[Joint.Crown].Y - 0.08f, "head down");
        Assert.True(After(Seen(new(0, 0, 1, 0, 0, 0)))[Joint.Head].Z > up[Joint.Head].Z + 0.12f, "leaning in");
        Assert.True(After(Seen(new(0, 0, 0, 1, 0, 0)))[Joint.Pelvis].Z > up[Joint.Pelvis].Z + 0.08f, "sliding down");
        // Like a mirror. The figure faces the viewer, so its -X is the left of the picture.
        Assert.True(After(Seen(new(0, 0, 0, 0, 1, 0)))[Joint.Head].X < up[Joint.Head].X - 0.1f, "leaning to their left"); Assert.True(After(Seen(new(0, 0, 0, 0, 0, 45)))[Joint.Nose].X < up[Joint.Nose].X - 0.04f, "turning to their left");
        using var s = new Sitter(); s.Set(Seen(default)); while (s.Advance(0.03)) { }
        Assert.False(s.Set(Seen(new(0.04f, 0, 0.03f, 0, 0, 3)))); Assert.False(s.Advance(0.03));                // the camera's shake moves nothing
        s.Set(Seen(default, "away")); Assert.True(s.Gone); s.Set(Seen(default)); Assert.False(s.Gone);
    }
    [Fact]
    public void Always_comes_to_rest()
    {
        foreach (var tension in new[] { 0, 0.05, 0.12, 0.2, 0.28, 0.42, 0.7, 1 }) foreach (var side in new[] { -0.4, 0, 0.4 })
        {
            var p = new Puppet(); p.Set(tension, side); double t = 0; for (; t < 20 && p.Alive; t += 0.016) p.Advance(0.016);
            Assert.True(t < 5, $"tension {tension}, side {side} was still moving after {t:0} s"); Assert.True(p.Finite);
            p.Set(tension > 0.5 ? 0.1 : 0.95, side); Assert.True(p.Alive);                    // and wakes again
        }
    }
    [Fact]
    public void Every_guide_can_be_drawn_and_fits_the_picture()
    {
        using var bmp = new Bitmap(300, 400, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(bmp); using var stage = new Stage3();
        foreach (var m in Guides.Moves.Concat(Guides.Fixes).Append(Guides.Two).Concat(Guides.MovesFor(true)).Append(Guides.TwoFor(true)))
            for (int i = 0; i < m.Steps.Length; i++)
            {
                g.Clear(Color.Transparent); stage.Draw(g, 300, 400, m, m.Arrive(i) + 0.01);
                int solid = 0, edge = 0; for (int y = 0; y < 400; y += 4) for (int x = 0; x < 300; x += 4) if (bmp.GetPixel(x, y).A > 0) { solid++; if (y < 4) edge++; }
                Assert.True(solid > 700, $"{m.Id} {i}: {solid}"); Assert.True(edge == 0, $"{m.Id} {i} goes over the top");
            }
    }
    [Fact]
    public void Bones_keep_their_length_and_feet_stay_down()
    {
        var f = new Figure();
        foreach (var m in Guides.Moves.Concat(Guides.Fixes).Append(Guides.Two).Concat(Guides.MovesFor(true)).Append(Guides.TwoFor(true)))
            for (double t = 0; t < m.Lap; t += 0.05)
            {
                f.Set(m.At(t).Pose); float D(Joint a, Joint b) => System.Numerics.Vector3.Distance(f[a], f[b]);
                Assert.All(f.J, j => Assert.True(float.IsFinite(j.X + j.Y + j.Z)));
                foreach (var (a, b, want) in new[] { (Joint.ShoulderL, Joint.ElbowL, 0.285f), (Joint.ShoulderR, Joint.ElbowR, 0.285f) }) Assert.InRange(D(a, b), want - 0.002f, want + 0.002f);
                if (m.Id != "march") Assert.InRange(f[Joint.FootL].Y, 0.07f, 0.11f);
                Assert.True(f[Joint.HandL].Y > (m.Room != Room.Open ? 0.25f : 0.4f) && f[Joint.Crown].Y > f[Joint.Neck].Y);
            }
    }
    [Fact]
    public void Corrections_end_with_the_ears_over_the_shoulders()
    {
        Assert.Equal(["close", "drop", "forward", "lean", "neck"], Guides.Fixes.Select(g => g.Id).Order());        // every reason Tallfred can give
        var f = new Figure();
        foreach (var g in Guides.Fixes)
        {
            float Off(int step) { f.Set(g.Steps[step].Pose); var e = f[Joint.Ear] - (f[Joint.ShoulderL] + f[Joint.ShoulderR]) / 2; return new System.Numerics.Vector2(e.X + 0.08f, e.Z).Length(); }
            Assert.True(Off(g.Steps.Length - 1) < 0.035f, $"{g.Id} ends {Off(g.Steps.Length - 1):0.000} m off"); Assert.True(Off(0) > Off(g.Steps.Length - 1) + 0.02f, g.Id);
        }
    }
    [Fact]
    public void A_break_starts_standing_and_varies()
    {
        var plans = Enumerable.Range(0, 10).Select(n => Guides.Break(n)).ToList();
        Assert.All(plans, p => { Assert.Equal("reach", p[0].Id); Assert.Equal(3, p.Distinct().Count()); Assert.Equal(90, p.Sum(m => m.Secs)); });
        Assert.Equal(Guides.Moves.Length, plans.SelectMany(p => p).Distinct().Count());
        foreach (var secs in new[] { 60, 90, 180 }) foreach (var seated in new[] { false, true }) for (int n = 0; n < 8; n++) { var p = Guides.Break(n, secs, seated); Assert.Equal(secs, p.Sum(m => m.Secs)); Assert.Equal(p.Length, p.Distinct().Count()); if (seated) Assert.All(p, m => Assert.NotEqual(Room.Open, m.Room)); }
    }
}
