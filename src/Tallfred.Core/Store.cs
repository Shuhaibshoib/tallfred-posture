using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tallfred;

public sealed class SavedState
{
    public Settings Settings { get; set; } = new();
    /// <summary>From before Tallfred knew about desk setups. Read once, then kept under Setups.</summary>
    public Baseline? Baseline { get; set; }
    /// <summary>Uprights for each combination of camera and screens, one per screen looked at.</summary>
    public Dictionary<string, List<Baseline>> Setups { get; set; } = [];
    public Dictionary<string, Day> Days { get; set; } = [];
    public Dictionary<string, bool> Desk { get; set; } = [];
    public Spot? Anchor { get; set; }
}
public sealed record Spot(double X, double Y);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SavedState))]
[JsonSerializable(typeof(ToWindow))]
[JsonSerializable(typeof(ToHost))]
[JsonSerializable(typeof(LetterFile))]
public sealed partial class Json : JsonSerializerContext;

/// <summary>One small JSON file in the user's profile. Written to a temp file first.</summary>
public sealed class Store(string dir)
{
    readonly string file = Path.Combine(dir, "tallfred.json");

    public SavedState Load()
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(file), Json.Default.SavedState) ?? new(); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (Exception)
        {
            try { File.Copy(file, file + ".broken", true); } catch (IOException) { /* nothing to keep */ }
            return new();
        }
    }

    public void Save(SavedState s)
    {
        foreach (var k in s.Days.Keys.Order().SkipLast(120).ToList()) s.Days.Remove(k);
        Directory.CreateDirectory(dir);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(s, Json.Default.SavedState));
        File.Move(file + ".tmp", file, true);
    }
}
