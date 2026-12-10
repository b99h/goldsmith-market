using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    // Current listings for one key (an item, or an item variant).
    public class Agg
    {
        public long Min = long.MaxValue;
        public long Qty;
        public int Auctions;
        public List<long[]> Prices = new List<long[]>(); // unit, qty
        public long Median;
    }

    // Today's running totals for one key, saved between snapshots in today.tsv.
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

    // One finished day for one key, saved in daily/<yyyy-MM-dd>.tsv.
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

    public class RunResult
    {
        public int Auctions;
        public int Written;
        public double SoldTotal;
        public bool SalesCounted;
        public List<string> Alerts = new List<string>();
    }

    // Turns auction snapshots into market rows for one house. Keeps its history as small TSV
    // files in Dir: the previous snapshot (prev.tsv), today's totals (today.tsv), one file per
    // finished day (daily/), and imported Undermine history (um/).
    public class Engine
    {
        // Days of daily medians kept for the averages (m3, m7, m14, m30).
        public const int HistoryDays = 30;
        // Days of history sent per item and per suffix.
        public const int TrendDays = 14;
        // Sales per day are averaged over this many days, today included.
        public const int SalesDays = 7;
        // Sales need at least this many hours of snapshot gaps before a rate is shown.
        const double MinSalesHours = 3;

        public string Dir;
        public int KeepDays = 120;          // daily files older than this are deleted
        public double DealDrop = 0.3;       // alert when the cheapest is this far under the 14 day usual
        public double SpikeRise = 0.3;      // alert when the price is this far over the 7 day usual
        public double MaxGapHours = 2.5;    // longer gaps between snapshots aren't used for sales
        public bool HistAll;                // keep daily history for every item, not just watched ones (the shared feed)
        public string FeedPath;             // when set, also writes the shared feed file for this house

        public Engine(string dir)
        {
            Dir = dir;
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(DailyDir);
            Directory.CreateDirectory(Path.Combine(dir, "um"));
        }

        string DailyDir { get { return Path.Combine(Dir, "daily"); } }
        string UmPath(string key) { return Path.Combine(Path.Combine(Dir, "um"), key.Replace(':', '_') + ".tsv"); }

        static string Inv(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }
        static double ParseD(string s) { double d; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d); return d; }
        static long ParseL(string s) { long l; long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out l); return l; }
        static string DayName(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        static DateTime ParseDay(string day) { return DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture); }

        // The whole step for one snapshot. snapTime is the Unix time of Blizzard's snapshot.
        // Writes Data.lua when luaPath is set and the feed file when FeedPath is set.
        public RunResult Process(List<Auction> auctions, long snapTime, string houseName, string watchText, string luaPath)
        {
            var res = new RunResult { Auctions = auctions.Count };
            var aggs = Aggregate(auctions);

            double gap;
            bool counted;
            var sold = EstimateSold(auctions, snapTime, out gap, out counted);
            res.SalesCounted = counted;
            foreach (double v in sold.Values) res.SoldTotal += v;

            string today = DayName(UnixTime.ToUtc(snapTime));
            var acc = UpdateToday(today, aggs, sold, counted ? gap : 0);

            var past = LoadDays(today, HistoryDays);
            var watchKeys = new HashSet<string>();
            foreach (WatchItem w in WatchItem.Parse(watchText)) watchKeys.Add(w.ItemId.ToString(CultureInfo.InvariantCulture));

            var keys = new HashSet<string>(acc.Keys);
            foreach (var d in past) if (d != null) keys.UnionWith(d.Keys);

            var rows = new List<string>();
            var hist = new List<string>();
            var medByKey = new Dictionary<string, long[]>();
            var qtyByKey = new Dictionary<string, double[]>();
            foreach (string key in keys)
            {
                // Daily medians and average listed, index 0 = today.
                var med = new long[HistoryDays + 1];
                var qty = new double[HistoryDays + 1];
                DayAcc ta;
                acc.TryGetValue(key, out ta);
                if (ta != null && ta.N > 0) { med[0] = (long)Math.Round(ta.SumMed / ta.N); qty[0] = ta.SumQty / ta.N; }
                double soldSum = ta != null ? ta.Sold : 0, hours = ta != null ? ta.Hours : 0;
                int days = (ta != null && ta.N > 0) ? 1 : 0;
                for (int i = 0; i < HistoryDays; i++)
                {
                    DayRow r;
                    if (past[i] == null || !past[i].TryGetValue(key, out r)) continue;
                    if (r.N > 0) { med[i + 1] = r.Med; qty[i + 1] = r.AvgQty; days++; }
                    if (i < SalesDays - 1) { soldSum += r.Sold; hours += r.Hours; }
                }
                bool watched = watchKeys.Contains(key);
                if (watched) days += FillFromUndermine(key, today, med, qty);
                if (days == 0) continue;
                medByKey[key] = med;
                qtyByKey[key] = qty;

                long m3 = Window(med, 3), m7 = Window(med, 7), m14 = Window(med, 14), m30 = Window(med, HistoryDays + 1);
                double soldPerDay = hours >= MinSalesHours ? soldSum / hours * 24 : -1;
                double avgQty = 0;
                int qn = 0;
                for (int i = 0; i < SalesDays; i++) if (med[i] > 0) { avgQty += qty[i]; qn++; }
                if (qn > 0) avgQty /= qn;

                Agg cur;
                aggs.TryGetValue(key, out cur);
                long cMin = cur != null ? cur.Min : 0, cMed = cur != null ? cur.Median : 0, cQty = cur != null ? cur.Qty : 0;
                int cAuc = cur != null ? cur.Auctions : 0;
                rows.Add(key + "\t" + cMin + "," + cMed + "," + cQty + "," + cAuc + "," + m3 + "," + m7 + "," + m14 + "," + m30 + ","
                    + (soldPerDay < 0 ? "" : soldPerDay.ToString("0.#", CultureInfo.InvariantCulture)) + "," + days + ","
                    + Math.Round(avgQty).ToString(CultureInfo.InvariantCulture));

                if (watched || (HistAll && key.IndexOf(':') < 0 && days >= 2))
                {
                    var sb = new StringBuilder();
                    for (int i = TrendDays - 1; i >= 0; i--) { sb.Append(med[i]); if (i > 0) sb.Append(','); }
                    hist.Add(key + "\t" + sb);
                }
            }
            res.Alerts = Alerts.Check(rows, watchText, Path.Combine(Dir, "alerts.tsv"), snapTime, DealDrop, SpikeRise);
            res.Written = rows.Count;
            var sfx = SuffixTrends(medByKey, qtyByKey);
            if (luaPath != null) MarketLua.Write(luaPath, snapTime, houseName, rows, hist, sfx);
            if (FeedPath != null) Feed.Write(FeedPath, snapTime, houseName, rows, hist, sfx);
            return res;
        }

        // Adds this snapshot to today's totals. On the first snapshot of a new day, the previous
        // day is saved to daily/ and old days are pruned. gapHours is 0 when sales weren't counted.
        Dictionary<string, DayAcc> UpdateToday(string today, Dictionary<string, Agg> aggs, Dictionary<string, double> sold, double gapHours)
        {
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
                a.SumMed += g.Median;
                a.N++;
                if (g.Min < a.Min) a.Min = g.Min;
                a.SumQty += g.Qty;
                if (g.Qty > a.MaxQty) a.MaxQty = g.Qty;
            }
            if (gapHours > 0)
            {
                // Every key seen today gets the hours, so a quiet item reads as 0 sold, not unknown.
                foreach (var kv in acc) kv.Value.Hours += gapHours;
                foreach (var kv in sold)
                {
                    DayAcc a;
                    if (!acc.TryGetValue(kv.Key, out a)) { a = new DayAcc { Hours = gapHours }; acc[kv.Key] = a; }
                    a.Sold += kv.Value;
                }
            }
            SaveToday(today, acc);
            return acc;
        }

        public static Dictionary<string, Agg> Aggregate(List<Auction> auctions)
        {
            var aggs = new Dictionary<string, Agg>();
            foreach (Auction a in auctions)
            {
                AddTo(aggs, a.Key, a);
                string b = Auction.BaseKey(a.Key);
                if (b != a.Key) AddTo(aggs, b, a);
            }
            foreach (Agg g in aggs.Values) g.Median = WeightedMedian(g.Prices, g.Qty);
            return aggs;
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
            prices.Sort((x, y) => x[0].CompareTo(y[0]));
            long half = (total + 1) / 2, seen = 0;
            foreach (long[] p in prices)
            {
                seen += p[1];
                if (seen >= half) return p[0];
            }
            return prices.Count > 0 ? prices[prices.Count - 1][0] : 0;
        }

        // Compares with the last snapshot. A listing that vanished with hours still on it was most
        // likely bought (a cancel looks the same, so this is an estimate). A commodity listing that
        // shrank was partly bought. Then saves this snapshot for next time.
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
                        string timeLeft = f[3];
                        Auction cur;
                        double n = 0;
                        if (nowIds.TryGetValue(kv.Key, out cur)) { if (cur.Qty < qty) n = qty - cur.Qty; }
                        else if (timeLeft == "LONG" || timeLeft == "VERY_LONG") n = qty;
                        else if (timeLeft == "MEDIUM") n = qty * 0.5;
                        if (n <= 0) continue;
                        Add(sold, key, n);
                        string b = Auction.BaseKey(key);
                        if (b != key) Add(sold, b, n);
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

        static void Add(Dictionary<string, double> d, string key, double n)
        {
            double x;
            d.TryGetValue(key, out x);
            d[key] = x + n;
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
                acc[f[0]] = new DayAcc
                {
                    SumMed = ParseD(f[1]), N = (int)ParseL(f[2]), Min = ParseL(f[3]),
                    SumQty = ParseD(f[4]), MaxQty = ParseL(f[5]), Sold = ParseD(f[6]), Hours = ParseD(f[7]),
                };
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
            return new DayRow
            {
                N = a.N,
                Med = a.N > 0 ? (long)Math.Round(a.SumMed / a.N) : 0,
                Min = a.Min == long.MaxValue ? 0 : a.Min,
                AvgQty = a.N > 0 ? a.SumQty / a.N : 0,
                MaxQty = a.MaxQty,
                Sold = a.Sold,
                Hours = a.Hours,
            };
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
            File.WriteAllText(Path.Combine(DailyDir, day + ".tsv"), sb.ToString());
        }

        void PruneDaily(string today)
        {
            DateTime t = ParseDay(today);
            foreach (string f in Directory.GetFiles(DailyDir, "*.tsv"))
            {
                DateTime d;
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)
                    && (t - d).TotalDays > KeepDays) File.Delete(f);
            }
        }

        // Loads up to `days` finished days before today. Index 0 is yesterday; missing days are null.
        Dictionary<string, DayRow>[] LoadDays(string today, int days)
        {
            var result = new Dictionary<string, DayRow>[days];
            DateTime t = ParseDay(today);
            for (int i = 0; i < days; i++)
            {
                string path = Path.Combine(DailyDir, DayName(t.AddDays(-(i + 1))) + ".tsv");
                if (!File.Exists(path)) continue;
                var d = new Dictionary<string, DayRow>();
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] f = line.Split('\t');
                    if (f.Length < 8) continue;
                    d[f[0]] = new DayRow
                    {
                        Med = ParseL(f[1]), Min = ParseL(f[2]), AvgQty = ParseD(f[3]), MaxQty = ParseL(f[4]),
                        Sold = ParseD(f[5]), Hours = ParseD(f[6]), N = (int)ParseL(f[7]),
                    };
                }
                result[i] = d;
            }
            return result;
        }

        // Fills days the helper has no data for from saved Undermine history. Returns how many it filled.
        int FillFromUndermine(string key, string today, long[] med, double[] qty)
        {
            var um = LoadUndermine(key);
            if (um.Count == 0) return 0;
            DateTime t0 = ParseDay(today);
            int filled = 0;
            for (int i = 0; i < med.Length; i++)
            {
                if (med[i] > 0) continue;
                long[] v;
                if (um.TryGetValue(DayName(t0.AddDays(-i)), out v) && v[0] > 0) { med[i] = v[0]; qty[i] = v[1]; filled++; }
            }
            return filled;
        }

        // Undermine's daily history, saved per item: date, price, quantity.
        Dictionary<string, long[]> LoadUndermine(string key)
        {
            var d = new Dictionary<string, long[]>();
            string path = UmPath(key);
            if (!File.Exists(path)) return d;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] f = line.Split('\t');
                if (f.Length < 3 || f[0].StartsWith("#")) continue;
                d[f[0]] = new long[] { ParseL(f[1]), ParseL(f[2]) };
            }
            return d;
        }

        // True when Undermine history for this key was saved within the last `days` days.
        public bool UndermineFresh(string key, int days)
        {
            string path = UmPath(key);
            return File.Exists(path) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalDays < days;
        }

        // Saves an Undermine daily.json answer. Accepts a list of day rows or an object keyed by
        // date; looks for a date plus price and quantity. Returns the number of days saved.
        public int SaveUndermineDaily(string key, string json)
        {
            object root = Json.Parse(json);
            object result = Json.Get(root, "result") ?? root;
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
                    var od = o as Dictionary<string, object>;
                    if (od == null) continue;
                    string day = null;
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
            File.WriteAllText(UmPath(key), "#from undermine\n" + string.Join("\n", rows.ToArray()) + "\n");
            return rows.Count;
        }

        // One row per suffix bonus key: for each of the last TrendDays days, oldest first, the median of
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
                    if (list != null && list.Count > 0)
                    {
                        sb.Append(MedianOf(list)).Append(':').Append(Math.Round(listed[kv.Key][i]).ToString(CultureInfo.InvariantCulture));
                        any = true;
                    }
                    if (i > 0) sb.Append(',');
                }
                if (any) rows.Add(kv.Key + "\t" + sb);
            }
            rows.Sort(string.CompareOrdinal);
            return rows;
        }

        // Median of the non-zero values among the first n days.
        static long Window(long[] med, int n)
        {
            var v = new List<long>();
            for (int i = 0; i < n && i < med.Length; i++) if (med[i] > 0) v.Add(med[i]);
            return MedianOf(v);
        }

        static long MedianOf(List<long> v)
        {
            if (v.Count == 0) return 0;
            v.Sort();
            int n = v.Count;
            return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2;
        }
    }
}
