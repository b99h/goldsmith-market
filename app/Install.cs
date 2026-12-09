// Goldsmith Helper: installing, updating and removing the app for the current
// Windows user. No admin rights needed; everything lives under the user's profile.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
                using (var m = System.Threading.Mutex.OpenExisting(Mutex)) return true;
            }
            catch { return false; }
        }

        // Asks the running app to close and waits for it, up to the given time.
        public static bool StopRunning(int ms)
        {
            if (!IsRunning()) return true;
            Raise(Quit);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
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
                    if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "GoldsmithHelper.exe"))) Paths.InstallDir = dir;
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
            if (p.IndexOfAny(new[] { '%', '"', '^', '!' }) >= 0) throw new HelperException("Pick a folder whose path has no % \" ^ or ! in it.");
            p = Path.GetFullPath(p).TrimEnd('\\', '/');
            if (p.Length <= 3) p = p + "\\";
            if (!string.Equals(Path.GetFileName(p), "Goldsmith Helper", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(p, "Goldsmith Helper");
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

        // Copies this exe into place, adds the Start menu entry and the Installed apps entry.
        public static void Install(bool startWithWindows)
        {
            if (!Signals.StopRunning(8000)) throw new HelperException("Goldsmith Helper is still running. Right click its tray icon, choose Exit, then try again.");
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

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFile(string name);

        // Folders made at a drive's root (D:\Goldsmith Helper) let every account on the PC change
        // what's in them, and this exe starts at sign in. So the install folder gets its own access
        // list: only this account, SYSTEM and Administrators, nothing inherited from the drive.
        // A folder that another account owns is refused, because its owner could change that back.
        public static void LockDown(string dir)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var system = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.LocalSystemSid, null);
            var admins = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null);
            var sec = Directory.GetAccessControl(dir, System.Security.AccessControl.AccessControlSections.Owner);
            var owner = sec.GetOwner(typeof(System.Security.Principal.SecurityIdentifier)) as System.Security.Principal.SecurityIdentifier;
            if (owner != null && !owner.Equals(me) && !owner.Equals(system) && !owner.Equals(admins))
                throw new HelperException("Another Windows account owns this folder.");
            var acl = new System.Security.AccessControl.DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            var inherit = System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit;
            foreach (var sid in new[] { me, system, admins })
                acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(sid, System.Security.AccessControl.FileSystemRights.FullControl, inherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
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

        // A running exe can't delete itself, so a hidden helper process removes the
        // folder a few seconds after this one closes.
        static void DeleteInstallFolderAfterExit()
        {
            if (!Directory.Exists(Paths.InstallDir)) return;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    // Only the app's own file goes, then the folder if that left it empty, so nothing
                    // else a player keeps there is touched.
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

    // Keeps the helper current: reads updates/latest.txt in the GitHub repo, downloads a
    // newer setup, checks its size and SHA-256, then runs it with --update. The new helper carries
    // the newest Goldsmith and puts it in the game folder on its next market update.
    public class SelfUpdate
    {
        public const string ReleaseBase = "https://raw.githubusercontent.com/b99h/goldsmith-market/main/updates/";
        // Public half of the key that signs latest.txt. The private half never goes near GitHub, so
        // someone who got into the GitHub account still couldn't push a helper players would accept.
        public const string SigningKey = "<RSAKeyValue><Modulus>ubjWk4v2LAVz6Nk0RfYluaCJHgo8adUaW0XEjVFiJN4a4qmbZpm4TR79wDY5YJgrdJJUqYhjgW1RkTk/swFejXBAFt4sgs/VkPfLpzor8Fo8g2FKDthjrmbCmz/ZHSI4nYh/YQbTHczFxZEfCfu+MB4CWbwgoRSS1sV684eRqqHIhD0X/bZGO2JIfqu5pm5BvZAJzbm4TYgvX3tSVhTIdaWzyzUwcusRqBVsVzYnWhfHwoMjc/Oe9c62A5Zto94dEfOTtnKwZOEJmcG60h9119NGUJBT0E7Udw27IHin6v2V4gKWCOLoK7sb/LaLb8TLU1D7SeNuKOSObSYPIB+LF9PrH/lGIz5hpf1K1JYwsgqMOmxQq14piCj3ce3kA7XJ6+hGMjNn7Nhh8keXZgUqWGIFC3F+GjHG1REyTQkCFo2PfuWf+7ujTtTl8/585iob6vYqSkP9x8WqHWg0KfOa+zixRn3oSHbMmEu5nl1b4uk1OMZujwocd7jsxAvkMlYd</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        public string Version = "", File = "", Sha256 = "", Addon = "", Sig = "";
        public long Size;

        // The exact text the signature covers, built from the fields rather than the file,
        // so line endings or extra lines can't change what was signed.
        public string Canonical()
        {
            return "goldsmith-update 1\nversion=" + Version + "\naddon=" + Addon + "\nfile=" + File
                + "\nsize=" + Size.ToString(CultureInfo.InvariantCulture) + "\nsha256=" + Sha256 + "\n";
        }

        public bool SignatureOk(string publicKeyXml = SigningKey)
        {
            if (string.IsNullOrEmpty(Sig)) return false;
            try
            {
                byte[] sig = Convert.FromBase64String(Sig);
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(publicKeyXml);
                    return rsa.VerifyData(Encoding.UTF8.GetBytes(Canonical()), CryptoConfig.MapNameToOID("SHA256"), sig);
                }
            }
            catch { return false; }
        }

        public static SelfUpdate Parse(string text)
        {
            var u = new SelfUpdate();
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                if (k == "version") u.Version = v;
                else if (k == "file") u.File = v;
                else if (k == "sha256") u.Sha256 = v.ToLowerInvariant();
                else if (k == "addon") u.Addon = v;
                else if (k == "sig") u.Sig = v;
                else if (k == "size") long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u.Size);
            }
            if (!Regex.IsMatch(u.Version, @"^\d+(\.\d+){1,3}$")) return null;
            if (!Regex.IsMatch(u.File, @"^[A-Za-z0-9._-]+\.exe$")) return null;
            if (!Regex.IsMatch(u.Sha256, "^[0-9a-f]{64}$") || u.Size <= 0 || u.Size > MaxSetupBytes) return null;
            if (u.Addon != "" && !Regex.IsMatch(u.Addon, @"^\d+(\.\d+){1,3}$")) return null;
            return u;
        }

        // The newer version on offer, or null when this one is current.
        public static SelfUpdate Check(IHttp http)
        {
            var r = http.Send("GET", ReleaseBase + "latest.txt", null, null, null);
            if (r.Status == 404) return null;
            if (r.Status != 200) throw new HelperException("The update check got an unexpected answer (" + r.Status + ").");
            var u = Parse(r.Body);
            if (u == null) throw new HelperException("The update information couldn't be read.");
            if (BundledAddon.CompareVersions(u.Version, AppInfo.Version) <= 0) return null;
            if (!u.SignatureOk()) throw new HelperException("An update was offered without a valid signature, so it was ignored.");
            return BundledAddon.CompareVersions(u.Version, AppInfo.Version) > 0 ? u : null;
        }

        public const long MaxSetupBytes = 50L * 1024 * 1024;

        public static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var sb = new StringBuilder();
                foreach (byte b in sha.ComputeHash(data)) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        // Downloads and checks the setup. Returns where it was saved.
        public string Download(IHttp http)
        {
            var r = http.Send("GET", ReleaseBase + File, null, null, null);
            if (r.Status != 200) throw new HelperException("The update couldn't be downloaded (" + r.Status + ").");
            if (r.Raw.Length != Size || Hash(r.Raw) != Sha256) throw new HelperException("The downloaded update didn't match its checksum, so it wasn't used.");
            string dir = Path.Combine(Paths.DataRoot, "update");
            Directory.CreateDirectory(dir);
            foreach (string old in Directory.GetFiles(dir, "*.exe")) { try { System.IO.File.Delete(old); } catch { } }
            string path = Path.Combine(dir, "Goldsmith Helper Setup " + Version + ".exe");
            System.IO.File.WriteAllBytes(path, r.Raw);
            return path;
        }

        public static void Launch(string setup)
        {
            Process.Start(new ProcessStartInfo { FileName = setup, Arguments = "--update", UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup) });
        }

        // Runs inside the downloaded setup: replace the installed copy, then start it again.
        public static void Apply()
        {
            try
            {
                Thread.Sleep(1500);
                Installer.Install(Installer.StartsWithWindows);
                Log.Write("Updated " + AppInfo.Name + " to " + AppInfo.Version + " by itself.");
                Installer.LaunchInstalled("--background --updated");
            }
            catch (Exception ex)
            {
                Log.Write("Self update to " + AppInfo.Version + " failed: " + ex.Message);
                try { if (System.IO.File.Exists(Paths.InstalledExe)) Installer.LaunchInstalled("--background"); } catch { }
            }
        }
    }

    // The Goldsmith addon travels inside the helper, so friends get both from one download.
    public static class BundledAddon
    {
        const string ResourceName = "Goldsmith.zip";

        public static bool Available
        {
            get { using (var s = Open()) return s != null; }
        }

        static Stream Open()
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        }

        public static string Version
        {
            get
            {
                using (var s = Open())
                {
                    if (s == null) return null;
                    using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                    {
                        foreach (var e in z.Entries)
                        {
                            if (!e.FullName.Replace('\\', '/').EndsWith("Goldsmith/Goldsmith.toc", StringComparison.OrdinalIgnoreCase)) continue;
                            using (var r = new StreamReader(e.Open()))
                            {
                                var m = Regex.Match(r.ReadToEnd(), @"##\s*Version:\s*([^\r\n]+)");
                                if (m.Success) return m.Groups[1].Value.Trim();
                            }
                        }
                    }
                }
                return AppInfo.AddonVersion;
            }
        }

        // Updates Goldsmith when the game folder has an older copy. Returns the new version, or null
        // when nothing changed. A folder without Goldsmith is left alone: the player chose not to install it.
        public static string UpdateIfOlder(string addOns)
        {
            if (!Available) return null;
            string have = Game.InstalledGoldsmithVersion(addOns);
            if (string.IsNullOrEmpty(have) || CompareVersions(Version, have) <= 0) return null;
            InstallTo(addOns);
            Log.Write("Updated the Goldsmith addon from " + have + " to " + Version + ".");
            return Version;
        }

        // True when the bundled copy is newer than what's in the game folder (or it's missing).
        public static bool IsNewerThanInstalled(string addOns)
        {
            string have = Game.InstalledGoldsmithVersion(addOns);
            if (string.IsNullOrEmpty(have)) return true;
            return CompareVersions(Version, have) > 0;
        }

        public static int CompareVersions(string a, string b)
        {
            var pa = (a ?? "").Split('.');
            var pb = (b ?? "").Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = 0, y = 0;
                if (i < pa.Length) int.TryParse(Regex.Match(pa[i], @"\d+").Value, out x);
                if (i < pb.Length) int.TryParse(Regex.Match(pb[i], @"\d+").Value, out y);
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        // Replaces the Goldsmith folder in AddOns with the bundled copy. Saved data lives in
        // the WTF folder, so nothing of the player's is lost.
        public static void InstallTo(string addOns)
        {
            using (var s = Open())
            {
                if (s == null) throw new HelperException("This copy of the helper doesn't include the Goldsmith addon.");
                using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    string root = Path.GetFullPath(addOns);
                    string target = Path.Combine(root, "Goldsmith");
                    string staging = Path.Combine(root, "Goldsmith.installing");
                    if (Directory.Exists(staging)) Directory.Delete(staging, true);
                    Directory.CreateDirectory(staging);
                    foreach (var e in z.Entries)
                    {
                        string name = e.FullName.Replace('\\', '/');
                        if (!name.StartsWith("Goldsmith/", StringComparison.OrdinalIgnoreCase)) continue;
                        string rel = name.Substring("Goldsmith/".Length);
                        if (rel == "") continue;
                        string dest = Path.GetFullPath(Path.Combine(staging, rel.Replace('/', Path.DirectorySeparatorChar)));
                        if (!dest.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                        if (name.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using (var src = e.Open())
                        using (var dst = File.Create(dest)) src.CopyTo(dst);
                    }
                    // Move the old copy aside first, so a locked file leaves it whole instead of half deleted.
                    string old = Path.Combine(root, "Goldsmith.old");
                    if (Directory.Exists(old)) Directory.Delete(old, true);
                    if (Directory.Exists(target))
                    {
                        try { Directory.Move(target, old); }
                        catch { Directory.Delete(staging, true); throw; }
                    }
                    Directory.Move(staging, target);
                    try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch { }
                }
            }
            Log.Write("Installed the Goldsmith addon " + Version + " to " + addOns);
        }
    }

    // Checks a Blizzard key before it's saved, and learns Forever's ruleset and houses.
    public class KeyCheck
    {
        public bool Ok;
        public bool Rejected;      // Blizzard said no to the key itself
        public string Message = "";
        public int Ruleset = 2;
        public List<House> Houses = GoldsmithHelper.Houses.Default();

        // Checks that the shared feed is up and carries this house.
        public static KeyCheck Feed(IHttp http, string feedBase, string region, int house)
        {
            var r = new KeyCheck();
            HttpResult idx;
            try { idx = http.Send("GET", feedBase + "index.json", null, null, null); }
            catch (Exception ex) { r.Message = "Couldn't reach the shared feed: " + ex.Message; return r; }
            if (idx.Status != 200) { r.Message = "The shared feed isn't available right now (HTTP " + idx.Status + ")."; return r; }
            var e = FeedEntry.Find(idx.Body, region, house);
            if (e == null) { r.Message = "The shared feed doesn't carry " + GoldsmithHelper.Houses.Name(house) + " (" + region.ToUpperInvariant() + ") yet."; return r; }
            r.Ok = true;
            r.Message = "The shared feed has your auction house.";
            return r;
        }

        public static KeyCheck Run(IHttp http, string region, string id, string secret)
        {
            var r = new KeyCheck();
            var bz = new Blizzard(http);
            string token;
            try { token = bz.Token(id, secret); }
            catch (HelperException ex) { r.Rejected = true; r.Message = ex.Message; return r; }
            catch (Exception ex) { r.Message = "Couldn't reach Blizzard: " + ex.Message; return r; }
            try
            {
                var idx = bz.Get(token, region, "/data/wow/ruleset/index", null);
                if (idx.Status != 200)
                {
                    r.Ok = true;
                    r.Message = "The key works, but Blizzard answered HTTP " + idx.Status + " for Forever's auction list. The first update will tell more.";
                    return r;
                }
                var ids = new List<int>();
                foreach (Match m in Regex.Matches(idx.Body, "\"id\"\\s*:\\s*(\\d+)"))
                {
                    int v = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (v < 100 && !ids.Contains(v)) ids.Add(v);
                }
                if (ids.Count > 0 && !ids.Contains(2)) r.Ruleset = ids[0];
                r.Houses = GoldsmithHelper.Houses.FromIndex(idx.Body);
                r.Ok = true;
                r.Message = "Key works, and Blizzard has Forever auction data.";
            }
            catch (Exception ex)
            {
                r.Ok = true;
                r.Message = "The key works, but checking Forever's auction list failed: " + ex.Message;
            }
            return r;
        }
    }
}
