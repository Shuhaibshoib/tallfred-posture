using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.DynamicDependency;

namespace Tallfred;

/// <summary>The window's process. It draws what the resident tells it and sends back what you press.</summary>
public partial class App : Application
{
    static NamedPipeClientStream pipe = null!;
    static string route = "now";
    MainWindow? window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Write(e.Exception);
    }

    public static int Run(string startAt)
    {
        route = startAt;
        // Asks Windows for the shared Windows App Runtime; offers the download if a PC doesn't have it.
        if (!Bootstrap.TryInitialize(0x00020007, "", new PackageVersion(2, 7, 2, 0), Bootstrap.InitializeOptions.OnNoMatch_ShowUI, out int hr)) return hr;
        if (Link.Connect(Link.Name(Program.DataDir), 5000).GetAwaiter().GetResult() is not { } p) return 1;
        pipe = p;
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
        return 0;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var wire = new Wire<ToWindow, ToHost>(pipe, Json.Default.ToWindow, Json.Default.ToHost);
        window = new MainWindow(wire, route);
        var queue = DispatcherQueue.GetForCurrentThread();
        _ = Task.Run(async () =>
        {
            await wire.Run(m => queue.TryEnqueue(() => window.Got(m)));
            queue.TryEnqueue(() => window.Close());         // the resident has gone, so has the window
        });
        wire.Send(new ToHost { Open = "hello" });
    }
}
