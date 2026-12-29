using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tallfred;

public sealed record Settings
{
    /// <summary>"camera" or "timer"; null until chosen on first run.</summary>
    public string? Mode { get; set; }
    public string? Camera { get; set; }
    public double BreakEvery { get; set; } = 30;
    /// <summary>0.7 relaxed, 1 balanced, 1.35 strict.</summary>
    public double Sensitivity { get; set; } = 1;
    public bool Nudges { get; set; } = true;
    public bool Sounds { get; set; }
    public bool Companion { get; set; } = true;
    public bool Autostart { get; set; }

    /// <summary>Signs Tallfred leaves alone: any of neck, forward, close, drop and lean, separated by commas.</summary>
    public string Ignore { get; set; } = "";
    /// <summary>Seconds of slumping before a nudge, and minutes between nudges.</summary>
    public double NudgeAfter { get; set; } = 25;
    public double NudgeGap { get; set; } = 4;
    public double BreakSecs { get; set; } = 90;
    /// <summary>Only movements that can be done in a chair.</summary>
    public bool Seated { get; set; }
    /// <summary>Hide Tallfred and hold its reminders while something fills the screen.</summary>
    public bool HushFullScreen { get; set; } = true;
    /// <summary>Who sits on the desktop: "giraffe" or "person".</summary>
    public string Buddy { get; set; } = "giraffe";
    /// <summary>Size of the desktop Tallfred.</summary>
    public double Size { get; set; } = 1;
    /// <summary>Standing height in centimetres, for the desk measurements. Never needed for tracking.</summary>
    public double? Height { get; set; }
    public bool? Inches { get; set; }
    // The person in the guides.
    public int Skin { get; set; } = 1;
    public string Hair { get; set; } = "short";
    public int HairColor { get; set; }
    public double Build { get; set; } = 1;
}

[JsonConverter(typeof(BeadConverter))]
public readonly record struct Bead(int Minute, string Type);

/// <summary>Beads are stored as [minute, "type"].</summary>
public sealed class BeadConverter : JsonConverter<Bead>
{
    public override Bead Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        r.Read(); int m = (int)r.GetDouble(); r.Read(); var s = r.GetString() ?? ""; r.Read();
        return new Bead(m, s);
    }
    public override void Write(Utf8JsonWriter w, Bead b, JsonSerializerOptions o) { w.WriteStartArray(); w.WriteNumberValue(b.Minute); w.WriteStringValue(b.Type); w.WriteEndArray(); }
}

public sealed class Day
{
    public string? Key { get; set; }
    public List<Bead> Beads { get; set; } = [];
    public double TallMs { get; set; }
    public double TrackedMs { get; set; }
    public int Shifts { get; set; }
    public bool Two { get; set; }

    // For checking Tallfred's own work. Numbers only.
    /// <summary>Time spent slipping or slumped, by the reason Tallfred gave.</summary>
    public Dictionary<string, double> LooseMs { get; set; } = [];
    public double SlumpedMs { get; set; }
    /// <summary>At the desk, but out of the camera's sight.</summary>
    public double UnseenMs { get; set; }
    public int Looks { get; set; }
    /// <summary>Looks that found nobody while someone was at the desk.</summary>
    public int Blank { get; set; }
    /// <summary>The model's average confidence in the face, 0 to 1.</summary>
    public double Sure { get; set; }
    public int Nudges { get; set; }
}

public sealed record Choice(string Label, string Act);
public sealed record Bubble(string Kind, string Text, List<Choice> Actions, long Until);

public sealed class View
{
    public string Status { get; set; } = "new";
    public double Tension { get; set; } = 1;
    public double Side { get; set; }
    public string? Advice { get; set; }
    /// <summary>What the advice is about: neck, forward, close, drop or lean.</summary>
    public string? Reason { get; set; }
    /// <summary>How they sit right now, while the camera can tell.</summary>
    public Live? Live { get; set; }
    public string Sensor { get; set; } = "off";
    public double NextBreakMs { get; set; }
    public double PausedMs { get; set; }
    public Bubble? Bubble { get; set; }
    public bool OnBreak { get; set; }
    public bool HasBaseline { get; set; }
    public int Screens { get; set; }
    public int Uprights { get; set; }
    /// <summary>Uprights learned without a clear view of the shoulders.</summary>
    public int Partial { get; set; }
    /// <summary>Tallfred has learned this person's slouch as well as their upright.</summary>
    public bool Fitted { get; set; }
    public Settings Settings { get; set; } = new();
    public Dictionary<string, bool> Desk { get; set; } = [];
    public Day Today { get; set; } = new();
}

/// <summary>
/// The working day: sitting time, breaks, nudges and beads. Time is always passed in, so a whole
/// day can be replayed in a test.
/// </summary>
public sealed class Session
{
    public const long Min = 60_000;
    const double TallBead = 15 * Min, StillAfter = 20 * Min;

    static readonly Dictionary<string, string> Advice = new()
    {
        ["neck"] = "Head has dropped. Float the crown up.",
        ["forward"] = "Head is creeping forward. Slide it back over your shoulders.",
        ["close"] = "You’re close to the screen. Sit back into the chair.",
        ["drop"] = "You’ve slid down. Bring your hips to the back of the seat.",
        ["lean"] = "Leaning to one side. Even out both hips.",
    };

    public Settings Settings { get; private set; }
    /// <summary>One for each screen this person looks at, in the present desk setup.</summary>
    public IReadOnlyList<Baseline> Uprights { get; private set; } = [];
    /// <summary>How many screens are in use, so the window can offer to learn each.</summary>
    public int Screens { get; set; } = 1;
    public Dictionary<string, Day> Days { get; }
    public Dictionary<string, bool> Desk { get; }
    public PostureTracker Tracker { get; } = new();
    public Bubble? Bubble { get; private set; }
    public double SitMs { get; private set; }
    public bool Away { get; private set; }
    public bool OnBreak { get; private set; }
    /// <summary>Something fills the screen. Reminders wait until it is over.</summary>
    public bool Hushed { get; set; }
    /// <summary>off, starting, ok, busy, denied, missing or failed.</summary>
    public string Sensor { get; private set; } = "off";
    public long PausedUntil { get; private set; }
    /// <summary>What happened since last drained: "say", "recovered" or "bead".</summary>
    public Queue<string> Events { get; } = new();

    long last, lastShift;
    long? lastSeen, lastSample;
    double dueAt, awayMs, slackMs, lastNudge = double.NegativeInfinity;
    bool stillTold, checkedIn;
    /// <summary>Where they last settled, for each screen, so that turning to the other one isn't a shift.</summary>
    readonly Dictionary<Baseline, Features> anchors = [];
    int moved;
    Live? live;

    public Session(long now, Settings? settings = null, Baseline? baseline = null, Dictionary<string, Day>? days = null, Dictionary<string, bool>? desk = null)
    {
        Settings = settings ?? new();
        if (baseline != null) UseSetup([baseline], now);
        Days = days ?? []; Desk = desk ?? [];
        last = lastShift = now;
        dueAt = Settings.BreakEvery * Min;
    }

    public bool CameraOn => Settings.Mode == "camera";
    bool Tracking => CameraOn && Sensor == "ok" && Uprights.Count > 0;
    /// <summary>At the desk, but out of the camera's sight.</summary>
    bool Hidden(long now) => Tracking && now - (lastSeen ?? now) > 20_000;
    public bool Paused(long now) => now < PausedUntil;

    static DateTime Local(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
    public static string KeyOf(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public Day Today(long now)
    {
        var k = KeyOf(Local(now));
        if (!Days.TryGetValue(k, out var d)) Days[k] = d = new Day();
        return d;
    }

    void Thread(string type, long now)
    {
        var d = Local(now);
        Today(now).Beads.Add(new Bead(d.Hour * 60 + d.Minute, type));
        Events.Enqueue("bead");
    }

    void Say(string kind, string text, long until, params Choice[] actions)
    {
        Bubble = new Bubble(kind, text, [.. actions], until);
        Events.Enqueue("say");
    }

    public void SetSensor(string state, long now)
    {
        if (state == "ok" && Sensor != "ok") lastSeen = now;
        if (state != "ok") { lastSample = null; Tracker.Reset(); }
        Sensor = state;
    }

    /// <summary>f is null when nobody is in frame.</summary>
    public void OnSample(Features? f, long now, float sure = 0)
    {
        if (!Away && Uprights.Count > 0)
        {
            var d = Today(now);
            if (f == null) d.Blank++; else d.Sure += (sure - d.Sure) / (d.Looks - d.Blank + 1);
            d.Looks++;
        }
        if (f == null || Uprights.Count > 0 && Uprights.All(u => Posture.Elsewhere(f, u))) return;
        lastSeen = now;
        if (Uprights.Count == 0) return;
        var b = Posture.Match(f, Uprights);
        Tracker.Push(f, b, Settings.Sensitivity, now, Settings.Ignore);
        live = live is { } was && lastSample is { } at ? Live.Mix(was, Posture.Now(f, b), (float)(1 - Math.Exp(-(now - at) / 550.0))) : Posture.Now(f, b);         // evens out the camera's shake
        lastSample = now;
        if (Tracker.State == "tall" && Bubble?.Kind == "nudge") { Bubble = null; Events.Enqueue("recovered"); }
        // A shift is a settled move to a different position, in shoulder widths.
        if (!anchors.TryGetValue(b, out var a)) anchors[b] = a = f;
        double dx = (f.X - a.X) / b.S, dy = (f.Y - a.Y) / b.S, dz = (f.Face - a.Face) / a.Face;
        moved = Math.Sqrt(dx * dx + dy * dy + dz * dz) > 0.18 ? moved + 1 : 0;
        if (moved >= 3)
        {
            if (now - lastShift > 20_000) Today(now).Shifts++;
            lastShift = now; anchors[b] = f; moved = 0; stillTold = false;
            if (Bubble?.Kind == "still") Bubble = null;
        }
    }

    bool IsAway(long now, double idleSec) => Tracking ? now - (lastSeen ?? now) > 20_000 && idleSec > 20 : idleSec >= 180;

    void ResetSitting(long now)
    {
        SitMs = 0; dueAt = Settings.BreakEvery * Min; checkedIn = false; lastShift = now; stillTold = false; anchors.Clear();
        if (Bubble?.Kind is "break" or "still" or "check") Bubble = null;
    }

    public void Tick(long now, double idleSec = 0)
    {
        double gap = Math.Max(0, now - last);
        last = now;
        if (gap > Min)                    // the PC slept
        {
            if (gap >= 5 * Min) { Away = false; awayMs = 0; ResetSitting(now); }
            return;
        }
        if (Settings.Mode == null) return;
        if (Bubble is { Until: > 0 } old && now > old.Until) Bubble = null;
        if (Paused(now) || OnBreak) { if (!OnBreak) Bubble = null; lastShift += (long)gap; return; }

        if (IsAway(now, idleSec))
        {
            awayMs = Away ? awayMs + gap : Tracking ? 20_000 : idleSec * 1000;
            Away = true; slackMs = 0;
            if (awayMs >= (Tracking ? 2 : 5) * Min && SitMs > 0)
            {
                if (SitMs >= 10 * Min) Thread("break", now);   // got up without being asked
                ResetSitting(now);
            }
            return;
        }
        if (Away) { Away = false; awayMs = 0; lastShift = now; anchors.Clear(); }

        SitMs += gap;
        bool live = Tracking && lastSample is { } s && now - s < 8000;
        if (live)
        {
            var day = Today(now);
            day.TrackedMs += gap;
            if (Tracker.State == "tall")
            {
                double before = Math.Floor(day.TallMs / TallBead);
                day.TallMs += gap;
                if (Math.Floor(day.TallMs / TallBead) > before) Thread("tall", now);
            }
            else
            {
                if (Tracker.Reason is { } why) day.LooseMs[why] = day.LooseMs.GetValueOrDefault(why) + gap;
                if (Tracker.State == "slack") day.SlumpedMs += gap;
            }
            slackMs = Tracker.State switch { "slack" => slackMs + gap, "tall" => 0, _ => slackMs };      // a brief half-recovery doesn't start the count again
        }
        else if (Hidden(now)) Today(now).UnseenMs += gap;

        if (Hushed) { if (Bubble?.Kind != "break") Bubble = null; return; }
        if (SitMs >= dueAt)
        {
            if (Bubble?.Kind != "break")
                Say("break", $"{Math.Round(SitMs / Min)} minutes in one place. Move for {(Settings.BreakSecs <= 60 ? "a minute" : Settings.BreakSecs <= 90 ? "ninety seconds" : $"{Settings.BreakSecs / 60:0} minutes")}?", 0,
                    new("Start", "break:start"), new("In 5 min", "break:snooze"), new("Skip", "break:skip"));
            return;
        }
        if (Bubble != null || !Settings.Nudges) return;
        if (live && slackMs >= Settings.NudgeAfter * 1000 && now - lastNudge >= Settings.NudgeGap * Min)
        {
            lastNudge = now; Today(now).Nudges++;
            Say("nudge", AdviceNow ?? "Grow tall.", now + 12_000, new Choice("Show me how", "fix"));
        }
        else if (live && !stillTold && now - lastShift >= StillAfter)
        {
            stillTold = true;
            Say("still", "Very still for 20 minutes. Shift your weight, any way you like.", now + 9000);
        }
        else if (!CameraOn && !checkedIn && SitMs >= dueAt / 2 && dueAt <= Settings.BreakEvery * Min)
        {
            checkedIn = true;
            Say("check", "Quick check. How are you sitting?", now + 40_000, new("Tall", "check:tall"), new("Just fixed it", "check:fixed"));
        }
    }

    string? AdviceNow => Tracker.Reason is { } r ? Advice.GetValueOrDefault(r) : null;

    public bool Act(string name, long now)
    {
        switch (name)
        {
            case "break:start": OnBreak = true; Bubble = null; break;
            case "break:cancel": OnBreak = false; break;
            case "break:snooze": dueAt = SitMs + 5 * Min; Bubble = null; break;
            case "break:skip": dueAt = SitMs + Settings.BreakEvery * Min; Bubble = null; break;
            case "break:done": OnBreak = false; Thread("break", now); ResetSitting(now); break;
            case "two:done":
                OnBreak = false;
                if (!Today(now).Two) { Today(now).Two = true; Thread("two", now); }
                ResetSitting(now);
                break;
            case "check:tall" or "check:fixed":
                if (Bubble?.Kind == "check") Thread("check", now);
                Bubble = null;
                break;
            case "calibrate" or "setup:later" or "fix": Bubble = null; break;
            case "pause": PausedUntil = now + 60 * Min; Bubble = null; break;
            case "resume": PausedUntil = 0; lastShift = now; break;
            default: return false;
        }
        return true;
    }

    public void Update(Settings s)
    {
        bool interval = s.BreakEvery != Settings.BreakEvery;
        Settings = s;
        if (interval) dueAt = s.BreakEvery * Min;
    }

    /// <summary>A new upright. It replaces the others unless it is for another screen, or a second try at the last one.</summary>
    public void Learn(Baseline b, bool another, long now, bool again = false) =>
        UseSetup(again ? [.. Uprights.SkipLast(1), b] : another ? [.. Uprights.Take(5), b] : [b], now);

    /// <summary>This person's own slouch, measured against the first upright.</summary>
    public void LearnSlouch(Baseline fitted, long now) => UseSetup([fitted, .. Uprights.Skip(1)], now);

    /// <summary>The desk setup has changed: carry on with the uprights learned there, if any.</summary>
    public void UseSetup(IEnumerable<Baseline> uprights, long now)
    {
        Uprights = [.. uprights.Where(b => b.Engine == Posture.Engine)];
        Tracker.Reset(); anchors.Clear(); moved = 0; live = null; lastShift = now; slackMs = 0;
        if (Bubble?.Kind == "setup" && Uprights.Count > 0) Bubble = null;
    }

    public void AskForSetup(long now) => Say("setup", "New desk setup. Show me your upright here?", now + 60_000, new("Show Tallfred", "calibrate"), new("Later", "setup:later"));

    public View View(long now)
    {
        double tension = 1, loosen = Math.Clamp(1 - 0.72 * (SitMs / (Settings.BreakEvery * Min)), 0.28, 1);
        string status; Live? sits = null;
        if (Settings.Mode == null) status = "new";
        else if (Paused(now)) status = "paused";
        else if (Away) status = "away";
        else if (CameraOn && Sensor != "ok") { status = Sensor is "starting" or "off" ? "starting" : "sensor"; tension = loosen; }
        else if (CameraOn && Uprights.Count == 0) status = "uncalibrated";
        else if (Hidden(now)) { status = "unseen"; tension = loosen; }
        else if (Tracking) { status = Tracker.State; tension = Tracker.Tension; sits = live; }
        else { status = "timer"; tension = loosen; }
        return new View
        {
            Status = status, Tension = tension, Side = Tracking ? Tracker.Side : 0.4, Advice = AdviceNow, Reason = Tracker.Reason, Live = sits, Sensor = Sensor,
            NextBreakMs = Math.Max(0, dueAt - SitMs), PausedMs = Math.Max(0, PausedUntil - now), Bubble = Bubble, OnBreak = OnBreak,
            HasBaseline = Uprights.Count > 0, Screens = Screens, Uprights = Uprights.Count, Partial = Uprights.Count(u => !u.Shoulders), Fitted = Uprights.Count > 0 && Uprights[0].Fit != null, Settings = Settings, Desk = Desk, Today = Today(now),
        };
    }

    public List<Day> Week(long now)
    {
        var noon = Local(now).Date;
        return [.. Enumerable.Range(0, 7).Select(i =>
        {
            var k = KeyOf(noon.AddDays(i - 6));
            var d = Days.GetValueOrDefault(k) ?? new Day();
            return new Day { Key = k, Beads = d.Beads, TallMs = d.TallMs, TrackedMs = d.TrackedMs, Shifts = d.Shifts, Two = d.Two };
        })];
    }
}
