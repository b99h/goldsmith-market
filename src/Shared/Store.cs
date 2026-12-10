using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldsmithHelper
{
    // Flat key/value settings saved as JSON. Strings, numbers and true/false only.
    public class Store
    {
        public Dictionary<string, object> Values = new Dictionary<string, object>();
        readonly string path;

        public Store(string path)
        {
            this.path = path;
            try
            {
                if (File.Exists(path))
                {
                    var d = Json.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
                    if (d != null) Values = d;
                }
            }
            catch { }
        }

        public bool Exists { get { return File.Exists(path); } }

        public string Str(string k, string def = "")
        {
            object v;
            if (Values.TryGetValue(k, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
            return def;
        }

        public long Num(string k, long def = 0)
        {
            object v;
            if (Values.TryGetValue(k, out v) && v != null && !(v is bool)) return Json.Long(v);
            return def;
        }

        public double Dbl(string k, double def)
        {
            object v;
            if (!Values.TryGetValue(k, out v) || v == null) return def;
            if (v is double) return (double)v;
            if (v is long) return (long)v;
            double d;
            return double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }

        public bool Bool(string k, bool def)
        {
            object v;
            if (Values.TryGetValue(k, out v) && v is bool) return (bool)v;
            return def;
        }

        // Reads a time saved with SetTime, or null.
        public DateTime? Time(string k)
        {
            DateTime d;
            if (!DateTime.TryParse(Str(k), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) return null;
            return DateTime.SpecifyKind(d, DateTimeKind.Utc);
        }

        public void Set(string k, object v) { Values[k] = v; }

        public void SetTime(string k, DateTime utc) { Values[k] = utc.ToString("o", CultureInfo.InvariantCulture); }

        public void Save()
        {
            var sb = new StringBuilder("{\n");
            int i = 0;
            foreach (var kv in Values)
            {
                sb.Append("  ").Append(Json.Quote(kv.Key)).Append(": ");
                object v = kv.Value;
                if (v == null) sb.Append("null");
                else if (v is bool) sb.Append((bool)v ? "true" : "false");
                else if (v is long || v is int) sb.Append(Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture));
                else if (v is double) sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture));
                else sb.Append(Json.Quote(Convert.ToString(v, CultureInfo.InvariantCulture)));
                sb.Append(++i < Values.Count ? ",\n" : "\n");
            }
            sb.Append("}\n");
            SafeFile.WriteText(path, sb.ToString());
        }
    }
}
