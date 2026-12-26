using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HyperSwitch
{
    public partial class MainView
    {
        bool inspecting, inspected, expandDrivers;
        RuntimeReport runtime;
        CpuReport cpu;
        AceReport ace;
        FeatureReport features;
        sealed class Entry
        {
            internal string Time, Message;
            internal bool Warning;
            public override string ToString() { return "[" + Time + "] " + Message; }
        }
        readonly List<Entry> entries = new List<Entry>(16);

        void ConfigureDetails()
        {
            RetryDiag.Click += async (s, e) => await RefreshAll();
            CopyReport.Click += (s, e) => Copy(Diagnostics.Format(status, runtime, cpu, features, ace));
            OpenAce.Click += (s, e) =>
            {
                try { host.OpenAce(); }
                catch (Exception ex) { Log(ex.Message, true); Toast(ex.Message); }
            };
            AceHelp.Click += (s, e) =>
            {
                ShowPrompt("ACE 更新与修复", "1. 退出游戏和启动器。\n2. 使用游戏平台的「修复游戏」或「验证文件完整性」功能。\n3. 完成后重新启动游戏，按客户端提示更新。\n\n如果问题持续，请联系游戏客服并附上报错信息。",
                    null, "ShieldIcon", "Game", null, null, "知道了");
            };
        }

        void ConfigureLog()
        {
            CopyLog.Click += (s, e) => Copy(String.Join(Environment.NewLine, entries));
            ClearLog.Click += (s, e) =>
            {
                entries.Clear();
                LogItems.Children.Clear();
                UpdateLogButtons();
                Toast("本次日志已清空");
            };
            RenderLastChange();
            for (int i = entries.Count - 1; i >= 0; i--) AddRow(entries[i]);
            UpdateLogButtons();
        }

        void Copy(string text)
        {
            try { Clipboard.SetText(text); Toast("已复制到剪贴板"); }
            catch (Exception ex) { Log(ex.Message, true); Toast("剪贴板暂时不可用，请重试。"); }
        }

        void RenderLastChange()
        {
            if (LastChangeText == null) return;
            BootKind kind;
            DateTime? stamp = files.LastChange(out kind);
            LastChangeText.Text = stamp.HasValue ?
                "上次切换    " + stamp.Value.ToString("yyyy-MM-dd  HH:mm:ss") + "    ·    " + BootSetting.Mode(kind)
                : "本次运行记录    ·    关闭程序后仅保留最后一次切换信息";
        }

        void UpdateLogButtons()
        {
            CopyLog.IsEnabled = ClearLog.IsEnabled = entries.Count > 0;
            if (entries.Count == 0)
            {
                var empty = new TextBlock { Text = "暂无操作记录", HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 36, 0, 0), Style = (Style)FindResource("MutedText") };
                LogItems.Children.Add(empty);
            }
        }

        void Log(string message, bool warning = false)
        {
            if (String.IsNullOrEmpty(message) || closed) return;
            var entry = new Entry { Time = DateTime.Now.ToString("HH:mm:ss"), Message = message, Warning = warning };
            entries.Insert(0, entry);
            if (entries.Count > 100) entries.RemoveAt(100);
            if (LogItems == null) return;
            if (entries.Count == 1) LogItems.Children.Clear();
            AddRow(entry);
            if (LogItems.Children.Count > 100) LogItems.Children.RemoveAt(100);
            UpdateLogButtons();
            if (page == 2) LogScroll.ScrollToHome();
        }

        void AddRow(Entry entry)
        {
            var row = new Grid { Margin = new Thickness(8, 11, 8, 11) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var stamp = new TextBlock { Text = entry.Time, FontSize = 13, FontFamily = (FontFamily)FindResource("MonoFont"),
                Margin = new Thickness(0, 3, 0, 0) };
            stamp.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var line = new TextBlock { Text = entry.Message, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
            line.SetResourceReference(TextBlock.ForegroundProperty, entry.Warning ? "Warn" : "Text");
            Grid.SetColumn(line, 1);
            row.Children.Add(stamp);
            row.Children.Add(line);
            LogItems.Children.Insert(0, row);
        }

        async void RequestDetails()
        {
            await ReadDetails(false);
        }

        internal async Task ReadDetails(bool refresh)
        {
            if (inspecting || closed || (inspected && !refresh)) return;
            EnsureDiagnostics();
            inspecting = true;
            runtime = null; cpu = null; ace = null; features = null;
            SyncControls();
            RenderDetails();
            var watch = Stopwatch.StartNew();
            try
            {
                await Task.WhenAll(ReadRuntime(), ReadCpu(), ReadAce(), ReadFeatures(refresh));
                if (closed) return;
                inspected = true;
                Log("系统检测完成  ·  " + watch.ElapsedMilliseconds + " ms"
                    + (features.FromCache ? "  ·  Windows 功能来自缓存" : ""));
                if (runtime.RuntimeError != null) Log("Hypervisor  ·  " + runtime.RuntimeError, true);
                if (runtime.Security.Error != null) Log("VBS  ·  " + runtime.Security.Error, true);
                if (cpu.Error != null) Log("CPU  ·  " + cpu.Error, true);
                if (ace.Error != null) Log("ACE  ·  " + ace.Error, true);
                if (features.Error != null) Log("Windows 功能  ·  " + features.Error, true);
            }
            catch (Exception ex) { Log(ex.Message, true); files.Report(ex); }
            finally
            {
                inspecting = false;
                if (!closed) { RenderDetails(); SyncControls(); }
            }
        }

        async Task ReadRuntime()
        {
            try { runtime = await host.ReadRuntime(); }
            catch (Exception ex) { runtime = new RuntimeReport { RuntimeError = ex.Message }; }
            if (!closed) RenderCpu();
        }

        async Task ReadCpu()
        {
            try { cpu = await host.ReadCpu(); }
            catch (Exception ex) { cpu = new CpuReport { Error = ex.Message }; }
            if (!closed) RenderCpu();
        }

        async Task ReadAce()
        {
            try { ace = await host.ReadAce(); }
            catch (Exception ex) { ace = new AceReport { Error = ex.Message }; }
            if (!closed) RenderAce();
        }

        async Task ReadFeatures(bool refresh)
        {
            try { features = await host.ReadFeatures(refresh); }
            catch (Exception ex) { features = new FeatureReport { Error = ex.Message }; }
            if (!closed) RenderFeatures();
        }

        void Field(StackPanel panel, string name, string value, double width = 122, bool positive = false)
        {
            int gap = panel == AceFields ? 4 : 2;
            var row = new Grid { Margin = new Thickness(0, gap, 0, gap) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var label = new TextBlock { Text = name, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                LineHeight = 20, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 5, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var text = new TextBlock { Text = value ?? "未知", FontSize = 13, LineHeight = 20,
                TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = TextAlignment.Right };
            text.SetResourceReference(TextBlock.ForegroundProperty, positive ? "Game" : "Text");
            row.Children.Add(label); row.Children.Add(text);
            Grid.SetColumn(text, 1);
            panel.Children.Add(row);
        }

        void RenderDetails()
        {
            RenderAce(); RenderCpu(); RenderFeatures();
        }

        void RenderCpu()
        {
            CpuFields.Children.Clear();
            CpuName.Text = cpu == null ? "正在读取处理器信息…" : (cpu.Error != null ? "无法读取处理器信息" : cpu.Name);
            CpuName.ToolTip = cpu == null ? null : cpu.Error;
            bool? hv = runtime == null ? null : runtime.Hypervisor;
            DockerState.Text = runtime == null ? "检测中" : runtime.DockerLabel;
            WslState.Text = runtime == null ? "检测中" : runtime.WslLabel;
            DockerState.SetResourceReference(TextBlock.ForegroundProperty, runtime != null && runtime.Docker == true ? "Game" : "Text");
            WslState.SetResourceReference(TextBlock.ForegroundProperty, runtime != null && runtime.Wsl == true ? "Game" : "Text");
            Field(CpuFields, "Hypervisor", runtime == null ? "检测中" : runtime.RuntimeLabel, 130, hv == true);
            Field(CpuFields, "本次启动参数", runtime == null ? "读取中" : runtime.LaunchLabel);
            Field(CpuFields, "启动项 (BCD)", status == null ? "读取中" : status.Boot.Label);
            Field(CpuFields, "虚拟化安全 (VBS)", runtime == null ? "检测中" : runtime.Security.VbsLabel, 136);
            Field(CpuFields, "内存完整性 (HVCI)", runtime == null ? "检测中" : SecurityReport.Running(runtime.Security.MemoryIntegrity), 136);
            if (runtime != null && runtime.Security.CredentialGuard == true) Field(CpuFields, "凭据保护", "运行中");
            Field(CpuFields, "VT-x / AMD-V", cpu == null ? "检测中" : cpu.Virtualization(hv));
            Field(CpuFields, "SLAT / VM Monitor", cpu == null ? "检测中" : cpu.Capabilities(hv), 132);
            CpuHint.Text = "运行状态仅供查看，模式由 BCD 启动项决定。";
        }

        void RenderFeatures()
        {
            FeatureFields.Children.Clear();
            CacheText.Text = features == null ? "正在检测…" : features.Error != null ? "读取失败" : features.FromCache
                ? "缓存 " + features.Captured.ToLocalTime().ToString("HH:mm") : "实时";
            CacheText.ToolTip = features == null ? null : features.Error ?? "重新检测会跳过缓存。";
            for (int i = 0; i < 3; ++i)
                Field(FeatureFields, FeatureReport.Names[i], features == null ? "—" : features.Label(i), 184, features != null && features.State[i] == 1);
        }

        void RenderAce()
        {
            AceFields.Children.Clear();
            AceState.Text = ace == null ? "检测中" : ace.Summary;
            AceState.SetResourceReference(TextBlock.ForegroundProperty, ace != null && ace.Running == true ? "Game" : "Sub");
            OpenAce.IsEnabled = ace != null && ace.Path != null;
            if (ace == null || ace.Error != null || ace.Path == null)
            {
                AceFields.Children.Add(new TextBlock { Text = ace == null ? "正在读取安装目录和服务…" : ace.Error ??
                    "在常用安装目录中没有找到 ACE。可通过游戏平台检查游戏文件。", TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22, Style = (Style)FindResource("MutedText"), Margin = new Thickness(0, 5, 0, 14) });
                if (ace == null || ace.Error != null) return;
            }
            if (ace.Path != null)
            {
                Field(AceFields, "组件版本", ace.Version, 70);
                Field(AceFields, "安装目录", ace.Path, 67);
            }
            Field(AceFields, "服务", ace.Service + (ace.StartMode == null ? "" : " · " + ace.StartMode), 70, ace.Service == "运行中");
            var drivers = (ace.Drivers ?? "未知").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int shownCount = drivers.Length > 4 && !expandDrivers ? 2 : drivers.Length;
            Field(AceFields, "驱动", String.Join(Environment.NewLine, drivers.Take(shownCount)), 55);
            if (drivers.Length > 4)
            {
                var more = new Button
                {
                    Content = expandDrivers ? "收起驱动列表" : "查看全部 " + drivers.Length + " 个驱动",
                    Style = (Style)FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Right,
                    Padding = new Thickness(7, 3, 0, 3), FontSize = 13
                };
                more.SetResourceReference(ForegroundProperty, "Accent");
                more.Click += (s, e) =>
                {
                    expandDrivers = !expandDrivers;
                    RenderAce();
                    if (!expandDrivers) DiagScroll.ScrollToHome();
                };
                AceFields.Children.Add(more);
            }
            Field(AceFields, "进程", ace.Processes, 57);
            if (ace.Path != null) Field(AceFields, "最近更新", ace.LastUpdate, 76);
        }
    }
}
