// Goldsmith Helper: talking to Blizzard. Shared by the Windows app and the
// feed builder that publishes market data for everyone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldsmithHelper
{
    public static class AppInfo
    {
        public const string Name = "Goldsmith Helper";
        public const string Version = "1.0.10";
        public const string AddonVersion = "0.9.6";
        // Where the shared market feed is published (a GitHub release that the feed job refreshes).
        public const string FeedBase = "https://github.com/b99h/goldsmith-market/releases/download/feed/";
    }

    public class HttpResult
    {
        public int Status;
        public string Body = "";
        public byte[] Raw = new byte[0];
        public DateTime? LastModified;
    }

    public interface IHttp
    {
        HttpResult Send(string method, string url, Dictionary<string, string> headers, string body, DateTime? ifModifiedSince);
    }

    public class WebHttp : IHttp
    {
        // Larger than anything Blizzard, Undermine, GitHub or an update sends back.
        public const long MaxResponseBytes = 300L * 1024 * 1024;

        static WebHttp()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        public HttpResult Send(string method, string url, Dictionary<string, string> headers, string body, DateTime? ifModifiedSince)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.UserAgent = "GoldsmithHelper/" + AppInfo.Version;
            req.Timeout = 180000;
            req.ReadWriteTimeout = 180000;
            if (headers != null) foreach (var kv in headers) req.Headers[kv.Key] = kv.Value;
            if (ifModifiedSince.HasValue) req.IfModifiedSince = ifModifiedSince.Value;
            if (body != null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentType = "application/x-www-form-urlencoded";
                req.ContentLength = bytes.Length;
                using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
            }
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw;
            }
            using (resp)
            {
                var r = new HttpResult { Status = (int)resp.StatusCode };
                using (var ms = new MemoryStream())
                {
                    new CappedStream(resp.GetResponseStream(), MaxResponseBytes).CopyTo(ms);
                    r.Raw = ms.ToArray();
                }
                r.Body = Encoding.UTF8.GetString(r.Raw);
                string lm = resp.Headers["Last-Modified"];
                DateTime d;
                if (!string.IsNullOrEmpty(lm) && DateTime.TryParse(lm, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d))
                    r.LastModified = DateTime.SpecifyKind(d, DateTimeKind.Utc);
                return r;
            }
        }
    }

    public class House
    {
        public int Id;
        public string Name;
        public override string ToString() { return Name; }
    }

    // Forever's auction houses: one per faction and game mode.
    public static class Houses
    {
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

        // Houses Blizzard lists for the region, in the usual order; unknown ones at the end.
        public static List<House> FromIndex(string json)
        {
            var ids = new List<int>();
            foreach (Match m in Regex.Matches(json ?? "", "\"id\"\\s*:\\s*(\\d+)"))
            {
                int id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (id >= 100 && !ids.Contains(id)) ids.Add(id);
            }
            if (ids.Count == 0) return Default();
            var l = new List<House>();
            foreach (int id in Order) if (ids.Contains(id)) l.Add(new House { Id = id, Name = Names[id] });
            foreach (int id in ids) if (!Names.ContainsKey(id)) l.Add(new House { Id = id, Name = Name(id) });
            return l;
        }
    }

    public class Blizzard
    {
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

    public class HelperException : Exception
    {
        public HelperException(string msg) : base(msg) { }
    }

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

        public void Set(string k, object v) { Values[k] = v; }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder("{\n");
            int i = 0;
            foreach (var kv in Values)
            {
                sb.Append("  ").Append(Quote(kv.Key)).Append(": ");
                object v = kv.Value;
                if (v == null) sb.Append("null");
                else if (v is bool) sb.Append((bool)v ? "true" : "false");
                else if (v is long || v is int) sb.Append(Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture));
                else if (v is double) sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture));
                else sb.Append(Quote(Convert.ToString(v, CultureInfo.InvariantCulture)));
                sb.Append(++i < Values.Count ? ",\n" : "\n");
            }
            sb.Append("}\n");
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }

    // Keys are encrypted with Windows' own protection for this user account,
    // so the saved file is useless on any other PC or account.

    // One house in the feed's index.json.
    public class FeedEntry
    {
        public string Region = "";
        public int House;
        public string File = "";
        public long T;
        public long Listings;
        public string Name;
        public long Items;

        public static List<FeedEntry> All(string json)
        {
            var list = new List<FeedEntry>();
            var houses = Json.Get(Json.Parse(json), "houses") as List<object>;
            if (houses == null) return list;
            foreach (object o in houses)
            {
                var e = new FeedEntry
                {
                    Region = (Json.Get(o, "region") as string ?? "").ToLowerInvariant(),
                    House = (int)Json.Long(Json.Get(o, "id")),
                    File = Json.Get(o, "file") as string ?? "",
                    T = Json.Long(Json.Get(o, "t")),
                    Listings = Json.Long(Json.Get(o, "listings")),
                };
                // Only a plain file name: the app never follows a path or address out of the index.
                if (e.File == "" || !Regex.IsMatch(e.File, "^[A-Za-z0-9._-]+$")) continue;
                list.Add(e);
            }
            return list;
        }

        public static FeedEntry Find(string json, string region, int house)
        {
            foreach (var e in All(json)) if (e.Region == (region ?? "").ToLowerInvariant() && e.House == house) return e;
            return null;
        }
    }
}
