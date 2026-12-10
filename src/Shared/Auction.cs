using System.Collections.Generic;
using System.Globalization;

namespace GoldsmithHelper
{
    // One listing from Blizzard's auction API.
    public class Auction
    {
        public long Id;
        public int ItemId;
        public string Key;      // item ID, plus ":" and its sorted bonus IDs for gear variants
        public long Qty;
        public long Unit;       // copper per item
        public string TimeLeft;
        public bool Commodity;

        // Every listing in a house or commodities answer. arrayName picks one list, e.g.
        // "commodities" when a house answer carries them inline; null takes "auctions" or
        // "commodities", whichever is there.
        public static List<Auction> Parse(string json, string arrayName, bool commodityFile)
        {
            var list = new List<Auction>();
            object root = Json.Parse(json);
            List<object> arr;
            if (arrayName != null) arr = Json.Get(root, arrayName) as List<object>;
            else arr = (Json.Get(root, "auctions") ?? Json.Get(root, "commodities")) as List<object>;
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
                var a = new Auction
                {
                    Id = Json.Long(Json.Get(o, "id")),
                    ItemId = itemId,
                    Qty = qty,
                    Unit = unit,
                    Commodity = commodity,
                    TimeLeft = (Json.Get(o, "time_left") as string) ?? "",
                    Key = itemId.ToString(CultureInfo.InvariantCulture),
                };
                var bonuses = Json.Get(item, "bonus_lists") as List<object>;
                if (!commodity && bonuses != null && bonuses.Count > 0)
                {
                    var ids = new List<long>();
                    foreach (object b in bonuses) ids.Add(Json.Long(b));
                    ids.Sort();
                    var parts = new string[ids.Count];
                    for (int k = 0; k < ids.Count; k++) parts[k] = ids[k].ToString(CultureInfo.InvariantCulture);
                    a.Key += ":" + string.Join(".", parts);
                }
                list.Add(a);
            }
            return list;
        }

        // Item IDs sold as commodities (one shared listing per price).
        public static HashSet<int> CommodityIds(List<Auction> auctions)
        {
            var ids = new HashSet<int>();
            foreach (Auction a in auctions) if (a.Commodity) ids.Add(a.ItemId);
            return ids;
        }

        // The plain item key of a variant key ("123:45.67" gives "123").
        public static string BaseKey(string key)
        {
            int c = key.IndexOf(':');
            return c < 0 ? key : key.Substring(0, c);
        }
    }
}
