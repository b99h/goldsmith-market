using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    // helper.log in the data folder. Rolls over to helper.old.log at 1 MB.
    public static class Log
    {
        const long MaxBytes = 1024 * 1024;
        static readonly object Lock = new object();
        public static event Action<string> Written;

        // Swaps the player's own profile folder for %USERPROFILE%, so a log they share doesn't show
        // their Windows user name.
        public static string Scrub(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return msg;
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home) && home.Length > 3)
                    msg = Regex.Replace(msg, Regex.Escape(home), "%USERPROFILE%", RegexOptions.IgnoreCase);
                string user = Environment.UserName;
                if (!string.IsNullOrEmpty(user) && user.Length >= 3)
                    msg = Regex.Replace(msg, @"(?<=[\\/])" + Regex.Escape(user) + @"(?=[\\/]|$)", "%USERNAME%", RegexOptions.IgnoreCase);
            }
            catch { }
            return msg;
        }

        public static void Write(string msg)
        {
            lock (Lock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.DataRoot);
                    var f = new FileInfo(Paths.LogFile);
                    if (f.Exists && f.Length > MaxBytes)
                    {
                        if (File.Exists(Paths.OldLogFile)) File.Delete(Paths.OldLogFile);
                        File.Move(Paths.LogFile, Paths.OldLogFile);
                    }
                    File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Scrub(msg) + Environment.NewLine);
                }
                catch { }
            }
            var w = Written;
            if (w != null) w(msg);
        }

        public static string[] Tail(int n)
        {
            try
            {
                if (!File.Exists(Paths.LogFile)) return new string[0];
                var lines = File.ReadAllLines(Paths.LogFile);
                int start = Math.Max(0, lines.Length - n);
                var r = new string[lines.Length - start];
                Array.Copy(lines, start, r, 0, r.Length);
                return r;
            }
            catch { return new string[0]; }
        }
    }
}
