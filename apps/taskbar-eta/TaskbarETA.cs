// TaskbarETA (formerly Wolt Taskbar Timer)
// Shows a live countdown for Wolt / Bolt Food deliveries and Yango taxi rides inside the Windows taskbar.
// Taskbar embedding works like FluentFlyout's widget: a per-pixel-alpha (layered) window
// is created as a child of the taskbar (Shell_TrayWnd), so it sits on the taskbar itself.
//
// Targets .NET Framework 4.8 (built into Windows 10/11) and C# 5, so it can be compiled
// with the csc.exe that ships with Windows - see build.bat.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("TaskbarETA")]
[assembly: System.Reflection.AssemblyProduct("TaskbarETA")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace TaskbarETA
{
    // ------------------------------------------------------------------ Win32
    static class Native
    {
        public const int WS_CHILD = 0x40000000, WS_POPUP = unchecked((int)0x80000000), WS_CLIPSIBLINGS = 0x04000000;
        public const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
        public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205;
        public const int WM_MOUSELEAVE = 0x2A3, WM_MOUSEACTIVATE = 0x21, WM_NCHITTEST = 0x84, WM_SETCURSOR = 0x20;
        public const int WM_CLIPBOARDUPDATE = 0x31D, WM_COPYDATA = 0x4A;
        public const int MA_NOACTIVATE = 3, HTCLIENT = 1, TME_LEAVE = 2;
        public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        public const int ULW_ALPHA = 2;
        public static readonly IntPtr HWND_TOP = IntPtr.Zero, HWND_TOPMOST = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Width { get { return Right - Left; } } public int Height { get { return Bottom - Top; } } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] public struct TRACKMOUSEEVENT { public int cbSize; public int dwFlags; public IntPtr hwndTrack; public int dwHoverTime; }
        [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref COPYDATASTRUCT l);
    }

    // ------------------------------------------------------------------ Order data
    class OrderInfo
    {
        public string Status;            // received, acknowledged, production, ready, fetched, delivered, not_delivered, rejected, refunded
        public DateTime? EtaUtc;
        public int RefreshSeconds = 30;
        public string Venue;
        public bool CourierDelivering;
        public string Method;            // homedelivery, takeaway, eatin
        public string Provider = "wolt"; // wolt | bolt
        public DateTime? EarliestUtc;    // Bolt gives a delivery window: EarliestUtc..EtaUtc
        public string TextOverride;      // provider-specific status text
        public string BigOverride;       // shown instead of a countdown (e.g. "Car is here")
        public bool IsRide { get { return Provider == "yango"; } }

        public bool Closed
        {
            get { return Status == "delivered" || Status == "not_delivered" || Status == "rejected" || Status == "refunded" || Status == "finished"; }
        }

        public bool OnTheWay
        {
            get { return Method != "takeaway" && (Status == "fetched" || (Status == "ready" && CourierDelivering)); }
        }

        public string StatusText
        {
            get
            {
                if (!string.IsNullOrEmpty(TextOverride) && (!Closed || IsRide)) return TextOverride;
                switch (Status)
                {
                    case "received":
                    case "acknowledged": return "Order received";
                    case "production": return "Being prepared";
                    case "ready":
                        if (Method == "takeaway" || Method == "eatin") return "Ready for pickup";
                        return CourierDelivering ? "On the way" : "Waiting for courier";
                    case "fetched": return "On the way";
                    case "delivered": return Method == "takeaway" ? "Picked up" : "Delivered";
                    case "not_delivered": return "Not delivered";
                    case "rejected": return "Order rejected";
                    case "refunded": return "Refunded";
                    case "finished": return "Order finished";
                    default: return string.IsNullOrEmpty(Status) ? "Tracking..." : Status;
                }
            }
        }
    }

    // Thrown when the service says the order doesn't exist (anymore).
    class OrderGoneException : Exception { public OrderGoneException(string m) : base(m) { } }

    // Bolt Food shared order links: https://food.bolt.eu/sharedActiveOrder/<token>
    // The page loads the order from deliveryuser.live.boltsvc.net/deliveryClient/public/getOrderByToken (POST {"token": ...}).
    static class BoltClient
    {
        public const string Prefix = "bolt:";
        static readonly Regex LinkRx = new Regex(@"https?://food\.bolt\.eu/(?:[A-Za-z]{2}(?:-[A-Za-z]{2,4})?/)?sharedActiveOrder/([A-Za-z0-9]{16,})", RegexOptions.IgnoreCase);
        static readonly string DeviceId = Guid.NewGuid().ToString();
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static string ExtractCode(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Match m = LinkRx.Match(text);
            return m.Success ? Prefix + m.Groups[1].Value : null;
        }

        public static bool Is(string code) { return code != null && code.StartsWith(Prefix); }
        static string Token(string code) { return code.Substring(Prefix.Length); }
        public static string PageUrl(string code) { return "https://food.bolt.eu/sharedActiveOrder/" + Token(code); }

        public static string Download(string code)
        {
            string url = "https://deliveryuser.live.boltsvc.net/deliveryClient/public/getOrderByToken?version=FW.1.125&language=en-US"
                + "&deviceId=" + DeviceId + "&deviceType=web&device_name=web&device_os_version=web";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
            req.Referer = "https://food.bolt.eu/";
            req.Headers["Origin"] = "https://food.bolt.eu";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            byte[] body = Encoding.UTF8.GetBytes("{\"token\":\"" + Token(code) + "\"}");
            req.ContentLength = body.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static object Path(object o, string path)
        {
            foreach (string part in path.Split(new char[] { '.' }))
            {
                if (o == null) return null;
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d != null) { object v; o = d.TryGetValue(part, out v) ? v : null; continue; }
                object[] a = o as object[];
                int idx;
                if (a != null && int.TryParse(part, out idx)) { o = idx < a.Length ? a[idx] : null; continue; }
                System.Collections.ArrayList al = o as System.Collections.ArrayList;
                if (al != null && int.TryParse(part, out idx)) { o = idx < al.Count ? al[idx] : null; continue; }
                return null;
            }
            return o;
        }

        public static string Str(object o, string path) { object v = Path(o, path); return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture); }

        static DateTime? Unix(object o, string path)
        {
            object v = Path(o, path);
            if (v == null) return null;
            try { double sec = Convert.ToDouble(v, CultureInfo.InvariantCulture); return sec > 0 ? (DateTime?)Epoch.AddSeconds(sec) : null; }
            catch { return null; }
        }

        static System.Collections.IEnumerable List(object o, string path)
        {
            return Path(o, path) as System.Collections.IEnumerable;
        }

        public static OrderInfo Parse(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            object root = js.DeserializeObject(json);
            string resultCode = Str(root, "code");
            object order = Path(root, "data.orders.0");
            if (resultCode != "0" || order == null)
                throw new OrderGoneException("order not found or finished");

            OrderInfo o = new OrderInfo();
            o.Provider = "bolt";
            o.RefreshSeconds = 15;
            o.Venue = Str(order, "provider.name.value");
            string state = Str(order, "order_state") ?? "";

            // progress steps: waiting_acceptance, preparation, going_to_provider, going_to_eater
            string activeStep = null; bool toEaterStarted = false;
            System.Collections.IEnumerable steps = List(order, "order_progress");
            if (steps != null)
                foreach (object step in steps)
                {
                    string type = Str(step, "type"), st = Str(step, "state");
                    if (st == "in_progress") activeStep = type;
                    if (type == "going_to_eater" && (st == "in_progress" || st == "completed")) toEaterStarted = true;
                }

            switch (state)
            {
                case "waiting_acceptance": o.Status = "received"; break;
                case "waiting_starting_preparation":
                case "waiting_preparation": o.Status = "production"; break;
                case "waiting_delivery":
                    if (toEaterStarted) { o.Status = "fetched"; o.CourierDelivering = true; }
                    else
                    {
                        o.Status = "ready";
                        o.TextOverride = activeStep == "going_to_provider" ? "Courier to restaurant" : (activeStep == "preparation" ? "Being prepared" : "Waiting for courier");
                    }
                    break;
                case "ready_for_pickup": o.Status = "ready"; o.Method = "takeaway"; break;
                case "delivered": o.Status = "delivered"; break;
                case "rejected": o.Status = "rejected"; break;
                case "failed": o.Status = "not_delivered"; break;
                default: o.Status = state.Length > 0 ? state : null; o.TextOverride = Str(order, "order_status_description.value"); break;
            }
            if (o.Method == null) o.Method = "homedelivery";

            o.EarliestUtc = Unix(order, "display_eta_options.range.min_delivery_eta");
            o.EtaUtc = Unix(order, "display_eta_options.range.max_delivery_eta") ?? o.EarliestUtc;
            if (!o.EtaUtc.HasValue)
            {
                string rel = Str(order, "expected_time_to_client_in_seconds");
                double sec;
                if (rel != null && double.TryParse(rel, NumberStyles.Float, CultureInfo.InvariantCulture, out sec) && sec > 0)
                    o.EtaUtc = DateTime.UtcNow.AddSeconds(sec);
            }
            if (o.Status == null) throw new Exception("Order status not found");
            return o;
        }
    }

    // Yango taxi shared rides: https://yango.com/route/<id>
    // The page polls POST https://yango.com/4.0/sharedroute/info with {"key": "<id>"}.
    // Statuses: search, driving/scheduling/scheduled, waiting, transporting, then finish/complete/cancelled/failed/expired/preexpired.
    static class YangoClient
    {
        public const string Prefix = "yango:";
        static readonly Regex LinkRx = new Regex(@"https?://(?:[A-Za-z0-9-]+\.)?yango\.[A-Za-z.]{2,6}/(?:[A-Za-z]{2}(?:-[A-Za-z]{2,4})?/)?route/([A-Za-z0-9]{16,})", RegexOptions.IgnoreCase);

        public static string ExtractCode(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Match m = LinkRx.Match(text);
            return m.Success ? Prefix + m.Groups[1].Value : null;
        }

        public static bool Is(string code) { return code != null && code.StartsWith(Prefix); }
        static string Key(string code) { return code.Substring(Prefix.Length); }
        public static string PageUrl(string code) { return "https://yango.com/route/" + Key(code) + "?lang=en"; }

        public static string Download(string code)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://yango.com/4.0/sharedroute/info");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.Headers["Accept-Language"] = "en";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
            req.Referer = "https://yango.com/route/" + Key(code) + "/";
            req.Headers["Origin"] = "https://yango.com";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            byte[] body = Encoding.UTF8.GetBytes("{\"key\":\"" + Key(code) + "\"}");
            req.ContentLength = body.Length;
            try
            {
                using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null && (r.StatusCode == HttpStatusCode.NotFound || r.StatusCode == HttpStatusCode.Gone))
                    throw new OrderGoneException("ride not found or finished");
                throw;
            }
        }

        public static OrderInfo Parse(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            object root = js.DeserializeObject(json);
            string status = BoltClient.Str(root, "status");
            if (string.IsNullOrEmpty(status)) throw new OrderGoneException("ride not found or finished");

            OrderInfo o = new OrderInfo();
            o.Provider = "yango";
            o.Method = "ride";
            o.RefreshSeconds = 15;

            string color = BoltClient.Str(root, "driver.color"), model = BoltClient.Str(root, "driver.model");
            string plate = BoltClient.Str(root, "driver.plates");
            string car = ((color != null ? Capitalize(color) + " " : "") + (model ?? "")).Trim();
            o.Venue = car.Length > 0 ? car + (plate != null ? " " + plate : "") : BoltClient.Str(root, "driver.car_info_text");

            string left = BoltClient.Str(root, "routeinfo.time_left");
            double sec;
            if (left != null && double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out sec) && sec >= 0)
                o.EtaUtc = DateTime.UtcNow.AddSeconds(sec);

            string plateTag = plate != null ? " \u00B7 " + plate : "";
            switch (status)
            {
                case "search":
                    o.Status = "search"; o.TextOverride = "Looking for a car"; o.EtaUtc = null; o.BigOverride = "Yango"; break;
                case "driving":
                case "scheduling":
                case "scheduled":
                    o.Status = "driving"; o.TextOverride = "Car coming" + plateTag; break;
                case "waiting":
                    o.Status = "waiting"; o.TextOverride = "Car is waiting" + plateTag; o.BigOverride = "Car is here"; o.EtaUtc = null; break;
                case "transporting":
                    o.Status = "transporting"; o.TextOverride = "On the way"; break;
                case "finish":
                case "complete":
                    o.Status = "delivered"; o.TextOverride = "Arrived"; break;
                case "cancelled":
                    o.Status = "rejected"; o.TextOverride = "Ride cancelled"; break;
                case "failed":
                case "expired":
                case "preexpired":
                    o.Status = "not_delivered"; o.TextOverride = "Ride ended"; break;
                default:
                    o.Status = status; o.TextOverride = BoltClient.Str(root, "display_info.status_title"); break;
            }
            return o;
        }

        static string Capitalize(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
    }

    // Routes a stored code to the right service.
    static class Tracker
    {
        public static string ExtractCode(string text)
        {
            return YangoClient.ExtractCode(text) ?? BoltClient.ExtractCode(text) ?? WoltClient.ExtractCode(text);
        }
        public static string PageUrl(string code)
        {
            if (YangoClient.Is(code)) return YangoClient.PageUrl(code);
            return BoltClient.Is(code) ? BoltClient.PageUrl(code) : WoltClient.PageUrl(code);
        }
        public static OrderInfo Fetch(string code)
        {
            if (YangoClient.Is(code)) return YangoClient.Parse(YangoClient.Download(code));
            return BoltClient.Is(code) ? BoltClient.Parse(BoltClient.Download(code)) : WoltClient.Parse(WoltClient.Download(code));
        }
        public static string Brand(string code)
        {
            if (YangoClient.Is(code)) return "Yango";
            return BoltClient.Is(code) ? "Bolt Food" : "Wolt";
        }
        public static bool IsRide(string code) { return YangoClient.Is(code); }
    }

    static class WoltClient
    {
        static readonly Regex LinkRx = new Regex(@"https?://track\.wolt\.com/(?:[A-Za-z]{2}(?:-[A-Za-z]{2,4})?/)?s/([A-Za-z0-9_\-]{6,})(\?[^\s""'<>#]*)?", RegexOptions.IgnoreCase);
        const string GiftSuffix = "?type=gift";

        // Returns the tracking code; gift links keep "?type=gift" on the end, e.g. "GFoc9...?type=gift".
        // Gift page links: https://wolt.com/en/gift/<code> (same code as track.wolt.com/s/<code>?type=gift)
        static readonly Regex GiftPageRx = new Regex(@"https?://(?:www\.)?wolt\.com/(?:[A-Za-z]{2}(?:-[A-Za-z]{2,4})?/)?(?:[A-Za-z]{3}/)?gift/([A-Za-z0-9_\-]{6,})", RegexOptions.IgnoreCase);

        public static string ExtractCode(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Match g = GiftPageRx.Match(text);
            if (g.Success) return g.Groups[1].Value + GiftSuffix;
            Match m = LinkRx.Match(text);
            if (!m.Success) return null;
            string query = m.Groups[2].Success ? m.Groups[2].Value : "";
            bool gift = Regex.IsMatch(query, @"[?&]type=gift(&|$)", RegexOptions.IgnoreCase);
            return m.Groups[1].Value + (gift ? GiftSuffix : "");
        }

        public static bool IsGift(string code) { return code != null && code.EndsWith(GiftSuffix, StringComparison.OrdinalIgnoreCase); }

        public static string PageUrl(string code) { return "https://track.wolt.com/en/s/" + code; }

        public static string Download(string code)
        {
            if (IsGift(code))
            {
                string bare = code.Substring(0, code.Length - GiftSuffix.Length);
                try { return Get("https://consumer-api.wolt.com/order-tracking-api/v1/details/tracking-code/track/gift/" + bare, "application/json"); }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotFound) throw;   // gift tracking is gone (usually: delivered)
                }
            }
            return Get(PageUrl(code), "text/html,application/xhtml+xml");
        }

        static string Get(string url, string accept)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
            req.Accept = accept;
            req.Headers["App-Language"] = "en";
            req.Headers["Accept-Language"] = "en";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // The tracking page is a Next.js page; the order object ("initialData") is embedded in the
        // HTML as an escaped JSON string. Quotes may be preceded by any number of backslashes.
        static string Field(string s, string name)
        {
            Match m = Regex.Match(s, "\"" + Regex.Escape(name) + "\\\\*\":\\s*(?:\\\\*\"((?:[^\"\\\\]|\\\\+u[0-9a-fA-F]{4})*)\\\\*\"|(null|true|false|-?[0-9.]+))");
            if (!m.Success) return null;
            if (m.Groups[1].Success) return Unescape(m.Groups[1].Value);
            string v = m.Groups[2].Value;
            return v == "null" ? null : v;
        }

        static string Unescape(string v)
        {
            return Regex.Replace(v, "\\\\+u([0-9a-fA-F]{4})", delegate (Match m) { return ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString(); });
        }

        static DateTime? ParseTime(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dto)) return dto.UtcDateTime;
            return null;
        }

        static readonly char[] WhiteSpace = new char[] { ' ', '\t', '\r', '\n', '\uFEFF' };

        public static OrderInfo Parse(string html)
        {
            int i = html.IndexOf("initialData", StringComparison.Ordinal);
            if (i < 0 && html.TrimStart(WhiteSpace).StartsWith("{")) i = 0;   // JSON from the tracking API
            if (i < 0) throw new Exception("Order data not found on the tracking page");
            string seg = html.Substring(i, Math.Min(24000, html.Length - i));
            // Gift pages wrap the order: initialData = { compliance, delivery: { status, ... }, gift_details, ... }
            Match del = Regex.Match(seg, "\"delivery\\\\*\":\\s*\\{");
            if (del.Success && del.Index < seg.IndexOf("\"status", StringComparison.Ordinal)) seg = seg.Substring(del.Index);

            OrderInfo o = new OrderInfo();
            o.Status = Field(seg, "status");
            o.Method = Field(seg, "delivery_method");
            int refresh;
            if (int.TryParse(Field(seg, "refresh_in_seconds") ?? "", out refresh)) o.RefreshSeconds = refresh;

            DateTime? delivery = ParseTime(Field(seg, "delivery_eta"));
            DateTime? pickup = ParseTime(Field(seg, "pickup_eta"));
            bool selfPickup = o.Method == "takeaway" || o.Method == "eatin";
            o.EtaUtc = selfPickup ? (pickup ?? delivery) : (delivery ?? pickup);

            o.CourierDelivering = Regex.IsMatch(seg, "\"is_delivering\\\\*\":\\s*true");

            int fl = seg.IndexOf("from_location", StringComparison.Ordinal);
            int tl = seg.IndexOf("to_location", StringComparison.Ordinal);
            if (fl >= 0)
            {
                string sub = tl > fl ? seg.Substring(fl, tl - fl) : seg.Substring(fl, Math.Min(600, seg.Length - fl));
                o.Venue = Field(sub, "en") ?? Field(sub, "az");
            }
            if (o.Status == null) throw new Exception("Order status not found on the tracking page");
            return o;
        }
    }

    static class AppInfo
    {
        public const string Name = "TaskbarETA";
        public const string LegacyName = "WoltTaskbarTimer";   // old name: settings, startup entry, process
    }

    // ------------------------------------------------------------------ Settings
    class Settings
    {
        public string Code;
        public int OffsetDip = -1;          // distance (DIP) from the anchor to the widget's right edge; -1 = default
        public bool AutoClipboard = true;

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }
        static string LegacyFilePath { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.LegacyName), "settings.ini"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                string path = File.Exists(FilePath) ? FilePath : (File.Exists(LegacyFilePath) ? LegacyFilePath : null);   // carry over old settings
                if (path == null) return s;
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "Code" && v.Length > 0) s.Code = v;
                    else if (k == "Offset") int.TryParse(v, out s.OffsetDip);
                    else if (k == "AutoClipboard") s.AutoClipboard = v != "0";
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new string[] {
                    "Code=" + (Code ?? ""),
                    "Offset=" + OffsetDip.ToString(CultureInfo.InvariantCulture),
                    "AutoClipboard=" + (AutoClipboard ? "1" : "0")
                });
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ Taskbar widget window
    class TaskbarPill : NativeWindow
    {
        public event EventHandler Clicked, RightClicked, HoverChanged, DragEnded;
        public event Action<int> Dragging;
        public bool Embedded { get; private set; }
        public bool Hover { get; private set; }
        public bool IsDragging { get { return dragged; } }

        bool down, dragged, tracking;
        int downX, startX;
        public int X, Y, W, H;
        public IntPtr Taskbar;

        public bool Create(bool allowEmbed)
        {
            Destroy();
            Taskbar = Native.FindWindow("Shell_TrayWnd", null);
            CreateParams cp = new CreateParams();
            cp.Caption = "TaskbarETA.Widget";
            if (allowEmbed && Taskbar != IntPtr.Zero)
            {
                cp.Parent = Taskbar;
                cp.Style = Native.WS_CHILD | Native.WS_CLIPSIBLINGS;
                cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE;
                try { CreateHandle(cp); Embedded = true; return true; }
                catch { }
            }
            cp = new CreateParams();
            cp.Caption = "TaskbarETA.Widget";
            cp.Style = Native.WS_POPUP;
            cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
            CreateHandle(cp);
            Embedded = false;
            return true;
        }

        public void Destroy()
        {
            if (Handle != IntPtr.Zero) { try { DestroyHandle(); } catch { } }
            Hover = false; down = false; dragged = false; tracking = false;
        }

        public bool Alive
        {
            get
            {
                if (Handle == IntPtr.Zero || !Native.IsWindow(Handle)) return false;
                if (Embedded) return Native.IsWindow(Taskbar) && Native.GetParent(Handle) == Taskbar;
                return true;
            }
        }

        // x,y are relative to the taskbar when embedded, otherwise screen coordinates
        public void Place(int x, int y)
        {
            X = x; Y = y;
            Native.SetWindowPos(Handle, Embedded ? Native.HWND_TOP : Native.HWND_TOPMOST, x, y, W, H, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }

        public void Hide() { if (Handle != IntPtr.Zero) Native.ShowWindow(Handle, Native.SW_HIDE); }

        // Push a 32-bit ARGB bitmap as the window's per-pixel-alpha content.
        public bool Render(Bitmap bmp)
        {
            W = bmp.Width; H = bmp.Height;
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hbmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hbmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(mem, hbmp);
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = 255; blend.AlphaFormat = 1; // AC_SRC_ALPHA
                return Native.UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screen);
                if (hbmp != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hbmp); }
                Native.DeleteDC(mem);
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)Native.MA_NOACTIVATE; return;
                case Native.WM_NCHITTEST:
                    m.Result = (IntPtr)Native.HTCLIENT; return;
                case Native.WM_SETCURSOR:
                    Cursor.Current = Cursors.Hand; m.Result = (IntPtr)1; return;
                case Native.WM_LBUTTONDOWN:
                    down = true; dragged = false; downX = Cursor.Position.X; startX = X;
                    Native.SetCapture(Handle); return;
                case Native.WM_MOUSEMOVE:
                    if (!tracking)
                    {
                        Native.TRACKMOUSEEVENT t = new Native.TRACKMOUSEEVENT();
                        t.cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)); t.dwFlags = Native.TME_LEAVE; t.hwndTrack = Handle;
                        tracking = Native.TrackMouseEvent(ref t);
                    }
                    if (!Hover) { Hover = true; Fire(HoverChanged); }
                    if (down)
                    {
                        int dx = Cursor.Position.X - downX;
                        if (!dragged && Math.Abs(dx) > 4) dragged = true;
                        if (dragged && Dragging != null) Dragging(startX + dx);
                    }
                    return;
                case Native.WM_LBUTTONUP:
                    if (down)
                    {
                        down = false; Native.ReleaseCapture();
                        if (dragged) { dragged = false; Fire(DragEnded); } else Fire(Clicked);
                    }
                    return;
                case Native.WM_RBUTTONUP:
                    Fire(RightClicked); return;
                case Native.WM_MOUSELEAVE:
                    tracking = false;
                    if (Hover && !down) { Hover = false; Fire(HoverChanged); }
                    return;
            }
            base.WndProc(ref m);
        }

        void Fire(EventHandler h) { if (h != null) h(this, EventArgs.Empty); }
    }

    // Hidden top-level window: clipboard listener + single-instance message target.
    class MessageWindow : NativeWindow
    {
        public const string Title = "TaskbarETA.IPC";
        public event EventHandler ClipboardChanged;
        public event Action<string> Received;

        public MessageWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = Title;
            cp.ExStyle = Native.WS_EX_TOOLWINDOW;
            CreateHandle(cp);
            Native.AddClipboardFormatListener(Handle);
        }

        public void Close()
        {
            Native.RemoveClipboardFormatListener(Handle);
            DestroyHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_CLIPBOARDUPDATE)
            {
                if (ClipboardChanged != null) ClipboardChanged(this, EventArgs.Empty);
                return;
            }
            if (m.Msg == Native.WM_COPYDATA)
            {
                try
                {
                    Native.COPYDATASTRUCT cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                    string s = cds.cbData > 0 ? Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2) : "";
                    if (Received != null) Received(s);
                }
                catch { }
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        public static bool SendToRunning(string text)
        {
            IntPtr h = Native.FindWindow(null, Title);
            if (h == IntPtr.Zero) return false;
            return SendTo(h, text);
        }

        public static bool SendTo(IntPtr h, string text)
        {
            text = text ?? "";
            IntPtr buf = Marshal.StringToHGlobalUni(text);
            try
            {
                Native.COPYDATASTRUCT cds = new Native.COPYDATASTRUCT();
                cds.dwData = (IntPtr)1; cds.cbData = text.Length * 2; cds.lpData = buf;
                Native.SendMessage(h, Native.WM_COPYDATA, IntPtr.Zero, ref cds);
            }
            finally { Marshal.FreeHGlobal(buf); }
            return true;
        }
    }

    // ------------------------------------------------------------------ Drawing
    static class Painter
    {
        public static readonly Color WoltBlue = Color.FromArgb(255, 0, 157, 224);
        public static readonly Color YangoRed = Color.FromArgb(255, 255, 0, 0);       // Yango logo red (#FF0000)
        static readonly Color AppColor = Color.FromArgb(255, 74, 85, 104);            // neutral slate for the app's own icon
        public static readonly Color BoltGreen = Color.FromArgb(255, 43, 134, 89);   // Bolt Food's action green (#2B8659)
        static readonly Color BoltGreenBright = Color.FromArgb(255, 52, 209, 134);     // brighter Bolt green for dark taskbars (#34D186)
        static readonly Color Green = Color.FromArgb(255, 46, 184, 92);
        static readonly Color Amber = Color.FromArgb(255, 240, 160, 32);
        static readonly Color Red = Color.FromArgb(255, 232, 72, 72);

        public static bool LightTaskbar()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // kind: 0 = counting down, 1 = late, 2 = delivered/done, 3 = failed/cancelled, 4 = loading/error
        public static Bitmap Draw(float s, int height, string big, string small, float progress, int kind, bool hover, bool light)
        {
            return Draw(s, height, big, small, progress, kind, hover, light, WoltBlue);
        }

        public static Bitmap Draw(float s, int height, string big, string small, float progress, int kind, bool hover, bool light, Color brand)
        {
            Color text = light ? Color.FromArgb(255, 26, 26, 26) : Color.FromArgb(255, 255, 255, 255);
            Color sub = light ? Color.FromArgb(255, 92, 92, 92) : Color.FromArgb(255, 200, 200, 200);
            Color bg = light ? Color.FromArgb(hover ? 235 : 190, 255, 255, 255) : Color.FromArgb(hover ? 70 : 40, 255, 255, 255);
            Color border = light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(28, 255, 255, 255);

            bool twoLines = height >= 30 * s && !string.IsNullOrEmpty(small);
            using (Font fBig = new Font("Segoe UI Semibold", (twoLines ? 13.5f : 12.5f) * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fSmall = new Font("Segoe UI", 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Bitmap probe = new Bitmap(1, 1))
            using (Graphics pg = Graphics.FromImage(probe))
            {
                pg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                StringFormat sf = StringFormat.GenericTypographic;
                string single = twoLines || string.IsNullOrEmpty(small) ? big : big + "  ·  " + small;
                // measure the countdown with a fixed template so the width doesn't jitter every second
                string bigTemplate = Regex.Replace(single == big ? big : single, "[0-9]", "8");
                float wBig = pg.MeasureString(bigTemplate, fBig, 1000, sf).Width;
                float wSmall = twoLines ? pg.MeasureString(small, fSmall, 1000, sf).Width : 0;

                float pad = 8 * s, ring = Math.Min(height - 12 * s, 22 * s), gap = 8 * s;
                int width = (int)Math.Ceiling(pad + ring + gap + Math.Max(wBig, wSmall) + pad + 2 * s);
                Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    RectangleF box = new RectangleF(0.5f, 0.5f, width - 1f, height - 1f);
                    using (GraphicsPath p = Rounded(box, 6 * s))
                    using (SolidBrush b = new SolidBrush(bg))
                    using (Pen pen = new Pen(border, 1f))
                    {
                        g.FillPath(b, p);
                        g.DrawPath(pen, p);
                    }

                    // progress ring
                    float rx = pad, ry = (height - ring) / 2f, th = Math.Max(2f, 2.6f * s);
                    RectangleF rr = new RectangleF(rx + th / 2, ry + th / 2, ring - th, ring - th);
                    if (!light && brand.ToArgb() == BoltGreen.ToArgb()) brand = BoltGreenBright;
                    Color accent = kind == 2 ? Green : kind == 1 ? Amber : kind == 3 ? Red : brand;
                    using (Pen track = new Pen(light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(55, 255, 255, 255), th))
                        g.DrawEllipse(track, rr);
                    using (Pen arc = new Pen(accent, th))
                    {
                        arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                        float sweep = kind == 0 ? Math.Max(4f, Math.Min(1f, progress) * 360f) : (kind == 4 ? 90f : 360f);
                        float start = kind == 4 ? progress * 360f - 90f : -90f;
                        g.DrawArc(arc, rr, start, sweep);
                    }
                    float cx = rx + ring / 2f, cy = ry + ring / 2f;
                    if (kind == 2)
                    {
                        using (Pen ck = new Pen(accent, th)) { ck.StartCap = LineCap.Round; ck.EndCap = LineCap.Round; ck.LineJoin = LineJoin.Round;
                            g.DrawLines(ck, new PointF[] { new PointF(cx - ring * 0.2f, cy), new PointF(cx - ring * 0.05f, cy + ring * 0.15f), new PointF(cx + ring * 0.22f, cy - ring * 0.14f) }); }
                    }
                    else if (kind == 3)
                    {
                        using (Pen x = new Pen(accent, th)) { x.StartCap = LineCap.Round; x.EndCap = LineCap.Round; float q = ring * 0.15f;
                            g.DrawLine(x, cx - q, cy - q, cx + q, cy + q); g.DrawLine(x, cx - q, cy + q, cx + q, cy - q); }
                    }
                    else
                    {
                        float dot = ring * 0.22f;
                        using (SolidBrush db = new SolidBrush(accent)) g.FillEllipse(db, cx - dot / 2, cy - dot / 2, dot, dot);
                    }

                    // text
                    float tx = pad + ring + gap;
                    using (SolidBrush tb = new SolidBrush(text))
                    using (SolidBrush sb = new SolidBrush(sub))
                    {
                        if (twoLines)
                        {
                            float hBig = fBig.GetHeight(g), hSmall = fSmall.GetHeight(g);
                            float top = (height - (hBig + hSmall - 2 * s)) / 2f;
                            g.DrawString(big, fBig, tb, tx, top, sf);
                            g.DrawString(small, fSmall, sb, tx, top + hBig - 2 * s, sf);
                        }
                        else
                        {
                            float hBig = fBig.GetHeight(g);
                            g.DrawString(single, fBig, tb, tx, (height - hBig) / 2f, sf);
                        }
                    }
                }
                return bmp;
            }
        }

        public static Icon TrayIcon()
        {
            using (Bitmap b = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush br = new SolidBrush(AppColor)) g.FillEllipse(br, 1, 1, 30, 30);
                    using (Pen p = new Pen(Color.White, 3f)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, 16, 16, 16, 8); g.DrawLine(p, 16, 16, 22, 19); }
                    using (SolidBrush w = new SolidBrush(Color.White)) g.FillEllipse(w, 14, 14, 4, 4);
                }
                IntPtr h = b.GetHicon();
                Icon tmp = Icon.FromHandle(h);
                Icon copy = (Icon)tmp.Clone();
                tmp.Dispose();
                Native.DestroyIcon(h);
                return copy;
            }
        }
    }

    // ------------------------------------------------------------------ App
    class TimerApp : ApplicationContext
    {
        readonly Settings settings = Settings.Load();
        readonly TaskbarPill pill = new TaskbarPill();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Control invoker = new Control();
        MessageWindow msg;

        string code;                   // current tracking code
        bool demo;
        OrderInfo order;
        string lastError;
        DateTime trackStartUtc, nextFetchUtc, demoStartUtc;
        DateTime? etaFirstSeenUtc, closedAtUtc;
        bool fetching, resumed, firstFetchDone;
        int notFoundCount;
        const int HideAfterDoneSeconds = 5;   // how long "Delivered" stays on the taskbar
        bool notifiedOnWay, notifiedSoon, notifiedClosed;
        int generation;                // invalidates in-flight fetches when the order changes
        string lastRenderKey;
        bool embedFailed;
        int dragX = int.MinValue;
        ToolStripMenuItem miHeader, miOpen, miStop, miAuto, miStartup;

        // If the old "WoltTaskbarTimer" startup entry exists, replace it with one for this exe.
        void MigrateStartup()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue(AppInfo.LegacyName) == null) return;
                    k.DeleteValue(AppInfo.LegacyName, false);
                    k.SetValue(AppInfo.Name, "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch { }
        }

        public TimerApp(string startArg)
        {
            MigrateStartup();
            invoker.CreateControl();
            msg = new MessageWindow();
            msg.ClipboardChanged += OnClipboard;
            msg.Received += delegate (string s)
            {
                if (s == Program.QuitMessage) { ExitThread(); return; }   // a newer launch is taking over
                HandleIncoming(s, true);
            };

            BuildMenu();
            tray.Icon = Painter.TrayIcon();
            tray.Text = AppInfo.Name;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseDoubleClick += delegate { OpenPage(); };

            pill.Clicked += delegate { OpenPage(); };
            pill.RightClicked += delegate { Native.SetForegroundWindow(msg.Handle); menu.Show(Cursor.Position); };
            pill.HoverChanged += delegate { Refresh(true); };
            pill.Dragging += delegate (int x) { dragX = x; Refresh(false); };
            pill.DragEnded += OnDragEnded;

            timer.Interval = 250;
            timer.Tick += delegate { Tick(); };
            timer.Start();

            string c = Tracker.ExtractCode(startArg);
            if (c != null) Track(c, false);
            else if (settings.Code != null) { resumed = true; Track(settings.Code, false); }
            else
            {
                string clip = null;
                try { if (Clipboard.ContainsText()) clip = Clipboard.GetText(); } catch { }
                c = Tracker.ExtractCode(clip);
                // A link left on the clipboard: track it quietly, and drop it silently if that order is already done.
                if (c != null) { resumed = true; Track(c, false); }
                // No order to track: start quietly in the tray (no popup on startup / wake).
            }
        }

        // ---------- menu
        void BuildMenu()
        {
            miHeader = new ToolStripMenuItem("Not tracking anything") { Enabled = false };
            ToolStripMenuItem miClip = new ToolStripMenuItem("Track link from clipboard", null, delegate { TrackFromClipboard(); });
            ToolStripMenuItem miEnter = new ToolStripMenuItem("Enter tracking link...", null, delegate { PromptForLink(); });
            miOpen = new ToolStripMenuItem("Open tracking page", null, delegate { OpenPage(); });
            miStop = new ToolStripMenuItem("Stop tracking", null, delegate { StopTracking(); });
            miAuto = new ToolStripMenuItem("Auto-track copied Wolt / Bolt / Yango links", null, delegate { settings.AutoClipboard = !settings.AutoClipboard; settings.Save(); });
            miStartup = new ToolStripMenuItem("Start with Windows", null, delegate { SetStartup(!GetStartup()); });
            ToolStripMenuItem miReset = new ToolStripMenuItem("Reset widget position", null, delegate { settings.OffsetDip = -1; settings.Save(); Refresh(true); });
            ToolStripMenuItem miDemo = new ToolStripMenuItem("Show preview (demo order)", null, delegate { StartDemo(); });
            ToolStripMenuItem miExit = new ToolStripMenuItem("Exit", null, delegate { ExitThread(); });

            menu.Items.AddRange(new ToolStripItem[] { miHeader, new ToolStripSeparator(), miClip, miEnter, miOpen, miStop,
                new ToolStripSeparator(), miAuto, miStartup, miReset, miDemo, new ToolStripSeparator(), miExit });
            menu.Opening += delegate
            {
                miHeader.Text = HeaderText();
                miOpen.Enabled = code != null;
                miStop.Enabled = code != null || demo;
                miAuto.Checked = settings.AutoClipboard;
                miStartup.Checked = GetStartup();
            };
        }

        string HeaderText()
        {
            if (code == null && !demo) return "Not tracking anything";
            if (order == null) return lastError != null ? "Can't load: " + lastError : "Loading...";
            string s = (order.Venue ?? Tracker.Brand(code) + (Tracker.IsRide(code) ? " ride" : " order")) + " - " + order.StatusText;
            if (order.EtaUtc.HasValue && !order.Closed)
                s += order.EarliestUtc.HasValue && order.EarliestUtc.Value < order.EtaUtc.Value
                    ? " (ETA " + order.EarliestUtc.Value.ToLocalTime().ToString("HH:mm") + "-" + order.EtaUtc.Value.ToLocalTime().ToString("HH:mm") + ")"
                    : " (ETA " + order.EtaUtc.Value.ToLocalTime().ToString("HH:mm") + ")";
            return s.Length > 90 ? s.Substring(0, 90) : s;
        }

        // ---------- tracking control
        void HandleIncoming(string text, bool fromOtherInstance)
        {
            string c = Tracker.ExtractCode(text);
            if (c != null) Track(c, true);
            else if (fromOtherInstance)
                tray.ShowBalloonTip(5000, AppInfo.Name, "Already running in the tray. Copy a Wolt, Bolt Food or Yango tracking link to start a timer.", ToolTipIcon.None);
        }

        void OnClipboard(object sender, EventArgs e)
        {
            if (!settings.AutoClipboard) return;
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { return; }
            string c = Tracker.ExtractCode(text);
            if (c != null && c != code) Track(c, true);
        }

        void TrackFromClipboard()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            string c = Tracker.ExtractCode(text);
            if (c != null) Track(c, true);
            else PromptForLink();
        }

        void PromptForLink()
        {
            using (Form f = new Form())
            {
                f.Text = AppInfo.Name;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi; f.Font = new Font("Segoe UI", 9f);
                f.ClientSize = new Size(440, 112); f.TopMost = true; f.ShowInTaskbar = true;
                Label l = new Label { Text = "Paste a Wolt, Bolt Food or Yango tracking link:", Left = 12, Top = 10, Width = 416, Height = 22 };
                TextBox t = new TextBox { Left = 12, Top = 36, Width = 416 };
                try { if (Clipboard.ContainsText()) { string ct = Clipboard.GetText(); if (Tracker.ExtractCode(ct) != null) t.Text = ct.Trim(); } } catch { }
                Button ok = new Button { Text = "Track", Left = 272, Top = 72, Width = 75, Height = 28, DialogResult = DialogResult.OK };
                Button cancel = new Button { Text = "Cancel", Left = 353, Top = 72, Width = 75, Height = 28, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, t, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog() == DialogResult.OK)
                {
                    string c = Tracker.ExtractCode(t.Text.Trim());
                    if (c != null) Track(c, true);
                    else MessageBox.Show("That doesn't look like a Wolt, Bolt Food or Yango tracking link.", AppInfo.Name);
                }
            }
        }

        void Track(string newCode, bool announce)
        {
            demo = false;
            if (announce) resumed = false;   // a link the user just gave us: always show it
            code = newCode;
            settings.Code = code; settings.Save();
            ResetOrderState();
            if (announce) tray.ShowBalloonTip(4000, "Tracking " + Tracker.Brand(code) + (Tracker.IsRide(code) ? " ride" : " order"), "The countdown is on your taskbar. Click it to open the tracking page.", ToolTipIcon.None);
            Refresh(true);
        }

        void StartDemo()
        {
            code = null; demo = true;
            ResetOrderState();
            resumed = false;
            demoStartUtc = DateTime.UtcNow;
            Refresh(true);
        }

        void ResetOrderState()
        {
            generation++;
            order = null; lastError = null; fetching = false; firstFetchDone = false; notFoundCount = 0;
            trackStartUtc = DateTime.UtcNow; nextFetchUtc = DateTime.MinValue;
            etaFirstSeenUtc = null; closedAtUtc = null;
            notifiedOnWay = notifiedSoon = notifiedClosed = false;
            lastRenderKey = null;
        }

        void StopTracking()
        {
            code = null; demo = false; resumed = false;
            settings.Code = null; settings.Save();
            ResetOrderState();
            pill.Destroy();
        }

        void OpenPage()
        {
            if (code == null) { if (!demo) PromptForLink(); return; }
            try { Process.Start(Tracker.PageUrl(code)); } catch { }
        }

        // ---------- fetching
        void StartFetch()
        {
            if (fetching || code == null) return;
            fetching = true;
            int gen = generation;
            string c = code;
            ThreadPool.QueueUserWorkItem(delegate
            {
                OrderInfo result = null; string error = null; bool notFound = false;
                try { result = Tracker.Fetch(c); }
                catch (OrderGoneException ex) { notFound = true; error = ex.Message; }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    notFound = r != null && r.StatusCode == HttpStatusCode.NotFound;
                    if (notFound)
                        error = WoltClient.IsGift(c) ? "gift link not found or expired" : "order not found";
                    else error = "no connection";
                }
                catch (Exception ex) { error = ex.Message; }
                try { invoker.BeginInvoke((MethodInvoker)delegate { OnFetched(gen, result, error, notFound); }); } catch { }
            });
        }

        void OnFetched(int gen, OrderInfo result, string error, bool notFound)
        {
            if (gen != generation) return;
            fetching = false;
            DateTime now = DateTime.UtcNow;
            if (result == null && notFound)
            {
                notFoundCount++;
                // Gift tracking disappears once the gift is delivered. If we were tracking it, treat it as delivered.
                if (order != null && !order.Closed)
                {
                    OrderInfo done = order;
                    done.Status = done.Method == "takeaway" || done.Method == "eatin" || done.OnTheWay || done.Status == "ready" ? "delivered" : "finished";
                    lastError = null;
                    Apply(done, now);
                    return;
                }
                // Link never worked (or a resumed gift that's already gone): give up after a few tries.
                if (resumed || notFoundCount >= 3)
                {
                    if (!resumed) Notify(AppInfo.Name, "That tracking link wasn't found (" + error + "). Stopped tracking.");
                    StopTracking();
                    return;
                }
            }
            if (result == null)
            {
                lastError = error;
                nextFetchUtc = now.AddSeconds(error == "no connection" ? 20 : 60);
                Refresh(true);
                return;
            }
            bool wasFirst = !firstFetchDone;
            firstFetchDone = true;
            lastError = null;
            notFoundCount = 0;

            // Resumed after a restart and the order is already finished: quietly drop it.
            if (wasFirst && resumed && result.Closed) { resumed = false; StopTracking(); return; }
            resumed = false;

            Apply(result, now);
            nextFetchUtc = now.AddSeconds(Math.Max(10, Math.Min(60, result.RefreshSeconds)));
        }

        void Apply(OrderInfo result, DateTime now)
        {
            // Rides have phases with separate countdowns (to pickup, then to destination): restart the ring per phase.
            if (result.IsRide && order != null && order.Status != result.Status) { etaFirstSeenUtc = null; notifiedSoon = false; }
            if (result.IsRide && !result.Closed && result.Status == "waiting" && (order == null || order.Status != "waiting"))
                Notify("Your car is here", result.Venue ?? "Your Yango car is waiting");
            order = result;
            if (order.EtaUtc.HasValue && !etaFirstSeenUtc.HasValue) etaFirstSeenUtc = now;
            if (order.Closed && !closedAtUtc.HasValue) closedAtUtc = now;

            if (order.OnTheWay && !notifiedOnWay && !order.Closed)
            {
                notifiedOnWay = true;
                Notify("Your order is on the way", (order.Venue != null ? order.Venue + " - " : "") + "courier has picked it up.");
            }
            if (order.Closed && !notifiedClosed)
            {
                notifiedClosed = true;
                if (order.IsRide) Notify(order.StatusText, order.Status == "delivered" ? "You've reached your destination." : "Open the ride page for details.");
                else Notify(order.StatusText, order.Status == "delivered" || order.Status == "finished" ? "Enjoy your meal!" : "Open the tracking page for details.");
            }
            Refresh(true);
        }

        void Notify(string title, string text)
        {
            try { tray.ShowBalloonTip(6000, title, text, ToolTipIcon.None); } catch { }
        }

        void DemoStep(DateTime now)
        {
            double t = (now - demoStartUtc).TotalSeconds;
            OrderInfo o = new OrderInfo();
            o.Venue = "Demo Burger";
            o.Method = "homedelivery";
            o.EtaUtc = demoStartUtc.AddMinutes(12);
            if (t < 8) o.Status = "production";
            else if (t < 16) { o.Status = "ready"; o.CourierDelivering = false; }
            else { o.Status = "fetched"; o.CourierDelivering = true; }
            if (order == null || order.Status != o.Status || order.CourierDelivering != o.CourierDelivering) Apply(o, now);
            else order = o;
        }

        // ---------- main loop
        void Tick()
        {
            DateTime now = DateTime.UtcNow;
            if (demo) DemoStep(now);
            else if (code != null && !fetching && now >= nextFetchUtc) StartFetch();

            if (order != null && !order.Closed && order.EtaUtc.HasValue && !notifiedSoon)
            {
                double left = ((order.EarliestUtc ?? order.EtaUtc).Value - now).TotalSeconds;   // start of the window for Bolt
                if (left > 0 && left <= 120 && order.Method != "takeaway")
                {
                    notifiedSoon = true;
                    if (!order.IsRide) Notify("Arriving in about 2 minutes", order.Venue ?? "Your " + Tracker.Brand(code) + " order");
                    else if (order.Status == "driving") Notify("Car arriving in about 2 minutes", order.Venue ?? "Your Yango car");
                }
            }
            if (closedAtUtc.HasValue && (now - closedAtUtc.Value).TotalSeconds >= HideAfterDoneSeconds) { StopTracking(); return; }
            // Safety net: if the ETA is more than an hour behind us and Wolt still hasn't said "delivered", stop.
            if (!demo && order != null && !order.Closed && order.EtaUtc.HasValue && (now - order.EtaUtc.Value).TotalMinutes > 60) { StopTracking(); return; }
            Refresh(false);
        }

        static string FormatSpan(TimeSpan t)
        {
            int total = (int)Math.Floor(t.TotalSeconds);
            if (total < 0) total = 0;
            int h = total / 3600, m = (total / 60) % 60, sec = total % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, sec) : string.Format("{0}:{1:00}", m, sec);
        }

        void Refresh(bool force)
        {
            if (code == null && !demo) { pill.Destroy(); tray.Text = AppInfo.Name; return; }

            DateTime now = DateTime.UtcNow;
            string brand = demo ? "Wolt" : Tracker.Brand(code);
            Color brandColor = brand == "Bolt Food" ? Painter.BoltGreen : brand == "Yango" ? Painter.YangoRed : Painter.WoltBlue;
            string big, small; int kind; float progress = 0;
            if (order == null)
            {
                big = brand;
                small = lastError != null ? "Can't load (" + lastError + ")" : (Tracker.IsRide(code) ? "Loading ride..." : "Loading order...");
                kind = lastError != null ? 3 : 4;
                progress = (float)((now - trackStartUtc).TotalSeconds % 1.5 / 1.5);
            }
            else if (order.Closed)
            {
                big = order.StatusText; small = order.Venue ?? brand;
                kind = order.Status == "delivered" || order.Status == "finished" ? 2 : 3;
            }
            else if (order.BigOverride != null)
            {
                big = order.BigOverride; small = order.StatusText;
                kind = order.Status == "waiting" ? 0 : 4; progress = order.Status == "waiting" ? 1f : (float)((now - trackStartUtc).TotalSeconds % 1.5 / 1.5);
            }
            else if (order.EtaUtc.HasValue)
            {
                // Delivery window (Bolt): count down to its start, then to its end; late only after the end.
                DateTime target = order.EarliestUtc.HasValue && now < order.EarliestUtc.Value ? order.EarliestUtc.Value : order.EtaUtc.Value;
                TimeSpan left = target - now;
                small = order.StatusText;
                if (left.TotalSeconds >= 0)
                {
                    big = FormatSpan(left); kind = 0;
                    DateTime start = etaFirstSeenUtc ?? trackStartUtc;
                    double total = (target - start).TotalSeconds;
                    progress = total <= 1 ? 1f : (float)Math.Max(0, Math.Min(1, (now - start).TotalSeconds / total));
                }
                else { big = "+" + FormatSpan(-left); kind = 1; }
                if (lastError != null) small += " (offline)";
            }
            else
            {
                big = brand; small = order.StatusText; kind = 4;
                progress = (float)((now - trackStartUtc).TotalSeconds % 1.5 / 1.5);
            }

            string tip = (order != null && order.Venue != null ? order.Venue + ": " : brand + ": ") + small + (order != null && !order.Closed && order.EtaUtc.HasValue ? " - " + big : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;

            // (re)create the widget when needed, e.g. after Explorer restarts
            if (!pill.Alive)
            {
                pill.Create(!embedFailed);
                lastRenderKey = null;
            }
            else
            {
                IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
                bool taskbarChanged = pill.Embedded && tb != pill.Taskbar;
                bool canReEmbed = !pill.Embedded && !embedFailed && tb != IntPtr.Zero; // Explorer came back after a restart
                if (taskbarChanged || canReEmbed) { pill.Create(!embedFailed); lastRenderKey = null; }
            }

            Native.RECT tr;
            if (!Native.GetWindowRect(pill.Taskbar != IntPtr.Zero ? pill.Taskbar : Native.FindWindow("Shell_TrayWnd", null), out tr) || tr.Width <= 0)
            {
                tr = new Native.RECT(); Rectangle wa = Screen.PrimaryScreen.Bounds;
                tr.Left = wa.Left; tr.Right = wa.Right; tr.Bottom = wa.Bottom; tr.Top = wa.Bottom - 48;
            }
            float s = Scale(pill.Taskbar);
            bool horizontal = tr.Width >= tr.Height;
            int height = horizontal ? Math.Max((int)(24 * s), tr.Height - 2 * (int)Math.Round(6 * s)) : (int)Math.Round(40 * s);
            bool light = Painter.LightTaskbar();

            string key = brand + "|" + big + "|" + small + "|" + kind + "|" + (int)(progress * 200) + "|" + pill.Hover + "|" + light + "|" + height + "|" + s;
            if (force || key != lastRenderKey)
            {
                using (Bitmap bmp = Painter.Draw(s, height, big, small, progress, kind, pill.Hover, light, brandColor))
                {
                    bool ok = pill.Render(bmp);
                    if (!ok && pill.Embedded)
                    {
                        // Layered child windows need Windows 8+ compatibility in the manifest; fall back to an overlay.
                        embedFailed = true;
                        pill.Create(false);
                        pill.Render(bmp);
                    }
                }
                lastRenderKey = key;
            }
            Position(tr, s, horizontal, height);
        }

        float Scale(IntPtr hwnd)
        {
            try { if (hwnd != IntPtr.Zero) { uint dpi = Native.GetDpiForWindow(hwnd); if (dpi > 0) return dpi / 96f; } }
            catch { }
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        // Anchor: left edge of the tray (clock/icons) if we can find it, otherwise the taskbar's right edge.
        int AnchorX(Native.RECT tr, float s)
        {
            IntPtr tray = pill.Taskbar == IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(pill.Taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.RECT nr;
            if (tray != IntPtr.Zero && Native.IsWindowVisible(tray) && Native.GetWindowRect(tray, out nr) && nr.Width > 0)
            {
                int rel = nr.Left - tr.Left;
                if (rel > tr.Width / 2 && rel < tr.Width - 40 * s) return rel;
            }
            return tr.Width;
        }

        void Position(Native.RECT tr, float s, bool horizontal, int height)
        {
            int x, y;
            if (horizontal)
            {
                int anchor = AnchorX(tr, s);
                int offset = settings.OffsetDip >= 0 ? (int)Math.Round(settings.OffsetDip * s) : (int)Math.Round(12 * s);
                x = dragX != int.MinValue ? (pill.Embedded ? dragX : dragX - tr.Left) : anchor - offset - pill.W;
                x = Math.Max((int)(4 * s), Math.Min(tr.Width - pill.W - (int)(4 * s), x));
                y = (tr.Height - height) / 2;
            }
            else
            {
                x = Math.Max(0, (tr.Width - pill.W) / 2);
                y = tr.Height - height - (int)Math.Round(120 * s);
            }
            if (!pill.Embedded) { x += tr.Left; y += tr.Top; }
            pill.Place(x, y);
        }

        void OnDragEnded(object sender, EventArgs e)
        {
            if (dragX == int.MinValue) return;
            Native.RECT tr;
            Native.GetWindowRect(pill.Taskbar, out tr);
            float s = Scale(pill.Taskbar);
            int anchor = AnchorX(tr, s);
            int x = pill.Embedded ? pill.X : pill.X - tr.Left;
            settings.OffsetDip = Math.Max(0, (int)Math.Round((anchor - x - pill.W) / s));
            settings.Save();
            dragX = int.MinValue;
            Refresh(true);
        }

        // ---------- startup registration
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        bool GetStartup()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(AppInfo.Name) != null; }
            catch { return false; }
        }
        void SetStartup(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(AppInfo.Name, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(AppInfo.Name, false);
                }
            }
            catch (Exception ex) { MessageBox.Show("Couldn't change startup setting: " + ex.Message, AppInfo.Name); }
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            pill.Destroy();
            tray.Visible = false;
            tray.Dispose();
            if (msg != null) msg.Close();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        public const string QuitMessage = "\u0001quit";

        static bool Acquire(Mutex m, int ms)
        {
            try { return m.WaitOne(ms); }
            catch (AbandonedMutexException) { return true; }   // previous instance exited without releasing it
        }

        // The newest launch wins: ask a running copy to exit; force-close it if it doesn't (e.g. older versions).
        static bool TakeOver(Mutex mutex)
        {
            MessageWindow.SendToRunning(QuitMessage);
            if (Acquire(mutex, 4000)) return true;
            try
            {
                Process me = Process.GetCurrentProcess();
                foreach (string name in new string[] { me.ProcessName, AppInfo.Name, AppInfo.LegacyName })
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        if (p.Id == me.Id) continue;
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                    }
            }
            catch { }
            return Acquire(mutex, 3000);
        }

        // Close a running copy of the old "Wolt Taskbar Timer" (different name, so it isn't covered by the mutex).
        static void CloseLegacyApp()
        {
            try
            {
                IntPtr h = Native.FindWindow(null, "WoltTaskbarTimer.IPC");
                if (h == IntPtr.Zero) return;
                MessageWindow.SendTo(h, QuitMessage);
                Thread.Sleep(1500);
                foreach (Process p in Process.GetProcessesByName(AppInfo.LegacyName))
                {
                    try { if (!p.WaitForExit(500)) { p.Kill(); p.WaitForExit(3000); } } catch { }
                }
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } // per-monitor v2
            catch { try { Native.SetProcessDPIAware(); } catch { } }

            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }

            string arg = args.Length > 0 ? string.Join(" ", args) : null;
            CloseLegacyApp();
            bool created;
            using (Mutex mutex = new Mutex(true, "TaskbarETA.SingleInstance", out created))
            {
                if (!created && !TakeOver(mutex)) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TimerApp(arg));
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }
}
