// Goldsmith market feed builder. Runs on a schedule (GitHub Actions), reads every
// Forever auction house with one Blizzard key, and writes one small gzip file per
// house plus index.json. The Goldsmith Helper app downloads its player's house from
// there, so players don't need a key of their own.
//
//   GoldsmithFeed --out <folder> [--regions us,eu]
//   Key from the environment: BLIZZARD_CLIENT_ID and BLIZZARD_CLIENT_SECRET.
//
// <folder>/state   history the builder keeps between runs (restore it before, save it after)
// <folder>/public  files to publish: index.json and <region>-<house>.tsv.gz
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    public static class FeedBuilder
    {
        public static int Main(string[] args)
        {
            string outDir = null, regions = "us";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--out") outDir = args[i + 1];
                if (args[i] == "--regions") regions = args[i + 1];
            }
            if (outDir == null) { Console.Error.WriteLine("Usage: GoldsmithFeed --out <folder> [--regions us,eu]"); return 2; }
            string id = Environment.GetEnvironmentVariable("BLIZZARD_CLIENT_ID");
            string secret = Environment.GetEnvironmentVariable("BLIZZARD_CLIENT_SECRET");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret))
            {
                Console.Error.WriteLine("BLIZZARD_CLIENT_ID and BLIZZARD_CLIENT_SECRET aren't set. Add them as repository secrets.");
                return 2;
            }
            try
            {
                var list = new List<string>(regions.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries));
                var r = Build(new WebHttp(), outDir, list, id, secret, DateTime.UtcNow);
                Console.WriteLine(r.Summary);
                return r.Published > 0 || r.Unchanged > 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Feed run failed: " + ex.Message);
                return 1;
            }
        }

        public class Result
        {
            public int Published, Unchanged, Missing, Failed;
            public List<string> Changed = new List<string>();   // file names written this run
            public string Summary = "";
        }

        public static Result Build(IHttp http, string outDir, List<string> regions, string id, string secret, DateTime now)
        {
            var res = new Result();
            string stateDir = Path.Combine(outDir, "state");
            string pubDir = Path.Combine(outDir, "public");
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(pubDir);
            foreach (var f in Directory.GetFiles(pubDir)) File.Delete(f); // only this run's changes get uploaded

            // Entries from earlier runs stay listed when a house didn't change.
            string indexPath = Path.Combine(stateDir, "index.json");
            var entries = new Dictionary<string, FeedEntry>();
            if (File.Exists(indexPath))
                foreach (var e in FeedEntry.All(File.ReadAllText(indexPath))) entries[e.Region + "-" + e.House] = e;

            var bz = new Blizzard(http);
            var log = new StringBuilder();
            foreach (string region in regions)
            {
                string token = bz.Token(id, secret);
                int ruleset = 2;
                List<House> houses = Houses.Default();
                var idx = bz.Get(token, region, "/data/wow/ruleset/index", null);
                if (idx.Status == 200)
                {
                    var ids = new List<int>();
                    foreach (Match m in Regex.Matches(idx.Body, "\"id\"\\s*:\\s*(\\d+)"))
                    {
                        int v = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                        if (v < 100 && !ids.Contains(v)) ids.Add(v);
                    }
                    if (ids.Count > 0 && !ids.Contains(2)) ruleset = ids[0];
                    houses = Houses.FromIndex(idx.Body);
                }
                else log.AppendLine(region + ": ruleset index answered HTTP " + idx.Status + ", using the usual houses");

                foreach (House h in houses)
                {
                    string key = region + "-" + h.Id;
                    try
                    {
                        string state = Path.Combine(Path.Combine(stateDir, region), h.Id.ToString(CultureInfo.InvariantCulture));
                        var st = new Store(Path.Combine(state, "run.json"));
                        DateTime? since = null;
                        DateTime lm;
                        if (DateTime.TryParse(st.Str("lastModified"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out lm))
                            since = DateTime.SpecifyKind(lm, DateTimeKind.Utc);
                        string path = "/data/wow/ruleset/" + ruleset + "/auctions/" + h.Id;
                        var house = bz.Get(token, region, path, entries.ContainsKey(key) ? since : null);
                        if (house.Status == 304) { res.Unchanged++; continue; }
                        if (house.Status == 404) { res.Missing++; entries.Remove(key); continue; }
                        if (house.Status != 200) { res.Failed++; log.AppendLine(key + ": HTTP " + house.Status); continue; }
                        string hash;
                        using (var md5 = MD5.Create()) hash = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(house.Body)));
                        if (hash == st.Str("lastHash") && entries.ContainsKey(key)) { res.Unchanged++; continue; }

                        var auctions = Engine.ParseAuctions(house.Body, false);
                        var com = bz.Get(token, region, path + "/commodities", null);
                        if (com.Status == 200) auctions.AddRange(Engine.ParseAuctionsFrom(com.Body, null, true));
                        else auctions.AddRange(Engine.ParseAuctionsFrom(house.Body, "commodities", true));

                        DateTime snap = house.LastModified ?? now;
                        string file = key + ".tsv.gz";
                        var engine = new Engine(state) { KeepDays = 35, HistAll = true, FeedPath = Path.Combine(pubDir, file) };
                        var r = engine.Process(auctions, Feed.Unix(snap), h.Name, "", null);
                        entries[key] = new FeedEntry { Region = region, House = h.Id, File = file, T = Feed.Unix(snap), Listings = r.Auctions };
                        entries[key].Name = h.Name;
                        entries[key].Items = r.Written;
                        st.Set("lastHash", hash);
                        st.Set("lastModified", snap.ToString("o", CultureInfo.InvariantCulture));
                        st.Save();
                        res.Published++;
                        res.Changed.Add(file);
                        log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1}: {2:N0} listings, {3:N0} items", key, h.Name, r.Auctions, r.Written));
                    }
                    catch (Exception ex)
                    {
                        res.Failed++;
                        log.AppendLine(key + ": " + ex.Message);
                    }
                }
            }

            bool firstIndex = !File.Exists(indexPath);
            string index = IndexJson(entries.Values, now);
            File.WriteAllText(indexPath, index);
            if (res.Published > 0 || firstIndex)
            {
                File.WriteAllText(Path.Combine(pubDir, "index.json"), index);
                res.Changed.Add("index.json");
            }
            res.Summary = log.ToString() + string.Format(CultureInfo.InvariantCulture,
                "Published {0}, unchanged {1}, not on this region {2}, failed {3}.", res.Published, res.Unchanged, res.Missing, res.Failed);
            return res;
        }

        static string IndexJson(IEnumerable<FeedEntry> entries, DateTime now)
        {
            var list = new List<FeedEntry>(entries);
            list.Sort((a, b) => string.CompareOrdinal(a.Region + a.House.ToString("D4", CultureInfo.InvariantCulture), b.Region + b.House.ToString("D4", CultureInfo.InvariantCulture)));
            var sb = new StringBuilder();
            sb.Append("{\"format\":").Append(Feed.FormatVersion).Append(",\"generated\":").Append(Feed.Unix(now)).Append(",\"houses\":[");
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (i > 0) sb.Append(',');
                sb.Append("\n{\"region\":").Append(Store.Quote(e.Region)).Append(",\"id\":").Append(e.House)
                  .Append(",\"name\":").Append(Store.Quote(e.Name ?? Houses.Name(e.House)))
                  .Append(",\"file\":").Append(Store.Quote(e.File)).Append(",\"t\":").Append(e.T)
                  .Append(",\"listings\":").Append(e.Listings).Append(",\"items\":").Append(e.Items).Append('}');
            }
            sb.Append("\n]}\n");
            return sb.ToString();
        }
    }
}
