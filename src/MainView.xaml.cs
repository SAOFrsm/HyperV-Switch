using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace HyperSwitch
{
    public partial class MainView : Window
    {
        readonly IHost host;
        readonly Storage files;
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2400) };
        readonly Button[] tabs;
        readonly Grid[] pages;
        readonly Illustration[] illustrations = new Illustration[6];
        Illustration art;
        int page;
        bool dark, loading, writing, closed, shown;
        Snapshot status;
        Button selectedChoice;
        readonly Stopwatch artClock = Stopwatch.StartNew();

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int length);

        internal MainView(IHost host, Storage files, Task<Snapshot> initialStatus = null)
        {
            this.host = host;
            this.files = files;
            InitializeComponent();
            tabs = new[] { NavHome, NavDiag, NavLog };
            pages = new[] { Home, Diag, Logs };
            var area = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, area.Width - 8);
            MinHeight = Math.Min(MinHeight, area.Height - 8);
            Width = Math.Min(Width, area.Width - 12);
            Height = Math.Min(Height, area.Height - 12);
            for (int i = 0; i < tabs.Length; ++i)
            {
                int index = i;
                tabs[i].Click += (s, e) => SelectPage(index);
            }
            MinButton.Click += (s, e) => WindowState = WindowState.Minimized;
            MaxButton.Click += (s, e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            CloseButton.Click += (s, e) => Close();
            Refresh.Click += async (s, e) => await RefreshAll();
            ThemeButton.Click += (s, e) =>
            {
                ApplyTheme(!dark);
                if (!files.Write("theme.txt", dark ? "dark" : "light")) Toast("主题已切换，无法保存偏好。");
                Log(dark ? "已切换为深色主题。" : "已切换为浅色主题。");
            };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); ToastPanel.Visibility = Visibility.Collapsed; };
            ConfigureActions();
            ConfigureDetails();
            Hero.MouseEnter += (s, e) => { if (artClock.ElapsedMilliseconds >= 7000) AnimateArt(); };
            PreviewKeyDown += HandleKeys;
            StateChanged += (s, e) => UpdateWindowState();
            SourceInitialized += (s, e) => ApplyChrome();
            SizeChanged += (s, e) => ArrangeWindow(e.NewSize.Width, e.NewSize.Height);
            Closing += OnClosing;
            Closed += (s, e) =>
            {
                closed = true; toastTimer.Stop(); StopCountdown(); StopActivity();
                if (art != null) art.Stop();
            };
            Loaded += async (s, e) =>
            {
                if (shown) return;
                shown = true;
                await BeginSession(initialStatus);
            };
            Role.Text = host.CanWrite ? "管理员权限" : "只读模式";
            Role.ToolTip = host.CanWrite ? "已获得管理员权限" : "只读模式不会改动启动设置";
            ApplyTheme(files.IsDark());
            ArrangeWindow(Width, Height);
            RenderLastChange();
        }

        internal async Task BeginSession(Task<Snapshot> initialStatus = null)
        {
            Log(host.CanWrite ? "已以管理员身份打开。" : "已进入只读模式。");
            await ReadMain(initialStatus);
        }

        void ApplyChrome()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            try
            {
                int night = dark ? 1 : 0, round = 2;
                DwmSetWindowAttribute(handle, 20, ref night, sizeof(int));
                DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        void UpdateWindowState()
        {
            bool max = WindowState == WindowState.Maximized;
            Scene.Margin = max ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : new Thickness(0);
            MaxButton.ToolTip = max ? "还原" : "最大化";
            MaxIcon.Data = Geometry.Parse(max ? "M1 4 H9 V12 H1Z M4 4 V1 H12 V9 H9" : "M1 1 H11 V11 H1Z");
            if (WindowState == WindowState.Minimized)
            {
                if (art != null) art.Stop();
                StopActivity();
            }
            else if (loading || writing || inspecting) StartActivity();
        }

        // Rows shrink before any labels would collide. Content pages have independent vertical scrolling.
        internal void ArrangeWindow(double width, double height)
        {
            // At high display scaling, even the available desktop may be smaller than our normal minimum.
            var scale = Math.Min(1, Math.Min(width / 660.0, height / 460.0));
            if (scale > 0 && scale < 1)
            {
                var transform = Scene.LayoutTransform as ScaleTransform;
                if (transform == null || Math.Abs(transform.ScaleX - scale) > .0001)
                    Scene.LayoutTransform = new ScaleTransform(scale, scale);
                width /= scale; height /= scale;
            }
            else if (Scene.LayoutTransform != Transform.Identity) Scene.LayoutTransform = Transform.Identity;
            bool compact = width < 745;
            bool notice = Notice.Visibility == Visibility.Visible;
            bool low = height < (notice ? 595 : 535);
            bool tiny = height < (notice ? 532 : 475);
            double horizontal = compact ? 18 : 28;
            double vertical = tiny ? 9 : low ? 14 : notice ? 18 : 24;
            Body.Margin = new Thickness(horizontal, 0, horizontal, 0);
            Home.Margin = new Thickness(0, vertical, 0, vertical);
            var pageInset = Math.Min(18, vertical);
            Diag.Margin = Logs.Margin = new Thickness(0, pageInset, 0, pageInset);
            StatusRow.Height = new GridLength(tiny ? 44 : low ? 54 : 66);
            HeroCopy.Margin = new Thickness(compact ? 22 : 31, 0, 0, 0);
            RuntimeTitle.FontSize = tiny ? 25 : Math.Min(low || compact ? 30 : 36, (width - 2 * horizontal) * .05);
            RuntimeTitle.Margin = tiny ? new Thickness(0, 0, 0, 1) : new Thickness(0, 6, 0, 7);
            RuntimeCaption.FontSize = low ? 14 : 16;
            ModeContext.FontSize = Kicker.FontSize = tiny ? 12 : 14;
            PhasePill.Padding = tiny ? new Thickness(7, 1, 7, 1) : new Thickness(9, 3, 9, 3);
            ChoiceHeading.Margin = new Thickness(0, tiny ? 9 : low ? 13 : notice ? 17 : 24, 0, tiny ? 7 : low ? 9 : 14);
            Choices.Height = tiny ? 72 : low ? 84 : notice ? 94 : 108;
            GameChoice.Padding = DockerChoice.Padding = new Thickness(compact ? 13 : 20, tiny ? 7 : 12, compact ? 12 : 20, tiny ? 7 : 12);
            double size = (tiny || compact) ? 44 : 54;
            GameLabel.Width = GameLabel.Height = DockerLabel.Width = DockerLabel.Height = size;
            Notice.Margin = new Thickness(0, tiny ? 8 : 13, 0, 0);
            Notice.Padding = new Thickness(14, tiny ? 4 : 8, 10, tiny ? 4 : 8);
            Home.RowDefinitions[0].MinHeight = tiny ? 127 : 151;
            Dialog.MaxHeight = Math.Max(240, height - 36);
        }

        void HandleKeys(object sender, KeyEventArgs e)
        {
            if (Overlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { CancelDialog(); e.Handled = true; }
                return;
            }
            if (e.Key == Key.F5)
            {
                e.Handled = true;
                if (Refresh.IsEnabled) Refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key >= Key.D1 && e.Key <= Key.D3) { SelectPage(e.Key - Key.D1); e.Handled = true; }
            if (e.Key == Key.Tab) { SelectPage((page + 1) % 3); e.Handled = true; }
        }

        void PaintTabs()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].SetResourceReference(ForegroundProperty, i == page ? "Accent" : "Muted");
                tabs[i].FontWeight = i == page ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(tabs[i], i == page ? "当前页面" : "");
            }
        }

        internal void SelectPage(int index)
        {
            if (page == index || Overlay.Visibility == Visibility.Visible) return;
            pages[page].Visibility = Visibility.Collapsed;
            page = index;
            pages[page].Visibility = Visibility.Visible;
            PaintTabs();
            Motion.Move(TabPosition, 23 + 84 * index);
            Motion.Reveal(pages[index]);
            if (page == 0) AnimateArt();
            else if (art != null) art.Stop();
            if (index == 1 && !inspected) RequestDetails();
            SyncControls();
        }

        internal void ApplyTheme(bool night)
        {
            dark = night;
            Theme.Apply(Resources, dark);
            ThemeIcon.Data = (Geometry)FindResource(dark ? "SunIcon" : "MoonIcon");
            ThemeButton.ToolTip = dark ? "切换到浅色主题" : "切换到深色主题";
            ApplyChrome();
            PaintTabs();
            RenderStatus();
            if (inspected || inspecting) RenderDetails();
        }

        Brush BrushOf(string key) { return (Brush)FindResource(key); }

        void ShowArt(BootKind emblem)
        {
            bool game = emblem == BootKind.Off, unknown = emblem == BootKind.Unknown;
            int index = (dark ? 3 : 0) + (unknown ? 2 : game ? 1 : 0);
            if (art != null && art == illustrations[index]) return;
            bool changing = art != null && art.Emblem != emblem;
            if (art != null) art.Stop();
            Artwork.Children.Clear();
            ModeGlyph.Data = unknown ? null : (Geometry)FindResource(game ? "GameIcon" : "DockerIcon");
            ModeGlyph.Visibility = unknown ? Visibility.Collapsed : Visibility.Visible;
            art = illustrations[index] ?? (illustrations[index] = new Illustration(dark, emblem, ModeGlyph.Data));
            Artwork.Opacity = unknown ? .65 : 1;
            Artwork.Children.Add(art.Element);
            if (shown || changing) AnimateArt(changing && !unknown);
        }

        void AnimateArt(bool changing = false)
        {
            if (page == 0 && WindowState != WindowState.Minimized && art != null)
            {
                artClock.Restart();
                art.Play(changing);
                if (changing) Motion.Reveal(ModeLine, 5, 230);
            }
        }

        void RenderStatus()
        {
            var emblem = status == null ? BootKind.Unknown : status.Emblem;
            bool game = emblem == BootKind.Off;
            var kind = status == null ? BootKind.Unknown : status.Boot.Kind;
            Resources["Active"] = Resources[emblem == BootKind.Unknown ? "Sub" : game ? "Game" : "Docker"];
            Hero.Background = Theme.Hero(dark, game);
            if (status != null)
            {
                ShowArt(emblem);
                RuntimeTitle.Text = status.Headline;
                RuntimeTitle.ToolTip = status.RuntimeError ?? "Windows 报告的 Hypervisor 实际加载状态，与 BIOS 中的硬件虚拟化开关分开显示。";
                ModeContext.Text = status.ModeContext;
                RuntimeCaption.Text = status.ModeLabel;
                RuntimeCaption.Margin = new Thickness(emblem == BootKind.Unknown ? 12 : 7, 0, 0, 0);
                ModeLine.ToolTip = "本次启动参数  " + status.LaunchLabel + "    ·    启动项 (BCD)  " + status.Boot.Label;
                AutomationProperties.SetName(Artwork, status.ModeContext + " " + status.ModeLabel);
                bool warning = status.Unresolved || status.NeedsRestart || !status.Hypervisor.HasValue || !status.Boot.Known;
                var color = warning ? "Warn" : game ? "Game" : "Docker";
                PhasePill.Visibility = Visibility.Visible;
                PhasePill.Background = BrushOf(color + "Tint");
                PhaseText.Text = status.Phase;
                PhaseIcon.Data = (Geometry)FindResource(status.NeedsRestart ? "ClockIcon"
                    : warning ? "WarnIcon" : status.HasTarget ? "CheckIcon" : "InfoIcon");
                PhaseIcon.StrokeThickness = warning || !status.HasTarget ? 1.55 : 2.1;
                PhaseText.Foreground = PhaseIcon.Stroke = Light.Fill = Halo.Fill = BrushOf(color);
                DockerState.Text = status.DockerLabel;
                DockerState.SetResourceReference(TextBlock.ForegroundProperty, status.Docker == true ? "Game" : "Text");
                WslState.Text = status.WslLabel;
                WslState.SetResourceReference(TextBlock.ForegroundProperty, status.Wsl == true ? "Game" : "Text");
                BootState.Text = status.Boot.Label;
                BootStat.ToolTip = status.Boot.Error ?? ("hypervisorlaunchtype  ·  " + status.Boot.Label);
                RenderNotice();
            }
            bool explicitChoice = kind == BootKind.Auto || kind == BootKind.Off;
            selectedChoice = !explicitChoice ? null : kind == BootKind.Auto ? DockerChoice : GameChoice;
            PaintChoice(GameChoice, GameMark, GameIndicator, "Game");
            PaintChoice(DockerChoice, DockerMark, DockerIndicator, "Docker");
            SyncControls();
        }

        void PaintChoice(Button button, System.Windows.Shapes.Path symbol, Border mark, string color)
        {
            bool chosen = selectedChoice == button;
            button.Background = BrushOf(chosen ? color + "Panel" : "Panel");
            button.BorderBrush = BrushOf(chosen ? color + "Edge" : "Edge");
            symbol.Data = (Geometry)FindResource(chosen ? "CheckIcon" : "ArrowIcon");
            mark.Background = chosen ? BrushOf(color) : Brushes.Transparent;
            symbol.StrokeThickness = chosen ? 2.3 : 1.7;
            symbol.Width = symbol.Height = chosen ? 13 : 18;
            symbol.Stroke = BrushOf(chosen ? "OnAccent" : "Muted");
            button.ToolTip = chosen ? "当前启动设置" : (color == "Game" ? "切换到三角洲模式" : "切换到 Docker 模式");
            bool unavailable = status == null || !host.CanWrite || !status.Boot.Known;
            mark.Visibility = unavailable && !chosen ? Visibility.Hidden : Visibility.Visible;
            button.Opacity = unavailable ? .72 : 1;
            AutomationProperties.SetItemStatus(button, chosen ? "已选作下次启动" : "");
        }

        void RenderNotice()
        {
            string message = null, action = null;
            ChoiceHelp.Text = "芯片图标跟随已保存的模式";
            if (!host.CanWrite)
            {
                message = status.Unresolved ? status.Advice : "只读模式下无法切换，打开管理员模式后可查看完整启动配置。";
                ChoiceHelp.Text = "只读模式下无法切换";
                action = "以管理员打开";
            }
            else if (!status.Boot.Known)
            {
                message = status.Unresolved ? status.Advice : "无法读取启动配置，已暂停切换。详情请查看操作日志。";
                ChoiceHelp.Text = "无法读取启动项，已暂停切换";
                action = "重新读取";
            }
            else if (!status.Hypervisor.HasValue)
            {
                message = "本次运行状态未知。启动项已读取，可在系统检测中查看详情。";
                action = "系统检测";
            }
            else if (status.Mismatch)
            {
                message = status.Advice;
                action = status.NeedsRestart ? "重启电脑" : "查看原因";
                if (status.NeedsRestart) ChoiceHelp.Text = "可在重启前改回原模式";
            }
            else if (status.Boot.Kind == BootKind.Default)
            {
                ChoiceHelp.Text = "当前使用系统默认设置，切换后需重启";
            }
            Notice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
            NoticeIcon.Data = (Geometry)FindResource(status.Unresolved ? "WarnIcon" : status.NeedsRestart ? "ClockIcon" : "InfoIcon");
            NoticeText.Text = message;
            NoticeAction.Content = action;
            Notice.ToolTip = status.Boot.Error;
            ArrangeWindow(ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
        }

        void StartActivity()
        {
            if (!Motion.Enabled || WindowState == WindowState.Minimized || SpinAngle.HasAnimatedProperties) return;
            SpinAngle.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(860))
            {
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        void StopActivity() { SpinAngle.BeginAnimation(RotateTransform.AngleProperty, null); }

        void SyncControls()
        {
            bool lockMain = loading || writing;
            bool canSwitch = !lockMain && host.CanWrite && status != null && status.Boot.Known;
            GameChoice.IsEnabled = canSwitch && GameChoice != selectedChoice;
            DockerChoice.IsEnabled = canSwitch && DockerChoice != selectedChoice;
            NoticeAction.IsEnabled = !lockMain;
            Refresh.IsEnabled = !lockMain && !inspecting;
            RetryDiag.IsEnabled = !inspecting && !lockMain;
            CopyReport.IsEnabled = inspected && !inspecting && status != null;
            if (lockMain || inspecting) StartActivity(); else StopActivity();
            Updated.Text = writing ? "正在核对启动配置…" : loading ? "正在读取系统状态…" : inspecting ? "正在检测系统…"
                : status == null ? "等待刷新" : "更新于 " + status.Captured.ToString("HH:mm:ss");
        }

        async Task RefreshAll()
        {
            if (loading || writing || inspecting) return;
            AnimateArt();
            if (page == 1) await Task.WhenAll(ReadMain(), ReadDetails(true));
            else await ReadMain();
        }

        internal async Task ReadMain(Task<Snapshot> initialStatus = null)
        {
            if (loading || writing || closed) return;
            loading = true;
            SyncControls();
            var watch = Stopwatch.StartNew();
            bool first = status == null;
            try
            {
                var next = await (initialStatus ?? host.ReadStatus());
                if (closed) return;
                status = next;
                Log("已读取状态  ·  Hypervisor " + status.RuntimeLabel + "  ·  BCD " + status.Boot.Label
                    + (initialStatus == null ? "  ·  " + watch.ElapsedMilliseconds + " ms" : ""));
                if (!status.Boot.Known) Log(status.Boot.Error, true);
                if (status.Unresolved) Log(status.Advice, true);
                if (status.Security.Error != null) Log("VBS  ·  " + status.Security.Error, true);
                if (status.RuntimeError != null) Log("Hypervisor  ·  " + status.RuntimeError, true);
            }
            catch (Exception ex)
            {
                files.Report(ex);
                status = new Snapshot { Boot = BootSetting.Failed("读取状态出错。"), RuntimeError = ex.Message };
                Log(ex.Message, true);
            }
            finally
            {
                loading = false;
                if (!closed)
                {
                    RenderStatus();
                    if (inspected || inspecting) RenderDetails();
                    if (first)
                    {
                        Motion.Reveal(HeroCopy, 5);
                        if (!shown) AnimateArt();
                    }
                }
            }
        }

        void Toast(string message)
        {
            toastTimer.Stop();
            ToastMessage.Text = message;
            ToastPanel.Visibility = Visibility.Visible;
            Motion.Reveal(ToastPanel);
            toastTimer.Start();
        }
    }
}
