using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    // Optional price history from Undermine Exchange (undermine.exchange), for players who use their
    // own Blizzard key and add an Undermine API key. Fills days from before the helper started.
    public class Undermine
    {
        const string ApiBase = "https://api.undermine.exchange/v1/";
        // Undermine allows 3,000 points an hour; each daily history call costs 3. Stay well under.
        const int PointsPerUpdate = 400;
        const int PointsPerCall = 3;
        // Saved history is fetched again after this many days.
        const int RefreshDays = 7;

        readonly IHttp http;
        public Undermine(IHttp http) { this.http = http; }

        static Dictionary<string, string> Auth(string key) { return new Dictionary<string, string> { { "Authorization", "ApiKey " + key } }; }

        // Finds the Forever entry for the player's house in Undermine's realm list. When it can't
        // tell, it saves the Forever names it saw (no keys) so they can be checked.
        public string FindRealm(Config cfg, string key)
        {
            var r = http.Send("GET", ApiBase + "static/realms.json", Auth(key), null, null);
            if (r.Status != 200) { Log.Write("Undermine answered HTTP " + r.Status + " for its realm list. Check the Undermine key."); return null; }
            string[] words = Houses.Name(cfg.House).ToLowerInvariant().Split(' ');
            var hits = new List<string>();
            var all = new List<string>();
            foreach (Match m in Regex.Matches(r.Body, "\\{[^{}]*\"slug\"\\s*:\\s*\"([^\"]+)\"[^{}]*\\}"))
            {
                string blob = m.Value.ToLowerInvariant();
                string slug = m.Groups[1].Value;
                if (!blob.Contains("forever")) continue;
                if (!all.Contains(slug)) all.Add(slug);
                bool ok = true;
                foreach (var w in words) if (!blob.Contains(w)) ok = false;
                // "Alliance PVP" must not match "Alliance RP PVP".
                if (ok && Array.IndexOf(words, "rp") < 0 && Regex.IsMatch(blob, "\\brp\\b")) ok = false;
                if (ok && !hits.Contains(slug)) hits.Add(slug);
            }
            string list = Path.Combine(Paths.DataRoot, "undermine-realms.txt");
            File.WriteAllText(list, "Forever entries in Undermine's realm list:\r\n" + string.Join("\r\n", all.ToArray()) + "\r\n");
            if (hits.Count == 1) { Log.Write("Undermine realm: " + hits[0]); return hits[0]; }
            Log.Write("Couldn't match your auction house in Undermine's realm list, so older history is off for now. The names it saw are in " + list + " (no keys in it).");
            return null;
        }

        // Fetches daily history for tracked items that don't have recent Undermine data yet.
        public void Backfill(Config cfg, Engine engine, string watch, HashSet<int> commodityIds)
        {
            if (!cfg.HasUndermine) return;
            string key = cfg.UndermineKey;
            if (key == "") return;
            string realm = cfg.UndermineRealm;
            if (realm == "")
            {
                realm = FindRealm(cfg, key);
                if (realm == null) return;
                cfg.UndermineRealm = realm;
                cfg.Save();
            }
            // The realm name came from Undermine's list and goes into a web address with the key attached.
            if (!Regex.IsMatch(realm, "^[A-Za-z0-9_-]{1,64}$")) { Log.Write("Undermine realm name looked wrong, so history was skipped."); return; }
            string region = cfg.Region;
            int spent = 0, done = 0;
            foreach (var w in WatchItem.Parse(watch))
            {
                if (spent >= PointsPerUpdate) break;
                string id = w.ItemId.ToString(CultureInfo.InvariantCulture);
                if (engine.UndermineFresh(id, RefreshDays)) continue;
                string url = commodityIds.Contains(w.ItemId)
                    ? ApiBase + "region/" + region + "/commodities/" + id + "/daily.json"
                    : ApiBase + "realm/" + region + "/" + realm + "/items/" + id + "/daily.json";
                var r = http.Send("GET", url, Auth(key), null, null);
                spent += PointsPerCall;
                if (r.Status == 200) { engine.SaveUndermineDaily(id, r.Body); done++; }
                else if (r.Status == 404) engine.SaveUndermineDaily(id, "{\"result\":[]}");
                else if (r.Status == 429) { Log.Write("Undermine asked to slow down; more history next update."); break; }
                else Log.Write("Undermine answered HTTP " + r.Status + " for item " + id);
            }
            if (done > 0) Log.Write("Undermine history added for " + done + " items.");
        }
    }
}
