// Installing, updating and removing the app for the current Windows user. No admin rights are
// needed; everything lives under the user's profile or a folder they own.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace GoldsmithHelper
{
    // Names shared by the running app and the installer, so one can ask the other to show or quit.
    public static class Signals
    {
        public const string Mutex = "Local\\GoldsmithHelper.Running";
        public const string Show = "Local\\GoldsmithHelper.Show";
        public const string Quit = "Local\\GoldsmithHelper.Quit";
        const int StopTimeoutMs = 8000;

        public static bool Raise(string name)
        {
            try
            {
                using (var e = EventWaitHandle.OpenExisting(name)) { e.Set(); return true; }
            }
            catch { return false; }
        }

        public static bool IsRunning()
        {
            try
            {
                using (System.Threading.Mutex.OpenExisting(Mutex)) return true;
            }
            catch { return false; }
        }

        // Asks the running app to close and waits for it. True once it's gone.
        public static bool StopRunning(int timeoutMs = StopTimeoutMs)
        {
            if (!IsRunning()) return true;
            Raise(Quit);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (!IsRunning()) return true;
                Thread.Sleep(200);
            }
            return !IsRunning();
        }
    }

    public static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GoldsmithHelper";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Goldsmith Helper";
        const string FolderName = "Goldsmith Helper";

        public static string StartMenuShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppInfo.Name + ".lnk"); }
        }

        public static string RunningExe { get { return Assembly.GetExecutingAssembly().Location; } }

        public static bool IsInstalledCopy
        {
            get { return string.Equals(Path.GetFullPath(RunningExe), Path.GetFullPath(Paths.InstalledExe), StringComparison.OrdinalIgnoreCase); }
        }

        public static bool IsInstalled { get { return File.Exists(Paths.InstalledExe); } }

        // Points Paths.InstallDir at the folder recorded at install time, if it still holds the app.
        public static void UseRegisteredLocation()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    string dir = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, Paths.ExeName))) Paths.InstallDir = dir;
                }
            }
            catch { }
        }

        // Turns the folder a player picked into the install folder: always its own
        // "Goldsmith Helper" folder, so uninstall never touches anything else that's there.
        public static string ChooseFolder(string picked)
        {
            string p = (picked ?? "").Trim().Trim('"');
            if (p == "") throw new HelperException("Choose a folder to install to.");
            if (!Path.IsPathRooted(p)) throw new HelperException("Use a full folder path, for example " + Paths.DefaultInstallDir + ".");
            // These characters mean something to cmd.exe, which removes the folder at uninstall.
            if (p.IndexOfAny(new[] { '%', '"', '^', '!' }) >= 0) throw new HelperException("Pick a folder whose path has no % \" ^ or ! in it.");
            p = Path.GetFullPath(p).TrimEnd('\\', '/');
            if (p.Length <= 3) p += "\\";
            if (!string.Equals(Path.GetFileName(p), FolderName, StringComparison.OrdinalIgnoreCase)) p = Path.Combine(p, FolderName);
            return p;
        }

        // Checks Windows lets this account write there (Program Files needs admin rights, which setup doesn't ask for).
        public static void CheckWritable(string dir)
        {
            bool made = !Directory.Exists(dir);
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (UnauthorizedAccessException)
            {
                throw new HelperException("Windows needs admin rights to install in " + dir + ". Pick a folder in your user folder or on another drive, for example " + Paths.DefaultInstallDir + ".");
            }
            catch (IOException ex)
            {
                throw new HelperException("Can't install in " + dir + ": " + ex.Message);
            }
            finally
            {
                try { if (made && Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0 && !IsInstalled) Directory.Delete(dir); } catch { }
            }
        }

        // True when the installed exe is byte for byte this one, so a fixed build with the same
        // version number is still offered as an update instead of "already installed".
        public static bool IsSameBuild
        {
            get
            {
                try
                {
                    byte[] a = File.ReadAllBytes(RunningExe), b = File.ReadAllBytes(Paths.InstalledExe);
                    if (a.Length != b.Length) return false;
                    for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
                    return true;
                }
                catch { return false; }
            }
        }

        public static string InstalledVersion
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                        return k == null ? null : k.GetValue("DisplayVersion") as string;
                }
                catch { return null; }
            }
        }

        // Copies this exe into place and adds the Start menu entry and the Installed apps entry.
        public static void Install(bool startWithWindows)
        {
            if (!Signals.StopRunning()) throw new HelperException("Goldsmith Helper is still running. Right click its tray icon, choose Exit, then try again.");
            bool fresh = !IsInstalled;
            Directory.CreateDirectory(Paths.InstallDir);
            try { LockDown(Paths.InstallDir); }
            catch (Exception ex)
            {
                if (fresh) throw new HelperException("Couldn't make " + Paths.InstallDir + " private to your Windows account, so setup stopped. Pick another folder, for example " + Paths.DefaultInstallDir + ". (" + ex.Message + ")");
                Log.Write("Couldn't make the install folder private: " + ex.Message);
            }
            string tmp = Paths.InstalledExe + ".new";
            File.Copy(RunningExe, tmp, true);
            // The old copy may take a moment to let go of its file after closing.
            for (int i = 0; ; i++)
            {
                try
                {
                    if (File.Exists(Paths.InstalledExe)) File.Delete(Paths.InstalledExe);
                    File.Move(tmp, Paths.InstalledExe);
                    break;
                }
                catch (IOException)
                {
                    if (i >= 20) throw new HelperException("Couldn't replace the installed copy because it's still in use. Close Goldsmith Helper and try again.");
                    Thread.Sleep(250);
                }
            }
            Unblock(Paths.InstalledExe);
            try { MakeShortcut(StartMenuShortcut, Paths.InstalledExe, "", "Prices and sales estimates for the Goldsmith addon"); }
            catch (Exception ex) { Log.Write("Couldn't add the Start menu shortcut: " + ex.Message); }
            WriteUninstallEntry();
            SetStartWithWindows(startWithWindows);
            Log.Write("Installed " + AppInfo.Name + " " + AppInfo.Version + " to " + Paths.InstallDir);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFile(string name);

        // Folders made at a drive's root (D:\Goldsmith Helper) let every account on the PC change
        // what's in them, and this exe starts at sign in. So the install folder gets its own access
        // list: only this account, SYSTEM and Administrators, nothing inherited from the drive.
        // A folder that another account owns is refused, because its owner could change that back.
        public static void LockDown(string dir)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            var me = WindowsIdentity.GetCurrent().User;
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var sec = Directory.GetAccessControl(dir, AccessControlSections.Owner);
            var owner = sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner != null && !owner.Equals(me) && !owner.Equals(system) && !owner.Equals(admins))
                throw new HelperException("Another Windows account owns this folder.");
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            foreach (var sid in new[] { me, system, admins })
                acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            // Setting it by path makes Windows pass the new list down to the files already inside.
            Directory.SetAccessControl(dir, acl);
        }

        // The downloaded file carries Windows' "came from the internet" mark, and copying keeps
        // it. The installed copy drops it so Windows doesn't warn again at every sign in.
        static void Unblock(string path)
        {
            try { if (Environment.OSVersion.Platform == PlatformID.Win32NT) DeleteFile(path + ":Zone.Identifier"); } catch { }
        }

        static void WriteUninstallEntry()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppInfo.Name);
                k.SetValue("DisplayVersion", AppInfo.Version);
                k.SetValue("Publisher", "Goldsmith");
                k.SetValue("DisplayIcon", Paths.InstalledExe + ",0");
                k.SetValue("InstallLocation", Paths.InstallDir);
                k.SetValue("UninstallString", "\"" + Paths.InstalledExe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + Paths.InstalledExe + "\" --uninstall --quiet");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                try { k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(Paths.InstalledExe).Length / 1024), RegistryValueKind.DWord); } catch { }
            }
        }

        public static bool StartsWithWindows
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue(RunName) != null;
                }
                catch { return false; }
            }
        }

        public static void SetStartWithWindows(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Paths.InstalledExe + "\" --background");
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                }
            }
            catch (Exception ex) { Log.Write("Couldn't change the start with Windows setting: " + ex.Message); }
        }

        // Removes the app. The saved settings, keys and history go too when asked.
        public static void Uninstall(bool removeData, bool removeMarketAddon)
        {
            string addOns = "";
            try { addOns = new Config().AddOns; } catch { }
            SetStartWithWindows(false);
            try { if (File.Exists(StartMenuShortcut)) File.Delete(StartMenuShortcut); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey); } catch { }
            if (removeMarketAddon) Game.RemoveMarketAddon(addOns);
            if (removeData)
            {
                try { if (Directory.Exists(Paths.DataRoot)) Directory.Delete(Paths.DataRoot, true); } catch { }
            }
            else Log.Write("Uninstalled. Settings and price history were kept in " + Paths.DataRoot);
            DeleteInstallFolderAfterExit();
        }

        // A running exe can't delete itself, so a hidden cmd.exe removes it a few seconds after
        // this process closes. Only the app's own file goes, then the folder if that left it empty,
        // so nothing else kept there is touched.
        static void DeleteInstallFolderAfterExit()
        {
            if (!Directory.Exists(Paths.InstallDir)) return;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    Arguments = "/c ping 127.0.0.1 -n 4 > nul & del /f /q \"" + Paths.InstalledExe + "\" \"" + Paths.InstalledExe + ".new\" & rmdir \"" + Paths.InstallDir + "\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath(),
                };
                Process.Start(psi);
            }
            catch { }
        }

        public static void MakeShortcut(string lnk, string target, string args, string description)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) throw new HelperException("Windows Script Host is not available.");
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        public static void LaunchInstalled(string args)
        {
            Process.Start(new ProcessStartInfo { FileName = Paths.InstalledExe, Arguments = args ?? "", UseShellExecute = false, WorkingDirectory = Paths.InstallDir });
        }

        public static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        }

        public static void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch { }
        }
    }
}
