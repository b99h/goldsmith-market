using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    public class House
    {
        public int Id;
        public string Name;
        public override string ToString() { return Name; }
    }

    // Forever's auction houses: one per faction and game mode.
    public static class Houses
    {
        public const int AllianceNormal = 111;
        public const int HordeNormal = 114;

        // Blizzard's ruleset index lists rulesets (ids under 100) and auction houses (ids from 100 up).
        const int FirstHouseId = 100;
        public const int DefaultRuleset = 2;

        // The order the houses are shown in.
        public static readonly int[] Order = { 111, 114, 117, 110, 113, 116, 119, 120, 121, 123, 124, 125, 112, 115, 118 };

        public static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            { 110, "Alliance PVP" }, { 111, "Alliance Normal" }, { 112, "Alliance Hardcore" },
            { 113, "Horde PVP" }, { 114, "Horde Normal" }, { 115, "Horde Hardcore" },
            { 116, "Blackwater PVP" }, { 117, "Blackwater Normal" }, { 118, "Blackwater Hardcore" },
            { 119, "Alliance RP" }, { 120, "Horde RP" }, { 121, "Blackwater RP" },
            { 123, "Alliance RP PVP" }, { 124, "Horde RP PVP" }, { 125, "Blackwater RP PVP" },
        };

        public static string Name(int id)
        {
            string n;
            return Names.TryGetValue(id, out n) ? n : "Auction house " + id;
        }

        public static List<House> Default()
        {
            var l = new List<House>();
            foreach (int id in Order) l.Add(new House { Id = id, Name = Names[id] });
            return l;
        }

        // The houses in a ruleset index answer, in the usual order, unknown ones at the end.
        public static List<House> FromIndex(string json)
        {
            var ids = IdsIn(json, true);
            if (ids.Count == 0) return Default();
            var l = new List<House>();
            foreach (int id in Order) if (ids.Contains(id)) l.Add(new House { Id = id, Name = Names[id] });
            foreach (int id in ids) if (!Names.ContainsKey(id)) l.Add(new House { Id = id, Name = Name(id) });
            return l;
        }

        // The ruleset to read auctions from: the usual one, unless the index doesn't list it.
        public static int RulesetFromIndex(string json)
        {
            var ids = IdsIn(json, false);
            return ids.Count > 0 && !ids.Contains(DefaultRuleset) ? ids[0] : DefaultRuleset;
        }

        // Every "id" in the answer, in order. The index nests rulesets and houses in a shape that
        // has changed before, so ids are picked out by range rather than by position.
        static List<int> IdsIn(string json, bool houses)
        {
            var ids = new List<int>();
            foreach (Match m in Regex.Matches(json ?? "", "\"id\"\\s*:\\s*(\\d+)"))
            {
                int id;
                if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                if ((id >= FirstHouseId) == houses && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }
    }

    public static class Regions
    {
        public static readonly string[] All = { "us", "eu", "kr", "tw" };

        // Region goes into web addresses, so only Blizzard's four region codes are used.
        public static string Check(string region)
        {
            string r = (region ?? "").Trim().ToLowerInvariant();
            return Array.IndexOf(All, r) >= 0 ? r : "us";
        }
    }

    // Blizzard's Game Data API, Forever namespace.
    public class Blizzard
    {
        public const string RulesetIndexPath = "/data/wow/ruleset/index";
        readonly IHttp http;

        public Blizzard(IHttp http) { this.http = http; }

        public string Token(string id, string secret)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret)) throw new HelperException("No Blizzard key saved yet. Open Goldsmith Helper settings and add it.");
            string basic = Convert.ToBase64String(Encoding.ASCII.GetBytes(id + ":" + secret));
            var r = http.Send("POST", "https://oauth.battle.net/token", new Dictionary<string, string> { { "Authorization", "Basic " + basic } }, "grant_type=client_credentials", null);
            if (r.Status != 200) throw new HelperException("Blizzard didn't accept the key (HTTP " + r.Status + "). Check the Client ID and Client Secret.");
            string token = Json.Get(Json.Parse(r.Body), "access_token") as string;
            if (string.IsNullOrEmpty(token)) throw new HelperException("Blizzard's answer had no access token.");
            return token;
        }

        public static string Url(string region, string path)
        {
            region = Regions.Check(region);
            return "https://" + region + ".api.blizzard.com" + path + "?namespace=dynamic-forever-" + region + "&locale=en_US";
        }

        public HttpResult Get(string token, string region, string path, DateTime? since)
        {
            return http.Send("GET", Url(region, path), new Dictionary<string, string> { { "Authorization", "Bearer " + token } }, null, since);
        }

        static string HousePath(int ruleset, int house)
        {
            return "/data/wow/ruleset/" + ruleset.ToString(CultureInfo.InvariantCulture) + "/auctions/" + house.ToString(CultureInfo.InvariantCulture);
        }

        // One house's listings. HTTP 304 means nothing changed since `since`.
        public HttpResult GetHouse(string token, string region, int ruleset, int house, DateTime? since)
        {
            return Get(token, region, HousePath(ruleset, house), since);
        }

        // Every listing in a house answer plus its commodities. Commodities come from their own
        // endpoint when Blizzard offers it, otherwise from the house answer itself.
        public List<Auction> ReadAuctions(string token, string region, int ruleset, int house, HttpResult houseAnswer)
        {
            var auctions = Auction.Parse(houseAnswer.Body, "auctions", false);
            var com = Get(token, region, HousePath(ruleset, house) + "/commodities", null);
            if (com.Status == 200) auctions.AddRange(Auction.Parse(com.Body, null, true));
            else auctions.AddRange(Auction.Parse(houseAnswer.Body, "commodities", true));
            return auctions;
        }

        // A fingerprint of an answer, to skip work when Blizzard serves the same snapshot again.
        public static string ContentHash(string body)
        {
            using (var md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(body ?? "")));
        }
    }
}
