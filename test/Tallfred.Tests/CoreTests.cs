using System.Text.Json;
using Xunit;

namespace Tallfred.Tests;

public record Pose(double Dy = 0, double Dx = 0, double Face = 1, double Zoom = 1, double Roll = 0, double Yaw = 0, double Neck = 1);

/// <summary>A pretend working day that runs in milliseconds.</summary>
sealed class Sim
{
    public static readonly long T0 = new DateTimeOffset(new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
    public long T = T0;
    public readonly Session S;
    public Sim(Settings s, Baseline? b = null) { S = new Session(T0, s, b); }
    public static Sim Camera() { var s = new Sim(new() { Mode = "camera" }, Body.Base); s.S.SetSensor("ok", T0); return s; }
    public static Sim Timer(bool nudges = true) => new(new() { Mode = "timer", Nudges = nudges });
    public void Run(double min, double idle = 0, Func<long, Pose?>? pose = null)
    {
        for (long end = T + (long)(min * Session.Min); T < end;)
        {
            T += 1000;
            if (pose != null) S.OnSample(pose(T) is { } p ? Body.F(p) : null, T);
            S.Tick(T, idle);
        }
    }
    public void Do(string a) => S.Act(a, T);
    public string[] Beads => [.. S.Today(T).Beads.Select(b => b.Type)];
}

static class Body
{
    /// <summary>A seated person facing the camera.</summary>
    public static Point3[] Person(Pose o)
    {
        const double cx = 0.6, cy = 0.45;
        Point3 At(double x, double y) => new((float)(cx + x * o.Zoom + o.Dx), (float)(cy + y * o.Zoom + o.Dy), 0.9f);
        double h = -0.02 - 0.26 * o.Neck + 0.26, e = 0.085 * o.Face * (1 - Math.Abs(o.Yaw)), s = 0.22;
        return [At(o.Yaw * 0.08, h + 0.02), At(e * 0.6, h - 0.02), At(-e * 0.6, h - 0.02), At(e, h), At(-e, h), At(s, 0.26 + o.Roll), At(-s, 0.26 - o.Roll)];
    }
    public static Features F(Pose o) => Posture.Read(Person(o))!;
    public static readonly Baseline Base = Posture.MakeBaseline(Enumerable.Repeat<Features?>(F(new()), 12))!;
    public static Deviation D(Pose o) => Posture.Compare(F(o), Base);
}

public class PostureTests
{
    [Fact] public void Own_upright_is_no_deviation() => Assert.Equal(0, Body.D(new()).Value);
    [Fact] public void Small_movement_is_forgiven() => Assert.Equal(0, Body.D(new(Dx: 0.02, Dy: 0.01)).Value);
    [Fact] public void Taller_than_baseline_is_fine() => Assert.Equal(0, Body.D(new(Dy: -0.08, Neck: 1.1)).Value);
    [Fact] public void Second_monitor_is_not_a_slouch() => Assert.True(Body.D(new(Yaw: 0.5)).Value < 0.3);

    public static TheoryData<Pose, string> Slouches => new()
    {
        { new(Neck: 0.72), "neck" }, { new(Face: 1.32), "forward" }, { new(Zoom: 1.45, Dy: -0.02), "close" }, { new(Dy: 0.2), "drop" }, { new(Roll: 0.06), "lean" },
    };
    [Theory, MemberData(nameof(Slouches))]
    public void Each_slouch_is_seen_and_named(Pose p, string why)
    {
        var d = Body.D(p);
        Assert.True(d.Value > 0.5, $"{why}: {d.Value}");
        Assert.Equal(why, d.Reason);
    }

    [Theory, InlineData(0.55), InlineData(-0.55)]
    public void A_camera_beside_the_screen_still_works(double yaw)
    {
        var b = Posture.MakeBaseline(Enumerable.Repeat<Features?>(Body.F(new(Yaw: yaw)), 12))!;
        Assert.True(Math.Abs(b.Yaw) > 0.38);        // the old rule called this turned away and never learned it
        Assert.Equal(0, Posture.Compare(Body.F(new(Yaw: yaw)), b).Value);
        Assert.True(Posture.Compare(Body.F(new(Yaw: yaw, Neck: 0.72)), b).Value > 0.5);
        Assert.Equal("close", Posture.Compare(Body.F(new(Yaw: yaw, Zoom: 1.45, Dy: -0.02)), b).Reason);
    }
    static readonly Features Side = new(0.12, 0.30, -0.55, true, 0.44, 0.55, 0.6, 0.40, -3, -0.08);
    static readonly Baseline SideBase = Posture.MakeBaseline(Enumerable.Repeat<Features?>(Side, 12))!;
    [Fact]
    public void Leaning_in_is_seen_by_a_camera_beside_the_screen()
    {
        var d = Posture.Compare(Side with { X = 0.31 }, SideBase);
        Assert.Equal("close", d.Reason); Assert.True(d.Value > 0.6);
        Assert.Equal(0, Posture.Compare(Side with { X = 0.5 }, SideBase).Value);      // sitting back is fine
    }
    [Fact]
    public void The_camera_can_stand_on_either_side()
    {
        var right = Side with { Yaw = 0.55, X = 0.56, Offset = 0.08, Slope = 3 };
        var b = Posture.MakeBaseline(Enumerable.Repeat<Features?>(right, 12))!;
        foreach (var x in new[] { 0.31, 0.37, 0.5 }) Assert.Equal(Posture.Compare(Side with { X = x }, SideBase).Value, Posture.Compare(right with { X = 1 - x }, b).Value, 6);
    }
    /// <summary>A monitor straight ahead, and a laptop with the camera to one side.</summary>
    static readonly Features Laptop = Side with { Yaw = 0.02, Face = 0.13, Ratio = 0.5, Neck = 0.5, Y = 0.6, X = 0.47, Slope = 9 };
    static Baseline Learned(Features f) => Posture.MakeBaseline(Enumerable.Repeat<Features?>(f, 12))!;
    [Fact]
    public void Turning_to_a_second_screen_is_fine_once_learned()
    {
        Baseline[] both = [SideBase, Learned(Laptop)];
        Assert.True(Posture.Compare(Laptop, SideBase).Value > 0.2);
        Assert.Equal(0, Posture.Compare(Laptop, Posture.Match(Laptop, both)).Value);
        Assert.Equal(0, Posture.Compare(Side, Posture.Match(Side, both)).Value);
        foreach (var slump in new[] { Side with { Y = 0.72, Neck = 0.42 }, Laptop with { Y = 0.76, Neck = 0.35 } }) Assert.True(Posture.Compare(slump, Posture.Match(slump, both)).Value > 0.6);
    }
    [Fact]
    public void A_laptop_under_the_monitor_is_told_apart()
    {
        var down = Side with { Neck = 0.42, Y = 0.63 }; Baseline[] both = [SideBase, Learned(down)];
        Assert.Equal(0, Posture.Compare(down, Posture.Match(down, both)).Value); Assert.Equal(0, Posture.Compare(Side, Posture.Match(Side, both)).Value);
    }
    [Fact]
    public void Uprights_learned_at_the_same_desk_agree()
    {
        // Camera beside the screen, and the body turned a little between them, which narrows the shoulders.
        Baseline Up(double face, double s, double x, double y, double neck, double slope, double off, double yaw) => new() { Engine = Posture.Engine, Face = face, S = s, X = x, Y = y, Neck = neck, Ratio = face / s, Slope = slope, Offset = off, Yaw = yaw, Shoulders = true };
        Baseline[] three = [Up(0.12, 0.30, 0.44, 0.55, 0.60, -3, -0.08, -0.55), Up(0.12, 0.29, 0.45, 0.57, 0.59, -1, -0.08, -0.60), Up(0.12, 0.245, 0.43, 0.59, 0.62, 1, -0.14, -0.56)];
        foreach (var a in three) foreach (var b in three)
            Assert.InRange(Posture.Compare(new(a.Face, a.S, a.Yaw, true, a.X, a.Y, a.Neck, a.Ratio, a.Slope, a.Offset), b).Value, 0, 0.25);
    }
    [Fact]
    public void Turning_the_whole_body_is_not_a_lean() =>
        Assert.Equal(0, Posture.Compare(Side with { S = 0.137, Slope = 24, Offset = 0.23, Ratio = 0.6 }, SideBase).Value);
    [Fact]
    public void Someone_standing_behind_is_not_you_at_your_desk()
    {
        var there = Side with { Y = 0.46, Face = 0.076 };
        Assert.True(Posture.Elsewhere(there, SideBase)); Assert.False(Posture.Elsewhere(Side, SideBase)); Assert.False(Posture.Elsewhere(Side with { Y = 0.46 }, SideBase));
        var s = new Session(0, new() { Mode = "camera" }, SideBase); s.SetSensor("ok", 0); s.OnSample(Side, 0);
        for (long t = 1000; t < 40_000; t += 1000) { s.OnSample(there, t); s.Tick(t, t / 1000.0); }
        Assert.True(s.Away);
    }
    [Fact]
    public void Advice_does_not_flicker_between_looks()
    {
        var t = new PostureTracker(); var said = new HashSet<string?>();
        for (int i = 0; i < 60; i++) { t.Push(Body.F(i % 3 == 0 ? new(Dy: 0.22) : new(Neck: 0.7)), Body.Base, 1, i * 600); if (i > 12) said.Add(t.Reason); }
        Assert.Equal(["neck"], said);
    }
    [Fact]
    public void A_half_recovery_does_not_restart_the_nudge()
    {
        var s = Sim.Camera(); s.Run(0.5, pose: _ => new());
        s.Run(18 / 60.0, pose: _ => new(Neck: 0.6)); s.Run(3 / 60.0, pose: _ => new(Neck: 0.83)); Assert.Equal("slipping", s.S.Tracker.State);
        s.Run(15 / 60.0, pose: _ => new(Neck: 0.6)); Assert.Equal("nudge", s.S.Bubble?.Kind);
    }
    /// <summary>Someone whose slouch barely shows, and someone whose slouch is large, are both caught at about the same point.</summary>
    [Theory, InlineData(0.84), InlineData(0.6)]
    public void A_persons_own_slouch_sets_the_line(double neck)
    {
        var slouch = Body.F(new(Neck: neck)); var fitted = Posture.LearnSlouch(Body.Base, Enumerable.Repeat<Features?>(slouch, 12), out var why)!; Assert.Null(why);
        Assert.InRange(Posture.Compare(slouch, fitted).Value, 0.7, 1); Assert.Equal(0, Posture.Compare(Body.F(new()), fitted).Value); Assert.Equal(0, Posture.Compare(Body.F(new(Dx: 0.02, Dy: 0.01)), fitted).Value);
        var g = fitted.Fit!; if (neck < 0.7) Assert.All([g.Drop, g.Close, g.Neck, g.Forward, g.Lean], x => Assert.True(x <= 1));          // plain enough already
        if (neck > 0.8) Assert.True(Posture.Compare(slouch, Body.Base).Value < 0.55);           // the usual line would have let it pass
    }
    [Fact]
    public void A_slouch_that_looks_like_the_upright_is_refused()
    {
        Assert.Null(Posture.LearnSlouch(Body.Base, Enumerable.Repeat<Features?>(Body.F(new(Dy: 0.02)), 12), out var why)); Assert.Equal("same", why);
        Assert.Null(Posture.LearnSlouch(Body.Base, [null, null, Body.F(new(Neck: 0.6))], out why)); Assert.Equal("unseen", why);
    }
    [Fact]
    public void What_the_camera_sees_becomes_a_pose()
    {
        Live N(Pose p) => Posture.Now(Body.F(p), Body.Base);
        Assert.Equal(default, N(new())); Assert.True(N(new(Neck: 0.7)).Neck > 0.7); Assert.True(N(new(Dy: 0.2)).Drop > 0.7); Assert.True(N(new(Zoom: 1.45, Dy: -0.02)).Close > 0.7);
        Assert.True(N(new(Roll: 0.06)).Side > 0.4); Assert.True(N(new(Roll: -0.06)).Side < -0.4); Assert.True(N(new(Yaw: 0.5)).Turn > 15); Assert.True(N(new(Yaw: -0.5)).Turn < -15);
        var s = Sim.Camera(); s.Run(0.2, pose: _ => new(Neck: 0.7)); Assert.True(s.S.View(s.T).Live!.Value.Neck > 0.6); s.Do("pause"); Assert.Null(s.S.View(s.T).Live);
    }
    [Fact]
    public void Signs_can_be_switched_off()
    {
        var lean = Body.F(new(Roll: 0.06)); Assert.Equal("lean", Posture.Compare(lean, Body.Base).Reason); Assert.Equal(0, Posture.Compare(lean, Body.Base, 1, "lean").Value);
        Assert.Equal("neck", Posture.Compare(Body.F(new(Neck: 0.7)), Body.Base, 1, "lean,close").Reason);
    }
    [Fact]
    public void Three_screens_are_all_upright_and_all_catch_a_slump()
    {
        Features At(double yaw, double x) => Side with { Yaw = yaw, X = x }; var looks = new[] { At(-0.6, 0.42), At(0, 0.47), At(0.62, 0.53) }; Baseline[] all = [.. looks.Select(Learned)];
        foreach (var f in looks) { Assert.Equal(0, Posture.Compare(f, Posture.Match(f, all)).Value); var low = f with { Y = f.Y + 0.15 }; Assert.True(Posture.Compare(low, Posture.Match(low, all)).Value > 0.7); }
    }
    [Theory, InlineData(0.75), InlineData(1), InlineData(1.35)]
    public void Size_in_the_picture_does_not_matter(double zoom)
    {
        // Taller, broader, or simply nearer the camera: everything is measured against the person's own upright.
        Features Big(Pose p) => Body.F(p with { Zoom = zoom }); var b = Learned(Big(new()));
        Assert.Equal(0, Posture.Compare(Big(new()), b).Value); Assert.Equal(Posture.Compare(Body.F(new(Neck: 0.72)), Body.Base).Value, Posture.Compare(Big(new(Neck: 0.72)), b).Value, 2);
    }
    [Fact]
    public void Desk_measurements_match_published_guides()
    {
        foreach (var (cm, sitDesk, standDesk) in new[] { (152.4, 57.2, 92.7), (170.2, 66.5, 104.0), (182.9, 71.0, 110.5) })
        {
            var r = Fit.For(cm); Assert.InRange(sitDesk, r[1].Low - 1, r[1].High + 1); Assert.InRange(standDesk, r[3].Low - 1, r[3].High + 1); Assert.True(r[0].High < r[1].Low && r[1].High < r[2].Low);
        }
        Assert.Equal("5 ft 7 in", Fit.Tall(170, true)); Assert.Equal("170 cm", Fit.Tall(170, false));
    }
    [Fact]
    public void A_failed_calibration_says_why()
    {
        string? Why(params (double Yaw, int N)[] looks) { Posture.MakeBaseline(looks.SelectMany(l => Enumerable.Repeat<Features?>(new Features(0.17, 0.44, l.Yaw, true, 0.6, 0.4, 0.6, 0.4, 0, 0), l.N)), out var w); return w; }
        Assert.Equal("unseen", Why((0, 7))); Assert.Equal("side", Why((1.2, 12))); Assert.Equal("moving", Why((-0.6, 6), (0, 1), (0.6, 6))); Assert.Null(Why((0, 9), (0.9, 5)));
    }
    [Fact] public void Baseline_needs_enough_good_samples() => Assert.Null(Posture.MakeBaseline([Body.F(new()), Body.F(new()), null]));

    [Fact]
    public void Nobody_there_means_no_features()
    {
        Assert.Null(Posture.Read([]));
        Assert.Null(Posture.Read([.. Body.Person(new()).Select(p => p with { V = 0.1f })]));
    }

    [Fact]
    public void A_glance_is_ignored_but_a_held_slouch_is_not()
    {
        var t = new PostureTracker(); long now = 0;
        void Run(Pose o, int ms) { for (long end = now + ms; now < end; now += 500) t.Push(Body.F(o), Body.Base, 1, now); }
        Run(new(), 5000); Run(new(Neck: 0.7), 1000); Assert.Equal("tall", t.State);
        Run(new(Neck: 0.6), 15000); Assert.Equal("slack", t.State);
        Run(new(), 3000); Assert.Equal("tall", t.State);
    }

    [Fact]
    public void Slow_sampling_still_catches_a_slouch()
    {
        var t = new PostureTracker(); long now = 0;
        for (int i = 0; i < 4; i++, now += 2500) t.Push(Body.F(new()), Body.Base, 1, now);
        for (int i = 0; i < 4; i++, now += 2500) t.Push(Body.F(new(Neck: 0.6)), Body.Base, 1, now);
        Assert.Equal("slack", t.State);
    }
}

public class SessionTests
{
    [Fact]
    public void Timer_checks_in_then_offers_a_break_and_threads_beads()
    {
        var s = Sim.Timer();
        s.Run(15.1); Assert.Equal("check", s.S.Bubble?.Kind);
        s.Do("check:tall"); s.Run(15); Assert.Equal("break", s.S.Bubble?.Kind);
        s.Do("break:snooze"); s.Run(4); Assert.Null(s.S.Bubble);
        s.Run(1.1); Assert.Equal("break", s.S.Bubble?.Kind);
        s.Do("break:start"); s.Run(2); s.Do("break:done");
        Assert.Equal(["check", "break"], s.Beads); Assert.Equal(0, s.S.SitMs);
    }
    [Fact]
    public void Skip_earns_nothing_and_waits_a_full_interval()
    {
        var s = Sim.Timer(nudges: false);
        s.Run(30.1); s.Do("break:skip"); s.Run(29); Assert.Null(s.S.Bubble);
        s.Run(1.2); Assert.Equal("break", s.S.Bubble?.Kind); Assert.Empty(s.Beads);
    }
    [Fact]
    public void Walking_away_counts_as_a_break()
    {
        var s = Sim.Timer(); s.Run(12); s.Run(6, idle: 400);
        Assert.Equal(["break"], s.Beads); Assert.Equal(0, s.S.SitMs); Assert.Equal("away", s.S.View(s.T).Status);
    }
    [Fact]
    public void Held_slouch_nudges_once_and_recovery_clears_it()
    {
        var s = Sim.Camera(); s.Run(1, pose: _ => new()); s.Run(0.55, pose: _ => new(Neck: 0.6));
        Assert.Equal("nudge", s.S.Bubble?.Kind); Assert.Contains("dropped", s.S.Bubble!.Text);
        s.Run(0.1, pose: _ => new()); Assert.Null(s.S.Bubble);
        s.S.Events.Clear(); s.Run(2, pose: _ => new(Neck: 0.6)); Assert.DoesNotContain("say", s.S.Events);
    }
    [Fact]
    public void Fifteen_tall_minutes_make_a_bead_and_a_statue_is_asked_to_shift()
    {
        var s = Sim.Camera(); s.Run(15.1, pose: _ => new()); Assert.Equal(["tall"], s.Beads);
        s.Run(5, pose: _ => new()); Assert.Equal("still", s.S.Bubble?.Kind);
    }
    [Fact]
    public void Shifting_is_counted_and_never_nagged()
    {
        var s = Sim.Camera(); s.Run(25, pose: t => new(Dx: (t - Sim.T0) / (5 * Session.Min) % 2 == 1 ? 0.08 : 0));
        Assert.True(s.S.Today(s.T).Shifts >= 4); Assert.NotEqual("still", s.S.Bubble?.Kind);
    }
    [Fact]
    public void Unseen_but_typing_is_still_sitting()
    {
        var s = Sim.Camera(); s.Run(3, idle: 2, pose: _ => null); Assert.False(s.S.Away);
        s.Run(3, idle: 60, pose: _ => null); Assert.True(s.S.Away);
    }
    [Fact]
    public void Pause_silences_everything()
    {
        var s = Sim.Timer(); s.Do("pause"); s.Run(45); Assert.Null(s.S.Bubble); Assert.Equal(0, s.S.SitMs);
        s.Run(16); Assert.Equal("timer", s.S.View(s.T).Status);
    }
    [Fact]
    public void Sleep_resets_sitting_time() { var s = Sim.Timer(); s.Run(20); s.T += 60 * Session.Min; s.S.Tick(s.T); Assert.Equal(0, s.S.SitMs); }
    [Fact]
    public void Daily_two_threads_one_bead_and_a_week_has_seven_days()
    {
        var s = Sim.Timer(); s.Do("two:done"); s.Do("two:done"); Assert.Equal(["two"], s.Beads);
        var w = s.S.Week(s.T); Assert.Equal(7, w.Count); Assert.Single(w[6].Beads);
    }
    [Fact]
    public void Baseline_from_another_model_is_ignored() =>
        Assert.False(new Session(0, new() { Mode = "camera" }, Body.Base with { Engine = "" }).View(0).HasBaseline);
}

public class StoreTests
{
    static string Temp() => Directory.CreateTempSubdirectory("tallfred-test-").FullName;
    [Fact]
    public void Survives_a_round_trip()
    {
        var dir = Temp(); var s = Sim.Timer(); s.Do("two:done");
        new Store(dir).Save(new() { Settings = s.S.Settings, Days = s.S.Days, Baseline = Body.Base, Anchor = new(3, 4) });
        var b = new Store(dir).Load();
        Assert.Equal("timer", b.Settings.Mode); Assert.Equal(Body.Base, b.Baseline); Assert.Equal("two", b.Days.Values.Single().Beads.Single().Type); Assert.Equal(4, b.Anchor!.Y);
    }
    [Fact]
    public void Each_desk_setup_keeps_its_own_uprights()
    {
        var dir = Temp(); var other = Body.Base with { Yaw = 0.5 };
        new Store(dir).Save(new() { Setups = { ["docked"] = [Body.Base with { Fit = new(1.2, Lean: 0.8) }, other], ["undocked"] = [other] } });
        var b = new Store(dir).Load(); Assert.Equal([Body.Base with { Fit = new(1.2, Lean: 0.8) }, other], b.Setups["docked"]); Assert.Equal([other], b.Setups["undocked"]);
    }
    [Fact]
    public void A_new_setup_asks_once_and_a_known_one_carries_on()
    {
        var s = Sim.Camera(); s.S.UseSetup([], s.T); s.S.AskForSetup(s.T);
        Assert.Equal("uncalibrated", s.S.View(s.T).Status); Assert.Equal("setup", s.S.Bubble?.Kind);
        s.Do("setup:later"); s.Run(1); Assert.Null(s.S.Bubble); Assert.Equal("uncalibrated", s.S.View(s.T).Status);
        s.S.UseSetup([Body.Base], s.T); s.Run(0.2, pose: _ => new()); Assert.Equal("tall", s.S.View(s.T).Status);
    }
    [Fact]
    public void Out_of_sight_but_typing_is_neither_tall_nor_away()
    {
        var s = Sim.Camera(); s.Run(0.2, pose: _ => new()); double tall = s.S.Today(s.T).TallMs; s.Run(1, idle: 0);
        Assert.Equal("unseen", s.S.View(s.T).Status); Assert.True(s.S.Today(s.T).TallMs - tall < 9000);
        s.Run(0.1, pose: _ => new()); Assert.Equal("tall", s.S.View(s.T).Status);
    }
    [Fact]
    public void Turning_between_screens_is_not_a_shift_but_moving_is()
    {
        var laptop = new Pose(Yaw: 0.5); var s = new Sim(new() { Mode = "camera" }, Body.Base); s.S.SetSensor("ok", s.T);
        s.S.Learn(Posture.MakeBaseline(Enumerable.Repeat<Features?>(Body.F(laptop), 12))!, true, s.T);
        s.Run(10, pose: t => t / 30_000 % 2 == 0 ? new() : laptop); Assert.Equal(0, s.S.Today(s.T).Shifts);
        s.Run(1, pose: _ => new(Dx: 0.12)); Assert.Equal(1, s.S.Today(s.T).Shifts);
        s.Run(1, pose: t => t / 1000 % 9 == 0 ? new() : new(Dx: 0.12)); Assert.Equal(1, s.S.Today(s.T).Shifts);       // a stray look isn't one
    }
    [Fact]
    public void Two_screens_and_no_movement_still_earns_the_reminder()
    {
        var laptop = new Pose(Yaw: 0.5); var s = new Sim(new() { Mode = "camera", BreakEvery = 60 }, Body.Base); s.S.SetSensor("ok", s.T);
        s.S.Learn(Posture.MakeBaseline(Enumerable.Repeat<Features?>(Body.F(laptop), 12))!, true, s.T);
        bool told = false; for (int i = 0; i < 44 && !told; i++) { s.Run(0.5, pose: _ => i % 2 == 0 ? new() : laptop); told = s.S.Bubble?.Kind == "still"; }
        Assert.True(told);
    }
    [Fact]
    public void The_day_keeps_count_of_why_and_how_well_it_saw()
    {
        var s = Sim.Camera(); s.Run(1, pose: _ => new()); s.Run(1, pose: _ => new(Neck: 0.6)); s.Run(1, pose: _ => null); var d = s.S.Today(s.T);
        Assert.InRange(d.LooseMs["neck"], 45_000, 70_000); Assert.True(d.SlumpedMs > 40_000); Assert.Equal(1, d.Nudges);
        Assert.InRange(d.UnseenMs, 30_000, 45_000); Assert.InRange(d.Looks, 178, 182); Assert.InRange(d.Blank, 58, 62);
        s.S.OnSample(Body.F(new()), s.T, 0.5f); Assert.True(d.Sure > 0);
        var dir = Directory.CreateTempSubdirectory("tallfred-test-").FullName; new Store(dir).Save(new() { Days = s.S.Days }); Assert.Equal(d.LooseMs["neck"], new Store(dir).Load().Days.Values.Last().LooseMs["neck"]);
    }
    [Fact]
    public void A_second_try_replaces_only_the_last_upright()
    {
        var s = Sim.Camera(); s.S.Learn(Body.Base with { Yaw = 0.5, Shoulders = false }, true, s.T); Assert.Equal(1, s.S.View(s.T).Partial);
        s.S.Learn(Body.Base with { Yaw = 0.52 }, true, s.T, again: true); Assert.Equal([0, 0.52], s.S.Uprights.Select(b => Math.Round(b.Yaw, 2))); Assert.Equal(0, s.S.View(s.T).Partial);
    }
    [Fact]
    public void Nothing_is_said_while_something_fills_the_screen()
    {
        var s = Sim.Camera(); s.Run(0.5, pose: _ => new()); s.S.Hushed = true; s.Run(32, pose: _ => new(Neck: 0.6)); Assert.Null(s.S.Bubble);
        s.S.Hushed = false; s.Run(0.1, pose: _ => new(Neck: 0.6)); Assert.Equal("break", s.S.Bubble?.Kind);
    }
    [Fact]
    public void Reminders_keep_to_the_times_chosen()
    {
        Sim Slumped(double after, double gap) { var s = new Sim(new() { Mode = "camera", NudgeAfter = after, NudgeGap = gap, BreakEvery = 60 }, Body.Base); s.S.SetSensor("ok", s.T); s.Run(0.2, pose: _ => new()); return s; }
        var quick = Slumped(10, 2); quick.Run(0.4, pose: _ => new(Neck: 0.6)); Assert.Equal("nudge", quick.S.Bubble?.Kind); quick.Run(5, pose: _ => new(Neck: 0.6)); Assert.InRange(quick.S.Today(quick.T).Nudges, 2, 3);
        var slow = Slumped(120, 20); slow.Run(1.5, pose: _ => new(Neck: 0.6)); Assert.Null(slow.S.Bubble); slow.Run(1, pose: _ => new(Neck: 0.6)); Assert.Equal(1, slow.S.Today(slow.T).Nudges);
    }
    [Fact]
    public void Learning_a_second_screen_keeps_the_first()
    {
        var s = Sim.Camera(); s.S.Learn(Body.Base with { Yaw = 0.5 }, true, s.T); Assert.Equal(2, s.S.Uprights.Count);
        s.S.Learn(Body.Base, false, s.T); Assert.Single(s.S.Uprights);
    }
    [Fact]
    public void Reads_what_the_first_version_saved()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "tallfred.json"), """{"settings":{"mode":"camera","cameraId":"abc","breakEvery":45,"sensitivity":1.35,"nudges":true,"sounds":false,"companion":true,"autostart":false},"baseline":{"face":0.1,"S":0.4,"x":1,"y":0.4,"neck":0.6,"ratio":0.25,"slope":1,"offset":0,"shoulders":true},"days":{"2026-12-21":{"beads":[[540,"tall"],[570,"break"]],"tallMs":900000,"trackedMs":1200000,"shifts":3,"two":false}},"desk":{"feet":true},"anchor":{"x":1700,"y":780}}""");
        var b = new Store(dir).Load();
        Assert.Equal(45, b.Settings.BreakEvery); Assert.Equal(2, b.Days["2026-12-21"].Beads.Count); Assert.True(b.Desk["feet"]);
        Assert.False(new Session(0, b.Settings, b.Baseline).View(0).HasBaseline);
    }
    [Fact]
    public void A_damaged_file_is_kept_aside_not_fatal()
    {
        var dir = Temp(); File.WriteAllText(Path.Combine(dir, "tallfred.json"), "{nope");
        Assert.Null(new Store(dir).Load().Settings.Mode); Assert.True(File.Exists(Path.Combine(dir, "tallfred.json.broken")));
    }
}
