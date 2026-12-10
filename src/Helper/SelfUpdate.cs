using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GoldsmithHelper
{
    // Keeps the helper current. Reads updates/latest.txt from the repository, checks its RSA
    // signature, downloads the newer setup it names, checks the setup's size and SHA-256, then runs
    // it with --update. The new helper carries the newest Goldsmith addon and puts it in the game
    // folder on its next market update.
    public class SelfUpdate
    {
        // Public half of the key that signs latest.txt. The private half is kept off GitHub, so
        // someone who got into the repository still couldn't publish a helper players would accept.
        public const string SigningKey = "<RSAKeyValue><Modulus>ubjWk4v2LAVz6Nk0RfYluaCJHgo8adUaW0XEjVFiJN4a4qmbZpm4TR79wDY5YJgrdJJUqYhjgW1RkTk/swFejXBAFt4sgs/VkPfLpzor8Fo8g2FKDthjrmbCmz/ZHSI4nYh/YQbTHczFxZEfCfu+MB4CWbwgoRSS1sV684eRqqHIhD0X/bZGO2JIfqu5pm5BvZAJzbm4TYgvX3tSVhTIdaWzyzUwcusRqBVsVzYnWhfHwoMjc/Oe9c62A5Zto94dEfOTtnKwZOEJmcG60h9119NGUJBT0E7Udw27IHin6v2V4gKWCOLoK7sb/LaLb8TLU1D7SeNuKOSObSYPIB+LF9PrH/lGIz5hpf1K1JYwsgqMOmxQq14piCj3ce3kA7XJ6+hGMjNn7Nhh8keXZgUqWGIFC3F+GjHG1REyTQkCFo2PfuWf+7ujTtTl8/585iob6vYqSkP9x8WqHWg0KfOa+zixRn3oSHbMmEu5nl1b4uk1OMZujwocd7jsxAvkMlYd</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        public const long MaxSetupBytes = 50L * 1024 * 1024;

        // Fields of latest.txt. Addon is the bundled Goldsmith version; it is covered by the
        // signature but only informational.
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

        // Reads latest.txt ("key=value" lines). Null when a field is missing or malformed.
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
            var r = http.Send("GET", AppInfo.UpdateBase + "latest.txt", null, null, null);
            if (r.Status == 404) return null;
            if (r.Status != 200) throw new HelperException("The update check got an unexpected answer (" + r.Status + ").");
            var u = Parse(r.Body);
            if (u == null) throw new HelperException("The update information couldn't be read.");
            if (Versions.Compare(u.Version, AppInfo.Version) <= 0) return null;
            if (!u.SignatureOk()) throw new HelperException("An update was offered without a valid signature, so it was ignored.");
            return u;
        }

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
            var r = http.Send("GET", AppInfo.UpdateBase + File, null, null, null);
            if (r.Status != 200) throw new HelperException("The update couldn't be downloaded (" + r.Status + ").");
            if (r.Raw.Length != Size || Hash(r.Raw) != Sha256) throw new HelperException("The downloaded update didn't match its checksum, so it wasn't used.");
            string dir = Paths.Downloads;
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
                Thread.Sleep(1500); // let the old helper finish closing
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

    public static class Versions
    {
        // Compares dotted versions number by number ("0.10" is newer than "0.9").
        public static int Compare(string a, string b)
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
    }
}
