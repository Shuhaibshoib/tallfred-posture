using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.ML.OnnxRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace Tallfred;

/// <summary>A source of 192 by 192 pictures, letterboxed, three ints per pixel.</summary>
interface IFrames : IAsyncDisposable { bool Next(int[] rgb); string Id { get; } }

sealed class CameraTrouble(string state) : Exception(state) { public string State => Message; }

/// <summary>
/// Looks at the camera now and then and reports seven points. A frame is shrunk straight into the
/// model's input, which the next frame overwrites. Nothing is kept, shown or sent.
/// </summary>
sealed class Watcher : IDisposable
{
    public const int Side = 192;
    readonly CancellationTokenSource stop = new();

    /// <summary>Look often: the window is showing your outline, or Tallfred is learning your upright.</summary>
    public volatile bool Eager;
    /// <summary>Someone is sitting steadily and well, so there is no hurry.</summary>
    public volatile bool Steady;
    /// <summary>A figure is mirroring them, so look a little more often.</summary>
    public volatile bool Mirrored;
    /// <summary>The camera in use, known once it has opened.</summary>
    public volatile string? Camera;

    public Watcher(Func<Task<IFrames>> open, Action<string> status, Action<Point3[]?> sample) => _ = Task.Run(async () =>
    {
        try
        {
            await using var frames = await open();
            Camera = frames.Id;
            using var model = new Model();
            var points = new Point3[Posture.Points];
            bool told = false; int blank = 0;
            while (!stop.IsCancellationRequested)
            {
                if (frames.Next(model.Input))
                {
                    if (!told) { told = true; status("ok"); }
                    blank = 0;
                    model.Run(points);
                    bool someone = Posture.Read(points) != null;
                    sample(someone ? [.. points] : null);
                }
                else if (++blank > 60) throw new CameraTrouble("busy");
                await Task.Delay(blank > 0 ? 100 : Eager ? 150 : Steady ? Mirrored ? 1000 : 2500 : Mirrored ? 300 : 600, stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (CameraTrouble e) { if (!stop.IsCancellationRequested) status(e.State); }
        catch (UnauthorizedAccessException) { status("denied"); }
        catch (Exception e) { Log.Write(e); if (!stop.IsCancellationRequested) status("failed"); }
    });

    public void Dispose() => stop.Cancel();
}

/// <summary>MoveNet Lightning, int8 except its first and last layers. One thread, a few milliseconds.</summary>
sealed class Model : IDisposable
{
    public readonly int[] Input = new int[Watcher.Side * Watcher.Side * 3];
    readonly InferenceSession session;
    readonly OrtValue input;
    readonly RunOptions run = new();

    public Model()
    {
        using var o = new SessionOptions
        {
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            EnableCpuMemArena = false,
        };
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        session = new InferenceSession(Path.Combine(AppContext.BaseDirectory, "Assets", "movenet-lightning-int8.onnx"), o);
        input = OrtValue.CreateTensorValueFromMemory(Input, [1, Watcher.Side, Watcher.Side, 3]);
    }

    public void Run(Point3[] into)
    {
        using var r = session.Run(run, ["input"], [input], ["output_0"]);
        var v = r[0].GetTensorDataAsSpan<float>();              // y, x, score for each point
        for (int i = 0; i < into.Length; i++) into[i] = new(v[i * 3 + 1], v[i * 3], v[i * 3 + 2]);
    }
    public void Dispose() { input.Dispose(); session.Dispose(); run.Dispose(); }
}

/// <summary>Shrinks a frame by averaging blocks of pixels.</summary>
static class Shrink
{
    public static void Nv12(ReadOnlySpan<byte> px, int w, int h, int[] rgb)
    {
        const int N = Watcher.Side;
        Array.Clear(rgb);
        double k = Math.Max(w, h) / (double)N;
        int ow = Math.Min(N, (int)Math.Round(w / k)), oh = Math.Min(N, (int)Math.Round(h / k)), left = (N - ow) / 2, top = (N - oh) / 2;
        int uv = w * h;
        for (int y = 0; y < oh; y++)
        {
            int y0 = (int)(y * k), y1 = Math.Min(h, Math.Max(y0 + 1, (int)((y + 1) * k))), at = ((top + y) * N + left) * 3;
            for (int x = 0; x < ow; x++, at += 3)
            {
                int x0 = (int)(x * k), x1 = Math.Min(w, Math.Max(x0 + 1, (int)((x + 1) * k))), sum = 0;
                for (int j = y0; j < y1; j++) foreach (byte b in px.Slice(j * w + x0, x1 - x0)) sum += b;
                int c = 298 * (sum / ((y1 - y0) * (x1 - x0)) - 16), q = uv + y0 / 2 * w + (x0 & ~1), u = px[q] - 128, v = px[q + 1] - 128;
                rgb[at] = Math.Clamp(c + 409 * v + 128 >> 8, 0, 255);
                rgb[at + 1] = Math.Clamp(c - 100 * u - 208 * v + 128 >> 8, 0, 255);
                rgb[at + 2] = Math.Clamp(c + 516 * u + 128 >> 8, 0, 255);
            }
        }
    }
}

/// <summary>
/// The webcam, opened in shared mode: Tallfred watches alongside a video call instead of blocking it.
/// </summary>
sealed class CameraFrames : IFrames
{
    readonly MediaCapture capture = new();
    MediaFrameReader? reader;
    byte[] buffer = [];
    volatile bool lost;
    public string Id { get; private set; } = "";

    /// <summary>Colour cameras only: Windows Hello's infrared camera sees people as negatives.</summary>
    static async Task<List<(MediaFrameSourceGroup Group, MediaFrameSourceInfo Info)>> Colour() =>
        [.. (await MediaFrameSourceGroup.FindAllAsync()).Select(g => (g, i: g.SourceInfos.Where(i => i.SourceKind == MediaFrameSourceKind.Color && i.DeviceInformation != null)
            .OrderBy(i => i.MediaStreamType == MediaStreamType.VideoPreview ? 0 : 1).FirstOrDefault())).Where(x => x.i != null).Select(x => (x.g, x.i!))
            .OrderBy(x => Rank(x.Item2.DeviceInformation)).ThenBy(x => x.g.SourceInfos.Count)];

    /// <summary>A plugged-in webcam was put where its owner wants it, so it beats the one in the lid. Virtual cameras come last.</summary>
    static int Rank(Windows.Devices.Enumeration.DeviceInformation d) =>
        !d.Id.StartsWith(@"\\?\usb#", StringComparison.OrdinalIgnoreCase) ? 2 : d.EnclosureLocation == null || d.EnclosureLocation.Panel == Windows.Devices.Enumeration.Panel.Unknown ? 0 : 1;

    /// <summary>The camera Tallfred would use now: the chosen one if it is there, else the likeliest.</summary>
    public static async Task<string?> Best(string? id) { var c = await List(); return c.FirstOrDefault(x => x.Id == id)?.Id ?? c.FirstOrDefault()?.Id; }

    public static async Task<List<CameraName>> List() => [.. (await Colour()).DistinctBy(c => c.Info.DeviceInformation.Id).Select(c => new CameraName(c.Info.DeviceInformation.Id, c.Info.DeviceInformation.Name))];

    public static async Task<IFrames> Open(string? id)
    {
        var found = await Colour();
        if (found.Count == 0) throw new CameraTrouble("missing");
        var pick = found.FirstOrDefault(c => c.Info.DeviceInformation.Id == id);
        if (pick.Group == null) pick = found[0];

        var me = new CameraFrames { Id = pick.Info.DeviceInformation.Id };
        try
        {
            await me.capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = pick.Group,
                SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                StreamingCaptureMode = StreamingCaptureMode.Video,
            });
            me.capture.Failed += (_, _) => me.lost = true;
            var source = me.capture.FrameSources[pick.Info.Id];
            me.reader = await me.capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Nv12);
            me.reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            if (await me.reader.StartAsync() != MediaFrameReaderStartStatus.Success) throw new CameraTrouble("busy");
            return me;
        }
        catch (Exception e)
        {
            await me.DisposeAsync();
            throw e is UnauthorizedAccessException or CameraTrouble ? e : new CameraTrouble("busy");
        }
    }

    public bool Next(int[] rgb)
    {
        if (lost) throw new CameraTrouble("busy");
        using var frame = reader!.TryAcquireLatestFrame();
        using var bmp = frame?.VideoMediaFrame?.SoftwareBitmap;
        if (bmp is not { BitmapPixelFormat: BitmapPixelFormat.Nv12 }) return false;
        int size = bmp.PixelWidth * bmp.PixelHeight * 3 / 2;
        if (buffer.Length != size) buffer = new byte[size];
        bmp.CopyToBuffer(buffer.AsBuffer());
        Shrink.Nv12(buffer, bmp.PixelWidth, bmp.PixelHeight, rgb);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (reader != null) { try { await reader.StopAsync(); } catch (Exception) { /* already gone */ } reader.Dispose(); }
        capture.Dispose();
        Array.Clear(buffer);
    }
}

/// <summary>Pictures from disk in place of a camera, for testing: lines of "seconds file" in a text file.</summary>
sealed class FileFrames : IFrames
{
    readonly List<(double Until, byte[] Px, int W, int H)> shots = [];
    public string Id => "pictures";
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    public FileFrames(string list)
    {
        double t = 0; var read = new Dictionary<string, (byte[] Px, int W, int H)>();
        foreach (var line in File.ReadAllLines(list))
        {
            var parts = line.Split(' ', 2); if (parts.Length < 2) continue;
            if (!read.TryGetValue(parts[1], out var p)) { using var bmp = new System.Drawing.Bitmap(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(list))!, parts[1])); read[parts[1]] = p = (Yuv(bmp), bmp.Width, bmp.Height); }
            shots.Add((t += double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), p.Px, p.W, p.H));
        }
    }
    static byte[] Yuv(System.Drawing.Bitmap b)
    {
        int w = b.Width, h = b.Height; var px = new byte[w * h * 3 / 2];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            var c = b.GetPixel(x, y);
            px[y * w + x] = (byte)((66 * c.R + 129 * c.G + 25 * c.B + 128 >> 8) + 16);
            if ((x & 1) == 0 && (y & 1) == 0) { int q = w * h + y / 2 * w + x; px[q] = (byte)((-38 * c.R - 74 * c.G + 112 * c.B + 128 >> 8) + 128); px[q + 1] = (byte)((112 * c.R - 94 * c.G - 18 * c.B + 128 >> 8) + 128); }
        }
        return px;
    }
    public bool Next(int[] rgb)
    {
        double t = clock.Elapsed.TotalSeconds % shots[^1].Until;
        var s = shots.First(x => t < x.Until);
        Shrink.Nv12(s.Px, s.W, s.H, rgb);
        return true;
    }
    public ValueTask DisposeAsync() => default;
}
