// Goldsmith Helper core: reads auction house snapshots, keeps price history,
// estimates sales, and writes the market data file Goldsmith reads in game.
// Written for C# 5 so Windows PowerShell 5.1 can compile it with Add-Type.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    // A small JSON reader: objects become Dictionary<string, object>, arrays
    // List<object>, numbers long or double, plus string, bool and null.
    public static class Json
    {
        public static object Parse(string s)
        {
            int i = 0;
            object v = Value(s, ref i);
            return v;
        }

        static void Ws(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end of JSON");
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr(s, ref i);
            if (c == '"') return Str(s, ref i);
            if (c == 't' && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (c == 'f' && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (c == 'n' && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            return Num(s, ref i);
        }

        static Dictionary<string, object> Obj(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i);
                string k = Str(s, ref i);
                Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("expected : in JSON");
                i++;
                d[k] = Value(s, ref i);
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return d; }
                throw new FormatException("expected , or } in JSON");
            }
        }

        static List<object> Arr(string s, ref int i)
        {
            var l = new List<object>();
            i++;
            Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Value(s, ref i));
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return l; }
                throw new FormatException("expected , or ] in JSON");
            }
        }

        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("expected string in JSON");
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("unterminated string in JSON");
        }

        static object Num(string s, ref int i)
        {
            int start = i;
            bool frac = false;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+') { i++; continue; }
                if (c == '.' || c == 'e' || c == 'E') { frac = true; i++; continue; }
                break;
            }
            if (i == start) throw new FormatException("bad value in JSON at " + start);
            string t = s.Substring(start, i - start);
            if (!frac)
            {
                long l;
                if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            }
            return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        public static object Get(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        public static long Long(object o)
        {
            if (o is long) return (long)o;
            if (o is double) return (long)Math.Round((double)o);
            if (o is string)
            {
                long l;
                if (long.TryParse((string)o, out l)) return l;
            }
            return 0;
        }
    }

    public class Auction
    {
        public long Id;
        public int ItemId;
        public string Key;      // item ID, plus its bonus IDs for gear variants
        public long Qty;
        public long Unit;       // copper per item
        public string TimeLeft;
        public bool Commodity;
    }

    public class Agg
    {
        public long Min = long.MaxValue;
        public long Qty;
        public int Auctions;
        public List<long[]> Prices = new List<long[]>(); // unit, qty
        public long Median;
    }

    public class DayAcc
    {
        public double SumMed;
        public int N;
        public long Min = long.MaxValue;
        public double SumQty;
        public long MaxQty;
        public double Sold;
        public double Hours;    // hours of snapshot gaps that sales were counted over
    }

    public class DayRow
    {
        public long Med;
        public long Min;
        public double AvgQty;
        public long MaxQty;
        public double Sold;
        public double Hours;
        public int N;
    }

    public class WatchItem
    {
        public string Kind;     // B: something you buy, S: something you sell
        public int ItemId;
        public string Name;
    }

    public class RunResult
    {
        public int Auctions;
        public int Keys;
        public int Written;
        public double SoldTotal;
        public bool SalesCounted;
        public List<string> Alerts = new List<string>();
        public string Note = "";
    }

    public class Engine
    {
        public string Dir;
        public int KeepDays = 120;
        public double DealDrop = 0.3;   // alert when the cheapest is this far under the 14 day usual
        public double SpikeRise = 0.3;  // alert when the price is this far over the 7 day usual
        public double MaxGapHours = 2.5;
        public bool HistAll;            // the shared feed keeps daily history for every item, not just watched ones
        public string FeedPath;         // when set, also writes the shared feed file for this house

        public Engine(string dir)
        {
            Dir = dir;
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, "daily"));
            Directory.CreateDirectory(Path.Combine(dir, "um"));
        }

        static string Inv(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }
        static double ParseD(string s) { double d; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d); return d; }
        static long ParseL(string s) { long l; long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out l); return l; }

        // Pulls every listing out of a house or commodities response.
        public static List<Auction> ParseAuctions(string json, bool commodityFile)
        {
            return ParseAuctionsFrom(json, null, commodityFile);
        }

        // arrayName picks one list out of the response, e.g. "commodities"
        // when a house response carries them inline. Null tries both.
        public static List<Auction> ParseAuctionsFrom(string json, string arrayName, bool commodityFile)
        {
            var list = new List<Auction>();
            object root = Json.Parse(json);
            List<object> arr;
            if (arrayName != null) arr = Json.Get(root, arrayName) as List<object>;
            else
            {
                arr = Json.Get(root, "auctions") as List<object>;
                if (arr == null) arr = Json.Get(root, "commodities") as List<object>;
            }
            if (arr == null) return list;
            foreach (object o in arr)
            {
                object item = Json.Get(o, "item");
                int itemId = (int)Json.Long(Json.Get(item, "id"));
                if (itemId <= 0) continue;
                long qty = Json.Long(Json.Get(o, "quantity"));
                if (qty <= 0) qty = 1;
                object up = Json.Get(o, "unit_price");
                long unit;
                bool commodity = commodityFile || up != null;
                if (up != null) unit = Json.Long(up);
                else
                {
                    long buyout = Json.Long(Json.Get(o, "buyout"));
                    if (buyout <= 0) continue; // bid only, no price to learn from
                    unit = buyout / qty;
                }
                if (unit <= 0) continue;
                var a = new Auction();
                a.Id = Json.Long(Json.Get(o, "id"));
                a.ItemId = itemId;
                a.Qty = qty;
                a.Unit = unit;
                a.Commodity = commodity;
                a.TimeLeft = (Json.Get(o, "time_left") as string) ?? "";
                a.Key = itemId.ToString(CultureInfo.InvariantCulture);
                var bonuses = Json.Get(item, "bonus_lists") as List<object>;
                if (!commodity && bonuses != null && bonuses.Count > 0)
                {
                    var ids = new List<long>();
                    foreach (object b in bonuses) ids.Add(Json.Long(b));
                    ids.Sort();
                    var parts = new string[ids.Count];
                    for (int k = 0; k < ids.Count; k++) parts[k] = ids[k].ToString(CultureInfo.InvariantCulture);
                    a.Key = a.Key + ":" + string.Join(".", parts);
                }
                list.Add(a);
            }
            return list;
        }

        // Item IDs sold as commodities (one shared listing per price).
        public static Dictionary<int, bool> CommodityIds(List<Auction> auctions)
        {
            var d = new Dictionary<int, bool>();
            foreach (Auction a in auctions) if (a.Commodity) d[a.ItemId] = true;
            return d;
        }

        static string BaseKey(string key)
        {
            int c = key.IndexOf(':');
            return c < 0 ? key : key.Substring(0, c);
        }

        static void AddTo(Dictionary<string, Agg> aggs, string key, Auction a)
        {
            Agg g;
            if (!aggs.TryGetValue(key, out g)) { g = new Agg(); aggs[key] = g; }
            if (a.Unit < g.Min) g.Min = a.Unit;
            g.Qty += a.Qty;
            g.Auctions++;
            g.Prices.Add(new long[] { a.Unit, a.Qty });
        }

        // Median by quantity: the price the middle unit on sale is listed at.
        static long WeightedMedian(List<long[]> prices, long total)
        {
            prices.Sort(delegate (long[] x, long[] y) { return x[0].CompareTo(y[0]); });
            long half = (total + 1) / 2, seen = 0;
            foreach (long[] p in prices)
            {
                seen += p[1];
                if (seen >= half) return p[0];
            }
            return prices.Count > 0 ? prices[prices.Count - 1][0] : 0;
        }

        public static Dictionary<string, Agg> Aggregate(List<Auction> auctions)
        {
            var aggs = new Dictionary<string, Agg>();
            foreach (Auction a in auctions)
            {
                AddTo(aggs, a.Key, a);
                string b = BaseKey(a.Key);
                if (b != a.Key) AddTo(aggs, b, a);
            }
            foreach (Agg g in aggs.Values) g.Median = WeightedMedian(g.Prices, g.Qty);
            return aggs;
        }

        // Compares with the last snapshot. A listing that vanished with hours
        // still on it was most likely bought (a cancel looks the same, so this
        // is an estimate). A commodity listing that shrank was partly bought.
        public Dictionary<string, double> EstimateSold(List<Auction> now, long snapTime, out double gapHours, out bool counted)
        {
            var sold = new Dictionary<string, double>();
            gapHours = 0;
            counted = false;
            string path = Path.Combine(Dir, "prev.tsv");
            var prev = new Dictionary<long, string[]>();
            long prevTime = 0;
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.StartsWith("#t=")) { prevTime = ParseL(line.Substring(3)); continue; }
                    string[] f = line.Split('\t');
                    if (f.Length < 4) continue;
                    prev[ParseL(f[0])] = f;
                }
            }
            var nowIds = new Dictionary<long, Auction>();
            foreach (Auction a in now) if (a.Id != 0) nowIds[a.Id] = a;

            if (prevTime > 0 && snapTime > prevTime)
            {
                gapHours = (snapTime - prevTime) / 3600.0;
                if (gapHours <= MaxGapHours)
                {
                    counted = true;
                    foreach (var kv in prev)
                    {
                        string[] f = kv.Value;
                        string key = f[1];
                        long qty = ParseL(f[2]);
                        string tl = f[3];
                        Auction cur;
                        double n = 0;
                        if (nowIds.TryGetValue(kv.Key, out cur))
                        {
                            if (cur.Qty < qty) n = qty - cur.Qty;
                        }
                        else if (tl == "LONG" || tl == "VERY_LONG") n = qty;
                        else if (tl == "MEDIUM") n = qty * 0.5;
                        if (n <= 0) continue;
                        double x;
                        sold.TryGetValue(key, out x);
                        sold[key] = x + n;
                        string b = BaseKey(key);
                        if (b != key)
                        {
                            sold.TryGetValue(b, out x);
                            sold[b] = x + n;
                        }
                    }
                }
            }

            var sb = new StringBuilder();
            sb.Append("#t=").Append(snapTime).Append('\n');
            foreach (Auction a in now)
            {
                if (a.Id == 0) continue;
                sb.Append(a.Id).Append('\t').Append(a.Key).Append('\t').Append(a.Qty).Append('\t').Append(a.TimeLeft).Append('\n');
            }
            File.WriteAllText(path, sb.ToString());
            return sold;
        }

        static string DayOf(long unix)
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        Dictionary<string, DayAcc> LoadToday(out string day)
        {
            var acc = new Dictionary<string, DayAcc>();
            day = null;
            string path = Path.Combine(Dir, "today.tsv");
            if (!File.Exists(path)) return acc;
            foreach (string line in File.ReadAllLines(path))
            {
                if (line.StartsWith("#day=")) { day = line.Substring(5); continue; }
                string[] f = line.Split('\t');
                if (f.Length < 8) continue;
                var a = new DayAcc();
                a.SumMed = ParseD(f[1]); a.N = (int)ParseL(f[2]); a.Min = ParseL(f[3]);
                a.SumQty = ParseD(f[4]); a.MaxQty = ParseL(f[5]); a.Sold = ParseD(f[6]); a.Hours = ParseD(f[7]);
                acc[f[0]] = a;
            }
            return acc;
        }

        void SaveToday(string day, Dictionary<string, DayAcc> acc)
        {
            var sb = new StringBuilder();
            sb.Append("#day=").Append(day).Append('\n');
            foreach (var kv in acc)
            {
                DayAcc a = kv.Value;
                sb.Append(kv.Key).Append('\t').Append(Inv(a.SumMed)).Append('\t').Append(a.N).Append('\t').Append(a.Min)
                  .Append('\t').Append(Inv(a.SumQty)).Append('\t').Append(a.MaxQty).Append('\t').Append(Inv(a.Sold))
                  .Append('\t').Append(Inv(a.Hours)).Append('\n');
            }
            File.WriteAllText(Path.Combine(Dir, "today.tsv"), sb.ToString());
        }

        static DayRow RowOf(DayAcc a)
        {
            var r = new DayRow();
            r.N = a.N;
            r.Med = a.N > 0 ? (long)Math.Round(a.SumMed / a.N) : 0;
            r.Min = a.Min == long.MaxValue ? 0 : a.Min;
            r.AvgQty = a.N > 0 ? a.SumQty / a.N : 0;
            r.MaxQty = a.MaxQty;
            r.Sold = a.Sold;
            r.Hours = a.Hours;
            return r;
        }

        void WriteDaily(string day, Dictionary<string, DayAcc> acc)
        {
            var sb = new StringBuilder();
            foreach (var kv in acc)
            {
                DayRow r = RowOf(kv.Value);
                if (r.N == 0 && r.Sold <= 0) continue;
                sb.Append(kv.Key).Append('\t').Append(r.Med).Append('\t').Append(r.Min).Append('\t').Append(Inv(r.AvgQty))
                  .Append('\t').Append(r.MaxQty).Append('\t').Append(Inv(r.Sold)).Append('\t').Append(Inv(r.Hours))
                  .Append('\t').Append(r.N).Append('\n');
            }
            File.WriteAllText(Path.Combine(Path.Combine(Dir, "daily"), day + ".tsv"), sb.ToString());
        }

        void PruneDaily(string today)
        {
            DateTime t = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (string f in Directory.GetFiles(Path.Combine(Dir, "daily"), "*.tsv"))
            {
                DateTime d;
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)
                    && (t - d).TotalDays > KeepDays) File.Delete(f);
            }
        }

        // Loads up to `days` finished days before today, newest first in the list index (0 = yesterday).
        Dictionary<string, DayRow>[] LoadDays(string today, int days)
        {
            var result = new Dictionary<string, DayRow>[days];
            DateTime t = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            for (int i = 0; i < days; i++)
            {
                string day = t.AddDays(-(i + 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string path = Path.Combine(Path.Combine(Dir, "daily"), day + ".tsv");
                if (!File.Exists(path)) continue;
                var d = new Dictionary<string, DayRow>();
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] f = line.Split('\t');
                    if (f.Length < 8) continue;
                    var r = new DayRow();
                    r.Med = ParseL(f[1]); r.Min = ParseL(f[2]); r.AvgQty = ParseD(f[3]); r.MaxQty = ParseL(f[4]);
                    r.Sold = ParseD(f[5]); r.Hours = ParseD(f[6]); r.N = (int)ParseL(f[7]);
                    d[f[0]] = r;
                }
                result[i] = d;
            }
            return result;
        }

        // Undermine's daily history, saved per item: date, price, quantity.
        Dictionary<string, long[]> LoadUm(string key)
        {
            var d = new Dictionary<string, long[]>();
            string path = Path.Combine(Path.Combine(Dir, "um"), key.Replace(':', '_') + ".tsv");
            if (!File.Exists(path)) return d;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] f = line.Split('\t');
                if (f.Length < 3 || f[0].StartsWith("#")) continue;
                d[f[0]] = new long[] { ParseL(f[1]), ParseL(f[2]) };
            }
            return d;
        }

        public bool UmFresh(string key, int days)
        {
            string path = Path.Combine(Path.Combine(Dir, "um"), key.Replace(':', '_') + ".tsv");
            return File.Exists(path) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalDays < days;
        }

        // Saves an Undermine daily.json response. Accepts a list of day rows or
        // an object keyed by date; looks for a date plus price and quantity.
        public int SaveUndermineDaily(string key, string json)
        {
            object root = Json.Parse(json);
            object result = Json.Get(root, "result");
            if (result == null) result = root;
            var rows = new List<string>();
            var list = result as List<object>;
            var dict = result as Dictionary<string, object>;
            if (list == null && dict != null)
            {
                foreach (var kv in dict) if (kv.Value is List<object>) { list = (List<object>)kv.Value; break; }
            }
            if (list != null)
            {
                foreach (object o in list)
                {
                    string day = null;
                    var od = o as Dictionary<string, object>;
                    if (od == null) continue;
                    foreach (var kv in od)
                    {
                        string sv = kv.Value as string;
                        if (sv != null && sv.Length >= 10 && sv[4] == '-' && sv[7] == '-') { day = sv.Substring(0, 10); break; }
                    }
                    if (day == null) continue;
                    rows.Add(day + "\t" + Json.Long(Json.Get(o, "price")) + "\t" + Json.Long(Json.Get(o, "quantity")));
                }
            }
            else if (dict != null)
            {
                foreach (var kv in dict)
                {
                    if (kv.Key.Length < 10 || kv.Key[4] != '-') continue;
                    rows.Add(kv.Key.Substring(0, 10) + "\t" + Json.Long(Json.Get(kv.Value, "price")) + "\t" + Json.Long(Json.Get(kv.Value, "quantity")));
                }
            }
            string path = Path.Combine(Path.Combine(Dir, "um"), key.Replace(':', '_') + ".tsv");
            File.WriteAllText(path, "#from undermine\n" + string.Join("\n", rows.ToArray()) + "\n");
            return rows.Count;
        }

        static long MedianOf(List<long> v)
        {
            if (v.Count == 0) return 0;
            v.Sort();
            int n = v.Count;
            if (n % 2 == 1) return v[n / 2];
            return (v[n / 2 - 1] + v[n / 2]) / 2;
        }

        public static List<WatchItem> ParseWatch(string s)
        {
            var list = new List<WatchItem>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (string part in s.Split('|'))
            {
                string[] f = part.Split(new char[] { ':' }, 3);
                if (f.Length < 2) continue;
                int id;
                if (!int.TryParse(f[1], out id)) continue;
                var w = new WatchItem();
                w.Kind = f[0];
                w.ItemId = id;
                w.Name = f.Length > 2 ? f[2] : ("item " + id);
                list.Add(w);
            }
            return list;
        }

        // Price alerts for the items Goldsmith tracks, from finished rows ("key<TAB>min,med,qty,auctions,m3,m7,m14,m30,sold,days,avgQty").
        // Shared by the helper's own update and the shared feed, so both alert the same way.
        // The same item alerts at most every 12 hours; alertsPath remembers when.
        public static List<string> CheckAlerts(List<string> lines, string watchText, string alertsPath, long now, double dealDrop, double spikeRise)
        {
            var result = new List<string>();
            var watch = ParseWatch(watchText);
            if (watch.Count == 0) return result;
            var rows = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                int tab = line.IndexOf('\t');
                if (tab > 0) rows[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            var last = new Dictionary<string, long>();
            if (File.Exists(alertsPath))
            {
                foreach (string line in File.ReadAllLines(alertsPath))
                {
                    string[] f = line.Split('\t');
                    if (f.Length == 2) last[f[0]] = ParseL(f[1]);
                }
            }
            foreach (WatchItem w in watch)
            {
                string key = w.ItemId.ToString(CultureInfo.InvariantCulture);
                string row;
                if (!rows.TryGetValue(key, out row)) continue;
                string[] f = row.Split(',');
                if (f.Length < 10) continue;
                long cMin = ParseL(f[0]), cMed = ParseL(f[1]), m7 = ParseL(f[5]), m14 = ParseL(f[6]);
                int days = (int)ParseL(f[9]);
                long when;
                last.TryGetValue(key, out when);
                if (now - when < 12 * 3600 || days < 3) continue;
                string msg = null;
                if (w.Kind == "B" && cMin > 0 && m14 > 0 && cMin <= m14 * (1 - dealDrop))
                    msg = string.Format("{0} is {1}% under its usual price: {2} each, usually {3}.", w.Name,
                        (int)Math.Round((1 - (double)cMin / m14) * 100), Money(cMin), Money(m14));
                else if (w.Kind == "S" && cMed > 0 && m7 > 0 && cMed >= m7 * (1 + spikeRise))
                    msg = string.Format("{0} is selling {1}% above its week price: {2}, usually {3}.", w.Name,
                        (int)Math.Round(((double)cMed / m7 - 1) * 100), Money(cMed), Money(m7));
                if (msg != null) { result.Add(msg); last[key] = now; }
            }
            var sb = new StringBuilder();
            foreach (var kv in last) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
            string dir = Path.GetDirectoryName(alertsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(alertsPath, sb.ToString());
            return result;
        }

        static string LuaStr(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '\\' || c == '"') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c < 32 || c == '|') sb.Append(' '); // | starts the game's colour and link codes
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        static string Money(long copper)
        {
            long g = copper / 10000, s = copper / 100 % 100;
            if (g > 0) return g + "g " + s + "s";
            return s + "s " + copper % 100 + "c";
        }

        // The whole hourly step. snapTime is the Unix time of Blizzard's snapshot.
        public RunResult Process(List<Auction> auctions, long snapTime, string houseName, string watchText, string luaPath)
        {
            var res = new RunResult();
            res.Auctions = auctions.Count;
            var aggs = Aggregate(auctions);
            res.Keys = aggs.Count;

            double gap;
            bool counted;
            var sold = EstimateSold(auctions, snapTime, out gap, out counted);
            res.SalesCounted = counted;
            foreach (double v in sold.Values) res.SoldTotal += v;

            string today = DayOf(snapTime);
            string accDay;
            var acc = LoadToday(out accDay);
            if (accDay != null && accDay != today)
            {
                WriteDaily(accDay, acc);
                acc = new Dictionary<string, DayAcc>();
                PruneDaily(today);
            }
            foreach (var kv in aggs)
            {
                DayAcc a;
                if (!acc.TryGetValue(kv.Key, out a)) { a = new DayAcc(); acc[kv.Key] = a; }
                Agg g = kv.Value;
                a.SumMed += g.Median; a.N++;
                if (g.Min < a.Min) a.Min = g.Min;
                a.SumQty += g.Qty;
                if (g.Qty > a.MaxQty) a.MaxQty = g.Qty;
            }
            if (counted)
            {
                // Every key watched today gets the hours, so a quiet item reads as 0 sold, not unknown.
                foreach (var kv in acc) kv.Value.Hours += gap;
                foreach (var kv in sold)
                {
                    DayAcc a;
                    if (!acc.TryGetValue(kv.Key, out a)) { a = new DayAcc(); a.Hours = gap; acc[kv.Key] = a; }
                    a.Sold += kv.Value;
                }
            }
            SaveToday(today, acc);

            // Stats over the last 30 days.
            var past = LoadDays(today, 30);
            var watch = ParseWatch(watchText);
            var watchKeys = new Dictionary<string, WatchItem>();
            foreach (WatchItem w in watch) watchKeys[w.ItemId.ToString(CultureInfo.InvariantCulture)] = w;

            var keys = new Dictionary<string, bool>();
            foreach (string k in acc.Keys) keys[k] = true;
            foreach (var d in past) if (d != null) foreach (string k in d.Keys) keys[k] = true;

            var lines = new List<string>();
            var hist = new List<string>();
            var medByKey = new Dictionary<string, long[]>();
            var qtyByKey = new Dictionary<string, double[]>();
            long nowUnix = snapTime;
            foreach (string key in keys.Keys)
            {
                // Daily medians, index 0 = today.
                var med = new long[31];
                var qty = new double[31];
                DayAcc ta;
                if (acc.TryGetValue(key, out ta) && ta.N > 0) { med[0] = (long)Math.Round(ta.SumMed / ta.N); qty[0] = ta.SumQty / ta.N; }
                double soldSum = ta != null ? ta.Sold : 0, hours = ta != null ? ta.Hours : 0;
                int ownDays = (ta != null && ta.N > 0) ? 1 : 0;
                for (int i = 0; i < 30; i++)
                {
                    DayRow r;
                    if (past[i] != null && past[i].TryGetValue(key, out r))
                    {
                        if (r.N > 0) { med[i + 1] = r.Med; qty[i + 1] = r.AvgQty; ownDays++; }
                        if (i < 6) { soldSum += r.Sold; hours += r.Hours; }
                    }
                }
                bool watched = watchKeys.ContainsKey(key);
                int umDays = 0;
                if (watched)
                {
                    var um = LoadUm(key);
                    if (um.Count > 0)
                    {
                        DateTime t0 = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        for (int i = 0; i <= 30; i++)
                        {
                            if (med[i] > 0) continue;
                            long[] v;
                            if (um.TryGetValue(t0.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out v) && v[0] > 0)
                            { med[i] = v[0]; qty[i] = v[1]; umDays++; }
                        }
                    }
                }
                int days = ownDays + umDays;
                if (days == 0) continue;
                medByKey[key] = med;
                qtyByKey[key] = qty;
                long m3 = Window(med, 3), m7 = Window(med, 7), m14 = Window(med, 14), m30 = Window(med, 31);
                double soldPerDay = hours >= 3 ? soldSum / hours * 24 : -1;
                double avgQty = 0; int qn = 0;
                for (int i = 0; i < 7; i++) if (med[i] > 0) { avgQty += qty[i]; qn++; }
                if (qn > 0) avgQty /= qn;

                Agg cur;
                aggs.TryGetValue(key, out cur);
                long cMin = cur != null ? cur.Min : 0, cMed = cur != null ? cur.Median : 0, cQty = cur != null ? cur.Qty : 0;
                int cAuc = cur != null ? cur.Auctions : 0;
                lines.Add(key + "\t" + cMin + "," + cMed + "," + cQty + "," + cAuc + "," + m3 + "," + m7 + "," + m14 + "," + m30 + ","
                    + (soldPerDay < 0 ? "" : soldPerDay.ToString("0.#", CultureInfo.InvariantCulture)) + "," + days + "," + Math.Round(avgQty));

                if (watched || (HistAll && key.IndexOf(':') < 0 && days >= 2))
                {
                    var sb = new StringBuilder();
                    for (int i = 13; i >= 0; i--) { sb.Append(med[i]); if (i > 0) sb.Append(','); }
                    hist.Add(key + "\t" + sb.ToString());
                }

            }
            res.Alerts = CheckAlerts(lines, watchText, Path.Combine(Dir, "alerts.tsv"), nowUnix, DealDrop, SpikeRise);
            res.Written = lines.Count;
            var sfx = SuffixTrends(medByKey, qtyByKey);
            if (luaPath != null) WriteLua(luaPath, snapTime, houseName, lines, hist, sfx);
            if (FeedPath != null) Feed.Write(FeedPath, snapTime, houseName, lines, hist, sfx);
            return res;
        }

        public const int TrendDays = 14;

        // One row per suffix bonus ID: for each of the last 14 days, oldest first, the median of
        // (suffixed price / plain item price) in thousandths and the total listed, as "ratio:qty".
        // A day with no pair of prices is left empty.
        public static List<string> SuffixTrends(Dictionary<string, long[]> med, Dictionary<string, double[]> qty)
        {
            var ratios = new Dictionary<string, List<long>[]>();
            var listed = new Dictionary<string, double[]>();
            foreach (var kv in med)
            {
                string key = kv.Key;
                int colon = key.IndexOf(':');
                if (colon <= 0) continue;
                string bonus = key.Substring(colon + 1);
                long[] baseMed;
                med.TryGetValue(key.Substring(0, colon), out baseMed);
                List<long>[] r;
                if (!ratios.TryGetValue(bonus, out r)) { r = new List<long>[TrendDays]; ratios[bonus] = r; listed[bonus] = new double[TrendDays]; }
                double[] q = qty[key];
                for (int i = 0; i < TrendDays && i < kv.Value.Length; i++)
                {
                    if (kv.Value[i] <= 0) continue;
                    listed[bonus][i] += q[i];
                    if (baseMed == null || baseMed[i] <= 0) continue;
                    if (r[i] == null) r[i] = new List<long>();
                    r[i].Add((long)Math.Round(1000.0 * kv.Value[i] / baseMed[i]));
                }
            }
            var rows = new List<string>();
            foreach (var kv in ratios)
            {
                var sb = new StringBuilder();
                bool any = false;
                for (int i = TrendDays - 1; i >= 0; i--)
                {
                    var list = kv.Value[i];
                    double q = listed[kv.Key][i];
                    if (list != null && list.Count > 0)
                    {
                        sb.Append(MedianOf(list)).Append(':').Append(Math.Round(q).ToString(CultureInfo.InvariantCulture));
                        any = true;
                    }
                    if (i > 0) sb.Append(',');
                }
                if (any) rows.Add(kv.Key + "\t" + sb.ToString());
            }
            rows.Sort(string.CompareOrdinal);
            return rows;
        }

        static long Window(long[] med, int n)
        {
            var v = new List<long>();
            for (int i = 0; i < n && i < med.Length; i++) if (med[i] > 0) v.Add(med[i]);
            return MedianOf(v);
        }

        // Data.lua: rows go in chunks of functions so no single function holds
        // too many constants for the game's Lua.
        public static void WriteLua(string path, long snapTime, string houseName, List<string> lines, List<string> hist, List<string> sfx = null)
        {
            var sb = new StringBuilder();
            sb.Append("-- Written by the Goldsmith Helper. Safe to delete; Goldsmith works without it.\n");
            sb.Append("GoldsmithMarket = { version = 1, t = ").Append(snapTime).Append(", written = ")
              .Append((long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds)
              .Append(", house = ").Append(LuaStr(houseName ?? ""))
              .Append(", fields = \"min,med,qty,auctions,m3,m7,m14,m30,soldPerDay,days,avgQty\", items = {}, variants = {}, hist = {}, sfx = {} }\n");
            AppendChunks(sb, lines, true);
            AppendChunks(sb, hist, false);
            if (sfx != null && sfx.Count > 0)
            {
                sb.Append("do local s = GoldsmithMarket.sfx\n");
                foreach (string row in sfx)
                {
                    int tab = row.IndexOf('\t');
                    if (tab <= 0) continue;
                    if (!SafeRow(row.Substring(0, tab), row.Substring(tab + 1), 's')) continue;
                    sb.Append("s[").Append(LuaStr(row.Substring(0, tab))).Append("]=").Append(LuaStr(row.Substring(tab + 1))).Append("\n");
                }
                sb.Append("end\n");
            }
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static readonly System.Text.RegularExpressions.Regex ItemKey = new System.Text.RegularExpressions.Regex(@"^[0-9]{1,9}(:[0-9]{1,9}(\.[0-9]{1,9}){0,15})?\z");
        static readonly System.Text.RegularExpressions.Regex PlainKey = new System.Text.RegularExpressions.Regex(@"^[0-9]{1,9}\z");
        static readonly System.Text.RegularExpressions.Regex NumberList = new System.Text.RegularExpressions.Regex(@"^[0-9.,:\-]{0,2000}\z");

        // True when a market row is only numbers and separators, the one shape Data.lua may hold.
        public static bool SafeRow(string key, string val, char kind)
        {
            if (key == null || val == null) return false;
            if (!(kind == 'i' ? ItemKey : PlainKey).IsMatch(key)) return false;
            return NumberList.IsMatch(val);
        }

        static void AppendChunks(StringBuilder sb, List<string> rows, bool items)
        {
            const int CHUNK = 4000;
            for (int start = 0; start < rows.Count; start += CHUNK)
            {
                sb.Append(items ? "do local f = function() local i, v = GoldsmithMarket.items, GoldsmithMarket.variants\n"
                               : "do local f = function() local h = GoldsmithMarket.hist\n");
                int end = Math.Min(rows.Count, start + CHUNK);
                for (int k = start; k < end; k++)
                {
                    string row = rows[k];
                    int tab = row.IndexOf('\t');
                    if (tab <= 0) continue;
                    string key = row.Substring(0, tab), val = row.Substring(tab + 1);
                    // These go into Lua source unquoted or in plain quotes, so only digits and
                    // separators get through. Anything else in a feed is dropped, never run.
                    if (!SafeRow(key, val, items ? 'i' : 'h')) continue;
                    if (!items) sb.Append("h[").Append(key).Append("]=\"").Append(val).Append("\"\n");
                    else if (key.IndexOf(':') < 0) sb.Append("i[").Append(key).Append("]=\"").Append(val).Append("\"\n");
                    else sb.Append("v[\"").Append(key).Append("\"]=\"").Append(val).Append("\"\n");
                }
                sb.Append("end f() end\n");
            }
        }
    }

    // The shared feed: one gzip file per auction house, published by the feed builder
    // and read by the helper app, so players don't need their own Blizzard key.
    //   #goldsmith-feed 1 / #t=<snapshot unix> / #house=<name> / #fields=...
    //   i<TAB>key<TAB>row       one line per item or suffix variant
    //   h<TAB>key<TAB>14 daily medians, oldest first
    //   s<TAB>bonus<TAB>14 days of suffix premium and listings (older helpers skip these lines)
    public class FeedData
    {
        public long T;
        public string House = "";
        public List<string> Lines = new List<string>();
        public List<string> Hist = new List<string>();
        public List<string> Sfx = new List<string>();
    }

    // Stops reading once a stream has given more than its limit, so a hostile or broken
    // gzip file can't fill memory when it's unpacked.
    public class CappedStream : Stream
    {
        readonly Stream inner; readonly long max; long read;
        public CappedStream(Stream inner, long max) { this.inner = inner; this.max = max; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = inner.Read(buffer, offset, count);
            read += n;
            if (read > max) throw new InvalidDataException("The file is larger than any real market file.");
            return n;
        }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { return read; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
    }

    public static class Feed
    {
        public const int FormatVersion = 1;
        // A whole house unpacks to about 3 MB today. 32 MB leaves room to grow while keeping
        // Data.lua small enough for the game to load at login.
        public const long MaxFeedBytes = 32L * 1024 * 1024;

        public static long Unix(DateTime d)
        {
            return (long)(d.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public static void Write(string path, long snapTime, string houseName, List<string> lines, List<string> hist, List<string> sfx = null)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Optimal))
            using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine("#goldsmith-feed " + FormatVersion);
                w.WriteLine("#t=" + snapTime);
                w.WriteLine("#house=" + (houseName ?? "").Replace("\n", " "));
                w.WriteLine("#fields=min,med,qty,auctions,m3,m7,m14,m30,soldPerDay,days,avgQty");
                foreach (string l in lines) { w.Write("i\t"); w.WriteLine(l); }
                foreach (string h in hist) { w.Write("h\t"); w.WriteLine(h); }
                if (sfx != null) foreach (string x in sfx) { w.Write("s\t"); w.WriteLine(x); }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static FeedData Read(byte[] gz)
        {
            var d = new FeedData();
            using (var ms = new MemoryStream(gz))
            using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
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
                    if (line[0] == 'i') d.Lines.Add(line.Substring(2));
                    else if (line[0] == 'h') d.Hist.Add(line.Substring(2));
                    else if (line[0] == 's') d.Sfx.Add(line.Substring(2));
                }
            }
            return d;
        }
    }
}
