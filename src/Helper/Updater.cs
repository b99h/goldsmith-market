using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GoldsmithHelper
{
    public class UpdateSummary
    {
        public bool Changed;
        public string Text = "";
        public List<string> Alerts = new List<string>();
        public string AddonUpdated;     // the Goldsmith version put in place, or null
    }

    // One market update: fetch prices (from the shared feed or with the player's own key), write
    // Data.lua, raise alerts, and keep a daily backup of Goldsmith's saved data.
    public class Updater
    {
        // Daily backups of Goldsmith's saved data kept.
        const int BackupDays = 14;
        const string NoNewData = "No new auction data from Blizzard yet.";

        readonly IHttp http;
        public Updater(IHttp http) { this.http = http; }

        public UpdateSummary Run(Config cfg)
        {
            if (!cfg.IsSetUp) throw new HelperException("Not set up yet. Open Goldsmith Helper settings.");
            if (!Directory.Exists(cfg.AddOns)) throw new HelperException("The AddOns folder in settings no longer exists: " + cfg.AddOns);
            // A newer helper carries a newer Goldsmith: put it in the game folder on its own.
            string addon = null;
            try { addon = BundledAddon.UpdateIfOlder(cfg.AddOns); }
            catch (Exception ex) { Log.Write("Couldn't update the Goldsmith addon yet, will try again next update: " + ex.Message); }

            var state = new Store(Paths.State);
            try { Backup(cfg, state); } catch (Exception ex) { Log.Write("Backup skipped: " + ex.Message); }
            // A different house, region or source starts fresh rather than trusting the last run's markers.
            bool sameSource = state.Str("source") == cfg.DataSource;
            var result = cfg.UsesFeed ? RunFeed(cfg, state, sameSource) : RunOwn(cfg, state, sameSource);
            if (addon != null) { result.AddonUpdated = addon; result.Changed = true; }
            return result;
        }

        UpdateSummary RunOwn(Config cfg, Store state, bool sameSource)
        {
            var sum = new UpdateSummary();
            var engine = new Engine(HouseDir(cfg)) { DealDrop = cfg.DealDrop, SpikeRise = cfg.SpikeRise };
            string dataLua = Game.WriteMarketAddon(cfg.AddOns);

            var bz = new Blizzard(http);
            string token = bz.Token(cfg.ClientId, cfg.ClientSecret);
            var house = bz.GetHouse(token, cfg.Region, cfg.Ruleset, cfg.House, sameSource ? state.Time("lastModified") : null);
            if (house.Status == 304) return NothingNew(sum);
            if (house.Status != 200) throw new HelperException("Blizzard answered HTTP " + house.Status + " for your auction house.");
            string hash = Blizzard.ContentHash(house.Body);
            if (sameSource && hash == state.Str("lastHash")) return NothingNew(sum);

            var auctions = bz.ReadAuctions(token, cfg.Region, cfg.Ruleset, cfg.House, house);
            DateTime snap = house.LastModified ?? DateTime.UtcNow;
            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            var res = engine.Process(auctions, UnixTime.From(snap), Houses.Name(cfg.House), save.Watch, dataLua);
            sum.Changed = true;
            sum.Text = string.Format(CultureInfo.InvariantCulture, "{0:N0} listings, {1:N0} items written, {2}.", res.Auctions, res.Written,
                res.SalesCounted ? string.Format(CultureInfo.InvariantCulture, "{0:N0} items look sold since last time", res.SoldTotal) : "sales count starts next update");
            Log.Write(sum.Text);
            NoteAlerts(cfg, save, res.Alerts, sum);

            try { new Undermine(http).Backfill(cfg, engine, save.Watch, Auction.CommodityIds(auctions)); }
            catch (Exception ex) { Log.Write("Undermine history skipped: " + ex.Message); }

            state.Set("source", cfg.DataSource);
            state.Set("lastHash", hash);
            state.SetTime("lastModified", snap);
            state.Set("lastItems", (long)res.Written);
            state.Set("lastListings", (long)res.Auctions);
            state.Save();
            return sum;
        }

        // Shared feed: download this house's file, write Data.lua, alert on the player's own items.
        UpdateSummary RunFeed(Config cfg, Store state, bool sameSource)
        {
            var sum = new UpdateSummary();
            string dataLua = Game.WriteMarketAddon(cfg.AddOns);

            var idx = http.Send("GET", cfg.FeedBase + "index.json", null, null, null);
            if (idx.Status == 404) throw new HelperException("The shared market feed isn't published yet, or is mid update. Trying again next time.");
            if (idx.Status != 200) throw new HelperException("The shared market feed answered HTTP " + idx.Status + ". Trying again next time.");
            FeedEntry entry = FeedEntry.Find(idx.Body, cfg.Region, cfg.House);
            if (entry == null) throw new HelperException("The shared market feed doesn't carry " + Houses.Name(cfg.House) + " (" + cfg.Region.ToUpperInvariant() + ") yet.");
            if (sameSource && entry.T > 0 && entry.T == state.Num("feedT") && Game.HasMarketData(dataLua))
            {
                DateTime at = UnixTime.ToUtc(entry.T).ToLocalTime();
                sum.Text = (DateTime.Now - at).TotalHours >= 1.5
                    ? "Already up to date, but the shared feed hasn't refreshed since " + at.ToString("h:mm tt") + ". It normally refreshes every 30 minutes."
                    : "Already up to date. Newest snapshot is from " + at.ToString("h:mm tt") + ".";
                Log.Write(sum.Text);
                return sum;
            }
            var file = http.Send("GET", cfg.FeedBase + entry.File, null, null, null);
            if (file.Status != 200) throw new HelperException("The shared market feed answered HTTP " + file.Status + " for your auction house. Trying again next time.");
            FeedData feed;
            try { feed = Feed.Read(file.Raw); }
            catch (Exception ex) { throw new HelperException("The shared market feed file couldn't be read: " + ex.Message); }

            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            // Daily history goes in for tracked items only, which keeps Data.lua small.
            var hist = feed.Hist;
            var watch = WatchItem.Parse(save.Watch);
            if (watch.Count > 0)
            {
                var keep = new HashSet<string>();
                foreach (var w in watch) keep.Add(w.ItemId.ToString(CultureInfo.InvariantCulture));
                hist = feed.Hist.FindAll(h => { int t = h.IndexOf('\t'); return t > 0 && keep.Contains(h.Substring(0, t)); });
            }
            MarketLua.Write(dataLua, feed.T, feed.House != "" ? feed.House : Houses.Name(cfg.House), feed.Items, hist, feed.Sfx);
            var alerts = Alerts.Check(feed.Items, save.Watch, Path.Combine(HouseDir(cfg), "alerts.tsv"), feed.T, cfg.DealDrop, cfg.SpikeRise);
            sum.Changed = true;
            DateTime snap = UnixTime.ToUtc(feed.T);
            sum.Text = string.Format(CultureInfo.InvariantCulture, "Shared feed: {0:N0} items written, snapshot from {1:g}.", feed.Items.Count, snap.ToLocalTime());
            Log.Write(sum.Text);
            NoteAlerts(cfg, save, alerts, sum);

            state.Set("source", cfg.DataSource);
            state.Set("feedT", feed.T);
            state.SetTime("lastModified", snap);
            state.Set("lastItems", (long)feed.Items.Count);
            state.Set("lastListings", entry.Listings);
            state.Save();
            return sum;
        }

        static string HouseDir(Config cfg) { return Path.Combine(Paths.HouseData, cfg.House.ToString(CultureInfo.InvariantCulture)); }

        static UpdateSummary NothingNew(UpdateSummary sum)
        {
            sum.Text = NoNewData;
            Log.Write(sum.Text);
            return sum;
        }

        static void NoteAlerts(Config cfg, Game.SaveInfo save, List<string> alerts, UpdateSummary sum)
        {
            if (save.Watch == "") Log.Write("Goldsmith hasn't saved its watch list yet. Log out of the game once with Goldsmith " + AppInfo.AddonVersion + " or newer.");
            if (cfg.Alerts) sum.Alerts.AddRange(alerts);
            foreach (var a in alerts) Log.Write("Alert: " + a);
        }

        // A copy of Goldsmith's saved data once a day, keeping BackupDays days.
        static void Backup(Config cfg, Store state)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (state.Str("lastBackup") == today) return;
            var save = Game.ReadGoldsmithSave(cfg.AddOns);
            if (save.Files.Count == 0) return;
            string dest = Path.Combine(Paths.Backups, today);
            foreach (var f in save.Files)
            {
                // .../WTF/Account/<account>/SavedVariables/Goldsmith.lua
                string account = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f)));
                string d = Path.Combine(dest, account);
                Directory.CreateDirectory(d);
                File.Copy(f, Path.Combine(d, Path.GetFileName(f)), true);
            }
            var dirs = new List<string>(Directory.GetDirectories(Paths.Backups));
            dirs.Sort(StringComparer.Ordinal);
            for (int i = 0; i < dirs.Count - BackupDays; i++) Directory.Delete(dirs[i], true);
            state.Set("lastBackup", today);
            state.Save();
            Log.Write("Backed up Goldsmith's saved data to " + dest);
        }
    }
}
