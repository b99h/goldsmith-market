using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace GoldsmithHelper
{
    // The Goldsmith addon ships inside the helper as an embedded Goldsmith.zip (holding a Goldsmith/
    // folder), so one download installs both. Builds without the zip still work; they just don't
    // offer to install the addon.
    public static class BundledAddon
    {
        const string ResourceName = "Goldsmith.zip";
        const string Folder = "Goldsmith/";

        public static bool Available
        {
            get { using (var s = Open()) return s != null; }
        }

        static Stream Open()
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        }

        // The bundled version, from its .toc file.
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
                            if (!e.FullName.Replace('\\', '/').EndsWith(Folder + "Goldsmith.toc", StringComparison.OrdinalIgnoreCase)) continue;
                            using (var r = new StreamReader(e.Open()))
                            {
                                string v = Game.TocField(r.ReadToEnd(), "Version");
                                if (v != null) return v;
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
            if (string.IsNullOrEmpty(have) || Versions.Compare(Version, have) <= 0) return null;
            InstallTo(addOns);
            Log.Write("Updated the Goldsmith addon from " + have + " to " + Version + ".");
            return Version;
        }

        // True when the bundled copy is newer than what's in the game folder (or it's missing).
        public static bool IsNewerThanInstalled(string addOns)
        {
            string have = Game.InstalledGoldsmithVersion(addOns);
            return string.IsNullOrEmpty(have) || Versions.Compare(Version, have) > 0;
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
                        if (!name.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) continue;
                        string rel = name.Substring(Folder.Length);
                        if (rel == "") continue;
                        // Never write outside the staging folder, whatever the zip says.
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
}
