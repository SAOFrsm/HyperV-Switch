using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace HyperSwitch
{
    internal sealed class CommandResult
    {
        internal int Code;
        internal string Output;
        internal string Reason
        {
            get
            {
                string s = (Output ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
                return s.Length == 0 ? "系统命令失败，退出码 " + Code : s.Substring(0, Math.Min(s.Length, 300));
            }
        }
    }

    internal sealed class WindowsBoot : IBootStore
    {
        internal static bool IsAdmin()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        // Only fixed system utilities and fixed verbs. Never search PATH or invoke a command shell.
        static CommandResult Run(string file, string args)
        {
            try
            {
                var system = Environment.SystemDirectory;
                var encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                var info = new ProcessStartInfo(Path.Combine(system, file), args)
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = system,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = encoding, StandardErrorEncoding = encoding
                };
                using (var p = Process.Start(info))
                {
                    if (p == null) throw new InvalidOperationException("系统命令未能启动。");
                    Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                    Task<string> stderr = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(8000))
                    {
                        try { p.Kill(); } catch (InvalidOperationException) { }
                        return new CommandResult { Code = -1, Output = "系统命令超时，请刷新并核对状态。" };
                    }
                    if (!Task.WaitAll(new Task[] { stdout, stderr }, 1500))
                        return new CommandResult { Code = -1, Output = "读取命令结果超时，请刷新。" };
                    return new CommandResult { Code = p.ExitCode, Output = (stdout.Result + "\n" + stderr.Result).Trim() };
                }
            }
            catch (Exception ex) { return new CommandResult { Code = -1, Output = ex.Message }; }
        }

        public BootSetting Read()
        {
            if (!IsAdmin()) return BootSetting.Failed("需要管理员权限才能读取启动设置。");
            var r = Run("bcdedit.exe", "/enum {current}");
            if (r.Code == 0) return BootSetting.Parse(r.Output);
            // On some Windows builds the virtual {current} ID fails to resolve as a command argument.
            if (r.Code > 0) r = Run("bcdedit.exe", "/enum OSLOADER");
            return r.Code == 0 ? BootSetting.Parse(r.Output) : BootSetting.Failed(r.Reason);
        }

        public string Set(BootKind target)
        {
            if (!IsAdmin()) return "修改启动项需要管理员权限。";
            string args;
            switch (target)
            {
                case BootKind.Off: args = "/set hypervisorlaunchtype off"; break;
                case BootKind.Auto: args = "/set hypervisorlaunchtype auto"; break;
                default: return "不支持此启动配置。";
            }
            var r = Run("bcdedit.exe", args);
            return r.Code == 0 ? null : r.Reason;
        }

        internal string Restart(BootKind expected)
        {
            if ((expected != BootKind.Auto && expected != BootKind.Off) || Read().Kind != expected)
                return "启动设置已改变或无法核对，已取消重启。";
            // The app owns the cancellable delay. Windows /t > 0 would also imply /f.
            var r = Run("shutdown.exe", "/r /t 0");
            return r.Code == 0 ? null : r.Reason;
        }
    }

    // A hung WMI provider must not queue new workers every time someone clicks Refresh.
    internal sealed class SingleQuery<T>
    {
        readonly object gate = new object();
        Task<T> running;
        internal async Task<T> Run(Func<T> query, int milliseconds, Func<string, T> failed)
        {
            Task<T> task;
            lock (gate)
            {
                if (running == null || running.IsCompleted)
                    running = Task.Run(() => { try { return query(); } catch (Exception ex) { return failed(ex.Message); } });
                task = running;
            }
            if (await Task.WhenAny(task, Task.Delay(milliseconds)).ConfigureAwait(false) == task)
                return await task.ConfigureAwait(false);
            return failed("检测超时，请稍后刷新。");
        }
    }

    internal sealed class WindowsHost : IHost
    {
        readonly WindowsBoot boot = new WindowsBoot();
        readonly Storage files;
        readonly SingleQuery<Snapshot> runtime = new SingleQuery<Snapshot>();
        readonly SingleQuery<SecurityReport> security = new SingleQuery<SecurityReport>();
        readonly SingleQuery<AceReport> ace = new SingleQuery<AceReport>();
        readonly SingleQuery<CpuReport> cpu = new SingleQuery<CpuReport>();
        readonly SingleQuery<FeatureReport> features = new SingleQuery<FeatureReport>();
        public bool CanWrite { get; private set; }
        internal WindowsHost(Storage files, bool readOnly)
        {
            this.files = files;
            CanWrite = !readOnly && WindowsBoot.IsAdmin();
        }

        static Snapshot ReadHypervisor()
        {
            var result = new Snapshot();
            using (var q = Diagnostics.Wmi("SELECT HypervisorPresent FROM Win32_ComputerSystem"))
            using (var rows = q.Get())
                foreach (ManagementObject row in rows)
                    using (row) { result.Hypervisor = row["HypervisorPresent"] as bool?; break; }
            if (!result.Hypervisor.HasValue) result.RuntimeError = "Windows 未返回 Hypervisor 状态。";
            return result;
        }

        public async Task<Snapshot> ReadStatus()
        {
            var hv = runtime.Run(ReadHypervisor, 4000, e => new Snapshot { RuntimeError = e });
            var bcd = Task.Run(() => boot.Read());
            var processes = Task.Run(() => Diagnostics.ReadProcesses(false));
            var guard = security.Run(Diagnostics.Security, 1500, e => new SecurityReport { Error = e });
            await Task.WhenAll(hv, bcd, processes, guard).ConfigureAwait(false);
            var state = new Snapshot
            {
                Launch = Diagnostics.LaunchParameter(), Security = guard.Result,
                Boot = bcd.Result, Hypervisor = hv.Result.Hypervisor, RuntimeError = hv.Result.RuntimeError,
                Docker = processes.Result.Docker, Wsl = processes.Result.Wsl, GenericVm = processes.Result.GenericVm
            };
            state.ChangedThisBoot = files.ChangedThisBoot(state.Boot.Kind);
            return state;
        }

        public Task<ChangeResult> Apply(BootKind expected, BootKind target)
        {
            if (!CanWrite) return Task.FromResult(new ChangeResult { Error = "只读模式无法写入启动项。" });
            return Task.Run(() => BootChange.Apply(boot, expected, target));
        }

        public Task<string> Restart(BootKind expected)
        {
            if (!CanWrite) return Task.FromResult("只读模式无法重启系统。");
            return Task.Run(() => boot.Restart(expected));
        }

        public Task<AceReport> ReadAce()
        {
            return ace.Run(Diagnostics.Ace, 5500, e => new AceReport { Error = e });
        }

        public Task<CpuReport> ReadCpu()
        {
            return cpu.Run(Diagnostics.Cpu, 5500, e => new CpuReport { Error = e });
        }

        public Task<FeatureReport> ReadFeatures(bool refresh)
        {
            return features.Run(() => Diagnostics.Features(files, refresh), 12000, e => new FeatureReport { Error = e });
        }

        public void OpenAce()
        {
            string path = Diagnostics.AcePath();
            if (path == null) throw new DirectoryNotFoundException("没有找到 ACE 安装目录。");
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Process.Start(new ProcessStartInfo(explorer, "\"" + path + "\"") { UseShellExecute = false })) { }
        }

        public void OpenCoreIsolation()
        {
            // Open the same read-only navigation link used by Microsoft's Device Security help.
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Process.Start(new ProcessStartInfo(explorer, "windowsdefender://coreisolation/") { UseShellExecute = false })) { }
        }
    }
}
