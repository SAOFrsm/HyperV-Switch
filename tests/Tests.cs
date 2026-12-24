using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace HyperSwitch
{
    internal sealed class FakeStore : IBootStore
    {
        internal BootKind Initial = BootKind.Auto, After = BootKind.Off;
        internal int Reads, Writes;
        internal string Failure;
        internal BootKind Written;
        public BootSetting Read() { return new BootSetting(++Reads == 1 ? Initial : After); }
        public string Set(BootKind value) { ++Writes; Written = value; return Failure; }
    }

    internal static partial class TestRunner
    {
        static int count;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAILED " + label);
            ++count;
        }

        static void Click(Button b)
        {
            if (b.IsEnabled) b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void TestBoot()
        {
            const string loader = "Windows Boot Loader\r\n-------------------\r\nidentifier              {current}\r\ndevice partition=C:\r\n";
            Check(BootSetting.Parse(loader + "hypervisorlaunchtype    Auto\r\n").Kind == BootKind.Auto, "explicit auto");
            Check(BootSetting.Parse(loader + "HYPERVISORLAUNCHTYPE   Off\t\r\n").Kind == BootKind.Off, "case + trailing whitespace");
            Check(BootSetting.Parse("Windows 启动加载器\n-----\n标识符  {current}\nhypervisorlaunchtype   自动").Kind == BootKind.Auto, "Chinese auto");
            Check(BootSetting.Parse("標識符  {current}\nhypervisorlaunchtype   關閉").Kind == BootKind.Off, "traditional Chinese off");
            Check(BootSetting.Parse(loader).Kind == BootKind.Default, "implicit default stays distinct");
            Check(BootSetting.Parse(null).Kind == BootKind.Unknown, "null does not mean auto");
            Check(BootSetting.Parse("access denied").Kind == BootKind.Unknown, "access denied");
            Check(BootSetting.Parse("hypervisorlaunchtype Auto").Kind == BootKind.Unknown, "no loader ID");
            Check(BootSetting.Parse(loader + "hypervisorlaunchtype    Unexpected").Kind == BootKind.Unknown, "unrecognized flag");
            Check(BootSetting.Parse(loader + "hypervisorlaunchtype Auto\r\nhypervisorlaunchtype Off").Kind == BootKind.Unknown, "duplicate");
            var other = loader.Replace("{current}", "{default}") + "hypervisorlaunchtype off";
            Check(BootSetting.Parse(other).Kind == BootKind.Unknown, "never parse a different loader");
            Check(BootSetting.Parse(other + "\r\n\r\n" + loader + "hypervisorlaunchtype Auto").Kind == BootKind.Auto, "select current in multiboot");
            Check(BootSetting.Parse(loader + "\r\n" + loader).Kind == BootKind.Unknown, "ambiguous loader");
            Check(new BootSetting(BootKind.Unknown).Error != null, "unknown has explanation");
            Check(BootSetting.ParseLaunch(null) == BootKind.Unknown, "no current boot evidence");
            Check(BootSetting.ParseLaunch("OTHER=A HYPERVISORLAUNCHTYPE=OFF MORE=0") == BootKind.Off, "Off at boot");
            Check(BootSetting.ParseLaunch("\tHypervisorLaunchType=Auto\r\nTEST") == BootKind.Auto, "Auto at boot");
            foreach (var input in new[] { "OTHER=OFF", "NOTHYPERVISORLAUNCHTYPE=OFF", "HYPERVISORLAUNCHTYPE=OFFLINE",
                "HYPERVISORLAUNCHTYPE=AUTO HYPERVISORLAUNCHTYPE=OFF", "HYPERVISORLAUNCHTYPE=" })
                Check(BootSetting.ParseLaunch(input) == BootKind.Unknown, "ambiguous launch option " + input);

            var fake = new FakeStore();
            var result = BootChange.Apply(fake, BootKind.Auto, BootKind.Off);
            Check(result.Success && result.Changed && result.Actual.Kind == BootKind.Off, "post-write verification");
            Check(fake.Reads == 2 && fake.Writes == 1 && fake.Written == BootKind.Off, "one write between reads");
            fake = new FakeStore { Initial = BootKind.Off, After = BootKind.Auto };
            Check(BootChange.Apply(fake, BootKind.Off, BootKind.Auto).Success && fake.Written == BootKind.Auto, "game to docker");
            fake = new FakeStore { Initial = BootKind.Default, After = BootKind.Auto };
            Check(BootChange.Apply(fake, BootKind.Default, BootKind.Auto).Changed, "explicit opt in from default");
            fake = new FakeStore();
            Check(!BootChange.Apply(fake, BootKind.Unknown, BootKind.Off).Success && fake.Writes == 0, "unknown starting value");
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Default).Success && fake.Writes == 0, "disallow default writes");
            Check(!BootChange.Apply(fake, BootKind.Auto, (BootKind)42).Success && fake.Writes == 0, "disallow invalid target");
            fake = new FakeStore { Initial = BootKind.Unknown };
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Off).Success && fake.Writes == 0, "unknown on fresh read");
            fake = new FakeStore { Initial = BootKind.Off };
            result = BootChange.Apply(fake, BootKind.Auto, BootKind.Off);
            Check(result.Success && !result.Changed && fake.Writes == 0, "other instance already applied");
            fake = new FakeStore { Initial = BootKind.Default };
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Off).Success && fake.Writes == 0, "changed by another app");
            fake = new FakeStore { After = BootKind.Auto };
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Off).Success && fake.Writes == 1, "readback mismatch");
            fake = new FakeStore { After = BootKind.Unknown };
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Off).Success, "readback unavailable");
            fake = new FakeStore { Failure = "access denied" };
            Check(!BootChange.Apply(fake, BootKind.Auto, BootKind.Off).Success && fake.Reads == 2, "failed exit still updates state");
            using (var mutex = new Mutex(false, @"Global\HyperV-Switch.BootChange.v2"))
            {
                if (mutex.WaitOne(1000))
                {
                    try
                    {
                        fake = new FakeStore();
                        result = Task.Run(() => BootChange.Apply(fake, BootKind.Auto, BootKind.Off)).Result;
                        Check(!result.Success && fake.Writes == 0, "cross-thread write exclusion");
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }

            var s = new Snapshot { Boot = new BootSetting(BootKind.Off), Hypervisor = true };
            Check(s.Unresolved && !s.NeedsRestart && s.Phase == "状态不一致", "Off by itself is not pending");
            s.ChangedThisBoot = true;
            Check(s.Emblem == BootKind.Off && s.NeedsRestart && s.Headline == "Hypervisor 已开启", "recent write with no launch parameter");
            s.ChangedThisBoot = false;
            s.Hypervisor = null;
            Check(!s.Mismatch && !s.NeedsRestart && s.RuntimeLabel == "未知", "unknown runtime must stay unknown");
            s.Hypervisor = false;
            Check(!s.Mismatch && s.ModeLabel == "三角洲模式" && s.Headline == "Hypervisor 已关闭", "game ready");
            s.Boot = new BootSetting(BootKind.Auto);
            Check(s.Mismatch && !s.NeedsRestart, "auto without hypervisor is not sufficient proof of a pending change");
            s.ChangedThisBoot = true;
            Check(s.NeedsRestart, "fresh docker setting");
            s.Boot = new BootSetting(BootKind.Default);
            Check(!s.NeedsRestart && !s.Mismatch, "implicit default is not a pending change");
            Check(s.Emblem == BootKind.Unknown, "implicit default has no claimed mode");
            s.Wsl = false; s.GenericVm = true;
            Check(s.WslLabel == "待确认", "vmmem alone is not WSL proof");
            Check(new CpuReport().Virtualization(null) == "未知", "unknown vt");
            Check(new CpuReport { Vt = false }.Virtualization(true) == "已启用", "masked BIOS capability");
            Check(new CpuReport { Vt = false }.Virtualization(null) == "未知", "no false firmware advice");
            Console.WriteLine("Boot state, transitions, invariants: OK");
        }

        static void TestLaunchEvidence()
        {
            var s = DemoHost.AfterRestart();
            Check(s.Unresolved && s.LaunchConflict && !s.NeedsRestart, "Off applied at boot, HVCI running");
            Check(s.Phase == "启动后未生效" && s.Advice.Contains("内存完整性") && !s.Advice.Contains("重启"), "no reboot loop");
            s.ChangedThisBoot = true;
            Check(!s.NeedsRestart, "matching explicit launch beats a stale local record");
            s.Launch = BootKind.Auto; s.ChangedThisBoot = false;
            Check(s.NeedsRestart && !s.Unresolved, "external Off edit since launch");
            s.Launch = BootKind.Off; s.Boot = BootSetting.Failed("只读");
            Check(s.Unresolved && s.ModeContext == "本次启动参数" && s.Emblem == BootKind.Off && !s.HasTarget, "read-only evidence kept separate");
            string report = Diagnostics.Format(s, null, null, null);
            Check(report.Contains("本次启动 hypervisorlaunchtype    Off") && report.Contains("BCD hypervisorlaunchtype    未知")
                && report.Contains("内存完整性 (HVCI)    运行中") && !report.Contains("Docker 模式"), "report after failed switch");
            s.Security = SecurityReport.FromRunning(2u, new uint[] { 1, 3 });
            Check(s.Security.MemoryIntegrity == false && s.Advice.Contains("凭据保护"), "credential guard without HVCI");
            s.Security = SecurityReport.FromRunning((ushort)2, new ushort[] { 3 });
            Check(s.Advice.Contains("VBS") && !s.Advice.Contains("内存完整性"), "other active services");
            s.Security = SecurityReport.FromRunning(null, null);
            Check(s.Security.MemoryIntegrity == null && s.Security.VbsLabel == "未知" && !s.Advice.Contains("仍在使用"), "unknown service evidence");
            s.Security = SecurityReport.FromRunning(1, new ushort[] { 0 });
            Check(s.Security.VbsLabel == "已启用，未运行" && s.Security.MemoryIntegrity == false, "configured is not running");
            s.Security = SecurityReport.FromRunning(7, new ushort[] { 1, 2 });
            Check(s.Security.VbsLabel == "未知" && s.Security.MemoryIntegrity == true && s.Security.CredentialGuard == true,
                "unrecognized status and simultaneous services");
            var kinds = new[] { BootKind.Unknown, BootKind.Default, BootKind.Off, BootKind.Auto };
            foreach (var target in kinds)
            foreach (var launch in new[] { BootKind.Unknown, BootKind.Off, BootKind.Auto })
            foreach (var hv in new bool?[] { true, false, null })
            foreach (bool changed in new[] { true, false })
            {
                s = new Snapshot { Boot = new BootSetting(target), Launch = launch, Hypervisor = hv, ChangedThisBoot = changed };
                Check(!(s.Unresolved && s.NeedsRestart), "reboot and investigation are mutually exclusive");
                if (hv == null || target == BootKind.Default || target == BootKind.Unknown || hv == (target == BootKind.Auto))
                    Check(!s.NeedsRestart, "never recommend a redundant restart");
                else if (launch == target) Check(!s.NeedsRestart && s.Unresolved, "already booted into requested setting");
                else Check(s.NeedsRestart == (launch != BootKind.Unknown || changed), "pending requires evidence");
                if (s.HasTarget) Check(s.Emblem == target, "emblem follows saved BCD");
            }
            Console.WriteLine("Boot parameters, service evidence and restart matrix: OK");
        }

        static void TestOptionsAndStorage()
        {
            Check(Options.Parse(new string[0]).Gui, "default GUI");
            Check(Options.Parse(new[] { "-mode", "STATUS" }).Mode == "status", "case-insensitive status");
            Check(Options.Parse(new[] { "-mode", "off", "-SkipRebootConfirm" }).SkipReboot, "skip reboot");
            Check(Options.Parse(new[] { "-mode", "toggle", "-ReadOnly" }) == null, "no writes from read-only");
            Check(Options.Parse(new[] { "-mode", "auto", "-mode", "off" }) == null, "duplicate mode rejected");
            Check(Options.Parse(new[] { "-mode" }) == null, "incomplete mode rejected");
            Check(Options.Parse(new[] { "-mode", "unknown" }) == null, "only listed modes accepted");
            Check(Options.Parse(new[] { "-other" }) == null, "unknown options rejected");
            var path = Path.Combine(Output, "isolated");
            var files = new Storage(path);
            Check(files.Write("theme.txt", "dark") && files.IsDark(), "v1 dark preference");
            Check(files.Write("theme.txt", "light") && !files.IsDark(), "toggle preference");
            Check(files.Write("last-state.txt", "2026-12-22 09:19:30 | off | 三角洲模式（关闭虚拟化）"), "legacy note");
            BootKind kind;
            Check(files.LastChange(out kind).HasValue && kind == BootKind.Off, "v1 note parsed");
            files.Write("last-state.txt", "invalid | off | invalid");
            Check(!files.LastChange(out kind).HasValue && kind == BootKind.Unknown, "bad note safely ignored");
            files.Remember(BootKind.Auto);
            Check(files.ChangedThisBoot(BootKind.Auto) && !files.ChangedThisBoot(BootKind.Off), "same boot only");
            files.Report(new InvalidOperationException("test logging"));
            Check(files.Read("error.log").Contains("test logging"), "error log");

            var now = DateTime.UtcNow;
            var lastBoot = now.AddHours(-10);
            var data = new FeatureReport { Captured = now.AddMinutes(-5) };
            data.State[0] = 1; data.State[1] = 2;
            var cached = FeatureReport.Decode(data.Encode(), now, lastBoot);
            Check(cached != null && cached.FromCache && cached.State[1] == 2 && cached.Label(2) == "未知", "feature cache hit");
            Check(FeatureReport.Decode(data.Encode(), now, now.AddMinutes(-1)) == null, "cache invalid after reboot");
            Check(FeatureReport.Decode(data.Encode(), now.AddHours(7), lastBoot) == null, "cache TTL");
            Check(FeatureReport.Decode(data.Encode(), now.AddHours(-1), lastBoot) == null, "future cache invalid");
            Check(FeatureReport.Decode("broken", now, lastBoot) == null, "bad cache ignored");
            Check(FeatureReport.Decode(now.Ticks + "|50|1|1", now, lastBoot) == null, "unexpected feature state");
            Check(FeatureReport.Decode(now.Ticks + "|-1|-1|-1", now, lastBoot) == null, "empty cache rejected");
            var reads = new SingleQuery<int>();
            int calls = 0;
            using (var gate = new ManualResetEventSlim(false))
            {
                var first = reads.Run(() => { Interlocked.Increment(ref calls); gate.Wait(2000); return 42; }, 50, e => -1);
                Check(first.Result == -1, "slow provider times out");
                var second = reads.Run(() => { ++calls; return 84; }, 1000, e => -1);
                gate.Set();
                Check(second.Result == 42 && calls == 1, "timed out query reused instead of piling up");
            }
            Check(reads.Run(() => { throw new Exception(); }, 1000, e => -5).Result == -5, "bad provider contained");
            Console.WriteLine("CLI, preferences, cache, provider timeout: OK");
        }

        static void PumpUntil(Func<bool> complete, int timeout = 2500)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(8) };
            var watch = Stopwatch.StartNew();
            timer.Tick += (s, e) =>
            {
                if (complete() || watch.ElapsedMilliseconds >= timeout) frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            if (!complete()) throw new TimeoutException("Dispatcher timed out");
        }

        static void TestActions()
        {
            var host = new DemoHost();
            var v = View(host);
            Check(host.ReadCount == 1 && host.FeatureCount == 0, "one initial status, deferred diagnostics");
            Check(v.GameChoice.IsEnabled && !v.DockerChoice.IsEnabled, "current setting cannot be applied twice");
            bool old = v.ThemeButton.ToolTip.ToString().Contains("浅色");
            v.ApplyTheme(!old);
            Check(host.ReadCount == 1 && host.FeatureCount == 0, "theme has no probes");
            Click(v.GameChoice);
            var dockerArt = v.Artwork.Children[0];
            Check(v.Overlay.Visibility == Visibility.Visible && v.CautionText.Text.Contains("Docker"), "warn if Docker active");
            Check(host.ChangeCount == 0, "opening the dialog is read-only");
            Click(v.CancelButton);
            Check(v.Overlay.Visibility == Visibility.Collapsed && host.ChangeCount == 0, "cancel changes nothing");
            Check(v.Artwork.Children[0] == dockerArt && v.ModeGlyph.Data == v.FindResource("DockerIcon"), "cancel keeps whale chip");
            Click(v.GameChoice); Click(v.ConfirmButton);
            Check(host.ChangeCount == 1 && host.RestartCount == 0 && v.Notice.Visibility == Visibility.Visible, "save separately from restart");
            Check(v.RuntimeTitle.Text == "Hypervisor 已开启" && v.BootState.Text == "Off"
                && v.ModeContext.Text == "目标模式" && v.RuntimeCaption.Text == "三角洲模式", "separate live state and selected BCD");
            Check(v.Artwork.Children[0] != dockerArt && v.ModeGlyph.Data == v.FindResource("GameIcon")
                && v.PhaseText.Text == "待重启" && v.Overlay.Visibility == Visibility.Collapsed, "verified edit reveals game chip immediately");
            Check(!v.GameChoice.IsEnabled && v.DockerChoice.IsEnabled, "undo path available");
            Check(v.NoticeAction.Content.ToString() == "重启电脑" && host.RestartCount == 0, "explicit restart action");
            Click(v.NoticeAction); Click(v.ConfirmButton);
            Check(v.DelayTrack.Visibility == Visibility.Visible && host.RestartCount == 0, "confirmation starts local countdown");
            v.UpdateCountdown(15).Wait();
            Check(Math.Abs(v.DelayProgress.ScaleX - .5) < .01 && v.DialogTitle.Text.Contains("15"), "countdown progress");
            Click(v.CancelButton); v.UpdateCountdown(30.2).Wait();
            Check(host.RestartCount == 0, "cancel disarms countdown");
            Click(v.DockerChoice); Click(v.ConfirmButton);
            Check(host.ChangeCount == 2 && v.Overlay.Visibility == Visibility.Collapsed &&
                v.Notice.Visibility == Visibility.Collapsed && host.RestartCount == 0, "reverting current boot suppresses restart");
            Check(v.Artwork.Children[0] == dockerArt && v.PhaseText.Text == "已生效", "revert restores cached Docker chip");
            host.FailChange = true;
            Click(v.GameChoice); Click(v.ConfirmButton);
            Check(v.DialogTitle.Text.Contains("未完成") && !v.ConfirmButton.IsEnabled && host.RestartCount == 0, "verification failure");
            Check(v.Artwork.Children[0] == dockerArt, "write failure does not select unverified chip");
            Click(v.CancelButton);
            host.FailChange = false;
            Click(v.GameChoice); Click(v.ConfirmButton); Click(v.NoticeAction); Click(v.ConfirmButton);
            v.UpdateCountdown(55).Wait();
            Check(host.RestartCount == 0 && v.DialogTitle.Text.Contains("未完成"), "late tick does not restart after sleep");
            Click(v.CancelButton);
            host.FailedRestart = true;
            Click(v.NoticeAction); Click(v.ConfirmButton); v.UpdateCountdown(30.1).Wait();
            Check(v.DialogBody.Text == "重启失败" && host.RestartCount == 1, "restart failure is shown");
            Click(v.CancelButton);
            host.FailedRestart = false;
            Click(v.NoticeAction); Click(v.ConfirmButton); v.UpdateCountdown(30).Wait(); v.UpdateCountdown(31).Wait();
            Check(host.RestartCount == 2 && v.Overlay.Visibility == Visibility.Collapsed, "one simulated restart per countdown");
            Click(v.NavDiag);
            Check(host.FeatureCount == 1 && v.CopyReport.IsEnabled, "lazy load");
            Click(v.NavHome); Click(v.NavDiag);
            Check(host.FeatureCount == 1, "switching tabs reuses session result");
            Click(v.RetryDiag);
            Check(host.FeatureCount == 2 && host.ReadCount == 2, "explicit refresh invalidates lazy state");
            host.LongList = true; Click(v.RetryDiag);
            Layout(v, 816, 602);
            var more = v.AceFields.Children.OfType<Button>().Single();
            Check(more.Content.ToString().Contains("9") && v.DiagScroll.ScrollableHeight < 2, "long driver list folded");
            Click(more); Layout(v, 816, 602);
            Check(v.DiagScroll.ScrollableHeight > 10, "expand driver list");
            Click(v.AceFields.Children.OfType<Button>().Single()); Layout(v, 816, 602);
            Check(v.DiagScroll.ScrollableHeight < 2, "collapse list after inspection");
            host.BadDiagnostics = true; Click(v.RetryDiag);
            Check(v.AceState.Text == "检测失败" && v.CacheText.Text == "读取失败" && v.RetryDiag.IsEnabled,
                "diagnostic failure isolated and retryable");
            Click(v.NavLog); Click(v.ClearLog);
            Check(!v.CopyLog.IsEnabled, "session log emptied");
            for (int i = 0; i < 105; ++i) v.ReadMain().GetAwaiter().GetResult();
            Check(v.LogItems.Children.Count == 100, "session history bounded");
            v.SelectPage(0);
            Click(v.NoticeAction); Click(v.ConfirmButton);
            v.Close(); v.UpdateCountdown(30).Wait();
            Check(host.RestartCount == 2, "close cancels countdown");

            host = new DemoHost(false, BootKind.Off) { CanWrite = false };
            v = View(host);
            v.AskChange(BootKind.Auto);
            Check(!v.DockerChoice.IsEnabled && v.Overlay.Visibility == Visibility.Collapsed && host.ChangeCount == 0, "read-only mode");
            v.Close();
            host = new DemoHost(true, BootKind.Unknown);
            v = View(host); v.AskChange(BootKind.Off);
            Check(!v.GameChoice.IsEnabled && !v.DockerChoice.IsEnabled && host.ChangeCount == 0, "fail closed on unreadable BCD");
            v.Close();
            host = new DemoHost(false, BootKind.Off);
            v = View(host); Click(v.DockerChoice); Click(v.ConfirmButton);
            Check(host.ChangeCount == 1 && v.BootState.Text == "Auto" && v.RuntimeTitle.Text == "Hypervisor 已关闭"
                && v.ModeGlyph.Data == v.FindResource("DockerIcon") && v.PhaseText.Text == "待重启", "docker pending");
            v.Close();
            host = new DemoHost { Data = DemoHost.AfterRestart() };
            v = View(host);
            Check(v.NoticeAction.Content.ToString() == "查看原因" && v.NoticeText.Text.Contains("内存完整性")
                && v.RuntimeTitle.Text == "Hypervisor 仍在运行" && v.ModeGlyph.Data == v.FindResource("GameIcon"), "no false Docker mode after Off reboot");
            Click(v.NoticeAction);
            Check(v.DialogBody.Text.Contains("HVCI") && v.DelayTrack.Visibility == Visibility.Collapsed, "action explains cause");
            Click(v.ConfirmButton);
            Check(host.SecurityPageCount == 1 && host.RestartCount == 0 && host.ChangeCount == 0, "security page only after explicit click");
            Click(v.DockerChoice); Click(v.ConfirmButton);
            Click(v.GameChoice); Click(v.ConfirmButton);
            Check(v.NoticeAction.Content.ToString() == "查看原因" && v.Overlay.Visibility == Visibility.Collapsed, "redo already booted Off does not prompt restart");
            host.Data = new DemoHost(false, BootKind.Auto).Data; Click(v.Refresh);
            Click(v.NoticeAction); Click(v.ConfirmButton);
            Check(v.Diag.Visibility == Visibility.Visible && host.RestartCount == 0 && host.SecurityPageCount == 1, "Auto mismatch opens diagnostics");
            v.Close();
            Console.WriteLine("Simulated UI actions, restart and diagnostics: OK");
        }

        static void TestAsync()
        {
            var prev = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                var host = new DemoHost { Delay = 110 };
                var first = host.ReadStatus();
                var v = new MainView(host, new Storage(Path.Combine(Output, "test-async")), first);
                var start = v.BeginSession(first);
                Check(!v.GameChoice.IsEnabled && !v.Refresh.IsEnabled, "startup interlock");
                PumpUntil(() => start.IsCompleted); start.GetAwaiter().GetResult();
                Check(host.ReadCount == 1, "preloaded snapshot used exactly once");
                Click(v.NavDiag);
                Check(!v.RetryDiag.IsEnabled && !v.CopyReport.IsEnabled && !v.Refresh.IsEnabled, "diagnostic refresh interlock");
                Click(v.NavHome);
                Check(v.Home.Visibility == Visibility.Visible && v.GameChoice.IsEnabled, "navigation during asynchronous WMI");
                PumpUntil(() => v.RetryDiag.IsEnabled);
                Check(host.FeatureCount == 1, "one lazy request");
                Click(v.GameChoice); Click(v.ConfirmButton); Click(v.ConfirmButton);
                Check(host.ChangeCount == 1 && !v.CancelButton.IsEnabled && !v.GameChoice.IsEnabled, "double click guarded");
                PumpUntil(() => v.Overlay.Visibility == Visibility.Collapsed);
                Check(host.RestartCount == 0 && v.PhaseText.Text == "待重启" && v.NoticeAction.IsEnabled,
                    "return to the dashboard with no implicit restart from double click");
                v.Close();
                var closing = new MainView(host, new Storage(Path.Combine(Output, "test-async")));
                var late = closing.BeginSession();
                closing.Close(); PumpUntil(() => late.IsCompleted);
                Check(late.Status == TaskStatus.RanToCompletion, "close while status is loading");
            }
            finally { SynchronizationContext.SetSynchronizationContext(prev); }
            Console.WriteLine("Dispatcher concurrency and teardown: OK");
        }

        static void TestCli()
        {
            var storage = new Storage(Path.Combine(Output, "cli"));
            var stdout = Console.Out;
            var stderr = Console.Error;
            var report = new StringWriter();
            try
            {
                Console.SetOut(report);
                Console.SetError(report);
                var host = new DemoHost();
                Check(Program.CommandLine(new Options { Mode = "status" }, host, storage) == 0, "read-only CLI returns zero");
                Check(host.ChangeCount == 0 && host.RestartCount == 0 && report.ToString().Contains("AntiCheatExpert"), "CLI report only");
                var opt = new Options { Mode = "toggle", SkipReboot = true };
                BootKind kind;
                Check(Program.CommandLine(opt, host, storage) == 0 && storage.LastChange(out kind) != null
                    && kind == BootKind.Off && host.RestartCount == 0, "CLI toggle auto to off without restart");
                host.Data = new DemoHost(false, BootKind.Off).Data;
                Check(Program.CommandLine(opt, host, storage) == 0 && storage.LastChange(out kind) != null
                    && kind == BootKind.Auto && host.RestartCount == 0, "CLI toggle off to auto without restart");
                host.Data.Boot = new BootSetting(BootKind.Unknown);
                Check(Program.CommandLine(opt, host, storage) == 1 && host.ChangeCount == 2, "CLI toggle refuses unknown source");
                host.Data.Boot = new BootSetting(BootKind.Off);
                host.FailChange = true;
                Check(Program.CommandLine(opt, host, storage) == 1 && host.RestartCount == 0, "CLI failure returns nonzero");
                var prompt = View(host);
                prompt.PromptAfterCommand(BootKind.Off);
                Check(prompt.DelayTrack.Visibility == Visibility.Collapsed, "CLI restart waits for confirmation");
                Click(prompt.ConfirmButton); Click(prompt.CancelButton); prompt.UpdateCountdown(33).Wait();
                Check(host.RestartCount == 0, "CLI can cancel scheduled operation");
            }
            finally { Console.SetOut(stdout); Console.SetError(stderr); }
            Console.WriteLine("Simulated CLI status, toggle and reboot cancellation: OK");
        }

        static void TestLayouts()
        {
            var host = new DemoHost();
            var v = View(host);
            int layouts = 0;
            foreach (var state in new[] {
                new DemoHost(true, BootKind.Auto).Data, new DemoHost(false, BootKind.Off).Data,
                new DemoHost(true, BootKind.Off).Data, new DemoHost(false, BootKind.Auto).Data,
                new DemoHost(true, BootKind.Default).Data, new DemoHost(null, BootKind.Unknown).Data,
                DemoHost.AfterRestart(), DemoHost.Pending(true), DemoHost.Pending(false),
                new DemoHost(null, BootKind.Auto).Data })
            {
                host.Data = state;
                v.ReadMain().GetAwaiter().GetResult();
                foreach (var size in new[] { new Size(550,350), new Size(622,413), new Size(660,460), new Size(700,500), new Size(720,535), new Size(800,540),
                    new Size(745,595), new Size(710,940), new Size(660,1190), new Size(1160,465),
                    new Size(816,602), new Size(960,690), new Size(1100,795), new Size(1920,1030) })
                {
                    Layout(v, size.Width, size.Height);
                    double bottom = v.Scene.ActualHeight - 54;
                    var last = v.Notice.Visibility == Visibility.Visible ? (FrameworkElement)v.Notice : v.Choices;
                    Check(last.TranslatePoint(new Point(0, last.ActualHeight), v.Scene).Y <= bottom, "footer clearance " + size);
                    Check(v.HeroCopy.ActualHeight + v.StatusRow.ActualHeight <= v.Hero.ActualHeight, "hero clearance " + size);
                    Check(v.GameChoice.ActualWidth > 285 && v.DockerChoice.ActualWidth > 285, "mode width " + size);
                    Check(v.RuntimeTitle.ActualWidth < v.Hero.ActualWidth * .49, "title clearance " + size + " " + v.RuntimeTitle.Text);
                    var chip = (FrameworkElement)v.Artwork.Children[0];
                    var left = chip.TranslatePoint(new Point(chip.ActualWidth * .45, 0), v.Hero).X;
                    var right = v.RuntimeTitle.TranslatePoint(new Point(v.RuntimeTitle.ActualWidth, 0), v.Hero).X;
                    Check(left > right + 10, "chip separated from headline " + size);
                    Check(v.ModeLine.ActualWidth < v.Hero.ActualWidth * .45 && v.PhaseText.ActualHeight > 0, "mode and phase clearance " + size);
                    Check(v.BootState.ActualWidth > 0 && v.WslState.ActualHeight > 0, "status strip");
                    layouts++;
                }
            }
            host.Data = new DemoHost().Data;
            v.ReadMain().GetAwaiter().GetResult();
            v.SelectPage(1);
            Layout(v, 816, 602);
            Check(v.DiagScroll.ScrollableHeight < 2, "default diagnostics fit without scrolling");
            v.Close();
            Console.WriteLine("Responsive layout scenarios: " + layouts + " OK");
        }

        static void Tests()
        {
            TestBoot();
            TestLaunchEvidence();
            TestOptionsAndStorage();
            TestActions();
            TestCli();
            TestAsync();
            TestLayouts();
            Console.WriteLine("PASS: {0} assertions", count);
        }
    }
}
