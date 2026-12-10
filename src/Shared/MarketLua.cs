using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    // Writes Goldsmith_Market/Data.lua, the market data the Goldsmith addon reads at login.
    //
    // Everything in it comes from market rows, which may come from a downloaded feed. Each row is
    // checked to be only digits and separators before it goes into Lua source, so a tampered feed
    // is dropped, never run.
    public static class MarketLua
    {
        public const string Fields = "min,med,qty,auctions,m3,m7,m14,m30,soldPerDay,days,avgQty";

        // Rows go in chunks of functions so no single function holds too many constants for the game's Lua.
        const int ChunkSize = 4000;

        static readonly Regex ItemKey = new Regex(@"^[0-9]{1,9}(:[0-9]{1,9}(\.[0-9]{1,9}){0,15})?\z");
        static readonly Regex PlainKey = new Regex(@"^[0-9]{1,9}\z");
        static readonly Regex BonusKey = new Regex(@"^[0-9]{1,9}(\.[0-9]{1,9}){0,15}\z");
        // Values are lists of plain numbers, some of them empty. Each number has at most 12 digits
        // (more copper than the game allows) and no sign, so the addon never reads a negative or
        // an infinite price.
        const int MaxValueLength = 2000;
        static readonly Regex NumberList = new Regex(@"^(?:[0-9]{1,12}(?:\.[0-9]{1,6})?)?(?:[,:](?:[0-9]{1,12}(?:\.[0-9]{1,6})?)?)*\z");

        public enum RowKind { Item, History, Suffix }

        // True when a market row has the one shape Data.lua may hold.
        public static bool SafeRow(string key, string val, RowKind kind)
        {
            if (key == null || val == null) return false;
            Regex keyShape = kind == RowKind.Item ? ItemKey : kind == RowKind.History ? PlainKey : BonusKey;
            return keyShape.IsMatch(key) && val.Length <= MaxValueLength && NumberList.IsMatch(val);
        }

        public static void Write(string path, long snapTime, string houseName, List<string> items, List<string> hist, List<string> sfx)
        {
            var sb = new StringBuilder();
            sb.Append("-- Written by the Goldsmith Helper. Safe to delete; Goldsmith works without it.\n");
            sb.Append("GoldsmithMarket = { version = 1, t = ").Append(snapTime).Append(", written = ").Append(UnixTime.Now)
              .Append(", house = ").Append(LuaString(houseName ?? ""))
              .Append(", fields = \"").Append(Fields).Append("\", items = {}, variants = {}, hist = {}, sfx = {} }\n");
            AppendChunks(sb, items, true);
            AppendChunks(sb, hist, false);
            if (sfx != null && sfx.Count > 0)
            {
                sb.Append("do local s = GoldsmithMarket.sfx\n");
                foreach (string row in sfx)
                {
                    int tab = row.IndexOf('\t');
                    if (tab <= 0) continue;
                    string key = row.Substring(0, tab), val = row.Substring(tab + 1);
                    if (!SafeRow(key, val, RowKind.Suffix)) continue;
                    sb.Append("s[").Append(LuaString(key)).Append("]=").Append(LuaString(val)).Append("\n");
                }
                sb.Append("end\n");
            }
            SafeFile.WriteText(path, sb.ToString());
        }

        static void AppendChunks(StringBuilder sb, List<string> rows, bool items)
        {
            for (int start = 0; start < rows.Count; start += ChunkSize)
            {
                sb.Append(items ? "do local f = function() local i, v = GoldsmithMarket.items, GoldsmithMarket.variants\n"
                                : "do local f = function() local h = GoldsmithMarket.hist\n");
                int end = Math.Min(rows.Count, start + ChunkSize);
                for (int k = start; k < end; k++)
                {
                    string row = rows[k];
                    int tab = row.IndexOf('\t');
                    if (tab <= 0) continue;
                    string key = row.Substring(0, tab), val = row.Substring(tab + 1);
                    if (!SafeRow(key, val, items ? RowKind.Item : RowKind.History)) continue;
                    if (!items) sb.Append("h[").Append(key).Append("]=\"").Append(val).Append("\"\n");
                    else if (key.IndexOf(':') < 0) sb.Append("i[").Append(key).Append("]=\"").Append(val).Append("\"\n");
                    else sb.Append("v[\"").Append(key).Append("\"]=\"").Append(val).Append("\"\n");
                }
                sb.Append("end f() end\n");
            }
        }

        static string LuaString(string s)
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
    }
}
