using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    // One house's feed file, as read back.
    public class FeedData
    {
        public long T;
        public string House = "";
        public List<string> Items = new List<string>();
        public List<string> Hist = new List<string>();
        public List<string> Sfx = new List<string>();
    }

    // The shared market feed: one gzip file per auction house, written by the feed builder and
    // read by the helper app. See docs/feed-format.md.
    public static class Feed
    {
        public const int FormatVersion = 1;

        // A whole house unpacks to about 3 MB today. Anything over this cap isn't a real feed file.
        public const long MaxFeedBytes = 32L * 1024 * 1024;

        public static void Write(string path, long snapTime, string houseName, List<string> items, List<string> hist, List<string> sfx)
        {
            SafeFile.Write(path, tmp =>
            {
                using (var fs = File.Create(tmp))
                using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
                using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
                {
                    w.NewLine = "\n";
                    w.WriteLine("#goldsmith-feed " + FormatVersion);
                    w.WriteLine("#t=" + snapTime);
                    w.WriteLine("#house=" + (houseName ?? "").Replace("\n", " "));
                    w.WriteLine("#fields=" + MarketLua.Fields);
                    foreach (string l in items) { w.Write("i\t"); w.WriteLine(l); }
                    foreach (string h in hist) { w.Write("h\t"); w.WriteLine(h); }
                    if (sfx != null) foreach (string x in sfx) { w.Write("s\t"); w.WriteLine(x); }
                }
            });
        }

        public static FeedData Read(byte[] gz)
        {
            var d = new FeedData();
            using (var ms = new MemoryStream(gz))
            using (var z = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(new CappedStream(z, MaxFeedBytes), Encoding.UTF8))
            {
                string first = r.ReadLine();
                if (first == null || !first.StartsWith("#goldsmith-feed ")) throw new InvalidDataException("Not a Goldsmith feed file.");
                int ver;
                int.TryParse(first.Substring(16).Trim(), out ver);
                if (ver > FormatVersion) throw new InvalidDataException("This feed needs a newer Goldsmith Helper.");
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.StartsWith("#t=")) { long.TryParse(line.Substring(3), out d.T); continue; }
                    if (line.StartsWith("#house=")) { d.House = line.Substring(7); if (d.House.Length > 64) d.House = d.House.Substring(0, 64); continue; }
                    if (line.Length < 3 || line[1] != '\t') continue;
                    // Unknown line types are skipped, so older helpers can read newer files.
                    if (line[0] == 'i') d.Items.Add(line.Substring(2));
                    else if (line[0] == 'h') d.Hist.Add(line.Substring(2));
                    else if (line[0] == 's') d.Sfx.Add(line.Substring(2));
                }
            }
            return d;
        }
    }

    // One house in the feed's index.json.
    public class FeedEntry
    {
        public string Region = "";
        public int House;
        public string Name;
        public string File = "";
        public long T;
        public long Listings;
        public long Items;

        public static List<FeedEntry> All(string json)
        {
            var list = new List<FeedEntry>();
            var houses = Json.Get(Json.Parse(json), "houses") as List<object>;
            if (houses == null) return list;
            foreach (object o in houses)
            {
                var e = new FeedEntry
                {
                    Region = (Json.Get(o, "region") as string ?? "").ToLowerInvariant(),
                    House = (int)Json.Long(Json.Get(o, "id")),
                    Name = Json.Get(o, "name") as string,
                    File = Json.Get(o, "file") as string ?? "",
                    T = Json.Long(Json.Get(o, "t")),
                    Listings = Json.Long(Json.Get(o, "listings")),
                    Items = Json.Long(Json.Get(o, "items")),
                };
                // Only a plain file name: the app never follows a path or address out of the index.
                if (!Regex.IsMatch(e.File, @"^[A-Za-z0-9_-]+(\.[A-Za-z0-9_-]+)*$")) continue;
                list.Add(e);
            }
            return list;
        }

        public static FeedEntry Find(string json, string region, int house)
        {
            string r = (region ?? "").ToLowerInvariant();
            foreach (var e in All(json)) if (e.Region == r && e.House == house) return e;
            return null;
        }
    }
}
