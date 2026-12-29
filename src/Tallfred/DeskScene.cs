namespace Tallfred;

public sealed record DeskItem(string Id, string Name, string How);

/// <summary>What is right and wrong on the desk page. Ticking an item puts it right with a small bounce.</summary>
sealed class DeskScene
{
    public static readonly DeskItem[] Items =
    [
        new("height", "Top of the screen at eye level, or just below", "Laptop? Raise it on a stand or some books and plug in a separate keyboard."),
        new("distance", "Screen an arm’s length away", "50 to 100 cm from your eyes. If text looks small, enlarge the text instead of leaning in."),
        new("centre", "Main screen straight ahead", "Two screens used equally? Sit facing the join between them."),
        new("elbows", "Elbows close, shoulders loose", "Bring the keyboard and mouse near enough that you never reach."),
        new("back", "Back against the chair", "Hips all the way back, lower back supported."),
        new("feet", "Feet flat", "On the floor. If they dangle, lower the chair or use a footrest."),
    ];

    readonly Dictionary<string, (double V, double Vel, double Goal)> s = [];
    public bool Calm;

    public DeskScene(Dictionary<string, bool> state) { foreach (var i in Items) { double v = state.GetValueOrDefault(i.Id) ? 1 : 0; s[i.Id] = (v, 0, v); } }
    public void Set(string id, bool on) => s[id] = s[id] with { Goal = on ? 1 : 0 };

    public bool Step(double dt)
    {
        dt = Math.Min(dt, 0.03); bool busy = false;
        foreach (var k in s.Keys.ToList())
        {
            var (v, vel, goal) = s[k];
            if (Calm) { s[k] = (goal, 0, goal); continue; }
            vel += ((goal - v) * 160 - vel * 14) * dt; v += vel * dt;
            if (Math.Abs(goal - v) + Math.Abs(vel) > 0.004) busy = true; else (v, vel) = (goal, 0);
            s[k] = (v, vel, goal);
        }
        return busy;
    }

    public DeskState State { get { float V(string id) => (float)s[id].V; return new(V("height"), V("distance"), V("centre"), V("elbows"), V("back"), V("feet")); } }
}
