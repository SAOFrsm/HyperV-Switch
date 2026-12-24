using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using Microsoft.Win32;

namespace HyperSwitch
{
    internal sealed class ProcessReport
    {
        internal bool? Docker, Wsl;
        internal bool GenericVm;
        internal string Ace;
    }

    // Read-only details. This object is never passed to the mode selector or write path.
    internal sealed class RuntimeReport
    {
        internal BootKind Launch;
        internal SecurityReport Security = new SecurityReport();
        internal bool? Hypervisor, Docker, Wsl;
        internal bool GenericVm;
        internal string RuntimeError;
        internal string LaunchLabel
        {
            get { return Launch == BootKind.Auto || Launch == BootKind.Off ? Launch.ToString() : "未读到明确参数"; }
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
    }

    internal sealed class SecurityReport
    {
        internal int? Vbs;
        internal bool? MemoryIntegrity, CredentialGuard;
        internal string Error;

        // Only running services count. A configured feature may be inactive.
        internal static SecurityReport FromRunning(object status, Array running)
        {
            var report = new SecurityReport();
            if (status != null)
            {
                int code = Convert.ToInt32(status, CultureInfo.InvariantCulture);
                if (code >= 0 && code <= 2) report.Vbs = code;
            }
            if (running != null)
            {
                var services = running.Cast<object>().Select(v => Convert.ToInt32(v, CultureInfo.InvariantCulture)).ToArray();
                report.MemoryIntegrity = services.Contains(2);
                report.CredentialGuard = services.Contains(1);
            }
            return report;
        }

        internal string VbsLabel
        {
            get
            {
                switch (Vbs)
                {
                    case 0: return "未启用";
                    case 1: return "已启用，未运行";
                    case 2: return "运行中";
                    default: return "未知";
                }
            }
        }
        internal static string Running(bool? active)
        {
            return !active.HasValue ? "未知" : active.Value ? "运行中" : "未运行";
        }
    }

    internal sealed class AceReport
    {
        internal string Error, Path, Version, Service, StartMode, Drivers, Processes, LastUpdate;
        internal bool? Running;
        internal string Summary
        {
            get
            {
                if (Error != null) return "检测失败";
                if (Running == true) return "运行中";
                if (Path == null) return "未找到目录";
                return Running == false ? "服务已停止" : "状态未知";
            }
        }
        internal string Describe()
        {
            if (Error != null) return Error;
            return String.Join(Environment.NewLine, "ACE 反作弊    " + Summary, "安装目录    " + (Path ?? "未找到"),
                "版本    " + (Version ?? "未知"), "服务    " + (Service ?? "未知") + "  " + StartMode,
                "驱动    " + Drivers, "进程    " + Processes, "最近更新    " + (LastUpdate ?? "未知"));
        }
    }

    internal sealed class CpuReport
    {
        internal string Error, Name;
        internal bool? Vt, Slat, Extensions;
        internal static string Support(bool? flag)
        {
            return flag == null ? "未知" : flag.Value ? "支持" : "未报告支持";
        }
        internal string Virtualization(bool? hv)
        {
            if (hv == true) return "已启用";
            if (!Vt.HasValue || (hv == null && Vt == false)) return "未知";
            return Vt.Value ? "已启用" : "未启用";
        }
        internal string Capabilities(bool? hv)
        {
            if (hv != false && (Slat == false || Extensions == false))
                return "暂无法判断";
            return Support(Slat) + " / " + Support(Extensions);
        }
    }

    internal sealed class FeatureReport
    {
        internal static readonly string[] Keys = { "VirtualMachinePlatform", "HypervisorPlatform", "Microsoft-Hyper-V-All" };
        internal static readonly string[] Names = { "虚拟机平台", "Windows 虚拟机监控程序平台", "Hyper-V" };
        internal readonly int[] State = { -1, -1, -1 };
        internal string Error;
        internal bool FromCache;
        internal DateTime Captured = DateTime.UtcNow;
        internal string Label(int index)
        {
            switch (State[index])
            {
                case 1: return "已启用";
                case 2: return "未启用";
                case 3: return "不可用";
                default: return "未知";
            }
        }
        internal string Encode()
        {
            return Captured.Ticks.ToString(CultureInfo.InvariantCulture) + "|" + String.Join("|", State);
        }
        internal static FeatureReport Decode(string data, DateTime now, DateTime boot)
        {
            string[] parts = data.Split('|');
            long ticks;
            if (parts.Length != 4 || !Int64.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ticks)
                || ticks <= boot.Ticks || ticks > now.Ticks || now.Ticks - ticks > TimeSpan.FromHours(6).Ticks) return null;
            var report = new FeatureReport { Captured = new DateTime(ticks, DateTimeKind.Utc), FromCache = true };
            for (int i = 0; i < 3; i++)
            {
                int state;
                if (!Int32.TryParse(parts[i + 1], out state) || state < -1 || state > 4) return null;
                report.State[i] = state;
            }
            return report.State.All(s => s < 1) ? null : report;
        }
    }

    internal static class Diagnostics
    {
        internal static ManagementObjectSearcher Wmi(string query, string scope = @"root\CIMV2")
        {
            return new ManagementObjectSearcher(scope, query, new EnumerationOptions
            {
                ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(10)
            });
        }

        internal static BootKind LaunchParameter()
        {
            try
            {
                var value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control", "SystemStartOptions", null);
                return BootSetting.ParseLaunch(value as string);
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
            return BootKind.Unknown;
        }

        internal static SecurityReport Security()
        {
            using (var query = Wmi("SELECT VirtualizationBasedSecurityStatus,SecurityServicesRunning FROM Win32_DeviceGuard",
                @"root\Microsoft\Windows\DeviceGuard"))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row) return SecurityReport.FromRunning(row["VirtualizationBasedSecurityStatus"], row["SecurityServicesRunning"] as Array);
            return new SecurityReport { Error = "Windows 未返回虚拟化安全状态。" };
        }

        internal static ProcessReport ReadProcesses(bool includeAce)
        {
            var report = new ProcessReport();
            try
            {
                var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                bool docker = false, wsl = false;
                foreach (var process in Process.GetProcesses())
                using (process)
                {
                    try
                    {
                        string name = process.ProcessName;
                        if (name.Equals("Docker Desktop", StringComparison.OrdinalIgnoreCase)) docker = true;
                        if (name.Equals("vmmemWSL", StringComparison.OrdinalIgnoreCase)) wsl = true;
                        if (name.Equals("vmmem", StringComparison.OrdinalIgnoreCase)) report.GenericVm = true;
                        if (includeAce && (name.StartsWith("ACE-", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("SGuard", StringComparison.OrdinalIgnoreCase))) names.Add(name);
                    }
                    catch (InvalidOperationException) { } // Process exited during the snapshot.
                    catch (System.ComponentModel.Win32Exception) { }
                }
                report.Docker = docker;
                report.Wsl = wsl;
                report.Ace = String.Join(", ", names);
            }
            catch { } // Unknown is distinct from a negative result.
            return report;
        }

        internal static CpuReport Cpu()
        {
            using (var query = Wmi("SELECT Name,VirtualizationFirmwareEnabled,SecondLevelAddressTranslationExtensions,VMMonitorModeExtensions FROM Win32_Processor"))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row) return new CpuReport
                    {
                        Name = Convert.ToString(row["Name"]).Trim(),
                        Vt = row["VirtualizationFirmwareEnabled"] as bool?,
                        Slat = row["SecondLevelAddressTranslationExtensions"] as bool?,
                        Extensions = row["VMMonitorModeExtensions"] as bool?
                    };
            return new CpuReport { Error = "没有读取到处理器信息。" };
        }

        internal static FeatureReport Features(Storage files, bool refresh)
        {
            const string cache = "features-v2.txt";
            if (!refresh)
            {
                var cached = FeatureReport.Decode(files.Read(cache, 200), DateTime.UtcNow, Storage.BootEstimate);
                if (cached != null) return cached;
            }
            var report = new FeatureReport();
            var filter = String.Join(" OR ", FeatureReport.Keys.Select(k => "Name='" + k + "'"));
            using (var query = Wmi("SELECT Name,InstallState FROM Win32_OptionalFeature WHERE " + filter))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                using (row)
                {
                    int i = Array.FindIndex(FeatureReport.Keys, k => k.Equals(row["Name"] as string, StringComparison.OrdinalIgnoreCase));
                    if (i >= 0 && row["InstallState"] != null) report.State[i] = Convert.ToInt32(row["InstallState"]);
                }
            if (report.State.Any(f => f > 0)) files.Write(cache, report.Encode());
            else report.Error = "未返回 Windows 功能状态。";
            return report;
        }

        internal static string AcePath()
        {
            foreach (var type in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                var root = Environment.GetFolderPath(type);
                if (String.IsNullOrEmpty(root)) continue;
                var path = Path.Combine(root, "AntiCheatExpert");
                if (Directory.Exists(path)) return path;
            }
            return null;
        }

        static string Status(string name)
        {
            using (var service = new ServiceController(name))
            {
                try
                {
                    switch (service.Status)
                    {
                        case ServiceControllerStatus.Running: return "运行中";
                        case ServiceControllerStatus.Stopped: return "已停止";
                        case ServiceControllerStatus.Paused: return "已暂停";
                        default: return "状态切换中";
                    }
                }
                catch (InvalidOperationException) { return "无法查询"; }
                catch (System.ComponentModel.Win32Exception) { return "未知"; }
            }
        }

        // Scan only the installation tree, without following junctions, sorting files or invoking sc.exe.
        static string NewestComponent(string root)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            DateTime latest = DateTime.MinValue;
            var watch = Stopwatch.StartNew();
            while (pending.Count > 0)
            {
                try
                {
                    var dir = pending.Pop();
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    foreach (var item in dir.EnumerateFileSystemInfos())
                    {
                        if (watch.ElapsedMilliseconds > 1000) return "扫描超时";
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (item is DirectoryInfo) pending.Push((DirectoryInfo)item);
                        else if (item.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                            || item.Extension.Equals(".sys", StringComparison.OrdinalIgnoreCase))
                            if (item.LastWriteTime > latest) latest = item.LastWriteTime;
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            return latest == DateTime.MinValue ? null : latest.ToString("yyyy-MM-dd HH:mm");
        }

        internal static AceReport Ace()
        {
            const string service = "AntiCheatExpert Service";
            var ace = new AceReport { Path = AcePath(), Service = Status(service), Drivers = "未知" };
            var processes = ReadProcesses(true).Ace;
            ace.Processes = processes == null ? "未知" : processes.Length == 0 ? "未检测到" : processes;
            if (ace.Service == "运行中" || !String.IsNullOrEmpty(processes)) ace.Running = true;
            else if (processes != null && ace.Service == "已停止") ace.Running = false;

            if (ace.Path != null)
            {
                try
                {
                    var exe = Path.Combine(ace.Path, "ACE-Service64.exe");
                    if (File.Exists(exe)) ace.Version = FileVersionInfo.GetVersionInfo(exe).FileVersion;
                    ace.LastUpdate = NewestComponent(ace.Path);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            try
            {
                using (var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                {
                    if (services == null) return ace;
                    using (var svc = services.OpenSubKey(service))
                    {
                        if (svc == null) ace.Service = "未找到";
                        else
                        {
                            var modes = new[] { "引导", "系统", "自动", "手动", "禁用" };
                            int mode = Convert.ToInt32(svc.GetValue("Start", -1));
                            if (mode >= 0 && mode < modes.Length) ace.StartMode = modes[mode];
                        }
                    }
                    string[] drivers = services.GetSubKeyNames().Where(n => n.StartsWith("ACE-", StringComparison.OrdinalIgnoreCase))
                        .Select(n => new { Name = n, Status = Status(n) })
                        .OrderByDescending(d => d.Status == "运行中").ThenBy(d => d.Name)
                        .Select(d => d.Name + "  " + d.Status).ToArray();
                    ace.Drivers = drivers.Length == 0 ? "未检测到" : String.Join(Environment.NewLine, drivers);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return ace;
        }

        internal static string Format(Snapshot mode, RuntimeReport state, CpuReport cpu, FeatureReport features, AceReport ace)
        {
            var lines = new List<string>();
            if (mode != null)
            {
                lines.Add("当前模式    " + mode.ModeLabel + "  ·  " + mode.Phase);
                lines.Add("BCD hypervisorlaunchtype    " + mode.Boot.Label);
                if (!mode.Boot.Known || mode.NeedsRestart) lines.Add(mode.Advice);
            }
            if (state != null)
            {
                lines.Add("");
                lines.Add("运行状态（仅供查看）");
                lines.Add("Hypervisor    " + state.RuntimeLabel);
                lines.Add("本次启动 hypervisorlaunchtype    " + state.LaunchLabel);
                lines.Add("基于虚拟化的安全性 (VBS)    " + state.Security.VbsLabel);
                lines.Add("内存完整性 (HVCI)    " + SecurityReport.Running(state.Security.MemoryIntegrity));
                lines.Add("凭据保护    " + SecurityReport.Running(state.Security.CredentialGuard));
                lines.Add("Docker Desktop    " + state.DockerLabel);
                lines.Add("WSL 2 (vmmemWSL)    " + state.WslLabel);
                if (state.RuntimeError != null) lines.Add(state.RuntimeError);
                if (state.Security.Error != null) lines.Add("VBS    " + state.Security.Error);
            }
            if (cpu != null)
            {
                bool? hv = state == null ? null : state.Hypervisor;
                lines.Add("");
                lines.Add("CPU    " + (cpu.Error ?? cpu.Name));
                lines.Add("VT-x / AMD-V    " + cpu.Virtualization(hv));
                lines.Add("SLAT / VM Monitor    " + cpu.Capabilities(hv));
            }
            if (features != null)
            {
                if (features.Error != null) lines.Add(features.Error);
                else for (int i = 0; i < 3; i++) lines.Add(FeatureReport.Names[i] + "    " + features.Label(i));
                if (features.FromCache) lines.Add("功能缓存    " + features.Captured.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
            }
            if (ace != null) { lines.Add(""); lines.Add(ace.Describe()); }
            return String.Join(Environment.NewLine, lines);
        }
    }
}
