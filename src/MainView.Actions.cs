using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HyperSwitch
{
    public partial class MainView
    {
        readonly DispatcherTimer countdown = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        readonly Stopwatch elapsed = new Stopwatch();
        Func<Task> confirm;
        IInputElement previousFocus;
        BootKind restartTarget;
        int shownSeconds;
        bool promptOnly;

        internal void PromptAfterCommand(BootKind target)
        {
            // CLI and desktop use the same opt-in delay. In CLI mode, dismissing returns to the shell.
            promptOnly = true;
            RestartPrompt(target, true);
            Loaded += (s, e) => CancelButton.Focus();
        }

        void ConfigureActions()
        {
            WireChoice(GameChoice, "Game", BootKind.Off);
            WireChoice(DockerChoice, "Docker", BootKind.Auto);
            NoticeAction.Click += async (s, e) =>
            {
                if (!host.CanWrite)
                {
                    try
                    {
                        using (var next = Program.Elevate(new Options())) if (next != null) Close();
                    }
                    catch (Win32Exception ex) { Toast(ex.NativeErrorCode == 1223 ? "已取消管理员授权" : ex.Message); }
                    return;
                }
                if (!status.Boot.Known) { await ReadMain(); return; }
                if (!status.Hypervisor.HasValue) { SelectPage(1); return; }
                RestartPrompt(status.Boot.Kind, false);
            };
            DialogClose.Click += (s, e) => CancelDialog();
            CancelButton.Click += (s, e) => CancelDialog();
            ConfirmButton.Click += async (s, e) =>
            {
                var next = confirm;
                if (writing || next == null) return;
                confirm = null;
                ConfirmButton.IsEnabled = false;
                try { await next(); }
                catch (Exception ex)
                {
                    files.Report(ex);
                    writing = false; StopCountdown(); SyncControls();
                    ShowProblem(ex.Message);
                }
            };
            countdown.Tick += async (s, e) => await UpdateCountdown(elapsed.Elapsed.TotalSeconds);
        }

        internal async Task UpdateCountdown(double elapsedSeconds)
        {
            if (!countdown.IsEnabled || closed) return;
            double left = 30 - elapsedSeconds;
            if (left <= 0)
            {
                StopCountdown();
                if (left < -3) { ShowProblem("计时中断，已取消此次重启。"); return; }
                await SubmitRestart();
                return;
            }
            DelayProgress.ScaleX = left / 30;
            int seconds = (int)Math.Ceiling(left);
            if (shownSeconds != seconds) { shownSeconds = seconds; DialogTitle.Text = seconds + " 秒后重启电脑"; }
        }

        void WireChoice(Button button, string color, BootKind target)
        {
            var shift = new TranslateTransform();
            button.RenderTransform = shift;
            button.MouseEnter += (s, e) =>
            {
                if (!button.IsEnabled) return;
                button.BorderBrush = BrushOf(color + "Edge");
                if (Motion.Enabled)
                {
                    double from = shift.Y;
                    shift.Y = -3;
                    shift.BeginAnimation(TranslateTransform.YProperty, Motion.Tween(from, -3, 160));
                }
            };
            button.MouseLeave += (s, e) =>
            {
                if (selectedChoice != button) button.BorderBrush = BrushOf("Edge");
                double from = shift.Y;
                shift.Y = 0;
                if (Motion.Enabled) shift.BeginAnimation(TranslateTransform.YProperty, Motion.Tween(from, 0, 160));
            };
            button.Click += (s, e) => AskChange(target);
        }

        void ShowPrompt(string title, string body, string caution, string icon, string color,
                        string primary, Func<Task> action, string cancel = "取消")
        {
            if (closed) return;
            if (Overlay.Visibility != Visibility.Visible) previousFocus = Keyboard.FocusedElement;
            Workspace.IsHitTestVisible = false;
            ToastPanel.Visibility = Visibility.Collapsed;
            Overlay.Visibility = Visibility.Visible;
            DialogTitle.Text = title;
            DialogBody.Text = body;
            DialogIcon.Data = (Geometry)FindResource(icon);
            DialogIconBox.Background = BrushOf(color + "Tint");
            DialogIcon.Stroke = icon == "DockerIcon" ? null : BrushOf(color);
            DialogIcon.Fill = icon == "DockerIcon" ? BrushOf(color) : null;
            CautionText.Text = caution;
            Caution.Visibility = String.IsNullOrEmpty(caution) ? Visibility.Collapsed : Visibility.Visible;
            DialogClose.IsEnabled = CancelButton.IsEnabled = true;
            DelayTrack.Visibility = Visibility.Collapsed;
            CancelButton.Content = cancel;
            ConfirmButton.Content = primary;
            ConfirmButton.Background = BrushOf(color == "Warn" ? "Accent" : color);
            ConfirmButton.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            ConfirmButton.IsEnabled = action != null;
            confirm = action;
            Motion.Reveal(Dialog, 12, 195);
            CancelButton.Focus();
        }

        void BusyPrompt(string title)
        {
            DialogTitle.Text = title;
            DialogBody.Text = "正在与 Windows 核对启动配置，请稍候。";
            Caution.Visibility = DelayTrack.Visibility = Visibility.Collapsed;
            DialogClose.IsEnabled = CancelButton.IsEnabled = ConfirmButton.IsEnabled = false;
            ConfirmButton.Visibility = Visibility.Collapsed;
            confirm = null;
        }

        void CancelDialog()
        {
            if (writing) return;
            if (countdown.IsEnabled)
            {
                StopCountdown();
                Log("已取消重启，启动设置保持不变。");
                Toast("已取消重启");
            }
            confirm = null;
            Overlay.Visibility = Visibility.Collapsed;
            Workspace.IsHitTestVisible = true;
            if (previousFocus != null) Keyboard.Focus(previousFocus);
            previousFocus = null;
            if (promptOnly) Close();
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (writing) { e.Cancel = true; return; }
            StopCountdown();
        }

        void ShowProblem(string error)
        {
            Log(error, true);
            ShowPrompt("操作未完成", error, null, "WarnIcon", "Warn", null, null, "知道了");
        }

        internal void AskChange(BootKind target)
        {
            if (loading || writing || status == null || !host.CanWrite || !status.Boot.Known ||
                target == status.Boot.Kind || Overlay.Visibility == Visibility.Visible) return;
            var previous = status.Boot.Kind;
            bool game = target == BootKind.Off;
            bool undo = status.Hypervisor == !game && status.Mismatch;
            string body = game ? "重启后将关闭 Hypervisor，WSL 2、依赖它的 Docker 容器和 Hyper-V 虚拟机将无法运行。"
                : "下次启动允许 Windows 自动加载 Hypervisor，用于 Docker Desktop 和 WSL 2。";
            if (undo) body += "\n这会改回与本次运行状态一致的配置。";
            body += "\n本次操作只保存设置，不会立即重启。";
            string warn = null;
            if (game)
            {
                bool running = status.Docker == true || status.Wsl == true || status.GenericVm;
                warn = (running ? "检测到虚拟机或 Docker 进程，请先保存工作。\n" : "")
                    + "关闭后，内存完整性等安全功能可能受影响。";
            }
            else if (!undo) warn = "若游戏与 Hypervisor 不兼容，重启后可能无法进入游戏。";
            ShowPrompt("切换到" + BootSetting.Mode(target) + "？", body, warn,
                game ? "GameIcon" : "DockerIcon", game ? "Game" : "Docker", "确认切换", () => Commit(previous, target));
        }

        async Task Commit(BootKind previous, BootKind target)
        {
            if (writing || !host.CanWrite) return;
            writing = true; SyncControls();
            BusyPrompt("正在保存启动设置");
            ChangeResult result;
            try { result = await host.Apply(previous, target); }
            catch (Exception ex)
            {
                files.Report(ex);
                result = new ChangeResult { Error = ex.Message };
            }
            finally { writing = false; }
            if (closed) return;
            status.Boot = result.Actual ?? BootSetting.Failed("请重新读取启动项。");
            status.ChangedThisBoot = result.Success && result.Changed;
            if (result.Changed)
            {
                if (!files.Remember(target)) Log("已写入启动项，但无法保存操作记录。", true);
                RenderLastChange();
            }
            RenderStatus();
            if (inspected) RenderDetails();
            if (!result.Success) { ShowProblem(result.Error); return; }
            if (!result.Changed)
            {
                CancelDialog();
                Log("启动设置已是目标模式，未重复写入。");
                Toast("已是目标配置");
                return;
            }
            Log("已保存并核对" + BootSetting.Mode(target) + "  ·  BCD " + result.Actual.Label);
            if (status.Hypervisor == (target == BootKind.Auto))
            {
                CancelDialog();
                Toast("已改回与本次运行一致的设置");
                return;
            }
            RestartPrompt(target, true);
        }

        void RestartPrompt(BootKind target, bool justSaved)
        {
            restartTarget = target;
            ShowPrompt(justSaved ? "启动设置已保存" : "准备重启电脑？",
                "下次启动设置为" + BootSetting.Mode(target) + "。请先保存文件并停止运行中的容器和虚拟机。\n\n选择重启后会开始 30 秒倒计时，期间可以取消。",
                null, "PowerIcon", target == BootKind.Off ? "Game" : "Docker",
                "30 秒后重启", BeginCountdown, "稍后重启");
        }

        Task BeginCountdown()
        {
            ShowPrompt("30 秒后重启电脑", "正在等待重启。点击下方按钮或按 Esc 可取消倒计时，已保存的启动设置会保留。",
                null, "ClockIcon", "Docker", null, null, "取消重启");
            DelayTrack.Visibility = Visibility.Visible;
            DelayProgress.ScaleX = 1; shownSeconds = 30;
            Log("已开始 30 秒重启倒计时。");
            elapsed.Restart(); countdown.Start();
            return Task.FromResult(0);
        }

        void StopCountdown() { countdown.Stop(); elapsed.Reset(); }

        async Task SubmitRestart()
        {
            writing = true; SyncControls(); BusyPrompt("正在请求重启");
            string error;
            try { error = await host.Restart(restartTarget); }
            catch (Exception ex) { files.Report(ex); error = ex.Message; }
            finally { writing = false; SyncControls(); }
            if (error != null) { ShowProblem(error); return; }
            CancelDialog();
            if (promptOnly) return;
            Log("已向 Windows 提交重启请求。");
            Toast("已提交重启请求");
        }
    }
}
