using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;

namespace GoldsmithHelper
{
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
        const int TimeoutMs = 180000;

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
            req.Timeout = TimeoutMs;
            req.ReadWriteTimeout = TimeoutMs;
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
                // .NET Framework follows a redirect from https to plain http. Nothing this app
                // downloads should ever leave https, so such an answer is refused unread.
                if (req.RequestUri.Scheme == Uri.UriSchemeHttps && resp.ResponseUri != null && resp.ResponseUri.Scheme != Uri.UriSchemeHttps)
                    throw new HelperException("A download was redirected away from a secure connection, so it was refused.");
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

    // Stops reading once a stream has given more than its limit, so a hostile or broken
    // download or gzip file can't fill memory.
    public class CappedStream : Stream
    {
        readonly Stream inner;
        readonly long max;
        long read;

        public CappedStream(Stream inner, long max) { this.inner = inner; this.max = max; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = inner.Read(buffer, offset, count);
            read += n;
            if (read > max) throw new InvalidDataException("The data is larger than expected.");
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
}
