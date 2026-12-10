using System;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    // An error whose message is meant for the player as is.
    public class HelperException : Exception
    {
        public HelperException(string msg) : base(msg) { }
    }

    public static class UnixTime
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long From(DateTime d) { return (long)(d.ToUniversalTime() - Epoch).TotalSeconds; }
        public static DateTime ToUtc(long seconds) { return Epoch.AddSeconds(seconds); }
        public static long Now { get { return From(DateTime.UtcNow); } }
    }

    public static class SafeFile
    {
        // Writes a temporary file next to the target, then swaps it in. A crash midway leaves the
        // old file whole instead of a half written or missing one.
        public static void Write(string path, Action<string> writeTemp)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            writeTemp(tmp);
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch (PlatformNotSupportedException) { File.Delete(path); File.Move(tmp, path); }
        }

        // UTF-8 without a byte order mark.
        public static void WriteText(string path, string text)
        {
            Write(path, tmp => File.WriteAllText(tmp, text, new UTF8Encoding(false)));
        }
    }
}
