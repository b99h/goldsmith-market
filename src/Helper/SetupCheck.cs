using System;
using System.Collections.Generic;

namespace GoldsmithHelper
{
    // Checks run from Settings before saving: that the shared feed carries the chosen house, or
    // that a Blizzard key works (and, with it, which ruleset and houses Forever has).
    public class SetupCheck
    {
        public bool Ok;
        public bool Rejected;      // Blizzard said no to the key itself
        public string Message = "";
        public int Ruleset = Houses.DefaultRuleset;
        public List<House> HouseList = Houses.Default();

        public static SetupCheck CheckFeed(IHttp http, string feedBase, string region, int house)
        {
            var r = new SetupCheck();
            HttpResult idx;
            try { idx = http.Send("GET", feedBase + "index.json", null, null, null); }
            catch (Exception ex) { r.Message = "Couldn't reach the shared feed: " + ex.Message; return r; }
            if (idx.Status != 200) { r.Message = "The shared feed isn't available right now (HTTP " + idx.Status + ")."; return r; }
            if (FeedEntry.Find(idx.Body, region, house) == null) { r.Message = "The shared feed doesn't carry " + Houses.Name(house) + " (" + region.ToUpperInvariant() + ") yet."; return r; }
            r.Ok = true;
            r.Message = "The shared feed has your auction house.";
            return r;
        }

        public static SetupCheck CheckKey(IHttp http, string region, string id, string secret)
        {
            var r = new SetupCheck();
            var bz = new Blizzard(http);
            string token;
            try { token = bz.Token(id, secret); }
            catch (HelperException ex) { r.Rejected = true; r.Message = ex.Message; return r; }
            catch (Exception ex) { r.Message = "Couldn't reach Blizzard: " + ex.Message; return r; }
            // The key works from here on; what follows only learns the houses.
            r.Ok = true;
            try
            {
                var idx = bz.Get(token, region, Blizzard.RulesetIndexPath, null);
                if (idx.Status != 200)
                {
                    r.Message = "The key works, but Blizzard answered HTTP " + idx.Status + " for Forever's auction list. The first update will tell more.";
                    return r;
                }
                r.Ruleset = Houses.RulesetFromIndex(idx.Body);
                r.HouseList = Houses.FromIndex(idx.Body);
                r.Message = "Key works, and Blizzard has Forever auction data.";
            }
            catch (Exception ex)
            {
                r.Message = "The key works, but checking Forever's auction list failed: " + ex.Message;
            }
            return r;
        }
    }
}
