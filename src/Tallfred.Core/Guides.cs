using System.Numerics;
using static Tallfred.BodyPose;

namespace Tallfred;

/// <summary>One thing to do: what to say, how long it takes to get there, how long to stay, and where the body ends up.</summary>
public sealed record Step(string Cue, double Go, double Stay, BodyPose Pose, params Joint[] Arrows);
/// <summary>Where the camera stands: degrees round the figure, metres of height in view, and what it looks at.</summary>
public sealed record Shot(float Yaw, float Pitch, float Tall, float X, float Y, float Z);
public sealed record Zone(Joint At, float Reach);
public enum Room { Open, Stool, Chair, Desk }

/// <summary>A movement or a correction, shown by the 3D figure one step at a time and then repeated.</summary>
public sealed record Guide(string Id, string Name, int Secs, string Area, string How, string Why, Shot Shot, Room Room, Zone[] Zones, Step[] Steps)
{
    /// <summary>A correction: starts wrong and ends right.</summary>
    public bool Fix => Area == "fix";
    public bool Band => Id == "two";
    /// <summary>A line up from the shoulder that the ear should meet.</summary>
    public bool Plumb => Id is "chin" or "neck" or "forward";
    public double Lap { get; } = Steps.Sum(s => s.Go + s.Stay);

    public readonly record struct Moment(BodyPose Pose, int Step, double Went, double Left);

    /// <summary>What the figure is doing after some seconds. Still: jump from pose to pose, for people who turn animations off.</summary>
    public Moment At(double t, bool still = false)
    {
        t %= Lap;
        for (int i = 0; ; i++)
        {
            var s = Steps[i];
            if (t < s.Go + s.Stay || i == Steps.Length - 1)
            {
                double u = s.Go <= 0 || still ? 1 : Math.Clamp(t / s.Go, 0, 1);
                return new(Mix(Steps[(i + Steps.Length - 1) % Steps.Length].Pose, s.Pose, (float)(u * u * (3 - 2 * u))), i, u, Math.Max(0, s.Go + s.Stay - t));
            }
            t -= s.Go + s.Stay;
        }
    }
    /// <summary>Seconds at which a step has arrived.</summary>
    public double Arrive(int step) => Steps.Take(step).Sum(s => s.Go + s.Stay) + Steps[step].Go;
}

public static class Guides
{
    static readonly ArmPose Hang = Stand.L, Desk = Sit.L;
    static BodyPose Tall => Stand;
    static readonly BodyPose Seat = Sit;

    static readonly Shot Whole = new(24, 7, 2.56f, 0, 1.04f, 0), Bust = new(18, 6, 1.02f, 0, 1.36f, 0), Desk3 = new(-94, 8, 1.62f, 0, 0.70f, 0.28f);

    public static readonly Guide[] Moves =
    [
        new("reach", "Stand and reach", 30, "whole", "Stand up. Reach both hands to the ceiling as you breathe in, then let them float down.",
            "Breaks up the sitting, which is the whole point.", Whole, Room.Open, [new(Joint.ShoulderL, 0.17f), new(Joint.ShoulderR, 0.17f), new(Joint.SideL, 0.15f), new(Joint.SideR, 0.15f)],
            [
                new("Stand tall, arms by your sides", 0, 1.2, Tall),
                new("Breathe in and reach up", 2.6, 1.4, Tall with { Y = 0.935f, Nod = -8, L = new(168, 24, 10, Grip: 0.02f), R = new(168, 24, 10, Grip: 0.02f) }, Joint.HandL, Joint.HandR),
                new("Breathe out and float down", 2.8, 0.4, Tall, Joint.HandL, Joint.HandR),
            ]),
        new("march", "March on the spot", 30, "whole", "Lift one knee at a time to a comfortable height. Let the opposite arm swing forward.",
            "Gets blood moving through legs that have been folded up.", Whole with { Yaw = 38 }, Room.Open, [new(Joint.KneeL, 0.22f), new(Joint.KneeR, 0.22f)],
            [
                new("Lift your left knee", 0.65, 0.12, Tall with { L = new(24, -90, 46), R = new(34, 90, 62), FootL = new(0.10f, 0.33f, 0.20f, -12) }, Joint.KneeL),
                new("And down", 0.5, 0.05, Tall),
                new("Lift your right knee", 0.65, 0.12, Tall with { R = new(24, -90, 46), L = new(34, 90, 62), FootR = new(0.10f, 0.33f, 0.20f, -12) }, Joint.KneeR),
                new("And down", 0.5, 0.05, Tall),
            ]),
        new("sitstand", "Sit and stand", 30, "whole", "Push your hips back and lower yourself until you just touch the chair, then stand up through your heels.",
            "Wakes the hips and thighs that hold you up in the chair.", new(-58, 8, 2.35f, 0, 0.92f, 0.02f), Room.Chair, [new(Joint.KneeL, 0.28f), new(Joint.KneeR, 0.28f), new(Joint.Pelvis, 0.19f)],
            [
                new("Stand in front of the chair", 0, 1, Tall with { FootL = new(0.13f, 0, 0.30f), FootR = new(0.13f, 0, 0.30f), Z = 0.28f }),
                new("Hips back, and lower slowly", 2.6, 0.7, new BodyPose { Y = 0.56f, Z = -0.06f, Tilt = 32, Bend = 4, L = new(94, 84, 8), R = new(94, 84, 8), FootL = new(0.13f, 0, 0.30f), FootR = new(0.13f, 0, 0.30f) }, Joint.Pelvis),
                new("Press through your heels to stand", 1.9, 0.6, Tall with { FootL = new(0.13f, 0, 0.30f), FootR = new(0.13f, 0, 0.30f), Z = 0.28f }, Joint.Pelvis),
            ]),
        new("rolls", "Shoulder rolls", 30, "upper", "Lift both shoulders towards your ears, roll them back, and let them drop.",
            "Lets go of the lift you hold while typing.", Bust with { Yaw = -48, Tall = 1.12f, Y = 1.33f }, Room.Open, [new(Joint.ShoulderL, 0.17f), new(Joint.ShoulderR, 0.17f), new(Joint.Neck, 0.09f)],
            [
                new("Lift your shoulders to your ears", 1.1, 0.35, Tall.Arms(Hang with { Shrug = 1, Back = -0.35f }), Joint.ShoulderL, Joint.ShoulderR),
                new("Roll them back", 0.9, 0.2, Tall.Arms(Hang with { Shrug = 0.55f, Back = 1 }), Joint.ShoulderL, Joint.ShoulderR),
                new("Let them drop", 0.9, 0.7, Tall.Arms(Hang with { Shrug = -0.12f }), Joint.ShoulderL, Joint.ShoulderR),
            ]),
        new("chin", "Chin glide", 30, "upper", "Look straight ahead. Glide your head straight back, as if making a double chin. Hold, then release.",
            "The opposite of peering at a screen.", new(-90, 2, 0.86f, 0, 1.47f, 0.03f), Room.Open, [new(Joint.Neck, 0.13f)],
            [
                new("Let your head rest", 1.4, 0.9, Tall with { Glide = 0.058f, Neck = 16, Nod = -3 }),
                new("Glide straight back, eyes level", 1.6, 0, Tall with { Glide = -0.014f, Neck = -4, Nod = 4 }, Joint.Head),
                new("Hold your double chin", 0, 3, Tall with { Glide = -0.014f, Neck = -4, Nod = 4 }),
            ]),
        new("look", "Look around", 30, "upper", "Turn your head slowly to one side as far as is comfortable, pause, then the other. Keep your shoulders still.",
            "Uses the range a fixed screen never asks for.", Bust with { Yaw = 0, Pitch = 16, Tall = 1.0f, Y = 1.40f }, Room.Open, [new(Joint.Neck, 0.12f)],
            [
                new("Turn slowly to your left", 1.9, 0, Tall with { Turn = 62 }, Joint.Nose), new("Pause there", 0, 1.4, Tall with { Turn = 62 }),
                new("Back to the middle", 1.3, 0.3, Tall, Joint.Nose),
                new("Turn slowly to your right", 1.9, 0, Tall with { Turn = -62 }, Joint.Nose), new("Pause there", 0, 1.4, Tall with { Turn = -62 }),
                new("Back to the middle", 1.3, 0.3, Tall, Joint.Nose),
            ]),
        new("squeeze", "Blade squeeze", 30, "upper", "Elbows bent at your sides. Draw your shoulder blades together, hold for three, release.",
            "Works the upper back that rounds over a keyboard.", new(152, 10, 1.14f, 0, 1.24f, 0), Room.Open, [new(Joint.BladeL, 0.125f), new(Joint.BladeR, 0.125f)],
            [
                new("Elbows bent, by your sides", 1.4, 0.8, Tall.Arms(new(14, 70, 92, Back: -0.5f, Palm: 0, Grip: 0.3f)) with { Hunch = 6 }),
                new("Draw your shoulder blades together", 1.3, 0, Tall.Arms(new(20, -52, 98, Back: 1.25f, Palm: 0, Grip: 0.3f)) with { Hunch = -5 }, Joint.BladeL, Joint.BladeR),
                new("Hold the squeeze", 0, 3, Tall.Arms(new(20, -52, 98, Back: 1.25f, Palm: 0, Grip: 0.3f)) with { Hunch = -5 }),
            ]),
        new("side", "Side bend", 30, "upper", "One arm overhead, lean gently away from it as you breathe out. Come back, change sides.",
            "Opens the ribs and the side of the lower back.", Whole with { Yaw = 0 }, Room.Open, [new(Joint.SideL, 0.19f), new(Joint.SideR, 0.19f)],
            Both(
                new("Right arm up, breathe in", 1.5, 0.2, Tall with { R = new(166, 8, 14, Grip: 0.03f) }, Joint.HandR),
                new("Lean to your left, breathe out", 1.7, 2, Tall with { X = -0.035f, Roll = 3, Side = 25, Tip = 4, R = new(170, 6, 20, Grip: 0.03f), L = new(37, 14, 10) }, Joint.HandR),
                new("Come back to the middle", 1.3, 0, Tall with { R = new(166, 8, 14, Grip: 0.03f) }, Joint.HandR),
                new("Lower your arm", 1.2, 0.2, Tall))),
    ];

    public static readonly Guide Two = new("two", "Daily two", 120, "two",
        "Stand on an elastic band, one end in each hand. Raise both arms out to shoulder height, elbows soft, then lower slowly. Stop when your shoulders tire.",
        "In a trial of 198 office workers, two minutes a day of this eased neck and shoulder pain over ten weeks. No band? Two water bottles will do.",
        Whole with { Yaw = 14 }, Room.Open, [new(Joint.ShoulderL, 0.15f), new(Joint.ShoulderR, 0.15f)],
        [
            new("Raise your arms to shoulder height", 1.7, 0.3, Tall.Arms(new(86, 24, 12, Palm: 0, Grip: 0.36f)), Joint.HandL, Joint.HandR),
            new("Lower them slowly", 2.4, 0.3, Tall.Arms(new(14, 24, 12, Palm: 0, Grip: 0.36f)), Joint.HandL, Joint.HandR),
        ]);

    /* Corrections, one for each reason Tallfred gives. All happen at a desk. */

    static readonly BodyPose Good = Seat;
    static readonly Zone[] Neck = [new(Joint.Neck, 0.15f), new(Joint.Head, 0.06f)], Low = [new(Joint.SideL, 0.17f), new(Joint.SideR, 0.17f), new(Joint.Back, 0.16f)];

    public static readonly Guide[] Fixes =
    [
        new("neck", "Your head has dropped", 24, "fix", "Float the crown of your head up until your ears are over your shoulders. Then raise what you’re looking at, not your chin.",
            "Looking down makes the back of your neck hold the weight of your head.", new(-92, 6, 1.18f, 0, 0.98f, 0.24f), Room.Desk, Neck,
            [
                new("Head dropped", 1.2, 1.5, Good with { Neck = 36, Glide = 0.045f, Nod = 40, Hunch = 22, Bend = 6 }),
                new("Float your crown up", 2, 0.3, Good with { Neck = 6, Glide = 0.01f, Nod = 6, Hunch = 4 }, Joint.Crown),
                new("Look straight ahead, ears over shoulders", 0.9, 3, Good),
            ]),
        new("forward", "Your head is creeping forward", 24, "fix", "Keep your eyes level and slide your head straight back until your ears are over your shoulders.",
            "The further forward your head sits, the harder your neck has to work.", new(-92, 5, 1.10f, 0, 1.01f, 0.24f), Room.Desk, Neck,
            [
                new("Head pushed forward", 1.2, 1.5, Good with { Neck = 30, Glide = 0.085f, Nod = -4, Hunch = 20, Bend = 4 }),
                new("Slide it straight back, eyes level", 1.9, 0.2, Good with { Glide = -0.012f, Neck = -2, Nod = 3 }, Joint.Head),
                new("Ears over shoulders. Relax into it", 0.8, 3, Good),
            ]),
        new("close", "You’re close to the screen", 24, "fix", "Sit back until the chair holds you. If the text is too small from there, make it bigger instead of leaning in.",
            "Leaning in leaves your back holding you up all day.", Desk3, Room.Desk, Low,
            [
                new("Leaning in", 1.2, 1.5, Good with { Tilt = 26, Bend = 14, Hunch = 14, Neck = 18, Glide = 0.05f, Nod = 2 }),
                new("Bring your hips to the back of the seat", 1.7, 0.3, Good with { Tilt = 10, Bend = 5, Neck = 6, Nod = 1 }, Joint.Head),
                new("Let the chair take your back", 1.3, 3, Good),
            ]),
        new("drop", "You’ve slid down", 26, "fix", "Plant your feet, push your hips to the back of the seat, then grow tall.",
            "Sliding down rounds your lower back and pushes your head forward.", Desk3, Room.Desk, Low,
            [
                new("Slid down in the seat", 1.3, 1.5, Slid),
                new("Plant both feet", 1, 0.4, Slid with { FootL = Good.FootL, FootR = Good.FootR }, Joint.FootR),
                new("Push your hips to the back", 1.6, 0.3, Good with { Tilt = 8, Bend = 18, Hunch = 14, Neck = 12, Glide = 0.03f, Nod = 6 }, Joint.Pelvis),
                new("Now grow tall", 1.4, 3, Good, Joint.Crown),
            ]),
        new("lean", "You’re leaning to one side", 24, "fix", "Put the same weight on both hips and let your shoulders settle level.",
            "Leaning on one elbow loads one side of your back and lifts one shoulder.", new(10, 6, 1.62f, 0, 0.70f, 0.05f), Room.Chair, [new(Joint.SideR, 0.2f), new(Joint.ShoulderR, 0.12f)],
            [
                new("Leaning on one side", 1.2, 1.5, Rest with { X = -0.03f, Roll = -8, Side = -26, Tip = 10, R = Rest.R with { Shrug = 0.7f }, L = Rest.L with { Shrug = -0.1f } }),
                new("Same weight on both hips", 1.5, 0.3, Rest with { Side = -9, Tip = 3, R = Rest.R with { Shrug = 0.4f } }, Joint.Crown),
                new("Let your shoulders drop level", 1.2, 3, Rest),
            ]),
    ];

    static BodyPose Slid => Good with { Z = 0.13f, Y = 0.505f, Tilt = -30, Bend = 38, Hunch = 26, Neck = 26, Glide = 0.05f, Nod = 4, FootL = new(0.11f, 0, 0.62f, 12), FootR = new(0.11f, 0, 0.62f, 12) };

    /// <summary>The same movement to one side, then the other.</summary>
    static Step[] Both(params Step[] one) => [.. one, .. one.Select(s => new Step(s.Cue.Replace("Right", "@").Replace("left", "right").Replace("@", "Left"), s.Go, s.Stay, s.Pose.Mirror(), [.. s.Arrows.Select(j => j == Joint.HandR ? Joint.HandL : j)]))];

    public static Guide? For(string? reason) => Fixes.FirstOrDefault(g => g.Id == reason);

    /* The same movements for someone who stays in the chair: wheelchair users, a quiet office, a bad knee. */

    static readonly Dictionary<string, (string Name, string How, string First)> InChair = new()
    {
        ["reach"] = ("Sit tall and reach", "Sit tall. Reach both hands to the ceiling as you breathe in, then let them float down.", "Sit tall, hands in your lap"),
        ["march"] = ("Seated march", "Sit tall and lift one knee at a time. If your legs don’t lift, swing your arms as if marching.", ""),
        ["two"] = ("Daily two", "Sit on an elastic band, one end in each hand. Raise both arms out to shoulder height, elbows soft, then lower slowly. Stop when your shoulders tire.", ""),
    };

    static Guide Seated(Guide g)
    {
        BodyPose Chair(BodyPose p)
        {
            bool idle = p.L.Raise < 15 && p.R.Raise < 15 && p.L.Bend < 20 && p.R.Bend < 20 || g.Id == "march";
            FootPose Foot(FootPose f) => f.Up > 0.1f ? new(0.11f, 0.16f, 0.40f, -8) : Sit.FootL;
            return p with { X = 0, Y = Sit.Y, Z = 0, Tilt = 0, Roll = 0, FootL = Foot(p.FootL), FootR = Foot(p.FootR), Keys = idle ? 1 : 0, Reach = Rest.Reach, High = Rest.High };
        }
        var t = InChair.GetValueOrDefault(g.Id); bool whole = g.Shot.Tall > 2;
        return g with
        {
            Name = t.Name ?? g.Name, How = t.How ?? g.How, Why = g.Id == "reach" ? "Changes your position without leaving the chair." : g.Why, Room = g.Id == "squeeze" ? Room.Stool : Room.Chair,        // the back of a chair would hide the shoulder blades
            Shot = g.Shot with { Y = whole ? 0.86f : g.Shot.Y - 0.405f, Tall = whole ? 2.2f : g.Shot.Tall },
            Steps = [.. g.Steps.Select((s, i) => s with { Pose = Chair(s.Pose), Cue = i == 0 && !string.IsNullOrEmpty(t.First) ? t.First : s.Cue })],
        };
    }
    static readonly Guide[] SeatedMoves = [.. Moves.Where(m => m.Id != "sitstand").Select(Seated)];
    static readonly Guide SeatedTwo = Seated(Two);

    public static Guide[] MovesFor(bool seated) => seated ? SeatedMoves : Moves;
    public static Guide TwoFor(bool seated) => seated ? SeatedTwo : Two;

    /// <summary>Thirty seconds a move. The big reach first, then an upper-body one, then the rest in turn.</summary>
    public static Guide[] Break(int n, double secs = 90, bool seated = false)
    {
        var all = MovesFor(seated); var upper = all.Where(m => m.Area == "upper").ToArray(); var legs = all.Where(m => m.Area == "whole" && m.Id != "reach").ToArray();
        IEnumerable<Guide> order = [all[0], upper[n % upper.Length], n % 2 == 1 ? upper[(n + 2) % upper.Length] : legs[n / 2 % legs.Length], .. Enumerable.Range(0, all.Length).Select(i => all[(n + i) % all.Length])];
        return [.. order.Distinct().Take(Math.Clamp((int)Math.Round(secs / 30), 1, all.Length))];
    }
}
