using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Image = Microsoft.UI.Xaml.Controls.Image;

namespace Tallfred;

/// <summary>
/// A drawing inside the window, made with the same code as the desktop Tallfred. Step returns true while
/// something is still moving; after that nothing runs until Wake.
/// </summary>
sealed partial class Sketch : Grid
{
    readonly Image image = new() { Stretch = Stretch.Fill };
    readonly Action<Graphics, float, float> paint;
    readonly Func<double, bool>? step;
    WriteableBitmap? shown; Bitmap? canvas; byte[] px = [];
    bool running; long last;
    // Not CompositionTarget.Rendering: while anything listens to that, WinUI redraws the whole window for every frame.
    Microsoft.UI.Dispatching.DispatcherQueueTimer? timer;
    /// <summary>Seconds between pictures.</summary>
    public double Beat = 0.015;
    /// <summary>The most pixels to draw along the longer side. Windows enlarges the result on the graphics chip, which costs next to nothing.</summary>
    public double Most = double.MaxValue;
    /// <summary>Set to false in Step when nothing has changed since the last picture.</summary>
    public bool Fresh = true;

    public Sketch(string name, Action<Graphics, float, float> paint, Func<double, bool>? step = null)
    {
        this.paint = paint; this.step = step;
        Children.Add(image);
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        AutomationProperties.SetName(image, name);
        SizeChanged += (_, _) => Paint();
        Loaded += (_, _) => { XamlRoot.Changed += Rescaled; Paint(); Wake(); };
        Unloaded += (_, _) => { Stop(); if (XamlRoot != null) XamlRoot.Changed -= Rescaled; canvas?.Dispose(); canvas = null; };
    }

    void Rescaled(XamlRoot r, XamlRootChangedEventArgs e) => Paint();

    public void Wake()
    {
        if (step == null) { Paint(); return; }
        if (running || !IsLoaded) return;
        running = true; last = 0;
        if (timer == null) { timer = DispatcherQueue.CreateTimer(); timer.Tick += (_, _) => Frame(); }
        timer.Interval = TimeSpan.FromSeconds(Beat); timer.Start();
    }
    void Stop() { running = false; timer?.Stop(); }

    void Frame()
    {
        if (!running) return;
        long now = System.Diagnostics.Stopwatch.GetTimestamp(); double dt = last == 0 ? Beat : System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalSeconds;
        last = now;
        Fresh = true; bool more = step!(dt);
        if (Fresh) Paint();
        if (!more) Stop();
    }

    public void Paint()
    {
        if (XamlRoot == null || ActualWidth < 1 || ActualHeight < 1) return;
        double s = Math.Min(XamlRoot.RasterizationScale, Most / Math.Max(ActualWidth, ActualHeight));
        int w = (int)Math.Round(ActualWidth * s), h = (int)Math.Round(ActualHeight * s);
        if (canvas == null || canvas.Width != w || canvas.Height != h)
        {
            canvas?.Dispose();
            px = GC.AllocateUninitializedArray<byte>(w * h * 4, pinned: true);
            canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(px, 0));
            image.Source = shown = new WriteableBitmap(w, h);
        }
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.Transparent); g.ScaleTransform((float)s, (float)s);
            paint(g, (float)ActualWidth, (float)ActualHeight);
        }
        px.CopyTo(0, shown!.PixelBuffer, 0, px.Length);
        shown.Invalidate();
    }
}
