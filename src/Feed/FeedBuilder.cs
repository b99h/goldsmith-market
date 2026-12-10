// Goldsmith market feed builder. Reads every Forever auction house with one Blizzard API key
// and writes one small gzip file per house plus index.json. The Goldsmith Helper downloads its
// player's house from there, so players don't need a key of their own.
//
//   GoldsmithFeed --out <folder> [--regions us,eu]
//   The key comes from the environment: BLIZZARD_CLIENT_ID and BLIZZARD_CLIENT_SECRET.
//
//   <folder>/state    history kept between runs (restore it before a run, save it after)
//   <folder>/public   this run's changes to publish: index.json and <region>-<house>.tsv.gz
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    public static class FeedBuilder
    {
        // Days of daily history the builder keeps per house: enough for the 30 day average.
        const int KeepDays = 35;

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
                Console.Error.WriteLine("Set BLIZZARD_CLIENT_ID and BLIZZARD_CLIENT_SECRET first.");
                return 2;
            }
            try
            {
                // Regions name files and folders, so only Blizzard's four codes are accepted.
                var list = new List<string>();
                foreach (string given in regions.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string code = given.Trim().ToLowerInvariant();
                    if (Array.IndexOf(Regions.All, code) < 0) { Console.Error.WriteLine("Unknown region \"" + given + "\". Use " + string.Join(", ", Regions.All) + "."); return 2; }
                    if (!list.Contains(code)) list.Add(code);
                }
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
            public string Summary = "";
        }

        enum Outcome { Published, Unchanged, Missing, Failed }

        public static Result Build(IHttp http, string outDir, List<string> regions, string id, string secret, DateTime now)
        {
            var res = new Result();
            string stateDir = Path.Combine(outDir, "state");
            string pubDir = Path.Combine(outDir, "public");
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(pubDir);
            foreach (var f in Directory.GetFiles(pubDir)) File.Delete(f); // only this run's changes get uploaded

            // Houses from earlier runs stay listed while they don't change.
            string indexPath = Path.Combine(stateDir, "index.json");
            var entries = new Dictionary<string, FeedEntry>();
            if (File.Exists(indexPath))
                foreach (var e in FeedEntry.All(File.ReadAllText(indexPath))) entries[e.Region + "-" + e.House] = e;

            var bz = new Blizzard(http);
            var log = new StringBuilder();
            foreach (string region in regions)
            {
                string token = bz.Token(id, secret);
                int ruleset = Houses.DefaultRuleset;
                List<House> houses = Houses.Default();
                var idx = bz.Get(token, region, Blizzard.RulesetIndexPath, null);
                if (idx.Status == 200)
                {
                    ruleset = Houses.RulesetFromIndex(idx.Body);
                    houses = Houses.FromIndex(idx.Body);
                }
                else log.AppendLine(region + ": ruleset index answered HTTP " + idx.Status + ", using the usual houses");

                foreach (House h in houses)
                {
                    string key = region + "-" + h.Id;
                    Outcome o;
                    try { o = BuildHouse(bz, token, region, ruleset, h, Path.Combine(Path.Combine(stateDir, region), h.Id.ToString(CultureInfo.InvariantCulture)), pubDir, key, entries, now, log); }
                    catch (Exception ex) { o = Outcome.Failed; log.AppendLine(key + ": " + ex.Message); }
                    if (o == Outcome.Published) res.Published++;
                    else if (o == Outcome.Unchanged) res.Unchanged++;
                    else if (o == Outcome.Missing) res.Missing++;
                    else res.Failed++;
                }
            }

            bool firstIndex = !File.Exists(indexPath);
            string index = IndexJson(entries.Values, now);
            File.WriteAllText(indexPath, index);
            if (res.Published > 0 || firstIndex) File.WriteAllText(Path.Combine(pubDir, "index.json"), index);
            res.Summary = log.ToString() + string.Format(CultureInfo.InvariantCulture,
                "Published {0}, unchanged {1}, not on this region {2}, failed {3}.", res.Published, res.Unchanged, res.Missing, res.Failed);
            return res;
        }

        static Outcome BuildHouse(Blizzard bz, string token, string region, int ruleset, House h, string stateDir, string pubDir,
            string key, Dictionary<string, FeedEntry> entries, DateTime now, StringBuilder log)
        {
            var st = new Store(Path.Combine(stateDir, "run.json"));
            bool listed = entries.ContainsKey(key);
            var house = bz.GetHouse(token, region, ruleset, h.Id, listed ? st.Time("lastModified") : null);
            if (house.Status == 304) return Outcome.Unchanged;
            if (house.Status == 404) { entries.Remove(key); return Outcome.Missing; }
            if (house.Status != 200) { log.AppendLine(key + ": HTTP " + house.Status); return Outcome.Failed; }
            string hash = Blizzard.ContentHash(house.Body);
            if (listed && hash == st.Str("lastHash")) return Outcome.Unchanged;

            var auctions = bz.ReadAuctions(token, region, ruleset, h.Id, house);
            DateTime snap = house.LastModified ?? now;
            string file = key + ".tsv.gz";
            var engine = new Engine(stateDir) { KeepDays = KeepDays, HistAll = true, FeedPath = Path.Combine(pubDir, file) };
            var r = engine.Process(auctions, UnixTime.From(snap), h.Name, "", null);
            entries[key] = new FeedEntry { Region = region, House = h.Id, Name = h.Name, File = file, T = UnixTime.From(snap), Listings = r.Auctions, Items = r.Written };
            st.Set("lastHash", hash);
            st.SetTime("lastModified", snap);
            st.Save();
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1}: {2:N0} listings, {3:N0} items", key, h.Name, r.Auctions, r.Written));
            return Outcome.Published;
        }

        static string IndexJson(IEnumerable<FeedEntry> entries, DateTime now)
        {
            var list = new List<FeedEntry>(entries);
            list.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Region, b.Region);
                return c != 0 ? c : a.House.CompareTo(b.House);
            });
            var sb = new StringBuilder();
            sb.Append("{\"format\":").Append(Feed.FormatVersion).Append(",\"generated\":").Append(UnixTime.From(now)).Append(",\"houses\":[");
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (i > 0) sb.Append(',');
                sb.Append("\n{\"region\":").Append(Json.Quote(e.Region)).Append(",\"id\":").Append(e.House)
                  .Append(",\"name\":").Append(Json.Quote(e.Name ?? Houses.Name(e.House)))
                  .Append(",\"file\":").Append(Json.Quote(e.File)).Append(",\"t\":").Append(e.T)
                  .Append(",\"listings\":").Append(e.Listings).Append(",\"items\":").Append(e.Items).Append('}');
            }
            sb.Append("\n]}\n");
            return sb.ToString();
        }
    }
}
