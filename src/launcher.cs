using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

[assembly: AssemblyTitle("HyperV-Switch · 三角洲战术版")]
[assembly: AssemblyDescription("Windows 虚拟化切换器 · 三角洲战术版")]
[assembly: AssemblyProduct("HyperV-Switch")]
[assembly: AssemblyCopyright("© 2026 SAOFrsm")]
[assembly: AssemblyVersion("2.3.1.0")]
[assembly: AssemblyFileVersion("2.3.1.0")]
[assembly: System.Windows.ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace HyperSwitch
{
    internal sealed class Options
    {
        internal string Mode = "gui";
        internal bool SkipReboot, ReadOnly, AfterUac;
        internal bool Gui { get { return Mode == "gui"; } }
        internal static Options Parse(string[] values)
        {
            var options = new Options();
            bool hasMode = false;
            for (int i = 0; i < values.Length; i++)
            {
                switch (values[i].ToLowerInvariant())
                {
                    case "-mode":
                        if (hasMode || ++i == values.Length) return null;
                        hasMode = true;
                        options.Mode = values[i].ToLowerInvariant();
                        if (!new[] { "gui", "status", "auto", "off", "toggle" }.Contains(options.Mode)) return null;
                        break;
                    case "-skiprebootconfirm": options.SkipReboot = true; break;
                    case "-readonly": options.ReadOnly = true; break;
                    case "-afteruac": options.AfterUac = true; break;
                    default: return null;
                }
            }
            if (options.ReadOnly && !options.Gui && options.Mode != "status") return null;
            return options;
        }
    }

    internal static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(uint processId);
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int id);
        [DllImport("kernel32.dll")] static extern uint GetFileType(IntPtr handle);

        internal static Process Elevate(Options options)
        {
            string args = "-Mode " + options.Mode + " -AfterUac" + (options.SkipReboot ? " -SkipRebootConfirm" : "");
            return Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args)
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
            });
        }

        [STAThread]
        static int Main(string[] args)
        {
            var options = Options.Parse(args);
            if (options == null) return 2;
            var storage = new Storage();
            try
            {
                if (!options.Gui && GetFileType(GetStdHandle(-11)) == 0) AttachConsole(0xffffffff);
                if (!options.Gui)
                {
                    // A WinExe with redirected pipes may have no console for SetConsoleOutputCP.
                    var utf8 = new System.Text.UTF8Encoding(false);
                    if (Console.IsOutputRedirected) Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
                    if (Console.IsErrorRedirected) Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
                }
                if (!options.ReadOnly && options.Mode != "status" && !WindowsBoot.IsAdmin())
                {
                    if (options.AfterUac) return 5;
                    try
                    {
                        using (var elevated = Elevate(options))
                        {
                            if (elevated == null) return 5;
                            if (options.Gui) return 0;
                            elevated.WaitForExit();
                            Console.WriteLine(elevated.ExitCode == 0 ? "操作完成。" : "管理员操作未完成。");
                            return elevated.ExitCode;
                        }
                    }
                    catch (Win32Exception ex)
                    {
                        if (ex.NativeErrorCode != 1223) throw;
                        if (!options.Gui) { Console.Error.WriteLine("已取消管理员授权。"); return 5; }
                        options.ReadOnly = true;
                    }
                }
                var host = new WindowsHost(storage, options.ReadOnly || options.Mode == "status");
                if (!options.Gui) return CommandLine(options, host, storage);
                return RunWindow(host, storage);
            }
            catch (Exception ex)
            {
                storage.Report(ex);
                if (options.Gui) MessageBox.Show(ex.Message, "HyperV-Switch", MessageBoxButton.OK, MessageBoxImage.Error);
                else Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        static int RunWindow(IHost host, Storage storage, Snapshot justChanged = null)
        {
            // Start only the BCD read during WPF startup.
            var initialStatus = justChanged == null ? host.ReadStatus() : Task.FromResult(justChanged);
            var app = new Application();
            app.DispatcherUnhandledException += (sender, e) =>
            {
                storage.Report(e.Exception);
                e.Handled = true;
                MessageBox.Show("界面遇到错误，程序将关闭。\n" + e.Exception.Message, "HyperV-Switch",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                app.Shutdown(1);
            };
            var view = new MainView(host, storage, initialStatus);
            if (justChanged != null) view.PromptAfterCommand(justChanged.Boot.Kind);
            return app.Run(view);
        }

        internal static int CommandLine(Options options, IHost host, Storage storage)
        {
            var status = host.ReadStatus();
            if (options.Mode == "status")
            {
                var runtime = host.ReadRuntime();
                var cpu = host.ReadCpu();
                var ace = host.ReadAce();
                var features = host.ReadFeatures(false);
                Task.WaitAll(status, runtime, cpu, ace, features);
                Console.WriteLine(Diagnostics.Format(status.Result, runtime.Result, cpu.Result, features.Result, ace.Result));
                Console.WriteLine("管理员权限    " + (WindowsBoot.IsAdmin() ? "有" : "无"));
                BootKind last;
                DateTime? when = storage.LastChange(out last);
                if (when.HasValue) Console.WriteLine("上次切换    " + when.Value.ToString("g") + "  " + BootSetting.Mode(last));
                return 0;
            }

            var state = status.GetAwaiter().GetResult();
            if (!state.Boot.Known) { Console.Error.WriteLine(state.Boot.Error); return 1; }
            var desired = options.Mode == "toggle" ? (state.Boot.Kind == BootKind.Off ? BootKind.Auto : BootKind.Off)
                : (options.Mode == "auto" ? BootKind.Auto : BootKind.Off);
            var result = host.Apply(state.Boot.Kind, desired).GetAwaiter().GetResult();
            if (!result.Success) { Console.Error.WriteLine(result.Error); return 1; }
            Console.WriteLine("BCD hypervisorlaunchtype = " + result.Actual.Label);
            state = state.After(result, storage);
            if (!result.Changed)
            {
                Console.WriteLine("已是目标配置，未重复写入。");
                Console.WriteLine(state.Advice);
                return 0;
            }
            if (!storage.Remember(desired, state.Original)) Console.Error.WriteLine("无法保存操作记录。");
            Console.WriteLine(state.Advice);
            if (!state.NeedsRestart || options.SkipReboot) return 0;
            return RunWindow(host, storage, state);
        }
    }
}
