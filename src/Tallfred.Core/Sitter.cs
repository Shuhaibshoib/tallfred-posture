using System.Drawing;

namespace Tallfred;

/// <summary>
/// How someone sits right now, against their own upright. 0 is upright and 1 plainly slumped.
/// Side and Turn have a direction: positive is towards the person's own left. Turn is in degrees.
/// </summary>
public readonly record struct Live(float Neck, float Forward, float Close, float Drop, float Side, float Turn)
{
    /// <summary>Whether two readings differ by more than the camera's own shake.</summary>
    public bool Near(Live o) => Math.Abs(Neck - o.Neck) < 0.13f && Math.Abs(Forward - o.Forward) < 0.13f && Math.Abs(Close - o.Close) < 0.13f && Math.Abs(Drop - o.Drop) < 0.13f && Math.Abs(Side - o.Side) < 0.17f && Math.Abs(Turn - o.Turn) < 10;
    public static Live Mix(Live a, Live b, float t) => new(a.Neck + (b.Neck - a.Neck) * t, a.Forward + (b.Forward - a.Forward) * t, a.Close + (b.Close - a.Close) * t, a.Drop + (b.Drop - a.Drop) * t, a.Side + (b.Side - a.Side) * t, a.Turn + (b.Turn - a.Turn) * t);
}

/// <summary>A 3D person on a chair who mirrors how you sit. Still while you are still.</summary>
public sealed class Sitter : IDisposable
{
    readonly Stage3 stage = new() { Sharp = 520 };         // it can move all day, so it is drawn a little more plainly than the guides
    BodyPose now = BodyPose.Rest, goal = BodyPose.Rest; Live shown; bool any;
    float worry, worryGoal, happy; Zone[] where = [];
    /// <summary>Nobody in the chair.</summary>
    public bool Gone { get; private set; }
    /// <summary>Animations are off in Windows: change pose without moving through the space between.</summary>
    public bool Calm;
    public Palette Look = Palette.Light;
    public Settings? Person;
    public Shot Shot = new(-36, 9, 1.56f, 0, 0.63f, 0.10f);

    /* Each sign of a slouch moves the body towards the pose its guide starts from. */
    static BodyPose Wrong(string id) => Guides.For(id)!.Steps[0].Pose;
    static readonly Zone[] LowRight = [new(Joint.SideR, 0.2f), new(Joint.ShoulderR, 0.12f)], LowLeft = [new(Joint.SideL, 0.2f), new(Joint.ShoulderL, 0.12f)];
    static readonly BodyPose Neck = Wrong("neck"), Forward = Wrong("forward"), Close = Wrong("close"), Drop = Wrong("drop");

    public static BodyPose Pose(Live l)
    {
        var p = BodyPose.Rest;
        // Signs overlap, since a slide also drops the head. The strongest shows in full and the rest in part.
        float most = Math.Max(Math.Max(l.Neck, l.Forward), Math.Max(l.Close, l.Drop));
        bool led = false;
        foreach (var (k, to) in new[] { (l.Drop, Drop), (l.Close, Close), (l.Neck, Neck), (l.Forward, Forward) })
        {
            if (k <= 0) continue;
            bool leads = k >= most && !led; led |= leads; p = BodyPose.Add(p, BodyPose.Sit, to, Math.Min(k, 1.1f) * (leads ? 1 : 0.25f));
        }
        // As in a mirror: their left is on the left of the picture, which is the figure's right.
        float s = -Math.Clamp(l.Side, -1.3f, 1.3f);
        return p with { X = p.X + 0.03f * s, Roll = 7 * s, Side = 24 * s, Tip = p.Tip - 6 * s, Turn = -Math.Clamp(l.Turn, -70, 70) };
    }

    /// <summary>Takes in what is known now. True if there is something to animate.</summary>
    public bool Set(View v)
    {
        bool gone = v.Status == "away"; float slack = (float)(1 - v.Tension);
        Live l = v.Status switch
        {
            "tall" or "slipping" or "slack" => v.Live ?? default,
            "paused" => new(0.75f, 0, 0, 0.3f, 0, 0),                       // dozing
            "timer" or "unseen" => new(slack * 0.5f, 0, 0, slack, 0, 0),    // no camera to go by, so it tires as you sit
            _ => default,
        };
        worryGoal = v.Status is "slipping" or "slack" ? Math.Clamp(slack * 1.15f, 0, 0.9f) : 0;
        if (worryGoal > 0) where = v.Reason == "lean" ? l.Side > 0 ? LowRight : LowLeft : Guides.For(v.Reason)?.Zones ?? [];
        return Move(l, gone);
    }

    /// <summary>Before an upright is known: just which way the head and shoulders point.</summary>
    public bool Set(Features? f) => Move(f == null ? default : new(0, 0, 0, 0, (float)Math.Clamp(f.Slope / 20, -1, 1), (float)(f.Yaw * 55)), f == null);

    bool Move(Live l, bool gone)
    {
        bool same = any && gone == Gone && l.Near(shown);
        Gone = gone;
        if (!same) { any = true; shown = l; goal = Pose(l); }
        return !same || Math.Abs(worry - worryGoal) > 0.03f;
    }

    public void Cheer() => happy = 1;

    /// <summary>Moves towards the pose. False once it has arrived, so the caller can stop drawing.</summary>
    public bool Advance(double dt)
    {
        dt = Math.Min(dt, 0.1); float a = Calm ? 1 : (float)(1 - Math.Exp(-dt * 7));
        now = BodyPose.Mix(now, goal, a); worry += (worryGoal - worry) * a; happy = Math.Max(0, happy - (float)dt * 0.7f);
        if (BodyPose.Apart(now, goal) > 0.004f || Math.Abs(worry - worryGoal) > 0.01f || happy > 0) return true;
        now = goal; worry = worryGoal; return false;
    }

    public void Draw(Graphics g, float w, float h)
    {
        stage.Look = Look; stage.Person = Person;
        stage.Draw(g, w, h, now, Shot, where, worry, happy > 0 ? happy * (1 - worry) * 0.5f : 0, Gone);
    }
    /// <summary>Where the head was last drawn, and about how wide it is.</summary>
    public (PointF At, float Size) Head(float w, float h) => stage.HeadAt(w, h);

    public void Dispose() => stage.Dispose();
}
