using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HyperSwitch
{
    internal enum BootKind { Unknown, Default, Auto, Off }

    internal sealed class BootSetting
    {
        internal readonly BootKind Kind;
        internal readonly string Error;
        internal BootSetting(BootKind kind, string error = null)
        {
            Kind = kind;
            Error = kind == BootKind.Unknown && String.IsNullOrWhiteSpace(error) ? "无法读取当前启动项。" : error;
        }
        internal bool Known { get { return Kind != BootKind.Unknown; } }
        internal string Label
        {
            get
            {
                switch (Kind)
                {
                    case BootKind.Off: return "Off";
                    case BootKind.Auto: return "Auto";
                    case BootKind.Default: return "系统默认";
                    default: return "未知";
                }
            }
        }
        internal static BootSetting Failed(string error) { return new BootSetting(BootKind.Unknown, error); }

        // SystemStartOptions describes the boot that already happened. It must never
        // substitute for reading the editable {current} loader before a write.
        internal static BootKind ParseLaunch(string options)
        {
            const string key = "HYPERVISORLAUNCHTYPE=";
            var result = BootKind.Unknown;
            if (String.IsNullOrWhiteSpace(options)) return result;
            foreach (var token in options.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!token.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
                if (result != BootKind.Unknown) return BootKind.Unknown;
                switch (token.Substring(key.Length).ToUpperInvariant())
                {
                    case "AUTO": result = BootKind.Auto; break;
                    case "OFF": result = BootKind.Off; break;
                    default: return BootKind.Unknown;
                }
            }
            return result;
        }

        // Read the actual current loader. Do not assume that the first/default OS is the running one.
        internal static BootSetting Parse(string output)
        {
            if (String.IsNullOrWhiteSpace(output)) return Failed("启动项没有返回内容。");
            string[] entries = Regex.Split(output.Trim(), @"(?:\r?\n)[ \t]*(?:\r?\n)+");
            var current = entries.Where(e => Regex.IsMatch(e, @"(?im)^\s*\S+\s+\{current\}[ \t]*\r?$")).ToArray();
            if (current.Length != 1) return Failed("未能识别当前 Windows 启动项。");
            var lines = current[0].Split('\n').Select(s => s.Trim())
                .Where(s => Regex.IsMatch(s, @"(?i)^hypervisorlaunchtype\b")).ToArray();
            if (lines.Length == 0) return new BootSetting(BootKind.Default);
            if (lines.Length == 1)
            {
                string[] fields = Regex.Split(lines[0], @"\s+");
                if (fields.Length == 2)
                {
                    switch (fields[1].ToLowerInvariant())
                    {
                        case "auto": case "自动": case "自動": return new BootSetting(BootKind.Auto);
                        case "off": case "关闭": case "關閉": return new BootSetting(BootKind.Off);
                    }
                }
            }
            return Failed("无法识别 hypervisorlaunchtype 的值，已阻止写入。");
        }

        internal static string Mode(BootKind kind)
        {
            switch (kind)
            {
                case BootKind.Off: return "三角洲模式";
                case BootKind.Auto: return "Docker 模式";
                case BootKind.Default: return "系统默认";
                default: return "未知";
            }
        }
    }

    internal sealed class Snapshot
    {
        internal BootSetting Boot = BootSetting.Failed("正在读取启动项");
        internal BootKind Launch;
        internal SecurityReport Security = new SecurityReport();
        internal bool? Hypervisor, Docker, Wsl;
        internal bool GenericVm;
        internal string RuntimeError;
        internal DateTime Captured = DateTime.Now;
        internal bool ChangedThisBoot;
        internal bool HasTarget { get { return Boot.Kind == BootKind.Auto || Boot.Kind == BootKind.Off; } }
        internal bool HasLaunch { get { return Launch == BootKind.Auto || Launch == BootKind.Off; } }
        internal string LaunchLabel { get { return HasLaunch ? Launch.ToString() : "未读到明确参数"; } }
        // If BCD is inaccessible, the chip can still show a known boot parameter,
        // explicitly labelled as such. Do not infer a Docker selection from VBS.
        internal BootKind Emblem
        {
            get { return HasTarget ? Boot.Kind : !Boot.Known && HasLaunch ? Launch : BootKind.Unknown; }
        }
        internal bool Mismatch
        {
            get { return HasTarget && Hypervisor.HasValue && Hypervisor.Value != (Boot.Kind == BootKind.Auto); }
        }
        internal bool NeedsRestart
        {
            // A matching launch parameter beats a stale note, including when the
            // user changes back to the launch setting in this very session.
            get { return Mismatch && (HasLaunch ? Launch != Boot.Kind : ChangedThisBoot); }
        }
        internal bool LaunchConflict
        {
            get { return HasLaunch && Hypervisor.HasValue && Hypervisor.Value != (Launch == BootKind.Auto); }
        }
        internal bool Unresolved { get { return Mismatch && !NeedsRestart || !Boot.Known && LaunchConflict; } }
        internal string Phase
        {
            get
            {
                if (!Hypervisor.HasValue) return "检测异常";
                if (NeedsRestart) return "待重启";
                if (Unresolved) return LaunchConflict ? "启动后未生效" : "状态不一致";
                if (!Boot.Known) return "启动项未知";
                return HasTarget ? "已生效" : "系统默认";
            }
        }
        internal string Headline
        {
            get
            {
                if (!Hypervisor.HasValue) return "Hypervisor 状态未知";
                if (Unresolved) return Hypervisor.Value ? "Hypervisor 仍在运行" : "Hypervisor 未加载";
                return Hypervisor.Value ? "Hypervisor 已开启" : "Hypervisor 已关闭";
            }
        }
        internal string ModeContext
        {
            get
            {
                if (!HasTarget) return !Boot.Known && HasLaunch ? "本次启动参数" : "启动设置";
                return Mismatch || !Hypervisor.HasValue ? "目标模式" : "当前模式";
            }
        }
        internal string ModeLabel
        {
            get
            {
                if (!HasTarget && !Boot.Known && HasLaunch) return LaunchLabel;
                return BootSetting.Mode(Boot.Kind);
            }
        }
        internal string RuntimeLabel
        {
            get { return Hypervisor == null ? "未知" : Hypervisor.Value ? "已加载" : "未加载"; }
        }
        internal string DockerLabel
        {
            get { return Docker == null ? "未知" : Docker.Value ? "运行中" : "未运行"; }
        }
        internal string WslLabel
        {
            get { return Wsl == null ? "未知" : Wsl.Value ? "运行中" : GenericVm ? "待确认" : "未检测到"; }
        }
        internal string Advice
        {
            get
            {
                if (Unresolved)
                {
                    if (Hypervisor == false) return (LaunchConflict ? "本次已按 Auto 启动。" : "启动项为 Auto。")
                        + "请检查硬件虚拟化和 Windows 虚拟机平台。";
                    var prefix = LaunchConflict ? "本次已按 Off 启动，" : "启动项为 Off，";
                    if (Security.MemoryIntegrity == true) return prefix + "内存完整性仍在使用 Hypervisor。";
                    if (Security.CredentialGuard == true) return prefix + "凭据保护仍在使用 Hypervisor。";
                    if (Security.Vbs == 2) return prefix + "基于虚拟化的安全性 (VBS) 仍在运行。";
                    return prefix + "请检查 Windows 安全功能和虚拟化环境。";
                }
                if (!Boot.Known) return Boot.Error;
                if (!Hypervisor.HasValue) return "未能检测本次运行状态，请刷新后重试。";
                if (NeedsRestart) return "已选择「" + ModeLabel + "」，请重启后确认是否生效。";
                if (Boot.Kind == BootKind.Default) return "未单独指定启动方式，当前使用系统默认设置。";
                return "当前运行状态与启动设置一致。";
            }
        }
    }

    internal interface IBootStore
    {
        BootSetting Read();
        string Set(BootKind target);
    }

    internal sealed class ChangeResult
    {
        internal BootSetting Actual;
        internal bool Changed;
        internal string Error;
        internal bool Success { get { return Error == null; } }
    }

    internal static class BootChange
    {
        // GUI and CLI both use this transaction. No process arguments come from user-entered text.
        internal static ChangeResult Apply(IBootStore store, BootKind expected, BootKind target)
        {
            if (target != BootKind.Auto && target != BootKind.Off)
                return new ChangeResult { Error = "目标启动项无效。" };
            if (expected == BootKind.Unknown)
                return new ChangeResult { Error = "启动设置未知，已阻止写入。请先刷新。" };

            bool acquired = false;
            using (var mutex = new Mutex(false, @"Global\HyperV-Switch.BootChange.v2"))
            {
                try
                {
                    try { acquired = mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) return new ChangeResult { Error = "另一个窗口正在切换模式，请稍后刷新。" };

                    var current = store.Read();
                    if (!current.Known) return new ChangeResult { Actual = current, Error = current.Error };
                    if (current.Kind == target) return new ChangeResult { Actual = current };
                    if (current.Kind != expected)
                        return new ChangeResult { Actual = current, Error = "启动项已在其他位置更改，请核对新状态后再操作。" };

                    string failure = store.Set(target);
                    var after = store.Read();
                    if (failure != null) return new ChangeResult { Actual = after, Error = failure };
                    if (after.Kind != target)
                        return new ChangeResult { Actual = after, Error = "写入后的核对未通过，请刷新并检查启动配置。" };
                    return new ChangeResult { Actual = after, Changed = true };
                }
                finally { if (acquired) mutex.ReleaseMutex(); }
            }
        }
    }

    internal interface IHost
    {
        bool CanWrite { get; }
        Task<Snapshot> ReadStatus();
        Task<ChangeResult> Apply(BootKind expected, BootKind target);
        Task<string> Restart(BootKind expected);
        Task<AceReport> ReadAce();
        Task<CpuReport> ReadCpu();
        Task<FeatureReport> ReadFeatures(bool refresh);
        void OpenAce();
        void OpenCoreIsolation();
    }
}
