using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace HyperSwitch
{
    internal sealed class Storage
    {
        internal readonly string DirectoryPath;
        static readonly Encoding Utf8 = new UTF8Encoding(true);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        internal static DateTime BootEstimate { get { return DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64()); } }

        internal Storage(string directory = null)
        {
            DirectoryPath = directory ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperV-Switch");
        }

        internal string Read(string name, int limit = 4096)
        {
            try
            {
                var file = new FileInfo(Path.Combine(DirectoryPath, name));
                if (!file.Exists || file.Length > limit || (file.Attributes & FileAttributes.ReparsePoint) != 0) return "";
                return File.ReadAllText(file.FullName, Utf8).Trim();
            }
            catch { return ""; }
        }

        internal bool Write(string name, string text)
        {
            string temporary = null;
            try
            {
                var dir = Directory.CreateDirectory(DirectoryPath);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                var file = new FileInfo(Path.Combine(dir.FullName, name));
                if (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                temporary = Path.Combine(dir.FullName, Guid.NewGuid().ToString("N") + ".tmp");
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, Utf8)) writer.Write(text);
                if (file.Exists) File.Replace(temporary, file.FullName, null);
                else File.Move(temporary, file.FullName);
                return true;
            }
            catch { return false; }
            finally { try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); } catch { } }
        }

        internal void Report(Exception ex)
        {
            string previous = Read("error.log", 64000);
            Write("error.log", previous + Environment.NewLine + "[" + DateTime.Now.ToString("s") + "] " + ex);
        }

        internal bool IsDark()
        {
            string choice = Read("theme.txt", 32);
            if (choice == "dark" || choice == "light") return choice == "dark";
            try
            {
                var key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                return Convert.ToInt32(Registry.GetValue(key, "AppsUseLightTheme", 1)) == 0;
            }
            catch { return true; }
        }

        internal bool Remember(BootKind kind, BootKind original)
        {
            return Write("last-state.txt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + " | " + kind.ToString().ToLowerInvariant() + " | " + BootSetting.Mode(kind) + " | " + original.ToString().ToLowerInvariant());
        }

        internal DateTime? LastChange(out BootKind mode)
        {
            BootKind original;
            return LastChange(out mode, out original);
        }

        DateTime? LastChange(out BootKind mode, out BootKind original)
        {
            original = mode = BootKind.Unknown;
            var fields = Read("last-state.txt").Split('|');
            DateTime local;
            if (fields.Length < 2 || !DateTime.TryParseExact(fields[0].Trim(), "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out local)) return null;
            switch (fields[1].Trim().ToLowerInvariant())
            {
                case "off": mode = BootKind.Off; break;
                case "auto": mode = BootKind.Auto; break;
                default: return null;
            }
            // The optional fourth field preserves the BCD value before the first change this boot.
            if (fields.Length >= 4)
                switch (fields[3].Trim().ToLowerInvariant())
                {
                    case "off": original = BootKind.Off; break;
                    case "auto": original = BootKind.Auto; break;
                    case "default": original = BootKind.Default; break;
                }
            return local;
        }

        internal BootKind StartingMode(BootKind current)
        {
            if (current != BootKind.Auto && current != BootKind.Off) return current;
            BootKind last, original;
            DateTime? when = LastChange(out last, out original);
            if (when.HasValue && last == current && when.Value.ToUniversalTime() >= BootEstimate && when.Value <= DateTime.Now)
                return original;
            return current;
        }
    }
}
