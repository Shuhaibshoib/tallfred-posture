namespace Tallfred;

/// <summary>
/// Furniture heights worth trying first for someone's height. The fractions sit in the middle of what
/// several published desk guides give for the same height (see the README); people's proportions differ.
/// </summary>
public static class Fit
{
    public readonly record struct Range(string Name, double Low, double High);

    public static Range[] For(double cm) =>
    [
        Around("Seat of the chair", cm * 0.25 + 1.5, 2), Around("Desk or keyboard, sitting", cm * 0.39, 3), Around("Top of the screen, sitting", cm * 0.70, 3),
        Around("Desk or keyboard, standing", cm * 0.61, 3), Around("Top of the screen, standing", cm * 0.94, 3),
    ];
    static Range Around(string name, double cm, double give) => new(name, Math.Round(cm - give), Math.Round(cm + give));

    public static string Say(Range r, bool inches) => inches ? $"{r.Low / 2.54:0} to {r.High / 2.54:0} in" : $"{r.Low:0} to {r.High:0} cm";
    public static string Tall(double cm, bool inches) { int i = (int)Math.Round(cm / 2.54); return inches ? $"{i / 12} ft {i % 12} in" : $"{cm:0} cm"; }
}
