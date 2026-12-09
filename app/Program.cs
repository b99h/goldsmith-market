// Goldsmith Helper: one exe that is both the installer and the app.
//   Opened from anywhere else (Downloads):  install or update, then start.
//   Opened from its installed place:         tray app (or bring the running one forward).
//   --background                             tray app, no window (used at Windows sign in).
//   --uninstall [--quiet]                    remove it (used by Installed apps).
//   --update                                 (downloaded setup) replace the installed copy, then restart it.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Goldsmith Helper")]
[assembly: AssemblyDescription("Auction prices and sales estimates for the Goldsmith addon in World of Warcraft Forever")]
[assembly: AssemblyProduct("Goldsmith Helper")]
[assembly: AssemblyCompany("Goldsmith")]
[assembly: AssemblyCopyright("Free to share")]
[assembly: AssemblyVersion("1.0.10.0")]
[assembly: AssemblyFileVersion("1.0.10.0")]
[assembly: ComVisible(false)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2", FrameworkDisplayName = ".NET Framework 4.7.2")]

namespace GoldsmithHelper
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            bool background = Has(args, "--background");
            bool uninstall = Has(args, "--uninstall");
            bool quiet = Has(args, "--quiet");
            try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Crash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Crash(e.ExceptionObject as Exception);

            Installer.UseRegisteredLocation();

            if (uninstall)
            {
                if (quiet) { Signals.StopRunning(8000); Installer.Uninstall(false, true); return 0; }
                Application.Run(new UninstallForm());
                return 0;
            }

            if (Has(args, "--update") && !Installer.IsInstalledCopy)
            {
                SelfUpdate.Apply();
                return 0;
            }

            if (!Installer.IsInstalledCopy && !Has(args, "--portable"))
            {
                var f = new InstallForm();
                Application.Run(f);
                if (f.Installed) Installer.LaunchInstalled("");
                return 0;
            }

            bool created;
            using (var running = new Mutex(true, Signals.Mutex, out created))
            {
                if (!created)
                {
                    if (!background) Signals.Raise(Signals.Show);
                    return 0;
                }
                using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, Signals.Show))
                using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Signals.Quit))
                {
                    Application.Run(new TrayApp(background, show, quit, Has(args, "--updated")));
                }
                running.ReleaseMutex();
            }
            return 0;
        }

        static bool Has(string[] args, string flag)
        {
            foreach (var a in args) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void Crash(Exception ex)
        {
            string msg = ex == null ? "Unknown error" : ex.ToString();
            Log.Write("Unexpected error: " + msg);
            try
            {
                MessageBox.Show("Goldsmith Helper ran into a problem and noted it in helper.log:\n\n" + (ex == null ? msg : ex.Message) + "\n\nThe log is in " + Paths.DataRoot,
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
