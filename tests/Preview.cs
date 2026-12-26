using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HyperSwitch
{
    // Linked into the test executable only. Every action, including restart, is simulated.
    internal sealed class DemoHost : IHost
    {
        internal Snapshot Data;
        internal RuntimeReport Runtime;
        internal int ReadCount, ChangeCount, RestartCount, FeatureCount, RuntimeCount, CpuCount, AceCount;
        internal int Probes { get { return FeatureCount + RuntimeCount + CpuCount + AceCount; } }
        internal bool FailChange, FailedRestart, BadDiagnostics, LongList;
        internal int Delay;
        public bool CanWrite { get; set; }
        internal DemoHost(bool? hv = true, BootKind boot = BootKind.Auto)
        {
            CanWrite = true;
            Data = new Snapshot(new BootSetting(boot)) { Captured = DateTime.Today.AddHours(9).AddMinutes(35).AddSeconds(48) };
            Runtime = new RuntimeReport { Hypervisor = hv, Docker = hv, Wsl = hv,
                Launch = boot == BootKind.Default ? BootKind.Unknown : boot,
                Security = SecurityReport.FromRunning(0, new ushort[] { 0 }) };
        }
        internal static Snapshot Pending(bool game)
        {
            return new Snapshot(new BootSetting(game ? BootKind.Off : BootKind.Auto), game ? BootKind.Auto : BootKind.Off)
                { Captured = DateTime.Today.AddHours(9).AddMinutes(35).AddSeconds(48) };
        }
        internal static DemoHost AfterRestart()
        {
            var host = new DemoHost(true, BootKind.Off);
            host.Runtime.Docker = host.Runtime.Wsl = false;
            host.Runtime.Security = SecurityReport.FromRunning(2, new ushort[] { 2 });
            return host;
        }
        public async Task<RuntimeReport> ReadRuntime()
        {
            ++RuntimeCount;
            if (Delay > 0) await Task.Delay(Delay);
            if (BadDiagnostics) throw new Exception("系统检测超时");
            return Runtime;
        }
        public async Task<Snapshot> ReadStatus()
        {
            ++ReadCount; if (Delay > 0) await Task.Delay(Delay);
            return Data;
        }
        public async Task<ChangeResult> Apply(BootKind expected, BootKind target)
        {
            ++ChangeCount; if (Delay > 0) await Task.Delay(Delay);
            if (FailChange) return new ChangeResult { Error = "未能核对启动项", Actual = Data.Boot };
            if (target == Data.Boot.Kind) return new ChangeResult { Actual = Data.Boot };
            Data = new Snapshot(new BootSetting(target), Data.Original);
            return new ChangeResult { Actual = Data.Boot, Changed = true };
        }
        public Task<string> Restart(BootKind expected)
        {
            ++RestartCount;
            return Task.FromResult(FailedRestart ? "重启失败" : (string)null);
        }
        public async Task<AceReport> ReadAce()
        {
            ++AceCount;
            if (Delay > 0) await Task.Delay(Delay);
            if (BadDiagnostics) throw new Exception("服务访问受限");
            return new AceReport { Path = @"C:\Program Files\AntiCheatExpert", Version = "30.2.2611.249", Service = "已停止",
                StartMode = "手动", Drivers = "ACE-BOOT  运行中\nACE-GAME  运行中\nACE-ADVT  已停止\nACE-SSC-DRV64  已停止"
                    + (LongList ? "\nACE-CORE1  已停止\nACE-CORE2  已停止\nACE-CORE3  已停止\nACE-CORE4  已停止\nACE-CORE5  已停止" : ""),
                Processes = "未检测到", Running = false, LastUpdate = "2026-12-22 09:19" };
        }
        public async Task<CpuReport> ReadCpu()
        {
            ++CpuCount;
            if (Delay > 0) await Task.Delay(Delay);
            if (BadDiagnostics) throw new Exception("处理器检测超时");
            return new CpuReport { Name = "13th Gen Intel(R) Core(TM) i9-13980HX", Vt = true, Slat = true, Extensions = true };
        }
        public async Task<FeatureReport> ReadFeatures(bool refresh)
        {
            ++FeatureCount;
            if (Delay > 0) await Task.Delay(Delay);
            if (BadDiagnostics) throw new Exception("功能检测超时");
            var f = new FeatureReport();
            f.State[0] = 1; f.State[1] = 2; f.State[2] = 1;
            return f;
        }
        public void OpenAce() { }
    }

    internal static partial class TestRunner
    {
        internal static string Output;
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Output = Path.GetFullPath(args.Length > 1 ? args[1] : "tests/output");
                Directory.CreateDirectory(Output);
                if (args.Length > 0 && args[0] == "render") Render();
                else if (args.Length > 0 && args[0] == "reel") Reel();
                else if (args.Length > 0 && args[0] == "bench") Benchmark();
                else if (args.Length > 0 && args[0] == "profile") Profile();
                else if (args.Length > 0 && args[0] == "frames") RecordFrames();
                else if (args.Length > 0 && args[0] == "test") Tests();
                else throw new ArgumentException("Use render | test | bench | profile | frames | reel");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        internal static void Layout(MainView v, double w, double h)
        {
            v.ArrangeWindow(w, h);
            v.Scene.Measure(new Size(w, h));
            v.Scene.Arrange(new Rect(0, 0, w, h));
            v.Scene.UpdateLayout();
        }

        internal static void Capture(MainView v, string name, double w = 816, double h = 602, double dpi = 120)
        {
            Layout(v, w, h);
            var shot = new RenderTargetBitmap((int)Math.Ceiling(w * dpi / 96), (int)Math.Ceiling(h * dpi / 96),
                dpi, dpi, PixelFormats.Pbgra32);
            shot.Render(v.Scene);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(shot));
            using (var f = File.Create(Path.Combine(Output, name + ".png"))) png.Save(f);
            Console.WriteLine("{0} {1} x {2}, hero={3:0}x{4:0} choices.y={5:0} footer.y={6:0} scroll={7:0}",
                name, v.Scene.ActualWidth, v.Scene.ActualHeight, v.Hero.ActualWidth, v.Hero.ActualHeight,
                v.Choices.TranslatePoint(new Point(), v.Scene).Y, v.Scene.ActualHeight - 54, v.DiagScroll == null ? 0 : v.DiagScroll.ScrollableHeight);
        }

        static MainView View(DemoHost host)
        {
            var files = new Storage(Path.Combine(Output, "test-state"));
            var v = new MainView(host, files);
            v.BeginSession().GetAwaiter().GetResult();
            return v;
        }

        static void Render()
        {
            var host = new DemoHost();
            var v = View(host);
            v.ApplyTheme(true);
            Capture(v, "dark");
            Capture(v, "small", 660, 460, 96);
            v.ApplyTheme(false);
            Capture(v, "light-docker");
            CaptureDiagnostics(v, "diag");
            host.LongList = true;
            v.ReadDetails(true).GetAwaiter().GetResult();
            Capture(v, "diag-long");
            v.SelectPage(0);
            host.Data = new DemoHost(false, BootKind.Off).Data;
            v.ReadMain().GetAwaiter().GetResult();
            Capture(v, "light");
            v.ApplyTheme(true);
            Capture(v, "game");
            host.Data = DemoHost.Pending(true);
            v.ReadMain().GetAwaiter().GetResult();
            Capture(v, "pending");
            Capture(v, "small-pending", 660, 460, 96);
            Capture(v, "scaled-pending", 622, 413, 192);
            Capture(v, "large-pending", 1170, 800, 96);
            host.Data = DemoHost.Pending(false); v.ReadMain().GetAwaiter().GetResult();
            Capture(v, "pending-docker");
            var rebooted = DemoHost.AfterRestart();
            host.Data = rebooted.Data; host.Runtime = rebooted.Runtime;
            v.ReadMain().GetAwaiter().GetResult();
            Capture(v, "after-restart");
            Capture(v, "small-game", 660, 460, 96);
            Capture(v, "wide-game", 1360, 900, 96);
            Capture(v, "scaled-game", 622, 413, 192);
            v.ApplyTheme(false); v.ReadDetails(true).GetAwaiter().GetResult();
            CaptureDiagnostics(v, "diag-security");
            Capture(v, "diag-small", 660, 460, 96);
            v.SelectPage(0); v.ApplyTheme(true);
            host.Data = new DemoHost(true, BootKind.Default).Data; v.ReadMain().GetAwaiter().GetResult();
            Capture(v, "default");
            host.Data = new DemoHost().Data; v.ReadMain().GetAwaiter().GetResult();
            v.AskChange(BootKind.Off);
            Capture(v, "confirm");
            v.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            v.AskChange(BootKind.Off);
            Click(v.ConfirmButton); Click(v.NoticeAction); Click(v.ConfirmButton);
            v.UpdateCountdown(12.1).Wait();
            Capture(v, "countdown");
            Click(v.CancelButton);
            v.SelectPage(2);
            Capture(v, "logs");
            var restricted = View(new DemoHost(null, BootKind.Unknown) { CanWrite = false });
            restricted.EndOpening();
            Capture(restricted, "unknown");
            restricted.Close();
            v.Close();
        }

        static void CaptureDiagnostics(MainView v, string name)
        {
            v.SelectPage(1);
            Capture(v, name);
            v.ApplyTheme(true);
            Capture(v, name + "-dark");
            v.ApplyTheme(false);
        }

        // Capture the actual WPF entrance and the settled dashboard. This
        // simulated host never reads or writes the real BCD.
        static void Reel()
        {
            using (var presentation = new HwndSource(new HwndSourceParameters("Opening",1,1) { WindowStyle=0 }))
            using (var dst = File.Create(Path.Combine(Output,"Opening.bgra")))
            {
                presentation.RootVisual = new DrawingVisual();
                var v = View(new DemoHost(false,BootKind.Off));
                Layout(v,816,602);
                var pixels = new byte[816 * 602 * 4];
                var clock = Stopwatch.StartNew();
                for (int i=0;i<80;i++)
                {
                    int target=i*40;
                    if (clock.ElapsedMilliseconds<target) PumpUntil(()=>clock.ElapsedMilliseconds>=target);
                    else Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.Background);
                    var shot=new RenderTargetBitmap(816,602,96,96,PixelFormats.Pbgra32);
                    shot.Render(v.Scene);
                    shot.CopyPixels(pixels,816*4,0);
                    dst.Write(pixels,0,pixels.Length);
                }
                Check(v.OpeningLayer == null, "opening has left the tree");
                v.Close();
            }
        }

        static void Benchmark()
        {
            var clock = Stopwatch.StartNew();
            var v = View(new DemoHost());
            var built = clock.Elapsed.TotalMilliseconds;
            Layout(v, 816, 602);
            var measured = clock.Elapsed.TotalMilliseconds;
            new RenderTargetBitmap(816, 602, 96, 96, PixelFormats.Pbgra32).Render(v.Scene);
            Console.WriteLine("view={0:0}ms layout={1:0}ms rendered={2:0}ms private={3:0}MB", built, measured,
                clock.Elapsed.TotalMilliseconds, Process.GetCurrentProcess().PrivateMemorySize64 / 1048576.0);
            v.Close();
        }

        static void Profile()
        {
            // A hidden presentation source supplies WPF's animation clock without displaying a test window.
            using (var presentation = new HwndSource(new HwndSourceParameters("Animation test", 1, 1) { WindowStyle = 0 }))
            {
                presentation.RootVisual = new DrawingVisual();
                ProfileAnimation();
            }
        }

        static void ProfileAnimation()
        {
            var v = View(new DemoHost());
            Layout(v, 816, 602);
            var clock = Stopwatch.StartNew();
            var lid = (Illustration)v.Artwork.Children[0];
            Console.WriteLine("Animations enabled={0}, render tier={1}, attached={2}", Motion.Enabled, RenderCapability.Tier >> 16, lid.Playing);
            var render = new RenderTargetBitmap(816,602,96,96,PixelFormats.Pbgra32);
            double minimumY = 0, maxReveal = 0;
            for (int i = 0; i < 7; i++)
            {
                int target = 280 * (i + 1);
                PumpUntil(() => clock.ElapsedMilliseconds >= target);
                render.Render(v.Scene);
                minimumY = Math.Min(minimumY, lid.Offset);
                if (v.OpeningLayer != null) maxReveal = Math.Max(maxReveal, v.OpeningLayer.Reveal);
                Console.WriteLine("At {0}ms, top layer Y={1:F3}", clock.ElapsedMilliseconds, lid.Offset);
            }
            Check(Motion.Enabled ? maxReveal > 120 : maxReveal == 0, "opening shutters travel with the animation clock");
            Check(v.OpeningLayer == null && v.HeroScene.Children.Count == 2, "shutters detach after opening");
            PumpUntil(() => clock.ElapsedMilliseconds >= 7000, 6500);
            render.Render(v.Scene);
            Console.WriteLine("Settled Y={0:F3}; spinner={1}", lid.Offset, v.SpinAngle.HasAnimatedProperties);
            Check(Motion.Enabled ? minimumY < -3 : minimumY == 0, "layer follows OS animation preference");
            Check(Math.Abs(lid.Offset) < .05 && !v.SpinAngle.HasAnimatedProperties && !lid.Playing, "idle animations stopped");
            var p = Process.GetCurrentProcess();
            p.Refresh();
            var baseline = p.TotalProcessorTime;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            var frame = new DispatcherFrame();
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
            p.Refresh();
            Console.WriteLine("Idle CPU over 5 s = {0:F2} ms, private={1:F1} MB", (p.TotalProcessorTime - baseline).TotalMilliseconds,
                p.PrivateMemorySize64 / 1048576.0);
            Click(v.Refresh);
            Check((!Motion.Enabled || lid.Playing) && v.OpeningLayer == null, "refresh replays only the radar");
            Click(v.NavLog);
            Check(!lid.Playing, "leaving the home tab stops its animation");
            Click(v.NavHome); v.Close();
            Check(!lid.Playing, "closing releases active animation clocks");
        }

        // Optional demonstration. Runs the compiled view on the WPF clock using only DemoHost data.
        static void RecordFrames()
        {
            using (var presentation = new HwndSource(new HwndSourceParameters("Preview", 1, 1) { WindowStyle = 0 }))
            {
                presentation.RootVisual = new DrawingVisual();
                var docker = new DemoHost();
                var v = View(docker);
                Layout(v, 816, 602);
                var clock = Stopwatch.StartNew();
                int count = 0;
                Action<int> capture = duration =>
                {
                    clock.Restart();
                    int previous = -1;
                    while (clock.ElapsedMilliseconds < duration)
                    {
                        int current = (int)clock.ElapsedMilliseconds;
                        if (current - previous < 48 && previous >= 0)
                            PumpUntil(() => clock.ElapsedMilliseconds >= previous + 48);
                        else
                            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        previous = (int)clock.ElapsedMilliseconds;
                        Layout(v, 816, 602);
                        var frame = new RenderTargetBitmap(816, 602, 96, 96, PixelFormats.Pbgra32);
                        frame.Render(v.Scene);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(frame));
                        using (var stream = File.Create(Path.Combine(Output, count.ToString("D4") + ".png"))) encoder.Save(stream);
                        count++;
                    }
                    Console.WriteLine("Captured {0} frames", count);
                };
                capture(1900);
                Click(v.GameChoice);
                capture(1950);
                Click(v.ConfirmButton);
                capture(2100);
                var restarted = DemoHost.AfterRestart();
                docker.Data = restarted.Data; docker.Runtime = restarted.Runtime;
                Click(v.Refresh);
                capture(2100);
                Click(v.ViewRuntime);
                capture(2250);
                Click(v.NavHome);
                capture(1750);
                v.ApplyTheme(false);
                capture(1500);
                Click(v.DockerChoice);
                capture(1250);
                Click(v.ConfirmButton);
                capture(1850);
                v.Close();
            }
        }
    }
}
