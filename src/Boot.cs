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

    // Only the verified BCD value selects a mode. History controls the reminder only.
    internal sealed class Snapshot
    {
        internal readonly BootSetting Boot;
        internal readonly BootKind Original;
        internal DateTime Captured = DateTime.Now;

        internal Snapshot(BootSetting boot, BootKind? original = null)
        {
            Boot = boot;
            Original = original ?? boot.Kind;
        }

        internal bool HasTarget { get { return Boot.Kind == BootKind.Auto || Boot.Kind == BootKind.Off; } }
        internal BootKind Emblem { get { return HasTarget ? Boot.Kind : BootKind.Unknown; } }
        internal bool NeedsRestart { get { return HasTarget && Boot.Kind != Original; } }
        internal string ModeLabel { get { return BootSetting.Mode(Boot.Kind); } }
        internal string Phase
        {
            get
            {
                if (!Boot.Known) return "读取失败";
                if (!HasTarget) return "未指定";
                return NeedsRestart ? "待重启" : "已设置";
            }
        }
        internal string StartLabel
        {
            get
            {
                if (Boot.Kind == BootKind.Off) return "关闭";
                if (Boot.Kind == BootKind.Auto) return "自动";
                return Boot.Known ? "跟随系统" : "未知";
            }
        }
        internal string Advice
        {
            get
            {
                if (!Boot.Known) return Boot.Error;
                if (!HasTarget) return "当前使用系统默认设置。";
                if (NeedsRestart) return "已保存「" + ModeLabel + "」，请在方便时重启电脑以应用启动设置。";
                return "当前启动项已设为「" + ModeLabel + "」。";
            }
        }

        internal Snapshot After(ChangeResult result, Storage files)
        {
            var actual = result.Actual ?? BootSetting.Failed("请重新读取启动项。");
            if (result.Success && result.Changed) return new Snapshot(actual, Original);
            return new Snapshot(actual, actual.Kind == Boot.Kind ? Original : files.StartingMode(actual.Kind));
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
        Task<RuntimeReport> ReadRuntime();
        Task<AceReport> ReadAce();
        Task<CpuReport> ReadCpu();
        Task<FeatureReport> ReadFeatures(bool refresh);
        void OpenAce();
    }
}
