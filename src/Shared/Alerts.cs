using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    // An item the player tracks in Goldsmith. The addon saves the list as
    // "B:itemId:name|S:itemId:name|...".
    public class WatchItem
    {
        public string Kind;     // B: something you buy, S: something you sell
        public int ItemId;
        public string Name;

        public static List<WatchItem> Parse(string s)
        {
            var list = new List<WatchItem>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (string part in s.Split('|'))
            {
                string[] f = part.Split(new[] { ':' }, 3);
                if (f.Length < 2) continue;
                int id;
                if (!int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) continue;
                list.Add(new WatchItem { Kind = f[0], ItemId = id, Name = f.Length > 2 ? f[2] : ("item " + id) });
            }
            return list;
        }
    }

    // Price alerts for tracked items. Used by both update paths (own key and shared feed),
    // so both alert the same way.
    public static class Alerts
    {
        // The same item alerts at most this often.
        public const long CooldownSeconds = 12 * 3600;
        // Items with less history than this don't have a reliable usual price yet.
        public const int MinDays = 3;

        // rows: finished market rows, "key<TAB>min,med,qty,auctions,m3,m7,m14,m30,sold,days,avgQty".
        // historyPath remembers when each item last alerted.
        public static List<string> Check(List<string> rows, string watchText, string historyPath, long now, double dealDrop, double spikeRise)
        {
            var result = new List<string>();
            var watch = WatchItem.Parse(watchText);
            if (watch.Count == 0) return result;
            var byKey = new Dictionary<string, string>();
            foreach (string line in rows)
            {
                int tab = line.IndexOf('\t');
                if (tab > 0) byKey[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            var last = new Dictionary<string, long>();
            if (File.Exists(historyPath))
            {
                foreach (string line in File.ReadAllLines(historyPath))
                {
                    string[] f = line.Split('\t');
                    long t;
                    if (f.Length == 2 && long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) last[f[0]] = t;
                }
            }
            foreach (WatchItem w in watch)
            {
                string key = w.ItemId.ToString(CultureInfo.InvariantCulture);
                string row;
                if (!byKey.TryGetValue(key, out row)) continue;
                string[] f = row.Split(',');
                if (f.Length < 10) continue;
                long cMin = Num(f[0]), cMed = Num(f[1]), m7 = Num(f[5]), m14 = Num(f[6]);
                int days = (int)Num(f[9]);
                long when;
                last.TryGetValue(key, out when);
                if (now - when < CooldownSeconds || days < MinDays) continue;
                string msg = null;
                if (w.Kind == "B" && cMin > 0 && m14 > 0 && cMin <= m14 * (1 - dealDrop))
                    msg = string.Format(CultureInfo.InvariantCulture, "{0} is {1}% under its usual price: {2} each, usually {3}.", w.Name,
                        (int)Math.Round((1 - (double)cMin / m14) * 100), Money(cMin), Money(m14));
                else if (w.Kind == "S" && cMed > 0 && m7 > 0 && cMed >= m7 * (1 + spikeRise))
                    msg = string.Format(CultureInfo.InvariantCulture, "{0} is selling {1}% above its week price: {2}, usually {3}.", w.Name,
                        (int)Math.Round(((double)cMed / m7 - 1) * 100), Money(cMed), Money(m7));
                if (msg != null) { result.Add(msg); last[key] = now; }
            }
            var sb = new StringBuilder();
            foreach (var kv in last) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
            string dir = Path.GetDirectoryName(historyPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(historyPath, sb.ToString());
            return result;
        }

        static long Num(string s)
        {
            long l;
            long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out l);
            return l;
        }

        // Copper as "12g 34s" or "56s 78c".
        public static string Money(long copper)
        {
            long g = copper / 10000, s = copper / 100 % 100;
            if (g > 0) return g + "g " + s + "s";
            return s + "s " + copper % 100 + "c";
        }
    }
}
