using System.Drawing;

namespace Tallfred;

public sealed record Palette(Color Sky, Color Floor, Color Card, Color Ink, Color Muted, Color Line, Color Gold, Color GoldDeep, Color GoldPale, Color Cobalt, Color CobaltDeep,
    Color Coral, Color String, Color Hoof, Color Tall, Color Break, Color Two, Color Check, Color Action, Color OnAction)
{
    static Color C(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
    public static readonly Color InkFixed = C(0x1B2142);
    public static readonly Palette Light = new(C(0xDCE6EE), C(0xC6D5E1), C(0xEAF1F6), C(0x1B2142), C(0x4C5779), C(0xA9BCCB), C(0xF2B01E), C(0xD9930A), C(0xFFE2A0), C(0x2F55E0), C(0x1F3BA6),
        C(0xE2553F), C(0x1B2142), C(0x1B2142), C(0xE0A100), C(0x2F55E0), C(0xE2553F), C(0x1E9E7A), C(0x2F55E0), C(0xFFFFFF));
    public static readonly Palette Dark = new(C(0x1A2142), C(0x131935), C(0x252D55), C(0xE9EEF8), C(0xA9B4D2), C(0x46507F), C(0xF2B01E), C(0xD9930A), C(0xFFE2A0), C(0x4668EE), C(0x2D49BE),
        C(0xE8604A), C(0x8F9BC4), C(0x8F9BC4), C(0xC98F00), C(0x5B7CFF), C(0xD8406C), C(0x1DB28C), C(0xF2B01E), C(0x1B2142));

    public Color Bead(string type) => type switch { "tall" => Tall, "break" => Break, "two" => Two, _ => Check };
}

public sealed record BeadKind(string Id, string Name, string One, string Many)
{
    public static readonly BeadKind[] All =
    [
        new("tall", "Tall time", "tall stretch", "tall stretches"), new("break", "Breaks", "break", "breaks"),
        new("check", "Check-ins", "check-in", "check-ins"), new("two", "Daily two", "daily two", "daily twos"),
    ];
    public static string Summary(IReadOnlyCollection<Bead> beads)
    {
        var parts = All.Select(k => (k, n: beads.Count(b => b.Type == k.Id))).Where(x => x.n > 0).Select(x => $"{x.n} {(x.n == 1 ? x.k.One : x.k.Many)}");
        var s = string.Join(", ", parts);
        return s == "" ? "no beads yet" : s;
    }
}
