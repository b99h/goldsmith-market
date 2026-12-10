using System;
using System.IO;

namespace GoldsmithHelper
{
    // Where the helper keeps things. Settings and history live in %LOCALAPPDATA%\GoldsmithHelper;
    // the app itself in the folder chosen at install time.
    public static class Paths
    {
        static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        public static readonly string DataRoot = Path.Combine(LocalAppData, "GoldsmithHelper");
        public static readonly string DefaultInstallDir = Path.Combine(Path.Combine(LocalAppData, "Programs"), "Goldsmith Helper");
        public const string ExeName = "GoldsmithHelper.exe";

        // Where the app is installed. Setup lets the player choose it; later runs read it back from
        // the Installed apps entry (Installer.UseRegisteredLocation).
        public static string InstallDir = DefaultInstallDir;

        public static string InstalledExe { get { return Path.Combine(InstallDir, ExeName); } }
        public static string Config { get { return Path.Combine(DataRoot, "config.json"); } }
        public static string State { get { return Path.Combine(DataRoot, "state.json"); } }
        public static string LogFile { get { return Path.Combine(DataRoot, "helper.log"); } }
        public static string OldLogFile { get { return Path.Combine(DataRoot, "helper.old.log"); } }
        public static string HouseData { get { return Path.Combine(DataRoot, "data"); } }
        public static string Backups { get { return Path.Combine(DataRoot, "backups"); } }
        public static string Downloads { get { return Path.Combine(DataRoot, "update"); } }
    }
}
