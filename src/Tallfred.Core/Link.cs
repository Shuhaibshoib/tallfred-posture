using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Tallfred;

/* The desktop Tallfred and the main window are separate processes, so closing the window gives all of
   its memory back. They talk over a pipe only this user can open, one JSON object per line. */

public sealed class ToWindow
{
    public View? View { get; set; }
    public List<Day>? Week { get; set; }
    public float[]? Pose { get; set; }          // x, y per point; empty when nobody is seen
    public float? Sure { get; set; }            // how sure the model is of the face, 0 to 1
    public string? Go { get; set; }
    public string? Event { get; set; }
    public bool? Calibrated { get; set; }
    public bool? Partial { get; set; }          // learned, but the shoulders were hard to see
    public string? Missed { get; set; }         // why not: "unseen", "side", "moving", "same"
    public List<CameraName>? Cameras { get; set; }
}
public sealed record CameraName(string Id, string Name);

public sealed class ToHost
{
    public string? Act { get; set; }
    public Settings? Settings { get; set; }
    public string? Desk { get; set; }
    public bool On { get; set; }
    public bool Calibrate { get; set; }
    public bool Another { get; set; }           // calibrate for one more screen
    public bool Slouch { get; set; }            // calibrate their slouch, not their upright
    public bool Again { get; set; }             // calibrate the last screen once more
    public bool? WatchPose { get; set; }
    public string? Ask { get; set; }            // "week", "cameras"
    public string? Open { get; set; }           // from a second launch
}

public static class Link
{
    /// <summary>One name per data folder, so a test copy never meets the real one.</summary>
    public static string Name(string dir) =>
        "tallfred-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dir).ToLowerInvariant() + Environment.UserName)))[..16];

    public static NamedPipeServerStream Serve(string name) =>
        new(name, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    public static async Task<NamedPipeClientStream?> Connect(string name, int ms)
    {
        var p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await p.ConnectAsync(ms).ConfigureAwait(false); return p; }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { p.Dispose(); return null; }
    }
}

/// <summary>Sends and receives messages over one pipe. Sending never blocks the caller.</summary>
public sealed class Wire<TIn, TOut>(PipeStream pipe, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TIn> tin, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TOut> tout) where TIn : class
{
    readonly Channel<TOut> outbox = Channel.CreateBounded<TOut>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Send(TOut m) => outbox.Writer.TryWrite(m);

    public async Task Run(Action<TIn> got)
    {
        using var stop = new CancellationTokenSource();
        var writing = Task.Run(async () =>
        {
            try
            {
                await foreach (var m in outbox.Reader.ReadAllAsync(stop.Token))
                {
                    await pipe.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(m, tout), stop.Token);
                    await pipe.WriteAsync("\n"u8.ToArray(), stop.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        });
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
                if (JsonSerializer.Deserialize(line, tin) is { } m) got(m);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or JsonException) { }
        // Let a last message out before hanging up.
        outbox.Writer.TryComplete();
        await Task.WhenAny(writing, Task.Delay(300));
        stop.Cancel();
        pipe.Dispose();
    }

    /// <summary>No more to send: flushes what is queued.</summary>
    public void Finish() => outbox.Writer.TryComplete();
}
