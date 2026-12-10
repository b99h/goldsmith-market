using System;
using System.Security.Cryptography;
using System.Text;

namespace GoldsmithHelper
{
    // Keys are encrypted with Windows' data protection for the current user account, so the saved
    // settings file is useless on any other PC or account.
    public static class Secret
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Goldsmith Helper key");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            try
            {
                byte[] dec = ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(dec);
            }
            catch { return ""; }
        }
    }

    // The player's settings (config.json).
    public class Config
    {
        public const int MinMinutes = 15;

        public readonly Store S = new Store(Paths.Config);

        public bool IsSetUp { get { return S.Exists && AddOns != "" && House > 0 && (UsesFeed || (ClientId != "" && ClientSecret != "")); } }

        // "feed": the shared Goldsmith market feed, no key needed. "own": the player's own Blizzard key.
        public string Source { get { return S.Str("source") == "own" ? "own" : "feed"; } set { S.Set("source", value); } }
        public bool UsesFeed { get { return Source == "feed"; } }
        // feedBase is only set by hand, to test another feed.
        public string FeedBase { get { string v = S.Str("feedBase"); return v != "" ? v.TrimEnd('/') + "/" : AppInfo.FeedBase; } }

        public string AddOns { get { return S.Str("addOns"); } set { S.Set("addOns", value); } }
        public string Region { get { return Regions.Check(S.Str("region", "us")); } set { S.Set("region", Regions.Check(value)); } }
        public int House { get { return (int)S.Num("house"); } set { S.Set("house", (long)value); } }
        public int Ruleset { get { return (int)S.Num("ruleset", Houses.DefaultRuleset); } set { S.Set("ruleset", (long)value); } }

        public string ClientId { get { return S.Str("clientId"); } set { S.Set("clientId", value); } }
        public string ClientSecret { get { return Secret.Unprotect(S.Str("clientSecret")); } set { S.Set("clientSecret", Secret.Protect(value)); } }
        public bool HasSecret { get { return S.Str("clientSecret") != ""; } }

        public bool HasUndermine { get { return S.Str("undermineKey") != ""; } }
        public string UndermineKey { get { return Secret.Unprotect(S.Str("undermineKey")); } set { S.Set("undermineKey", Secret.Protect(value)); } }
        public string UndermineRealm { get { return S.Str("undermineRealm"); } set { S.Set("undermineRealm", value); } }
        public void ForgetUndermine() { S.Set("undermineKey", ""); UndermineRealm = ""; }

        public bool Alerts { get { return S.Bool("alerts", true); } set { S.Set("alerts", value); } }
        public bool Enabled { get { return S.Bool("enabled", true); } set { S.Set("enabled", value); } }
        public int Minutes { get { return (int)Math.Max(MinMinutes, S.Num("minutes", 30)); } set { S.Set("minutes", (long)Math.Max(MinMinutes, value)); } }
        // Alert thresholds; only set by hand in config.json.
        public double DealDrop { get { return S.Dbl("dealDrop", 0.3); } }
        public double SpikeRise { get { return S.Dbl("spikeRise", 0.3); } }

        // Identifies where market data comes from, so a change of house, region or source starts fresh.
        public string DataSource { get { return Source + ":" + Region + ":" + House; } }

        public void Save() { S.Save(); }
    }
}
