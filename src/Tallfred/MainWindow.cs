using System.Drawing.Drawing2D;
using System.Globalization;
using System.Numerics;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Pen = System.Drawing.Pen;
using PointF = System.Drawing.PointF;
using RectangleF = System.Drawing.RectangleF;
using SizeF = System.Drawing.SizeF;

namespace Tallfred;

sealed partial class MainWindow : Microsoft.UI.Xaml.Window
{
    const double Bar = 48, Edge = 44;

    readonly Wire<ToWindow, ToHost> wire;
    readonly Grid root = new();
    readonly Canvas stage = new();
    readonly Border floor = new();
    readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new(Edge - 6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Puppet puppet = new() { Label = true };
    readonly Sketch figure;
    readonly Sitter sitter = new();
    /// <summary>The 3D person stands in for the giraffe on the Now page.</summary>
    bool Human => route == "now" && view?.Settings.Buddy == "person";
    readonly string first;

    View? view;
    string route = "";
    Action? paint, layout, leave;
    Action<ToWindow>? hear;
    bool heldUp, pendingTwo;
    Guide? fix;
    string learnWhat = "";
    int breaks;

    Palette Look => root.ActualTheme == ElementTheme.Dark ? Palette.Dark : Palette.Light;
    double W => root.ActualWidth;
    double H => root.ActualHeight - Bar;
    double FloorH => route switch { "desk" or "week" or "settings" => 0, "move" => 116, _ => 216 };
    double Above => Math.Max(80, H - FloorH);

    public MainWindow(Wire<ToWindow, ToHost> wire, string first)
    {
        this.wire = wire; this.first = first;
        Title = "Tallfred";
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "tallfred.ico"));
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        double scale = Native.Screen(Native.Cursor().X, Native.Cursor().Y).Scale;
        var (work, _) = Native.Screen(Native.Cursor().X, Native.Cursor().Y);
        int w = Math.Min((int)(1040 * scale), work.R - work.L), h = Math.Min((int)(700 * scale), work.B - work.T);
        AppWindow.MoveAndResize(new(work.L + (work.R - work.L - w) / 2, work.T + (work.B - work.T - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter o) { o.PreferredMinimumWidth = (int)(900 * scale); o.PreferredMinimumHeight = (int)(620 * scale); }

        puppet.Calm = Native.AnimationsOff();
        figure = new Sketch("Tallfred, a wooden push-puppet giraffe. Hold the blue base to make it flop.",
            (g, cw, ch) => { if (Human) { sitter.Look = Look; sitter.Person = view!.Settings; sitter.Draw(g, cw, ch); } else { puppet.Look = Look; puppet.Draw(g, 0, 0, cw, ch); } }, dt => { bool more = Human ? sitter.Advance(dt) : false; if (!Human) { puppet.Advance(dt); more = puppet.Alive; } return more && figure!.Visibility == Visibility.Visible; });
        Toy();

        root.RowDefinitions.Add(new() { Height = new(Bar) }); root.RowDefinitions.Add(new());
        root.SetValue(Panel.BackgroundProperty, Paint("Sky"));
        var drag = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var bar = new Grid(); bar.Children.Add(drag); bar.Children.Add(tabs);
        foreach (var (id, name) in new[] { ("now", "Now"), ("move", "Move"), ("desk", "Desk"), ("week", "Week"), ("settings", "Settings") }) tabs.Children.Add(Tab(id, name));
        stage.Children.Add(floor); stage.Children.Add(figure);
        Grid.SetRow(stage, 1);
        root.Children.Add(bar); root.Children.Add(stage);
        Content = root;
        if (Program.Testing("light")) root.RequestedTheme = ElementTheme.Light; else if (Program.Testing("dark")) root.RequestedTheme = ElementTheme.Dark;
        SetTitleBar(drag);
        root.SizeChanged += (_, _) => Arrange();
        root.ActualThemeChanged += (_, _) => Themed();
        root.Loaded += (_, _) => Themed();
        var blink = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        blink.Tick += (_, _) => { if (!Human && figure.Visibility == Visibility.Visible && AppWindow.IsVisible) { puppet.Blink(); figure.Wake(); } blink.Interval = TimeSpan.FromSeconds(puppet.NextBlink()); };
        blink.Start();
        Closed += (_, _) => { sitter.Dispose(); leave?.Invoke(); blink.Stop(); wire.Finish(); };
    }

    void Themed()
    {
        AppWindow.TitleBar.ButtonForegroundColor = ((SolidColorBrush)Paint("Ink")).Color;
        AppWindow.TitleBar.ButtonBackgroundColor = AppWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        AppWindow.TitleBar.ButtonHoverBackgroundColor = ((SolidColorBrush)Paint("Line")).Color;
        AppWindow.TitleBar.ButtonHoverForegroundColor = ((SolidColorBrush)Paint("Ink")).Color;
        root.Background = Paint("Sky"); floor.Background = Paint("Floor");
        if (view != null && route != "" && route != "player") Go(route); else figure.Paint();
    }

    /* ---------- talking to the resident ---------- */

    void Send(ToHost m) => wire.Send(m);
    void Act(string name) => Send(new ToHost { Act = name });

    public void Got(ToWindow m)
    {
        if (m.View != null)
        {
            bool starting = view == null; view = m.View;
            if (starting) { Activate(); if (first == "break") StartBreak(); else Go(first); } else Refresh();
        }
        if (m.Go == "quit") { Close(); return; }
        if (m.Go != null)
        {
            Activate(); Native.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (m.Go == "break") { if (route != "player") StartBreak(); } else if (route != "player") Go(m.Go);
        }
        hear?.Invoke(m);
    }

    void Cheer() { puppet.Cheer(); sitter.Cheer(); figure.Wake(); }

    void Refresh()
    {
        if (view == null) return;
        if (Human) { sitter.Calm = puppet.Calm; if (sitter.Set(view)) figure.Wake(); }
        else if (!heldUp && puppet.Set(view.Status is "away" or "paused" ? 0.12 : view.Tension, -view.Side)) figure.Wake();
        paint?.Invoke();
    }

    /* ---------- moving between pages ---------- */

    void Go(string to)
    {
        if (view!.Settings.Mode == null && to != "calibrate") to = "welcome";
        learnWhat = to is "add" or "slouch" ? to : ""; if (learnWhat != "") to = "calibrate";
        if (to == "fix") { fix = Guides.For(view.Reason) ?? Guides.Fixes[0]; to = "move"; }
        leave?.Invoke();
        leave = paint = layout = null; hear = null; heldUp = false;
        route = to;
        while (stage.Children.Count > 2) stage.Children.RemoveAt(2);
        foreach (Button t in tabs.Children.Cast<Button>())
        {
            bool on = (string)t.Tag == to;
            t.Foreground = Paint(on ? "Ink" : "Muted");
            ((Ellipse)((Grid)t.Content).Children[1]).Opacity = on ? 1 : 0;
            AutomationProperties.SetItemStatus(t, on ? "Current page" : "");
        }
        tabs.Visibility = to is "welcome" or "calibrate" or "player" ? Visibility.Collapsed : Visibility.Visible;
        figure.Visibility = to is "desk" or "week" or "settings" or "calibrate" or "move" or "player" ? Visibility.Collapsed : Visibility.Visible;
        switch (to)
        {
            case "move": MovePage(); break;
            case "desk": DeskPage(); break;
            case "week": WeekPage(); break;
            case "settings": SettingsPage(); break;
            case "welcome": WelcomePage(); break;
            case "calibrate": CalibratePage(); break;
            case "player": PlayerPage(); break;
            default: route = "now"; NowPage(); break;
        }
        figure.Beat = Human ? 0.045 : 0.015; figure.Most = Human ? 520 : double.MaxValue; AutomationProperties.SetName(figure.Children[0], Human ? "A 3D person who sits the way you are sitting" : "Tallfred, a wooden push-puppet giraffe. Hold the blue base to make it flop.");
        Arrange(); Refresh(); figure.Paint(); figure.Wake();
    }

    void Arrange()
    {
        if (W < 10) return;
        Put(floor, 0, H - FloorH, W, FloorH);
        // The figure stands on the floor line, in the right-hand half.
        Put(figure, W * 0.54, 0, W * 0.46, Above * 1.175);
        layout?.Invoke();
    }

    static void Put(FrameworkElement e, double x, double y, double w = double.NaN, double h = double.NaN)
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y); e.Width = double.IsNaN(w) ? w : Math.Max(0, w); e.Height = double.IsNaN(h) ? h : Math.Max(0, h);
    }

    /* ---------- the toy ---------- */

    void Toy()
    {
        string? Under(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) { var p = e.GetCurrentPoint(figure).Position; return Human ? null : puppet.Hit((float)p.X, (float)p.Y); }
        figure.PointerPressed += (_, e) => { if (Under(e) != "base") return; figure.CapturePointer(e.Pointer); puppet.Press(true); figure.Wake(); };
        void Let(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) { puppet.Press(false); figure.Wake(); }
        figure.PointerReleased += Let; figure.PointerCaptureLost += Let;
    }

    /* ---------- small parts ---------- */

    Brush Paint(string name)
    {
        // Theme brushes looked up from code follow the app, so read the right dictionary directly.
        var themes = Application.Current.Resources.ThemeDictionaries;
        var key = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast ? "HighContrast" : root.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        return (Brush)((ResourceDictionary)themes[key])[name];
    }
    static Style Style(string name) => (Style)Application.Current.Resources[name];
    static FontFamily Font(string name) => (FontFamily)Application.Current.Resources[name];

    static TextBlock Text(string s, string style = "Body") => new() { Text = s, Style = Style(style) };
    static Button Button(string label, string style, Action click) { var b = new Button { Content = label, Style = Style(style) }; b.Click += (_, _) => click(); return b; }
    static StackPanel Row(double gap, params UIElement[] kids) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap }; foreach (var k in kids) p.Children.Add(k); return p; }
    static StackPanel Column(double gap, params UIElement[] kids) { var p = new StackPanel { Spacing = gap }; foreach (var k in kids) p.Children.Add(k); return p; }
    static string Plural(double n, string w) => $"{n} {w}{(n == 1 ? "" : "s")}";
    static double Mins(double ms) => Math.Max(1, Math.Ceiling(ms / 60000));

    Button Tab(string id, string name)
    {
        var g = new Grid { Height = Bar };
        g.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, FontFamily = Font("MediumFont"), FontSize = 15 });
        g.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Paint("Coral"), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 5), Opacity = 0 });
        var b = new Button { Content = g, Style = Style("Tab"), Tag = id };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => Go(id);
        return b;
    }

    /// <summary>Four kinds of bead. Shape and colour both carry the meaning.</summary>
    FrameworkElement Bead(string type, double size)
    {
        var fill = Paint("Bead" + char.ToUpperInvariant(type[0]) + type[1..]);
        double k = size / 24;
        Shape s = type switch
        {
            "tall" => new Ellipse { Width = 18 * k, Height = 18 * k },
            "break" => new Rectangle { Width = size, Height = 14 * k, RadiusX = 6 * k, RadiusY = 6 * k },
            "two" => new Rectangle { Width = 18 * k, Height = 18 * k, RadiusX = 3 * k, RadiusY = 3 * k },
            _ => new Rectangle { Width = 16 * k, Height = 16 * k, RadiusX = 2 * k, RadiusY = 2 * k, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform { Angle = 45 } },
        };
        s.Fill = fill;
        var g = new Grid { Width = size, Height = size };
        g.Children.Add(s); g.Children.Add(new Ellipse { Width = 4.4 * k, Height = 4.4 * k, Fill = Paint("Sky") });
        return g;
    }

    Rectangle Cord(double thick = 2) => new() { Height = thick, RadiusX = 1, RadiusY = 1, Fill = Paint("Line"), VerticalAlignment = VerticalAlignment.Center };

    /* ---------- Now ---------- */

    (string Word, string Line, double T) Mood()
    {
        var v = view!; double t = v.Tension;
        return v.Status switch
        {
            "tall" => ("Tall", "Right where you set your upright.", t),
            "slipping" => ("Slipping", v.Advice ?? "", t),
            "slack" => ("Slumped", v.Advice ?? "", t),
            "away" => ("Away", "Time away from the chair counts as a break.", 0.25),
            "paused" => ("Resting", $"Camera and reminders are off for {Plural(Mins(v.PausedMs), "minute")}.", 0.25),
            "starting" => ("Waking", "Starting the camera.", 0.8),
            "uncalibrated" => ("Almost", "Tallfred needs to see your upright once before it can mirror you.", 0.8),
            "sensor" => ("No view", Trouble(v.Sensor), 0.8),
            "unseen" => ("No view", "The camera can’t see you from here, so Tallfred is only keeping time.", t),
            _ => t > 0.7 ? ("Fresh", "The string is tight. It loosens as you sit and tightens when you move.", t)
                : t > 0.42 ? ("Loosening", "The string is loosening. Change how you’re sitting, any way you like.", t)
                : ("Move", "The string is slack. Get up to tighten it.", t),
        };
    }
    static string Trouble(string s) => s switch
    {
        "busy" => "The camera isn’t sending a picture. Tallfred tries again every 30 seconds, and break timing carries on.",
        "denied" => "Windows is blocking the camera. Allow desktop apps to use it, and break timing carries on meanwhile.",
        "missing" => "No camera found. Plug one in, or switch to no camera in Settings.",
        _ => "The camera could not start. Tallfred tries again every 30 seconds, and break timing carries on.",
    };

    void NowPage()
    {
        // One word, as tall as you are: it fills its column, so narrow letters stand high and wide ones lie low.
        const double deep = 40;
        double t = 1, goal = 1; string word = "";
        var say = Text("", "Lead"); AutomationProperties.SetLiveSetting(say, AutomationLiveSetting.Polite);
        var acts = Row(10); var thread = new Grid { Height = 26 };
        var sketch = new Sketch("", (g, w, h) =>
        {
            float per = Letters.Width(word, t); if (per <= 0) return;
            float size = Math.Min(w / per, (float)((h - deep) / 0.76));
            Letters.Draw(g, word, t, size, 0, h - (float)deep, Look.Ink);
        }, dt =>
        {
            t += (goal - t) * (puppet.Calm ? 1 : 1 - Math.Exp(-dt * 9));
            return Math.Abs(goal - t) > 0.004;
        })
        { Beat = 0.030 };
        foreach (var e in new FrameworkElement[] { sketch, say, acts, thread }) stage.Children.Add(e);
        if (Human && view!.Settings.Mode == "camera") { Send(new ToHost { WatchPose = true }); leave = () => Send(new ToHost { WatchPose = false }); }      // look often while they can see themselves
        layout = () =>
        {
            double top = H - FloorH;
            Put(sketch, 40, top - (H + Bar) * 0.52, W * 0.49, (H + Bar) * 0.52 + deep);
            Put(say, Edge, top + 32, W * 0.47); Put(acts, Edge, H - 104); Put(thread, Edge, H - 46, W - Edge * 2, 26);
        };
        string wanted = ""; int count = -1;
        paint = () =>
        {
            var v = view!; var (w, line, tension) = Mood();
            if (w != word) { word = w; AutomationProperties.SetName(sketch.Children[0], w); sketch.Paint(); }
            // A word this size needn't follow every breath.
            if (Math.Abs(tension - goal) > 0.05 || tension is > 0.97 or < 0.05) goal = tension;
            if (Math.Abs(goal - t) > 0.012) sketch.Wake();
            var kind = v.Bubble?.Kind;
            string next = v.Status == "paused" ? "" : kind == "break" ? "Break is due." : $"Next break in {Mins(v.NextBreakMs)} min.";
            if (say.Text != $"{line} {next}")
            {
                say.Inlines.Clear(); say.Inlines.Add(new Run { Text = line + " " }); say.Inlines.Add(new Run { Text = next, FontFamily = Font("StrongFont") });
            }
            string want = $"{v.Status}/{kind}/{(v.Status == "sensor" ? v.Sensor : "")}";
            if (want != wanted)
            {
                wanted = want; acts.Children.Clear();
                void Add(string label, string act, bool main = false) => acts.Children.Add(Button(label, main ? "Main" : "Quiet", () => Act(act)));
                if (v.Status == "paused") Add("Wake up", "resume", true);
                else if (v.Status == "uncalibrated") acts.Children.Add(Button("Set my upright", "Main", () => Go("calibrate")));
                else
                {
                    if (v.Status is "slipping" or "slack") acts.Children.Add(Button("Show me how", "Main", () => Go("fix")));
                    Add("Take a break", "break:start", v.Status is not ("slipping" or "slack"));
                    if (kind == "break") { Add("In 5 min", "break:snooze"); Add("Skip", "break:skip"); }
                    else if (kind == "check") { Add("I’m sitting tall", "check:tall"); Add("Just fixed it", "check:fixed"); }
                    else Add("Rest for 1 hour", "pause");
                    if (v.Status == "sensor" && v.Sensor == "denied") acts.Children.Add(Button("Open camera settings", "Quiet", () => _ = Windows.System.Launcher.LaunchUriAsync(new("ms-settings:privacy-webcam"))));
                }
            }
            if (v.Today.Beads.Count == count) return;
            bool grew = count >= 0 && v.Today.Beads.Count > count; count = v.Today.Beads.Count;
            thread.Children.Clear();
            AutomationProperties.SetName(thread, "Today: " + BeadKind.Summary(v.Today.Beads));
            thread.Children.Add(Cord());
            if (count == 0)
            {
                var hint = Text("Today’s string is empty. Your next break threads the first bead.", "Small");
                thread.Children.Add(new Border { Child = hint, Background = Paint("Floor"), Padding = new(0, 2, 14, 2), HorizontalAlignment = HorizontalAlignment.Left });
                return;
            }
            var beads = Row(3); thread.Children.Add(beads);
            foreach (var b in v.Today.Beads.TakeLast(Math.Max(4, (int)((W - 100) / 25)))) beads.Children.Add(Bead(b.Type, 22));
            if (grew)
            {
                Cheer();
                if (!puppet.Calm) Slide(beads.Children[^1], new Vector3((float)W, 0, 0), Vector3.Zero, 0.7);
            }
        };
    }

    static void Slide(UIElement e, Vector3 from, Vector3 to, double secs)
    {
        e.Translation = from;
        e.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { e.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromSeconds(secs) }; e.Translation = to; });
    }

    /* ---------- Move ---------- */

    void StartBreak() { Go("player"); }

    /// <summary>The 3D figure with what to do underneath. Drag to look at it from another side.</summary>
    sealed class Teacher
    {
        public readonly Sketch Picture; public readonly StackPanel Words; readonly TextBlock count, cue; readonly MainWindow w; readonly Stage3 stage = new();
        Guide guide = Guides.Moves[0]; double t, spin, goal; bool dragging; double grabbed; string said = "";

        public Teacher(MainWindow w)
        {
            this.w = w; count = Text("", "Small"); cue = Text("", "Lead"); cue.FontFamily = Font("StrongFont"); cue.FontSize = 20; cue.LineHeight = 26;
            Words = Column(2, count, cue);
            Picture = new Sketch("", (g, cw, ch) => { stage.Look = w.Look; stage.Person = w.view!.Settings; stage.Draw(g, cw, ch, guide, t, w.puppet.Calm); }, Step) { Beat = 0.030 };
            Picture.PointerPressed += (_, e) => { dragging = Picture.CapturePointer(e.Pointer); grabbed = e.GetCurrentPoint(Picture).Position.X; };
            Picture.PointerMoved += (_, e) => { if (!dragging) return; double x = e.GetCurrentPoint(Picture).Position.X; spin = goal += (x - grabbed) * 0.6; grabbed = x; };
            Picture.PointerReleased += (_, _) => dragging = false; Picture.PointerCaptureLost += (_, _) => dragging = false;
            Picture.Unloaded += (_, _) => stage.Dispose();
        }
        /// <summary>For people who can't drag: an eighth of a turn at a time.</summary>
        public void Turn() { goal += 45; if (w.puppet.Calm) spin = goal; }

        public void Show(Guide g) { guide = g; t = g.Steps[0].Arrows.Length > 0 ? 0 : g.Steps[0].Go; spin = goal = 0; said = ""; AutomationProperties.SetName(Picture.Children[0], $"A 3D figure showing: {g.Name}. {g.How}"); Say(); Picture.Paint(); Picture.Wake(); }

        bool Step(double dt)
        {
            double before = t; t += Math.Min(dt, 0.1);
            bool turning = Math.Abs(goal - spin) > 0.05 || stage.Spin != (float)spin; spin += (goal - spin) * (1 - Math.Exp(-dt * 9)); if (Math.Abs(goal - spin) < 0.05) spin = goal;
            stage.Spin = (float)spin; Picture.Fresh = turning || !Stage3.Same(guide, t, before, w.puppet.Calm);
            Say(); return true;
        }
        void Say()
        {
            var now = guide.At(t, w.puppet.Calm); var step = guide.Steps[now.Step]; int n = guide.Steps.Length; bool wrong = guide.Fix && now.Step == 0, right = guide.Fix && now.Step == n - 1;
            string s = step.Cue + (now.Went >= 1 && step.Stay >= 2.5 && !wrong ? $"  {Math.Ceiling(now.Left)}" : ""); if (s == said) return; said = s;
            cue.Text = s; count.Text = wrong ? "Not like this" : right ? "Like this" : guide.Fix ? $"Step {now.Step} of {n - 1}" : $"Step {now.Step + 1} of {n}";
            count.Foreground = w.Paint(wrong ? "Coral" : right ? "BeadCheck" : "Muted");
        }
    }

    void MovePage()
    {
        var list = Column(0); var title = Text("Move", "Title"); var start = fix; fix = null;
        var scroll = new ScrollViewer { Content = list, Padding = new(0, 0, 10, 0) };
        var rows = new List<(Guide M, Button B, StackPanel More)>(); var teacher = new Teacher(this);
        void Show(Guide m)
        {
            foreach (var (x, b, more) in rows)
            {
                bool on = x == m; more.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                b.Background = on ? Paint("Card") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                AutomationProperties.SetItemStatus(b, on ? "Showing" : "");
            }
            teacher.Show(m);
        }
        void Group(string head, IEnumerable<Guide> guides)
        {
            var h = Text(head, "Small"); h.Margin = new(14, list.Children.Count > 0 ? 18 : 0, 0, 4); AutomationProperties.SetHeadingLevel(h, AutomationHeadingLevel.Level2); list.Children.Add(h);
            foreach (var m in guides)
            {
                var name = Text(m.Name + (m.Id == "two" && view!.Today.Two ? "  (done today)" : ""), "Strong");
                var more = Column(0, Text(m.How, "Small"), Text(m.Why, "Small"));
                var b = Button("", "Row", () => Show(m)); b.Content = Column(0, name, more);
                AutomationProperties.SetName(b, m.Name); AutomationProperties.SetHelpText(b, m.How);
                rows.Add((m, b, more)); list.Children.Add(b);
            }
        }
        Group("Fix your posture", Guides.Fixes); Group("Get moving", [Guides.TwoFor(view!.Settings.Seated), .. Guides.MovesFor(view.Settings.Seated)]);
        var acts = Row(10, Button(view.Settings.BreakSecs <= 60 ? "Start a 1-minute break" : view.Settings.BreakSecs <= 90 ? "Start a 90-second break" : $"Start a {view.Settings.BreakSecs / 60:0}-minute break", "Main", () => Act("break:start")), Button("Start the daily two", "Quiet", () => { pendingTwo = true; Act("break:start"); }));
        var turn = Button("Turn", "Quiet", teacher.Turn); ToolTipService.SetToolTip(turn, "Or drag the figure"); AutomationProperties.SetName(turn, "Turn the figure");
        foreach (var e in new FrameworkElement[] { title, scroll, acts, teacher.Picture, teacher.Words, turn }) stage.Children.Add(e);
        layout = () =>
        {
            Put(title, Edge, 18); Put(scroll, Edge - 14, 78, W * 0.44 + 14, Above - 86); Put(acts, Edge, H - 80);
            Put(teacher.Picture, W * 0.5, 0, W * 0.5 - 16, Above - 8); Put(teacher.Words, W * 0.54, Above + 18, W * 0.46 - Edge - 96); Put(turn, W - Edge - 78, Above + 30);
        };
        heldUp = true; Show(start ?? (view!.Status is "slipping" or "slack" ? Guides.For(view.Reason) : null) ?? Guides.Fixes[0]);
    }

    void PlayerPage()
    {
        bool two = pendingTwo; pendingTwo = false;
        var mine = view!.Settings; Guide[] plan = two ? [Guides.TwoFor(mine.Seated)] : Guides.Break(breaks++, mine.BreakSecs, mine.Seated); var teacher = new Teacher(this);
        heldUp = true;
        var title = Text("", "Tall"); var say = Text("", "Lead"); var count = new Canvas();
        var next = new Button(); int n = -1, left = 0; bool ended = false;
        const int beads = 15;
        var cord = Cord(); count.Children.Add(cord); Canvas.SetTop(cord, 12);
        var dots = Enumerable.Range(0, beads).Select(_ => new Ellipse { Width = 16, Height = 16, Fill = Paint("BeadTall"), TranslationTransition = puppet.Calm ? null : new Vector3Transition { Duration = TimeSpan.FromSeconds(0.5) } }).ToList();
        foreach (var d in dots) { Canvas.SetTop(d, 5); count.Children.Add(d); }
        var acts = Row(10);

        // Beads travel along the string as the seconds go.
        void Beads()
        {
            if (n < 0) return;
            int done = (int)Math.Round((1 - (double)left / plan[n].Secs) * beads); double w = W * 0.48;
            for (int i = 0; i < beads; i++) dots[i].Translation = new Vector3((float)(i >= beads - done ? w - (beads - i) * 18 : i * 18), 0, 0);
            AutomationProperties.SetName(count, $"{left} seconds left");
        }
        void Finish() { ended = true; Act(two ? "two:done" : "break:done"); Go("now"); }
        void Next()
        {
            if (++n >= plan.Length) { Finish(); return; }
            var m = plan[n]; left = m.Secs; bool last = n == plan.Length - 1;
            title.Text = m.Name; say.Text = m.How;
            next = Button(last ? "Done" : $"Next: {plan[n + 1].Name}", last ? "Main" : "Quiet", Next);
            acts.Children.Clear(); acts.Children.Add(next); acts.Children.Add(Button("Stop", "Quiet", () => Go("now")));
            teacher.Show(m); Beads();
        }
        foreach (var e in new FrameworkElement[] { title, say, acts, count, teacher.Picture, teacher.Words }) stage.Children.Add(e);
        layout = () =>
        {
            double size = Math.Clamp(W * 0.084, 54, 104); title.FontSize = size; title.LineHeight = size * 0.9; title.Measure(new(W * 0.5, 999));
            Put(title, Edge, Above - title.DesiredSize.Height - 14, W * 0.5);
            Put(teacher.Picture, W * 0.52, 0, W * 0.48 - 16, Above + 84); Put(teacher.Words, W * 0.56, Above + 104, W * 0.44 - Edge);
            Put(say, Edge, Above + 24, W * 0.47); Put(acts, Edge, H - 98); Put(count, Edge, H - 44, W * 0.48, 26); cord.Width = W * 0.48; Beads();
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => { if (--left <= 0) { Next(); if (!ended) layout?.Invoke(); } else Beads(); };
        leave = () => { timer.Stop(); if (!ended) Act("break:cancel"); };
        Next(); timer.Start();
    }

    /* ---------- Desk ---------- */

    void DeskPage()
    {
        var scene = new DeskScene(view!.Desk) { Calm = puppet.Calm }; var show = new Stage3();
        var sketch = new Sketch("A person at a desk in 3D. Each item you tick is put right in the picture.", (g, w, h) => { show.Look = Look; show.Person = view!.Settings; show.Draw(g, (float)w, (float)h, scene.State); }, scene.Step) { Beat = 0.022 };
        sketch.Unloaded += (_, _) => show.Dispose();
        var lead = Text("", "Body"); lead.Foreground = Paint("Muted");
        var list = Column(6);
        void Count()
        {
            int left = DeskScene.Items.Count(i => !view!.Desk.GetValueOrDefault(i.Id));
            lead.Text = left == 0 ? "All set. Check again if you change desks." : left == DeskScene.Items.Length ? "Fix the furniture first. Tick each one when it’s true for you." : $"{left} left to put right.";
        }
        // Furniture heights for this person's own height. A place to start, not a rule.
        var mineNow = view!.Settings; bool inches = mineNow.Inches ?? !RegionInfo.CurrentRegion.IsMetric; var numbers = Column(3); var tall = Text("", "Strong");
        var slider = new Slider { Minimum = 135, Maximum = 210, StepFrequency = 1, Value = mineNow.Height ?? 170, IsThumbToolTipEnabled = false, MinWidth = 200 }; AutomationProperties.SetName(slider, "Your height");
        void Numbers()
        {
            numbers.Children.Clear(); tall.Text = mineNow.Height is { } h ? $"Your height: {Fit.Tall(h, inches)}" : "Slide to your height"; AutomationProperties.SetHelpText(slider, tall.Text);
            if (mineNow.Height is { } cm) foreach (var r in Fit.For(cm)) { var g = new Grid(); g.Children.Add(Text(r.Name, "Small")); var v = Text(Fit.Say(r, inches)); v.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(v); numbers.Children.Add(g); }
            else numbers.Children.Add(Text("Tallfred then suggests chair, desk and screen heights. It isn’t used for tracking.", "Small"));
        }
        var saving = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.6) }; saving.Tick += (_, _) => { saving.Stop(); Send(new ToHost { Settings = mineNow }); };
        slider.ValueChanged += (_, e) => { view!.Settings = mineNow = mineNow with { Height = e.NewValue }; Numbers(); saving.Stop(); saving.Start(); };
        var unit = Button(inches ? "Use cm" : "Use inches", "Quiet", () => { }); unit.Click += (_, _) => { inches = !inches; view!.Settings = mineNow = mineNow with { Inches = inches }; unit.Content = inches ? "Use cm" : "Use inches"; Numbers(); Send(new ToHost { Settings = mineNow }); };
        unit.HorizontalAlignment = HorizontalAlignment.Right; unit.Padding = new(12, 5, 12, 5); tall.VerticalAlignment = VerticalAlignment.Center; var topRow = new Grid(); topRow.Children.Add(tall); topRow.Children.Add(unit); Numbers();
        list.Children.Add(new Border { Background = Paint("Card"), CornerRadius = new(14), Padding = new(16, 12, 16, 12), Margin = new(2, 0, 0, 10), Child = Column(4, topRow, slider, numbers) });
        leave = () => { if (saving.IsEnabled) { saving.Stop(); Send(new ToHost { Settings = mineNow }); } };
        foreach (var item in DeskScene.Items)
        {
            var box = new CheckBox { IsChecked = view!.Desk.GetValueOrDefault(item.Id), Content = Column(1, Text(item.Name, "Strong"), Text(item.How, "Small")), VerticalContentAlignment = VerticalAlignment.Top, Padding = new(10, 4, 0, 6), CornerRadius = new(10) };
            foreach (var key in new[] { "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed" }) box.Resources[key] = Paint("BeadCheck");
            foreach (var key in new[] { "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver" }) box.Resources[key] = new SolidColorBrush(Microsoft.UI.Colors.White);
            AutomationProperties.SetName(box, item.Name); AutomationProperties.SetHelpText(box, item.How);
            void Tick(bool on) { view!.Desk[item.Id] = on; scene.Set(item.Id, on); sketch.Wake(); Send(new ToHost { Desk = item.Id, On = on }); Count(); }
            box.Checked += (_, _) => Tick(true); box.Unchecked += (_, _) => Tick(false);
            list.Children.Add(box);
        }
        var title = Text("Desk", "Title"); var scroll = new ScrollViewer { Content = list, Padding = new(0, 0, 14, 0) };
        foreach (var e in new FrameworkElement[] { title, lead, scroll, sketch }) stage.Children.Add(e);
        layout = () => { double w = Math.Max(360, W * 0.42); Put(title, Edge, 18); Put(lead, Edge, 76, w); Put(scroll, Edge - 2, 114, w, H - 126); Put(sketch, Edge + w + 24, 30, W - w - Edge * 2 - 24, H - 60); };
        Count();
    }

    /* ---------- Week ---------- */

    void WeekPage()
    {
        Send(new ToHost { Ask = "week" });
        hear = m =>
        {
            if (m.Week is not { } days || stage.Children.Count > 2) return;
            string Name(Day d, string f) => DateTime.ParseExact(d.Key!, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString(f, CultureInfo.GetCultureInfo("en-GB"));
            var all = days.SelectMany(d => d.Beads).ToList(); int most = Math.Max(8, days.Max(d => d.Beads.Count));
            double tracked = days.Sum(d => d.TrackedMs), tall = days.Sum(d => d.TallMs);
            var best = days.MaxBy(d => d.Beads.Count)!;
            var lead = Text(all.Count == 0 ? "Seven strings, ready for beads. Take a break or do the daily two to start one."
                : $"{Plural(all.Count, "bead")} in seven days, most on {Name(best, "dddd")}." + (tracked > 30 * 60000 ? $" You sat tall for {Math.Round(100 * tall / tracked)}% of the time Tallfred could see you." : ""), "Lead");
            var title = Text("Week", "Title");
            var rail = new Rectangle { Height = 10, RadiusX = 5, RadiusY = 5, Fill = Paint("Cobalt") };
            var strings = new List<(Grid Column, StackPanel Beads, Rectangle Cord, Ellipse Knot, TextBlock Label)>();
            stage.Children.Add(title); stage.Children.Add(lead);
            for (int i = 0; i < 7; i++)
            {
                var d = days[i]; bool today = i == 6;
                var beads = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2, Margin = new(0, 0, 0, 12) };
                var cord = new Rectangle { Width = 2, Fill = Paint("Line"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 8) };
                var knot = new Ellipse { Width = 6, Height = 6, Fill = Paint("Line"), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 5) };
                var col = new Grid { CornerRadius = new(0, 0, 14, 14), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), IsTabStop = true, UseSystemFocusVisuals = true };
                col.Children.Add(cord); col.Children.Add(knot); col.Children.Add(beads);
                col.PointerEntered += (_, _) => col.Background = Paint("Card"); col.PointerExited += (_, _) => col.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                string about = $"{Name(d, "dddd")}\n{BeadKind.Summary(d.Beads)}" + (d.TrackedMs > 60000 ? $"\nTall {Math.Round(100 * d.TallMs / d.TrackedMs)}% of {Math.Round(d.TrackedMs / 60000)} min seen\n{Plural(d.Shifts, "posture shift")}" : "");
                ToolTipService.SetToolTip(col, new ToolTip { Content = Text(about, "Small"), Placement = Microsoft.UI.Xaml.Controls.Primitives.PlacementMode.Right });
                AutomationProperties.SetName(col, about.Replace("\n", ". "));
                var label = Text($"{(today ? "Today" : Name(d, "ddd"))} · {d.Beads.Count}", "Small"); label.TextAlignment = TextAlignment.Center;
                if (today) { label.Foreground = Paint("Ink"); label.FontFamily = Font("StrongFont"); }
                stage.Children.Add(col); stage.Children.Add(label); strings.Add((col, beads, cord, knot, label));
            }
            stage.Children.Add(rail);
            var legend = Row(26, [.. BeadKind.All.Select(k => { var n = Text($"{k.Name}  {all.Count(b => b.Type == k.Id)}", "Small"); n.Foreground = Paint("Ink"); return (UIElement)Row(8, Bead(k.Id, 20), n); })]);
            stage.Children.Add(legend);
            double sized = 0;
            layout = () =>
            {
                Put(title, Edge, 18); Put(lead, Edge, 78, W - Edge * 2);
                double top = 142, bottom = H - 92, w = (W - Edge * 2) / 7, size = Math.Min(26, (bottom - top - 26) / most - 2);
                Put(rail, Edge, top - 10, W - Edge * 2, 10);
                for (int i = 0; i < 7; i++)
                {
                    var (col, beads, _, _, label) = strings[i];
                    Put(col, Edge + w * i + w / 2 - 37, top, 74, bottom - top); Put(label, Edge + w * i, bottom + 8, w);
                    if (Math.Abs(size - sized) > 0.1) { beads.Children.Clear(); foreach (var b in days[i].Beads.AsEnumerable().Reverse()) beads.Children.Add(Bead(b.Type, Math.Max(3, size))); }
                }
                sized = size;
                Put(legend, Edge, H - 46);
            };
            Arrange();
        };
    }

    /* ---------- Settings ---------- */

    void SettingsPage()
    {
        var s = view!.Settings;
        var list = Column(0); list.MaxWidth = 760; list.HorizontalAlignment = HorizontalAlignment.Left;
        void Save(Settings next) { view!.Settings = s = next; Send(new ToHost { Settings = next }); }
        void Item(string name, string about, FrameworkElement control)
        {
            var g = new Grid { Padding = new(0, 14, 0, 14), ColumnSpacing = 30, BorderBrush = Paint("Floor"), BorderThickness = new(0, list.Children.Count > 0 ? 1.5 : 0, 0, 0) };
            g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            g.Children.Add(Column(1, Text(name, "Strong"), Text(about, "Small")));
            Grid.SetColumn(control, 1); control.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(control);
            if (control is not Microsoft.UI.Xaml.Controls.Button) AutomationProperties.SetName(control, name);       // a button is called what it says
            AutomationProperties.SetHelpText(control, about);
            list.Children.Add(g);
        }
        ComboBox Pick<T>(T now, Action<T> set, params (T V, string L)[] o)
        {
            var c = new ComboBox { MinWidth = 160, CornerRadius = new(10) };
            foreach (var (_, l) in o) c.Items.Add(l);
            c.SelectedIndex = Array.FindIndex(o, x => Equals(x.V, now));
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) set(o[c.SelectedIndex].V); };
            return c;
        }
        ToggleSwitch Switch(bool now, Action<bool> set)
        {
            var t = new ToggleSwitch { IsOn = now, OnContent = "", OffContent = "", MinWidth = 0 };
            foreach (var key in new[] { "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed" }) t.Resources[key] = Paint("BeadCheck");
            t.Toggled += (_, _) => set(t.IsOn); return t;
        }
        void Part(string name) { var h = Text(name, "Strong"); h.FontSize = 20; h.LineHeight = 26; h.Margin = new(0, list.Children.Count > 0 ? 30 : 4, 0, 4); AutomationProperties.SetHeadingLevel(h, AutomationHeadingLevel.Level2); list.Children.Add(h); }
        FrameworkElement Dots(string what, System.Drawing.Color[] colors, int now, Action<int> set)
        {
            var row = Row(6);
            for (int i = 0; i < colors.Length; i++)
            {
                int k = i; var c = colors[i]; var ring = new Border { Width = 32, Height = 32, CornerRadius = new(16), BorderThickness = new(3), Padding = new(3) };
                ring.Child = new Ellipse { Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, c.R, c.G, c.B)) }; ring.BorderBrush = i == now ? Paint("Action") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                var b = Button("", "Row", () => { set(k); for (int j = 0; j < row.Children.Count; j++) { var r = (Border)((Button)row.Children[j]).Content; r.BorderBrush = j == k ? Paint("Action") : new SolidColorBrush(Microsoft.UI.Colors.Transparent); AutomationProperties.SetItemStatus(row.Children[j], j == k ? "Chosen" : ""); } });
                b.Content = ring; b.Padding = new(0); b.MinWidth = 0; b.HorizontalAlignment = HorizontalAlignment.Left; AutomationProperties.SetName(b, $"{what} {i + 1} of {colors.Length}"); AutomationProperties.SetItemStatus(b, i == now ? "Chosen" : ""); row.Children.Add(b);
            }
            return row;
        }
        bool camera = s.Mode == "camera"; int v0 = view!.Uprights;
        Part("Tracking");
        Item("How Tallfred follows you", camera ? "The camera light stays on while Tallfred is watching. Pictures are never saved, shown or sent." : "Tallfred loosens as you sit and tightens when you move.",
            Pick(s.Mode, m => { Save(s with { Mode = m }); Go(m == "camera" && !view!.HasBaseline ? "calibrate" : "settings"); }, ("camera", "Camera"), ("timer", "No camera")));
        if (camera)
        {
            Item("Your upright", view!.Partial > 0 ? "Tallfred couldn’t see your shoulders at one of your screens, so it notices less there. Set it again with both in view."
                : v0 > 1 ? $"Tallfred knows it for {v0} screens here, and keeps one set for each desk setup." : "Tallfred keeps one for each desk setup. Set it again if you move a screen, the chair or the camera.", Button("Set my upright", "Quiet", () => Go("calibrate")));
            if (v0 > 0)
            {
                Item("Your slouch", view!.Fitted ? "Learned. Tallfred draws the line where you really slump. Teach it again if it’s too fussy or too kind." : "Show Tallfred how you really slump, and it draws the line there instead of guessing.", Button(view!.Fitted ? "Teach it again" : "Teach Tallfred my slouch", "Quiet", () => Go("slouch")));
                Item("Other ways you work", "A standing desk, or a second chair. Tallfred accepts each one as upright.", Button("Add a position", "Quiet", () => Go("add")));
            }
            var which = new ComboBox { MinWidth = 160, MaxWidth = 260, CornerRadius = new(10) };
            Item("Camera", "Anywhere that sees your head and shoulders. Straight ahead works best.", which);
            hear = m =>
            {
                if (m.Cameras is not { } cams || which.Items.Count > 0) return;
                foreach (var c in cams) which.Items.Add(c.Name);
                which.SelectedIndex = cams.FindIndex(c => c.Id == s.Camera);
                which.PlaceholderText = cams.Count == 0 ? "None found" : "Automatic";
                which.SelectionChanged += (_, _) => { if (which.SelectedIndex >= 0) Save(s with { Camera = cams[which.SelectedIndex].Id }); };
            };
            Send(new ToHost { Ask = "cameras" });
            Item("How strict", "Relaxed lets you roam further before Tallfred slumps.", Pick(s.Sensitivity, x => Save(s with { Sensitivity = x }), (0.7, "Relaxed"), (1, "Balanced"), (1.35, "Strict")));
            var watch = Column(0);
            foreach (var (id, name) in new[] { ("neck", "Head dropping"), ("forward", "Head creeping forward"), ("close", "Leaning in"), ("drop", "Sliding down"), ("lean", "Leaning to one side") })
            {
                var box = new CheckBox { Content = name, IsChecked = !s.Ignore.Contains(id), MinWidth = 210, Padding = new(8, 4, 0, 4), MinHeight = 0 };
                void Set(bool on) { var off = s.Ignore.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(); if (on) off.Remove(id); else off.Add(id); Save(s with { Ignore = string.Join(",", off) }); }
                box.Checked += (_, _) => Set(true); box.Unchecked += (_, _) => Set(false); watch.Children.Add(box);
            }
            Item("What Tallfred watches for", "Untick anything that’s normal for you, such as a lean you need for a bad hip.", watch);
        }
        Part("Reminders and breaks");
        Item("Break after", "Minutes of sitting. Walking away resets the count.", Pick(s.BreakEvery, x => Save(s with { BreakEvery = x }), (20, "20 minutes"), (30, "30 minutes"), (45, "45 minutes"), (60, "60 minutes")));
        Item("Break length", "Thirty seconds for each movement.", Pick(s.BreakSecs, x => Save(s with { BreakSecs = x }), (60, "1 minute"), (90, "90 seconds"), (180, "3 minutes")));
        Item("Movements", "Seated only keeps every movement in the chair.", Pick(s.Seated, x => Save(s with { Seated = x }), (false, "Standing and seated"), (true, "Seated only")));
        Item("Posture reminders", "A short line from Tallfred when you’ve slumped or sat still for a while. Break invitations stay on.", Switch(s.Nudges, x => Save(s with { Nudges = x })));
        if (camera)
        {
            Item("Remind me after", "How long you can slump before Tallfred speaks up.", Pick(s.NudgeAfter, x => Save(s with { NudgeAfter = x }), (10, "10 seconds"), (25, "25 seconds"), (60, "1 minute"), (180, "3 minutes")));
            Item("At most every", "The shortest time between posture reminders.", Pick(s.NudgeGap, x => Save(s with { NudgeGap = x }), (2, "2 minutes"), (4, "4 minutes"), (10, "10 minutes"), (30, "30 minutes")));
        }
        Item("Quiet in full screen", "Tallfred hides, and holds its reminders, during presentations, films and games.", Switch(s.HushFullScreen, x => Save(s with { HushFullScreen = x })));
        Part("The person in the guides");
        var model = new Stage3(); double turned = 0; Sketch face = null!;
        face = new Sketch("A preview of the person in the guides", (g, cw, ch) => { model.Look = Look; model.Person = s; model.Spin = (float)turned; model.Draw(g, cw, ch, Guides.Moves[0], 0.1, true); }) { Width = 190, Height = 230 }; face.Unloaded += (_, _) => model.Dispose();
        var looks = Column(10,
            Dots("Skin", Figure.Dress.Skins, s.Skin, x => { Save(s with { Skin = x }); face.Paint(); }), Dots("Hair", Figure.Dress.Hairs, s.HairColor, x => { Save(s with { HairColor = x }); face.Paint(); }),
            Pick(s.Hair, x => { Save(s with { Hair = x }); face.Paint(); }, ("short", "Short hair"), ("long", "Long hair"), ("scarf", "Headscarf"), ("none", "No hair")),
            Pick(s.Build, x => { Save(s with { Build = x }); face.Paint(); }, (0.9, "Slim"), (1, "Medium"), (1.2, "Large")));
        AutomationProperties.SetName(looks.Children[2], "Hair"); AutomationProperties.SetName(looks.Children[3], "Build"); looks.VerticalAlignment = VerticalAlignment.Center;
        list.Children.Add(Row(28, face, looks));
        Part("Tallfred");
        Item("Tallfred on the desktop", "A small Tallfred above your other windows. Drag it anywhere.", Switch(s.Companion, x => Save(s with { Companion = x })));
        Item("Who keeps you company", "The person sits the way you sit, live. The giraffe slumps when you do.", Pick(s.Buddy, x => Save(s with { Buddy = x }), ("giraffe", "Tallfred the giraffe"), ("person", "3D person")));
        Item("Size on the desktop", "", Pick(s.Size, x => Save(s with { Size = x }), (0.7, "Small"), (1, "Medium"), (1.35, "Large")));
        Item("Sounds", "A soft wooden tock.", Switch(s.Sounds, x => Save(s with { Sounds = x })));
        Item("Start with Windows", "Opens quietly in the tray.", Switch(s.Autostart, x => Save(s with { Autostart = x })));
        var about = Column(8,
            Text("Tallfred compares you with your own upright. It can’t measure your spine, and a slump now and then does no harm. Changing position often matters more than holding a perfect one.", "Small"),
            Text("Tallfred isn’t medical advice. Stop any move that hurts. See a doctor or physiotherapist about pain that lasts, or about numbness or weakness in an arm or leg.", "Small"));
        about.Margin = new(0, 20, 0, 40); about.MaxWidth = 620; about.HorizontalAlignment = HorizontalAlignment.Left; list.Children.Add(about);
        var title = Text("Settings", "Title"); var scroll = new ScrollViewer { Content = list };
        stage.Children.Add(title); stage.Children.Add(scroll);
        layout = () => { Put(title, Edge, 18); Put(scroll, Edge, 84, W - Edge - 8, H - 84); list.Width = Math.Min(760, W - Edge * 2 - 20); };
    }

    /* ---------- first run ---------- */

    TextBlock Headline(string s) { var t = Text(s, "Tall"); t.FontSize = Math.Clamp(W * 0.074, 50, 92); t.LineHeight = t.FontSize * 0.92; return t; }

    void WelcomePage()
    {
        heldUp = true; puppet.Set(0, 1);
        var head = Headline("Meet Tallfred.\nA bit slack."); var say = Text("A push puppet stands because its string is tight. Tallfred slumps when you do, and stands when you do.", "Lead");
        FrameworkElement act = null!;
        void Place() { head.Measure(new(W * 0.55, 999)); Put(head, Edge, Above - head.DesiredSize.Height - 22, W * 0.55); }
        act = Button("Pull the string", "Main", () =>
        {
            puppet.Set(1); Cheer();
            head.Text = "How should\nTallfred follow you?"; stage.Children.Remove(say); stage.Children.Remove(act);
            Button Choice(string name, string about, string mode)
            {
                var b = Button("", "Row", () =>
                {
                    view!.Settings = view.Settings with { Mode = mode }; Send(new ToHost { Settings = view.Settings });
                    Go(mode == "camera" ? "calibrate" : "now");
                });
                var title = Text(name, "Strong"); title.FontSize = 17;
                b.Content = Column(4, title, Text(about, "Small")); b.Background = Paint("Card"); b.BorderBrush = Paint("Line"); b.Padding = new(18, 14, 18, 14); b.CornerRadius = new(16); b.VerticalContentAlignment = VerticalAlignment.Top;
                AutomationProperties.SetName(b, name); AutomationProperties.SetHelpText(b, about);
                return b;
            }
            var a = Choice("With the camera", "Tallfred mirrors how you sit, live. Pictures are never saved, shown or sent. In a shared office, check the camera rules first.", "camera");
            var c = Choice("Without a camera", "Tallfred loosens as you sit and tightens when you move. You’ll get a quick check-in between breaks.", "timer");
            stage.Children.Add(a); stage.Children.Add(c);
            layout = () => { Place(); double w = (W * 0.54 - Edge) / 2 - 8; Put(a, Edge, Above + 22, w, FloorH - 44); Put(c, Edge + w + 14, Above + 22, w, FloorH - 44); };
            layout(); a.Focus(FocusState.Programmatic);
        });
        foreach (var e in new[] { head, say, act }) stage.Children.Add(e);
        layout = () => { Place(); Put(say, Edge, Above + 42, W * 0.44); Put(act, Edge, Above + 116); };
    }

    void CalibratePage()
    {
        const string how = "Look at the screen you work on, not the camera. Hips back, crown floating up. Tall but comfortable.";
        // Upright first, then one for each other screen, then this person's own slouch. "add" and "slouch" do one part alone.
        bool add = learnWhat == "add", slouch = learnWhat == "slouch", alone = add || slouch; int learned = add ? Math.Max(1, view!.Uprights) : 0; bool partial = false;
        float[]? target = null; var seen = DateTime.MinValue; DateTime? holding = null; bool keep = false;
        var head = Headline(slouch ? "Now slump\nlike you do" : add ? "Show Tallfred\nanother way" : "Show Tallfred\nyour upright"); var say = Text("", "Lead"); AutomationProperties.SetLiveSetting(say, AutomationLiveSetting.Polite);
        var hold = Button(slouch ? "This is my slouch" : add ? "Learn this position" : "This is my upright", "Main", () => { }); hold.IsEnabled = false;
        Button later = null!; later = Button("Later", "Quiet", () => { if (partial) Next(); else if (add || slouch) Go(slouch && !alone ? "now" : "settings"); else if (learned > 0) Slump(); else Go("now"); }); var acts = Row(10, hold, later);
        void Finish() { Go("now"); Cheer(); }
        void Ask(string title, string yes, string no)
        {
            head.Text = title; hold.Content = yes; AutomationProperties.SetName(hold, yes); later.Content = no; AutomationProperties.SetName(later, no);
            layout!(); paint!();
        }
        void Next()
        {
            partial = false; learned++;
            if (add) Finish(); else if (learned >= view!.Screens) Slump(); else Ask("Use another\nscreen?", "Learn this one too", "Done");
        }
        void Slump() { slouch = true; Ask("Now slump\nlike you do", "This is my slouch", "Skip"); }
        // Themselves, in 3D. Until an upright is known it can only follow the head and shoulders; after that it follows the slouch too.
        var me = new Sitter { Person = view!.Settings, Calm = puppet.Calm, Shot = new(-14, 7, 1.24f, 0, 0.84f, 0.06f) }; Sketch mirror = null!;
        mirror = new Sketch("A 3D person who sits the way you are sitting", (g, w, h) =>
        {
            me.Look = Look; me.Draw(g, w, h);
            if (holding is not { } from) return;
            var (at, size) = me.Head(w, h); float r = size * 0.85f; g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Look.Gold, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawArc(pen, at.X - r, at.Y - r, r * 2, r * 2, -90, (float)Math.Clamp((DateTime.Now - from).TotalSeconds / 3.5, 0.01, 1) * 360);
        }, dt => me.Advance(dt) || holding != null)
        { Beat = 0.045, Most = 520 };
        mirror.Unloaded += (_, _) => me.Dispose();
        void Follow()
        {
            bool here = view!.Sensor == "ok" && (DateTime.Now - seen).TotalSeconds < 1.5; me.Shot = me.Shot with { Yaw = slouch ? -40 : -14 };
            bool moved = !here || target == null ? me.Set((Features?)null) : slouch && view.Live != null ? me.Set(view) : me.Set(Posture.Read([.. Enumerable.Range(0, Posture.Points).Select(k => new Point3(target[k * 2], target[k * 2 + 1], 1))]));
            if (moved) mirror.Wake();
        }
        foreach (var e in new FrameworkElement[] { mirror, head, say, acts }) stage.Children.Add(e);
        layout = () =>
        {
            head.Measure(new(W * 0.52, 999)); Put(head, Edge, Above - head.DesiredSize.Height - 22, W * 0.52);
            Put(mirror, W * 0.54, 0, W * 0.42, Above); Put(say, Edge, Above + 42, W * 0.44); Put(acts, Edge, Above + 116);
        };
        paint = () =>
        {
            Follow(); if (holding != null) return;
            bool ok = view!.Sensor == "ok", visible = ok && (DateTime.Now - seen).TotalSeconds < 1.5;
            hold.IsEnabled = visible;
            if (keep && visible) return;
            keep = false;
            string s = !ok ? view.Sensor is "starting" or "off" ? "Starting the camera. The first time takes a few seconds." : Trouble(view.Sensor)
                : !visible ? "Tallfred can’t see you yet. Get your head and both shoulders in the camera’s view. It can stand to one side."
                : slouch ? "Look at your main screen and slump the way you do at the end of a long day."
                : add && !partial ? "Stand, or sit the other way you work, and look at your screen. Tallfred will accept that as upright too."
                : partial ? "Tallfred can’t see both shoulders when you look here, so it will only notice you sliding down or leaning in. Tilt the camera or sit back a little to do better."
                : learned == 0 ? how : "Look at your other screen the way you usually do. Then turning to it won’t count as a slouch.";
            if (say.Text != s) say.Text = s;
        };
        hold.Click += (_, _) => { holding = DateTime.Now; mirror.Wake(); hold.IsEnabled = false; say.Text = "Hold it there and breathe normally."; Send(new ToHost { Calibrate = true, Another = learned > 0, Again = partial, Slouch = slouch }); };
        hear = m =>
        {
            if (m.Pose is { } p) { if (p.Length > 0) { target = p; seen = DateTime.Now; } Follow(); }
            if (m.Calibrated is not { } done) return;
            holding = null;
            if (done)
            {
                if (slouch) { Finish(); return; }
                partial = m.Partial == true;
                if (partial) Ask("Shoulders\nout of view", "Try again", "Keep it"); else Next();
                return;
            }
            keep = true; say.Text = m.Missed switch
            {
                "side" => learned > 0 ? "The camera can’t see enough of your face when you look there. You can leave this one out." : "The camera sees you side-on. Move it closer to the screen you look at, then try again.",
                "same" => "From here that looks the same as your upright. Slump further, or move the camera a little, and try again.",
                "moving" => "Your head was turning. Look at your screen as you normally do for three seconds, and try again.",
                _ => "Tallfred lost sight of you. Keep your head and both shoulders in view for three seconds, and try again.",
            };
        };
        leave = () => Send(new ToHost { WatchPose = false });
        Send(new ToHost { WatchPose = true });
    }
}
