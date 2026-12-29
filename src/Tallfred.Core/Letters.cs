using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;

namespace Tallfred;

public sealed class LetterFile
{
    public int Em { get; set; }
    public Dictionary<string, Glyph> Glyphs { get; set; } = [];
    public sealed class Glyph
    {
        public string O { get; set; } = "";      // outline steps, e.g. M1L1Q3Z0
        public int[] W { get; set; } = [];       // advance at width 50, 100, 150
        public int[][] P { get; set; } = [];     // points at the same three widths
    }
}

/// <summary>
/// The big word is drawn from outlines, not a font: Windows can't slide a variable font's width
/// smoothly, and the word has to squash as you do. t is 1 for tall and narrow, 0 for squat and wide.
/// </summary>
public static class Letters
{
    static readonly Lazy<LetterFile> file = new(() =>
        JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "letters.json")), Json.Default.LetterFile)!);

    static (int lo, float u) At(double t) { double s = (1 - Math.Clamp(t, 0, 1)) * 2; int lo = s >= 1 ? 1 : 0; return (lo, (float)(s - lo)); }
    static float Mix(int[] v, int lo, float u) => v[lo] + (v[lo + 1] - v[lo]) * u;

    /// <summary>Width of the text for a font size of 1.</summary>
    public static float Width(string text, double t)
    {
        var (lo, u) = At(t);
        return text.Sum(c => file.Value.Glyphs.TryGetValue(c.ToString(), out var g) ? Mix(g.W, lo, u) : 0) / file.Value.Em;
    }

    public static void Draw(Graphics g, string text, double t, float size, float x, float baseline, Color color)
    {
        var (lo, u) = At(t);
        float k = size / file.Value.Em;
        using var path = new GraphicsPath(FillMode.Winding);
        foreach (char c in text)
        {
            if (!file.Value.Glyphs.TryGetValue(c.ToString(), out var gl)) continue;
            int[] a = gl.P[lo], b = gl.P[lo + 1]; int i = 0;
            PointF Next() { var q = new PointF(x + (a[i] + (b[i] - a[i]) * u) * k, baseline - (a[i + 1] + (b[i + 1] - a[i + 1]) * u) * k); i += 2; return q; }
            PointF at = default, start = default;
            for (int s = 0; s < gl.O.Length;)
            {
                char op = gl.O[s++]; int n = 0; while (s < gl.O.Length && char.IsDigit(gl.O[s])) n = n * 10 + gl.O[s++] - '0';
                switch (op)
                {
                    case 'M': at = start = Next(); path.StartFigure(); break;
                    case 'L': { var q = Next(); path.AddLine(at, q); at = q; break; }
                    case 'Q':     // TrueType runs of off-curve points, with the on-curve points implied halfway
                        var off = Next();
                        for (int j = 1; j < n; j++)
                        {
                            var q = Next(); var end = j == n - 1 ? q : new PointF((off.X + q.X) / 2, (off.Y + q.Y) / 2);
                            path.AddBezier(at, new(at.X + (off.X - at.X) * 2 / 3, at.Y + (off.Y - at.Y) * 2 / 3), new(end.X + (off.X - end.X) * 2 / 3, end.Y + (off.Y - end.Y) * 2 / 3), end);
                            at = end; off = q;
                        }
                        break;
                    case 'Z': path.CloseFigure(); at = start; break;
                }
            }
            x += Mix(gl.W, lo, u) * k;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var brush = new SolidBrush(color); g.FillPath(brush, path);
    }
}
