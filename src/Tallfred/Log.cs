namespace Tallfred;

/// <summary>A short diary in the data folder: starts, stops, camera changes and errors. Never pictures or positions.</summary>
static class Log
{
    const int Max = 64 * 1024;
    static readonly object gate = new();
    static string? last;

    public static void Write(string line)
    {
        lock (gate)
        {
            if (line == last) return;           // the camera can stay busy for hours
            last = line;
            try
            {
                var file = new FileInfo(Path.Combine(Program.DataDir, "tallfred.log"));
                file.Directory!.Create();
                if (file.Exists && file.Length > Max) file.MoveTo(file.FullName + ".old", true);
                File.AppendAllText(Path.Combine(Program.DataDir, "tallfred.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* nowhere to say so */ }
        }
    }
    public static void Write(Exception e) => Write("error " + e);
}
