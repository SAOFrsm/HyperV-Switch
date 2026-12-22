using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("HyperV-Switch")]
[assembly: AssemblyDescription("hypervisorlaunchtype switcher: Delta Force / Docker Desktop")]
[assembly: AssemblyProduct("HyperV-Switch")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

static class Program
{
    private const string ResourceName = "HyperV-Switch.ps1";

    /// <summary>
    /// Entry point.
    /// The app manifest requests administrator rights (requireAdministrator),
    /// so the process is already elevated when Main runs.
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HyperV-Switch");
            Directory.CreateDirectory(dataDir);
            string ps1Path = Path.Combine(dataDir, "HyperV-Switch.ps1");

            // ---- read the embedded PowerShell payload ----
            byte[] payload;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
            {
                if (s == null)
                {
                    Fail("Embedded script resource is missing (" + ResourceName + ").");
                    return 2;
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    payload = ms.ToArray();
                }
            }

            // ---- extract only if changed (keeps file write rare) ----
            bool needWrite = true;
            if (File.Exists(ps1Path))
            {
                try
                {
                    byte[] cur = File.ReadAllBytes(ps1Path);
                    if (cur.Length == payload.Length)
                    {
                        bool same = true;
                        for (int i = 0; i < cur.Length; i++)
                        {
                            if (cur[i] != payload[i]) { same = false; break; }
                        }
                        needWrite = !same;
                    }
                }
                catch { needWrite = true; }
            }
            if (needWrite) File.WriteAllBytes(ps1Path, payload);

            // ---- build powershell.exe arguments ----
            StringBuilder arg = new StringBuilder();
            arg.Append("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"");
            arg.Append(ps1Path);
            arg.Append("\"");
            if (args.Length == 0)
            {
                arg.Append(" -Mode gui");
            }
            else
            {
                foreach (string a in args)
                {
                    arg.Append(' ');
                    arg.Append(QuoteArg(a));
                }
            }

            string ps = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell\\v1.0\\powershell.exe");

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = ps;
            psi.Arguments = arg.ToString();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.WorkingDirectory = dataDir;

            Process p = Process.Start(psi);
            if (p == null)
            {
                Fail("Could not start Windows PowerShell.");
                return 3;
            }
            return 0;
        }
        catch (Exception ex)
        {
            Fail("Startup failed:\r\n" + ex.Message);
            return 1;
        }
    }

    static string QuoteArg(string a)
    {
        if (a == null) return "\"\"";
        if (a.Length == 0) return "\"\"";
        bool needQuote = false;
        foreach (char c in a)
        {
            if (char.IsWhiteSpace(c) || c == '"') { needQuote = true; break; }
        }
        if (!needQuote) return a;
        StringBuilder sb = new StringBuilder();
        sb.Append('"');
        int bs = 0;
        foreach (char c in a)
        {
            if (c == '\\') { bs++; }
            else if (c == '"')
            {
                sb.Append('\\', bs * 2);
                sb.Append("\\\"");
                bs = 0;
                continue;
            }
            else
            {
                if (bs > 0) { sb.Append('\\', bs); bs = 0; }
            }
            if (c != '\\' && c != '"') sb.Append(c);
        }
        if (bs > 0) sb.Append('\\', bs * 2);
        sb.Append('"');
        return sb.ToString();
    }

    static void Fail(string msg)
    {
        try
        {
            MessageBox.Show(msg, "HyperV-Switch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }
}
