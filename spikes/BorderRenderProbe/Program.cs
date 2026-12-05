// Spike T2b (descartable): compara técnicas de render de las superficies de la barra.
// Uso: BorderRenderProbe.exe <técnica> [--measure] [--idle 60] [--anim 30] [--hold N] [--animate]
//   técnicas: a | a2 | c-host | c-solid | b1-sys | b1-mica | b1-accent | b1-blur | b1-solid | b2-sys | b2-accent | b2-solid ...
//   --measure  capturas de esquinas (r 4/12/24 sobre claro/oscuro), franja con fondo a rayas, hit-test, CPU/RAM y cierra.
//   --animate  (o PROBE_ANIMATE=1) anima la isla central cada 2 s (150 ms ease-out) hasta cerrar.
//   --hold N   muestra N segundos, guarda una franja y cierra.
// Nunca manda teclas; todas las ventanas son WS_EX_NOACTIVATE (no roban el foco).
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.IO.Path;
using System.Windows.Threading;

namespace BorderRenderProbe;

public static class Program
{
    static string _tech, _file;
    static IBarSurface _bar;
    static Window _bg;
    static Canvas _bgCanvas;
    static string _dir;
    static double _centerW = Geo.CenterSmall;
    static readonly Dictionary<string, object> R = new();
    static List<double> _frameMs;
    static TimeSpan _lastRender;
    static bool _recording;
    static int _toggles;

    [STAThread]
    public static void Main(string[] args)
    {
        _tech = args.Length > 0 ? args[0] : "a";
        _file = _tech + Environment.GetEnvironmentVariable("PROBE_TAG");
        _dir = AppContext.GetData("ProbeDir") as string ?? FindProbeDir();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { File.AppendAllText(Path.Combine(_dir, "results", "errors.log"), $"{_tech}: {e.Exception}\n"); e.Handled = true; app.Shutdown(1); };
        app.Startup += async (_, _) => await Run(args);
        app.Run();
    }

    static string FindProbeDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "BorderRenderProbe.csproj"))) d = d.Parent;
        return d?.FullName ?? AppContext.BaseDirectory;
    }

    static IBarSurface Create(string t) => t switch
    {
        "a" => new SingleWindowSurface(t, layered: true, composition: false, "solid"),
        "a2" => new SingleWindowSurface(t, layered: false, composition: false, "solid"),
        "c-host" => new SingleWindowSurface(t, layered: false, composition: true, "host"),
        "c-solid" => new SingleWindowSurface(t, layered: false, composition: true, "solid"),
        "c2-host" => new SingleWindowSurface(t, layered: false, composition: true, "host", split: true),
        "c2-solid" => new SingleWindowSurface(t, layered: false, composition: true, "solid", split: true),
        "c2-mica" => new SingleWindowSurface(t, layered: false, composition: true, "mica", split: true),
        "c2-hostna" => new SingleWindowSurface(t, layered: false, composition: true, "hostna", split: true),
        _ when t.StartsWith("b1-") => new IslandWindowsSurface(t, region: false, t[3..]),
        _ when t.StartsWith("b2-") => new IslandWindowsSurface(t, region: true, t[3..]),
        _ => throw new ArgumentException(t),
    };

    static async Task Run(string[] args)
    {
        int Arg(string n, int def) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : def; }
        bool measure = args.Contains("--measure");
        bool animate = args.Contains("--animate") || Environment.GetEnvironmentVariable("PROBE_ANIMATE") == "1";
        int hold = Arg("--hold", 0);
        R["tech"] = _tech;

        // Fondo propio detrás de la barra (topmost, debajo de ella): claro, oscuro o a rayas. Sirve de destino del hit-test.
        _bgCanvas = new Canvas();
        _bg = Content.NewWindow(false, new Int32Rect(0, Geo.IslandY - 36, Geo.W, Geo.H + 48));
        _bg.Background = Brushes.Black;
        _bg.Content = _bgCanvas;
        SetBackground("stripes");
        _bg.Show();

        var sw = Stopwatch.StartNew();
        _bar = Create(_tech);
        _bar.Show();
        R["showMs"] = sw.Elapsed.TotalMilliseconds;
        foreach (var h in _bar.Hwnds) Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        await Task.Delay(1500);

        if (animate && !measure)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (_, _) => Toggle();
            t.Start();
        }
        if (args.Contains("--midshots"))
        {
            // Capturas de la isla central durante la animación (hilo aparte, BitBlt a t = 0/30/60/90/120/200 ms), crecer y achicar.
            var c = Geo.Center(Geo.CenterBig);
            int x0 = c.X - 20, w = c.Width + 40, y0 = Geo.IslandY - 6, h = Geo.H + 12;
            var all = new List<int[]>();
            for (int k = 0; k < 2; k++)
            {
                await Task.Delay(800);
                var frames = new List<int[]>();
                var th = new Thread(() =>
                {
                    var s = Stopwatch.StartNew();
                    foreach (var t in new[] { 0, 30, 60, 90, 120, 200 })
                    {
                        while (s.Elapsed.TotalMilliseconds < t) Thread.SpinWait(50);
                        frames.Add(Native.CaptureScreen(x0, y0, w, h));
                    }
                });
                Toggle();
                th.Start();
                await Task.Run(th.Join);
                all.AddRange(frames);
            }
            var o = new int[w * (h + 2) * all.Count];
            Array.Fill(o, unchecked((int)0xFFFF00FF));
            for (int i = 0; i < all.Count; i++) Array.Copy(all[i], 0, o, i * (h + 2) * w, w * h);
            SavePng(Path.Combine(_dir, "shots", $"{_file}_midanim.png"), o, w, (h + 2) * all.Count);
            Quit();
            return;
        }
        if (hold > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(hold));
            SavePng(Path.Combine(_dir, "shots", $"{_file}_hold.png"), Native.CaptureScreen(0, Geo.IslandY - 36, Geo.W, Geo.H + 48), Geo.W, Geo.H + 48);
            Quit();
            return;
        }
        if (measure) await Measure(Arg("--idle", 60), Arg("--anim", 30));
        if (measure) Quit();
    }

    static void Quit()
    {
        _bar.Close(); _bg.Close();
        Application.Current.Shutdown();
    }

    static void SetBackground(string kind)
    {
        _bgCanvas.Children.Clear();
        int w = Geo.W, h = Geo.H + 48;
        if (kind == "light") _bg.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xF3));
        else if (kind == "dark") _bg.Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x14));
        else
        {
            _bg.Background = Brushes.White;
            for (int x = 0; x < w; x += 256)
                _bgCanvas.Children.Add(Pos(new Rectangle { Width = 128, Height = h, Fill = new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)) }, x + 128, 0));
            for (int x = 0; x < w; x += 96)
                _bgCanvas.Children.Add(Pos(new TextBlock { Text = "Zero", FontSize = 30, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(x / 96 % 3 == 0 ? Colors.Red : x / 96 % 3 == 1 ? Colors.Lime : Colors.DodgerBlue) }, x, 40));
        }
    }

    static UIElement Pos(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }

    static void Toggle()
    {
        double from = _centerW, to = _centerW == Geo.CenterSmall ? Geo.CenterBig : Geo.CenterSmall;
        _centerW = to;
        if (_recording) _toggles++;
        if (_recording)
        {
            _lastRender = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
            var stop = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            stop.Tick += (_, _) => { stop.Stop(); CompositionTarget.Rendering -= OnRendering; };
            stop.Start();
        }
        _bar.AnimateCenter(from, to);
    }

    static void OnRendering(object s, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime;
        if (t == _lastRender) return; // mismo cuadro
        if (_lastRender != TimeSpan.Zero) _frameMs.Add((t - _lastRender).TotalMilliseconds);
        _lastRender = t;
    }

    static async Task Measure(int idleS, int animS)
    {
        string shots = Path.Combine(_dir, "shots");
        // 1) Esquinas: radio 4/12/24 sobre claro y oscuro, sin contorno. Recorte 32×32 de la esquina sup. izq. de la isla izquierda, ×6.
        _bar.SetStroke(false);
        var crops = new List<(int[] px, string label)>();
        var aa = new Dictionary<string, object>();
        foreach (var bg in new[] { "light", "dark" })
        {
            SetBackground(bg);
            foreach (int r in new[] { 4, 12, 24 })
            {
                _bar.SetRadius(r);
                await Task.Delay(600);
                var px = Native.CaptureScreen(Geo.Margin - 4, Geo.IslandY - 4, 32, 32);
                crops.Add((px, $"{bg} r{r}"));
                aa[$"{bg}_r{r}"] = AaMetric(px, r);
            }
        }
        R["aa"] = aa;
        SaveGrid(Path.Combine(shots, $"{_file}_corners.png"), crops, 32, 6, 3);
        // 2) Franjas a radio 12 con contorno, sobre los tres fondos (recorte de 1400 px desde la izquierda, incluye la isla central).
        _bar.SetRadius(12); _bar.SetStroke(true);
        foreach (var bg in new[] { "light", "dark", "stripes" })
        {
            SetBackground(bg);
            await Task.Delay(700);
            int x0 = 0, w = Geo.W / 2 + 300, y0 = Geo.IslandY - 16, h = Geo.H + 32;
            SavePng(Path.Combine(shots, $"{_file}_strip_{bg}.png"), Native.CaptureScreen(x0, y0, w, h), w, h);
        }
        // 3) Hit-test (WindowFromPoint) con fondo a rayas.
        var bgH = new WindowInteropHelper(_bg).Handle;
        var barH = _bar.Hwnds;
        string Who(int x, int y)
        {
            nint h = Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = x, Y = y }), 2);
            return h == bgH ? "fondo" : barH.Contains(h) ? "barra" : $"otra({Native.ClassName(h)})";
        }
        var l = Geo.Left; var c = Geo.Center(_centerW);
        R["hit"] = new Dictionary<string, string>
        {
            ["huecoEntreIslas"] = Who(l.X + l.Width + 40, l.Y + Geo.H / 2),
            ["margenArriba"] = Who(l.X + 60, l.Y - 4),
            ["dentroIsla"] = Who(l.X + 10, l.Y + Geo.H / 2),
            ["esquinaFuera(1,1)"] = Who(l.X + 1, l.Y + 1),
            ["bordeCentralSup"] = Who(c.X + c.Width / 2, l.Y + 1),
        };
        // 4) Reposo.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        await Task.Delay(3000);
        var slices = new List<object>();
        for (int s = 0; s < idleS / 10; s++) slices.Add(await Sample(10));
        R["idle"] = await Sample(1);
        R["idleSlices10s"] = slices;
        var p = Process.GetCurrentProcess(); p.Refresh();
        R["privateMB"] = p.PrivateMemorySize64 / 1048576.0;
        R["workingSetMB"] = p.WorkingSet64 / 1048576.0;
        // 5) Animación: alterna el ancho de la isla central cada 2 s.
        _frameMs = new List<double>();
        _recording = true;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Toggle();
        timer.Start();
        R["anim"] = await Sample(animS);
        timer.Stop();
        _recording = false;
        p.Refresh();
        R["privateMBAfterAnim"] = p.PrivateMemorySize64 / 1048576.0;
        R["workingSetMBAfterAnim"] = p.WorkingSet64 / 1048576.0;
        double period = 1000.0 / 179.0;
        R["frames"] = new Dictionary<string, object>
        {
            ["count"] = _frameMs.Count,
            ["meanMs"] = _frameMs.Count > 0 ? _frameMs.Average() : 0,
            ["maxMs"] = _frameMs.Count > 0 ? _frameMs.Max() : 0,
            ["over25ms(60Hz perdido)"] = _frameMs.Count(x => x > 25),
            ["framesPorAnimacion"] = _frameMs.Count / Math.Max(1.0, _toggles),
        };
        await Task.Delay(300);
        File.WriteAllText(Path.Combine(_dir, "results", $"{_file}.json"), JsonSerializer.Serialize(R, new JsonSerializerOptions { WriteIndented = true }));
    }

    static async Task<Dictionary<string, object>> Sample(int seconds)
    {
        var p = Process.GetCurrentProcess();
        nint dwm = 0;
        var d = Process.GetProcessesByName("dwm").FirstOrDefault();
        if (d != null) dwm = Native.OpenProcess(0x1000, false, d.Id);
        ulong c0 = Native.SelfCycles(), dw0 = 0, dw1 = 0;
        if (dwm != 0) Native.QueryProcessCycleTime(dwm, out dw0);
        p.Refresh(); var t0 = p.TotalProcessorTime;
        var sw = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        double secs = sw.Elapsed.TotalSeconds;
        ulong c1 = Native.SelfCycles();
        if (dwm != 0) { Native.QueryProcessCycleTime(dwm, out dw1); Native.CloseHandle(dwm); }
        p.Refresh();
        const double hz = 4691e6;
        return new Dictionary<string, object>
        {
            ["seconds"] = secs,
            ["cyclesPerSec"] = (c1 - c0) / secs,
            ["pctOneCore@4.69GHz"] = (c1 - c0) / secs / hz * 100,
            ["cpuMs"] = (p.TotalProcessorTime - t0).TotalMilliseconds,
            ["dwmCyclesPerSec"] = dwm != 0 ? (dw1 - dw0) / secs : -1,
            ["dwmPctOneCore"] = dwm != 0 ? (dw1 - dw0) / secs / hz * 100 : -1,
        };
    }

    /// <summary>Píxeles intermedios (ni fondo ni relleno, tolerancia 10) en el cuadrado de la esquina: 0 = sin antialiasing.</summary>
    static object AaMetric(int[] px, int r)
    {
        int Get(int x, int y) => px[y * 32 + x];
        int bgc = Get(1, 1);
        int fill = Get(29, 8); // dentro de la isla, arriba de los cuadrados de contenido
        static int Dist(int a, int b) => Math.Max(Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)), Math.Max(Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)), Math.Abs((a & 255) - (b & 255))));
        int inter = 0;
        for (int y = 4; y <= 4 + r && y < 32; y++)
            for (int x = 4; x <= 4 + r && x < 32; x++) if (!(x >= 22 && y >= 12))
            {
                int v = Get(x, y);
                if (Dist(v, bgc) > 10 && Dist(v, fill) > 10) inter++;
            }
        return new { intermediate = inter, contrast = Dist(bgc, fill) };
    }

    static BitmapSource ToBitmap(int[] px, int w, int h) => BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);

    static void SavePng(string path, int[] px, int w, int h)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(ToBitmap(px, w, h)));
        using var f = File.Create(path);
        enc.Save(f);
    }

    /// <summary>Recortes ampliados (vecino más cercano) en una grilla, con 4 px de separación gris.</summary>
    static void SaveGrid(string path, List<(int[] px, string label)> crops, int size, int zoom, int cols)
    {
        int cell = size * zoom, gap = 4;
        int rows = (crops.Count + cols - 1) / cols;
        int W = cols * cell + (cols + 1) * gap, H = rows * cell + (rows + 1) * gap;
        var o = new int[W * H];
        Array.Fill(o, unchecked((int)0xFF808080));
        for (int i = 0; i < crops.Count; i++)
        {
            int ox = gap + (i % cols) * (cell + gap), oy = gap + (i / cols) * (cell + gap);
            for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                    o[(oy + y) * W + ox + x] = crops[i].px[(y / zoom) * size + x / zoom];
        }
        SavePng(path, o, W, H);
    }
}
