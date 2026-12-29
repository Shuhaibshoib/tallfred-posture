namespace Tallfred;

/// <summary>One body point. X and Y share the same unit; V is the model's confidence.</summary>
public readonly record struct Point3(float X, float Y, float V);

/// <summary>A few ratios that describe how someone is sitting. No picture survives past this.</summary>
public sealed record Features(double Face, double S, double Yaw, bool Shoulders, double X, double Y, double Neck, double Ratio, double Slope, double Offset);

/// <summary>How much each sign counts for this person, learned from their own slouch. 1 is the usual weight.</summary>
public sealed record Gains(double Drop = 1, double Close = 1, double Neck = 1, double Forward = 1, double Lean = 1)
{
    public double Of(string sign) => sign switch { "drop" => Drop, "close" => Close, "neck" => Neck, "forward" => Forward, _ => Lean };
}

public sealed record Baseline
{
    public string Engine { get; init; } = "";
    public double Face { get; init; }
    public double S { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Neck { get; init; }
    public double Ratio { get; init; }
    public double Slope { get; init; }
    public double Offset { get; init; }
    /// <summary>Which way the head faces when upright. Not zero when the camera stands beside the screen.</summary>
    public double Yaw { get; init; }
    public bool Shoulders { get; init; }
    public Gains? Fit { get; init; }
}

public readonly record struct Deviation(double Value, string? Reason, double Side);

/// <summary>
/// Compares a person with their own calibrated upright. Nothing here knows about an "ideal" posture.
/// </summary>
public static class Posture
{
    /// <summary>Baselines from another model don't line up with this one's points.</summary>
    public const string Engine = "movenet-lightning";

    // MoveNet's first seven points, in order.
    const int Nose = 0, EarL = 3, EarR = 4, ShL = 5, ShR = 6;
    public const int Points = 7;

    public static Features? Read(ReadOnlySpan<Point3> p)
    {
        if (p.Length < Points || p[Nose].V < 0.3f || (p[EarL].V + p[EarR].V) / 2 < 0.2f) return null;
        var (ex, ey) = ((p[EarL].X + p[EarR].X) / 2, (p[EarL].Y + p[EarR].Y) / 2);
        var (sx, sy) = ((p[ShL].X + p[ShR].X) / 2, (p[ShL].Y + p[ShR].Y) / 2);
        double face = Dist(p[EarL], p[EarR]), S = Dist(p[ShL], p[ShR]);
        if (face < 0.02 || S < 0.05) return null;
        var (l, r) = p[ShL].X > p[ShR].X ? (p[ShL], p[ShR]) : (p[ShR], p[ShL]);
        return new Features(face, S, (p[Nose].X - ex) / face, Math.Min(p[ShL].V, p[ShR].V) >= 0.3f, ex, ey,
            (sy - ey) / S, face / S, Math.Atan2(l.Y - r.Y, l.X - r.X) * 180 / Math.PI, (ex - sx) / S);
    }

    static double Dist(Point3 a, Point3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static double Median(IEnumerable<double> v) { var a = v.Order().ToArray(); return a[a.Length / 2]; }

    /// <summary>Turned away from where they normally look, say to a second monitor: ear distance is no longer a size cue.</summary>
    static bool Turned(Features f, double yaw) => Math.Abs(f.Yaw - yaw) > 0.38;

    public static Baseline? MakeBaseline(IEnumerable<Features?> samples) => MakeBaseline(samples, out _);

    /// <summary>Median of several samples, or null and the reason when there is too little to trust.</summary>
    public static Baseline? MakeBaseline(IEnumerable<Features?> samples, out string? missed)
    {
        const int min = 8;
        missed = null;
        var seen = samples.Where(f => f != null).Select(f => f!).ToList();
        if (seen.Count < min) { missed = "unseen"; return null; }
        double yaw = Median(seen.Select(f => f.Yaw));
        if (Math.Abs(yaw) > 0.8) { missed = "side"; return null; }          // close to a profile: too little face to measure
        var ok = seen.Where(f => !Turned(f, yaw)).ToList();
        if (ok.Count < min) { missed = "moving"; return null; }
        return new Baseline
        {
            Engine = Engine, Yaw = Median(ok.Select(f => f.Yaw)),
            Face = Median(ok.Select(f => f.Face)), S = Median(ok.Select(f => f.S)), X = Median(ok.Select(f => f.X)), Y = Median(ok.Select(f => f.Y)),
            Neck = Median(ok.Select(f => f.Neck)), Ratio = Median(ok.Select(f => f.Ratio)), Slope = Median(ok.Select(f => f.Slope)), Offset = Median(ok.Select(f => f.Offset)),
            Shoulders = ok.Count(f => f.Shoulders) * 2 > ok.Count,
        };
    }

    /// <summary>
    /// People keep one upright per screen they look at. Picks the one learned facing this way; when two
    /// face the same way, as with a laptop under a monitor, the one they are closest to.
    /// </summary>
    public static Baseline Match(Features f, IReadOnlyList<Baseline> uprights)
    {
        double near = uprights.Min(b => Math.Abs(f.Yaw - b.Yaw));
        return uprights.Where(b => Math.Abs(f.Yaw - b.Yaw) <= near + 0.15).MinBy(b => Compare(f, b).Value)!;
    }

    /// <summary>Clearly higher and smaller than the person at the desk: standing further back, or someone behind them.</summary>
    public static bool Elsewhere(Features f, Baseline b) => (f.Y - b.Y) / b.S < -0.25 && f.Face < b.Face * 0.85;

    /// <summary>How far from the person's own upright, 0 (there) to 1 (gone), and why.</summary>
    /// <param name="ignore">Signs this person has asked Tallfred to leave alone, separated by commas.</param>
    public static Deviation Compare(Features f, Baseline b, double sensitivity = 1, string ignore = "")
    {
        double max = 0; string? why = null;
        Measure(f, b, (sign, v) => { v *= b.Fit?.Of(sign) ?? 1; if (v > max && !ignore.Contains(sign)) { max = v; why = sign; } });
        // The first fifth is forgiven: small movement is healthy, not a fault.
        double value = Math.Clamp((max * sensitivity - 0.2) / 0.8, 0, 1);
        double side = ignore.Contains("lean") ? 0 : (f.Offset - b.Offset + (f.Slope - b.Slope) / 60) * 3;
        return new Deviation(value, value > 0 ? why : null, Math.Clamp(side, -1, 1));
    }

    /// <summary>Learns where to draw the line for one person: their own slouch should count as one, whatever their build, chair or camera.</summary>
    public static Baseline? LearnSlouch(Baseline upright, IEnumerable<Features?> samples, out string? missed)
    {
        missed = null; var signs = new Dictionary<string, List<double>>(); int seen = 0;
        foreach (var f in samples) if (f != null) { seen++; Measure(f, upright, (sign, v) => { if (!signs.TryGetValue(sign, out var l)) signs[sign] = l = []; l.Add(v); }); }
        if (seen < 8) { missed = "unseen"; return null; }
        // The larger of two readings of one sign stands, so take a high middle value.
        double Typical(string sign) => signs.TryGetValue(sign, out var l) && l.Count >= seen / 2 ? l.Order().ElementAt((int)(l.Count * 0.6)) : 0;
        if (signs.Keys.All(k => Typical(k) < 0.25)) { missed = "same"; return null; }
        // Look harder only if this slouch would have been missed. If one sign already gives it away, raising the rest would just cry wolf.
        double most = signs.Keys.Max(Typical) >= 0.9 ? 1 : 1.7;
        double Gain(string sign) { double v = Typical(sign); return v < 0.3 ? 1 : Math.Clamp(0.95 / v, 0.75, most); }
        return upright with { Fit = new(Gain("drop"), Gain("close"), Gain("neck"), Gain("forward"), Gain("lean")) };
    }

    /// <summary>The same signs with their directions, for a figure that sits as they sit.</summary>
    public static Live Now(Features f, Baseline b)
    {
        float neck = 0, forward = 0, close = 0, drop = 0, side = 0;
        Measure(f, b, (sign, v) =>
        {
            float k = (float)Math.Clamp(v * (b.Fit?.Of(sign) ?? 1), 0, 1.3); k = k < 0.12f ? 0 : (k - 0.12f) / 0.88f;      // the camera's own shake
            switch (sign) { case "neck": neck = k; break; case "forward": forward = k; break; case "close": close = Math.Max(close, k); break; case "drop": drop = k; break; }
        });
        if (f.Shoulders && b.Shoulders && f.S > b.S * 0.7) side = (float)Math.Clamp(((f.Slope - b.Slope) / 16 + (f.Offset - b.Offset) / 0.35) / 1.5, -1.3, 1.3);
        float turn = (float)Math.Clamp((f.Yaw - b.Yaw) * 60, -70, 70);
        return new(neck, forward, close, drop, Math.Abs(side) < 0.15f ? 0 : side, Math.Abs(turn) < 7 ? 0 : turn);
    }

    /// <summary>Each sign of a slouch, where 1 means plainly slumped for most people.</summary>
    static void Measure(Features f, Baseline b, Action<string, double> Weigh)
    {
        bool turned = Turned(f, b.Yaw);
        Weigh("drop", (f.Y - b.Y) / b.S / 0.45);
        if (!turned) Weigh("close", (f.Face / b.Face - 1) / 0.4);
        // With the camera beside the screen, leaning in shows as sliding sideways, the way the nose points.
        if (Math.Abs(b.Yaw) > 0.3) Weigh("close", (f.X - b.X) * Math.Sign(b.Yaw) / b.S / 0.5);
        // Shoulders much narrower than usual mean the body has turned, and nothing measured against them holds.
        if (f.Shoulders && b.Shoulders && f.S > b.S * 0.7)
        {
            Weigh("neck", (1 - f.Neck / b.Neck) / 0.3);
            // From the side, a small turn of the body narrows the shoulders far more than a head creeping forward does.
            if (!turned && Math.Abs(b.Yaw) <= 0.3) Weigh("forward", (f.Ratio / b.Ratio - 1) / 0.28);
            Weigh("lean", Math.Max((Math.Abs(f.Slope - b.Slope) - 4) / 12, (Math.Abs(f.Offset - b.Offset) - 0.05) / 0.3));
        }
    }
}

/// <summary>Smoothed tension (1 taut, 0 slack) with hysteresis on the named state.</summary>
public sealed class PostureTracker
{
    public double Tension { get; private set; } = 1;
    public string State { get; private set; } = "tall";
    public string? Reason { get; private set; }
    public double Side { get; private set; }
    /// <summary>True while the readings are still catching up with a change.</summary>
    public bool Settling { get; private set; }
    long? last;
    readonly Dictionary<string, double> reasons = [];

    public void Reset() { Tension = 1; State = "tall"; Reason = null; Side = 0; last = null; Settling = false; reasons.Clear(); }

    public PostureTracker Push(Features f, Baseline b, double sensitivity, long now, string ignore = "")
    {
        var d = Posture.Compare(f, b, sensitivity, ignore);
        double dt = last is { } t0 ? now - t0 : 1e9;
        last = now;
        // Slow to blame, quick to forgive.
        double target = 1 - d.Value, a = 1 - Math.Exp(-dt / (target > Tension ? 600 : 2500));
        Settling = Math.Abs(target - Tension) > 0.12;
        Tension += (target - Tension) * a;
        Side += (d.Side - Side) * a;
        // Name what has weighed most lately, not whatever led in the last look.
        double r = 1 - Math.Exp(-dt / 2500);
        foreach (var k in reasons.Keys) reasons[k] *= 1 - r;
        if (d.Reason != null) reasons[d.Reason] = reasons.GetValueOrDefault(d.Reason) + r * d.Value;
        if (reasons.Count > 0) Reason = reasons.MaxBy(x => x.Value).Key;
        double t = Tension;
        if (State == "tall") { if (t < 0.6) State = t < 0.3 ? "slack" : "slipping"; }
        else if (t > 0.72) State = "tall";
        else if (t < 0.3) State = "slack";
        else if (State == "slack" && t > 0.42) State = "slipping";
        return this;
    }
}
