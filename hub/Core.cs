// Small Apps - catalog, downloads, installs. No UI in this file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace SmallApps
{
    static class Info
    {
        public const string Name = "Small Apps";
        public const string Version = "1.0.0";   // keep in step with AssemblyInfo in Program.cs and catalog/catalog.source.json
        public const string Repo = "https://github.com/masterbatesai/small-apps";
        public const string CatalogUrl = Repo + "/releases/latest/download/catalog.json";
    }

    static class Paths
    {
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmallApps");
        public static string Apps { get { return Path.Combine(Root, "apps"); } }
        public static string Temp { get { return Path.Combine(Root, "temp"); } }
        public static string State { get { return Path.Combine(Root, "installed.json"); } }
        public static string CatalogCache { get { return Path.Combine(Root, "catalog.json"); } }
        public static string AppDir(string id) { return Path.Combine(Apps, id); }
    }

    // An error whose message is written for the person using the app.
    class UserException : Exception
    {
        public UserException(string message) : base(message) { }
        public UserException(string message, Exception inner) : base(message, inner) { }
    }

    class Package
    {
        public string Version, File, Url, Sha256;
        public long Size;
    }

    class AppEntry : Package
    {
        public string Id, Name, Summary, Exe, RunValue, Homepage, Credit;
        public byte[] Preview;
    }

    class Catalog
    {
        public Package Hub;
        public List<AppEntry> Apps = new List<AppEntry>();
        public string LocalDir;      // set when the catalog came from a folder on this PC
        public bool Fallback;        // true when the online list couldn't be loaded
    }

    // ------------------------------------------------------------------ Catalog
    static class CatalogReader
    {
        static readonly Regex IdRx = new Regex("^[a-z0-9][a-z0-9-]{0,40}$");
        static readonly Regex FileRx = new Regex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,100}$");
        static readonly Regex ShaRx = new Regex("^[0-9a-fA-F]{64}$");

        public static Catalog Parse(string json, string localDir)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 32 * 1024 * 1024;
            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("apps")) throw new InvalidDataException("not a catalog");

            Catalog c = new Catalog();
            c.LocalDir = localDir;
            Dictionary<string, object> hub = Obj(root, "hub");
            if (hub != null) { c.Hub = new Package(); ReadPackage(hub, c.Hub); }

            object[] apps = root["apps"] as object[];
            if (apps == null) throw new InvalidDataException("not a catalog");
            foreach (object o in apps)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                AppEntry a = new AppEntry();
                try
                {
                    ReadPackage(d, a);
                    a.Id = Str(d, "id"); a.Name = Str(d, "name"); a.Summary = Str(d, "summary");
                    a.Exe = Str(d, "exe"); a.RunValue = Str(d, "runValue");
                    a.Homepage = Str(d, "homepage"); a.Credit = Str(d, "credit");
                    string pv = Str(d, "preview");
                    if (!string.IsNullOrEmpty(pv)) a.Preview = Convert.FromBase64String(pv);
                    if (a.Id == null || !IdRx.IsMatch(a.Id) || string.IsNullOrEmpty(a.Name)) continue;
                    if (!IsPlainFile(a.Exe) || !a.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (a.Homepage != null && !a.Homepage.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) a.Homepage = null;
                }
                catch (InvalidDataException) { continue; }     // one bad entry shouldn't hide the others
                catch (FormatException) { continue; }
                c.Apps.Add(a);
            }
            return c;
        }

        static void ReadPackage(Dictionary<string, object> d, Package p)
        {
            p.Version = Str(d, "version"); p.File = Str(d, "file"); p.Url = Str(d, "url"); p.Sha256 = Str(d, "sha256");
            object size; if (d.TryGetValue("size", out size) && size != null) p.Size = Convert.ToInt64(size, CultureInfo.InvariantCulture);
            if (!IsPlainFile(p.File) || p.Sha256 == null || !ShaRx.IsMatch(p.Sha256) || Versions.Parse(p.Version) == null)
                throw new InvalidDataException("bad package");
        }

        static bool IsPlainFile(string s) { return s != null && FileRx.IsMatch(s) && !s.Contains("..") && !s.EndsWith("."); }
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as string : null; }
        static Dictionary<string, object> Obj(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }

        // Online list first. If it can't be reached: the copy shipped next to this exe, then the last list we saw.
        public static Catalog Load(string overrideSource)
        {
            if (!string.IsNullOrEmpty(overrideSource) && !overrideSource.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string full = Path.GetFullPath(overrideSource);
                return Parse(File.ReadAllText(full, Encoding.UTF8), Path.GetDirectoryName(full));
            }
            try
            {
                string json = Net.GetString(string.IsNullOrEmpty(overrideSource) ? Info.CatalogUrl : overrideSource);
                Catalog c = Parse(json, null);
                try { Directory.CreateDirectory(Paths.Root); File.WriteAllText(Paths.CatalogCache, json, new UTF8Encoding(false)); } catch (Exception) { }
                return c;
            }
            catch (Exception)
            {
                string beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.json");
                foreach (string f in new string[] { beside, Paths.CatalogCache })
                {
                    try
                    {
                        if (!File.Exists(f)) continue;
                        Catalog c = Parse(File.ReadAllText(f, Encoding.UTF8), f == beside ? Path.GetDirectoryName(f) : null);
                        c.Fallback = true;
                        return c;
                    }
                    catch (Exception) { }
                }
                throw new UserException("The app list couldn't be loaded. Check your connection, then choose Check for updates.");
            }
        }
    }

    static class Versions
    {
        public static Version Parse(string s) { Version v; return s != null && Version.TryParse(s, out v) ? v : null; }
        public static bool Newer(string candidate, string current)
        {
            Version a = Parse(candidate), b = Parse(current);
            return a != null && (b == null || a > b);
        }
    }

    // ------------------------------------------------------------------ Downloads
    class CancelFlag { public volatile bool Set; }
    class CancelledException : Exception { }

    static class Net
    {
        static HttpWebRequest Make(string url)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new UserException("The download link isn't secure, so it was blocked.");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "SmallApps/" + Info.Version;
            r.Timeout = 20000; r.ReadWriteTimeout = 20000;
            r.AllowAutoRedirect = true;
            r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            return r;
        }

        public static string GetString(string url)
        {
            using (WebResponse resp = Make(url).GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static void ToFile(string url, string path, long expected, Action<long> progress, CancelFlag cancel)
        {
            using (WebResponse resp = Make(url).GetResponse())
            {
                if (!string.Equals(resp.ResponseUri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) throw new UserException("The download link isn't secure, so it was blocked.");
                using (Stream s = resp.GetResponseStream()) Copy(s, path, expected, progress, cancel);
            }
        }

        public static void Copy(Stream s, string path, long expected, Action<long> progress, CancelFlag cancel)
        {
            byte[] buf = new byte[81920];
            long done = 0; int n;
            using (FileStream f = File.Create(path))
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (cancel.Set) throw new CancelledException();
                    f.Write(buf, 0, n); done += n;
                    if (expected > 0 && done > expected) throw new UserException("The download was damaged, so it wasn't installed. Try again.");
                    progress(done);
                }
        }
    }

    // ------------------------------------------------------------------ Start with Windows
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        // Path of the exe that a startup entry points to, or null.
        public static string Target(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string v = k == null ? null : k.GetValue(value) as string;
                    if (string.IsNullOrEmpty(v)) return null;
                    v = v.Trim();
                    if (v.StartsWith("\"")) { int e = v.IndexOf('"', 1); return e > 1 ? v.Substring(1, e - 1) : v.Trim('"'); }
                    int x = v.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    return x > 0 ? v.Substring(0, x + 4) : v;
                }
            }
            catch (Exception) { return null; }
        }

        public static bool IsOn(string value, string exe)
        {
            string t = Target(value);
            return t != null && string.Equals(t, exe, StringComparison.OrdinalIgnoreCase) && !TurnedOffInTaskManager(value);
        }

        // Task Manager's Startup page turns entries off in a separate key: an odd first byte means off.
        static bool TurnedOffInTaskManager(string value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    byte[] b = k == null ? null : k.GetValue(value) as byte[];
                    return b != null && b.Length > 0 && (b[0] & 1) == 1;
                }
            }
            catch (Exception) { return false; }
        }

        public static void Set(string value, string exe, bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(value, "\"" + exe + "\"");
                else k.DeleteValue(value, false);
            }
            if (on)
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                    if (k != null) k.DeleteValue(value, false);
        }

        // Point an existing entry at a new exe without changing whether it's on.
        public static void Repoint(string value, string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (k != null && k.GetValue(value) != null) k.SetValue(value, "\"" + exe + "\"");
        }
    }

    // ------------------------------------------------------------------ Installed apps
    class RunState
    {
        public bool Ours;            // the copy we installed is running
        public string ElsewherePath; // another copy is running ("" when its path can't be read)
        public bool Any { get { return Ours || ElsewherePath != null; } }
    }

    class Installer
    {
        readonly object gate = new object();
        Dictionary<string, string> installed = new Dictionary<string, string>();   // id -> version

        public Installer()
        {
            try
            {
                if (File.Exists(Paths.State))
                    installed = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(Paths.State, Encoding.UTF8)) ?? installed;
            }
            catch (Exception) { }
            try { if (Directory.Exists(Paths.Temp)) Directory.Delete(Paths.Temp, true); } catch (Exception) { }
        }

        public static string ExePath(AppEntry a) { return Path.Combine(Paths.AppDir(a.Id), a.Exe); }

        public string InstalledVersion(AppEntry a)
        {
            lock (gate)
            {
                string v;
                return installed.TryGetValue(a.Id, out v) && File.Exists(ExePath(a)) ? v : null;
            }
        }

        void Remember(string id, string version)
        {
            lock (gate)
            {
                if (version == null) installed.Remove(id); else installed[id] = version;
                Directory.CreateDirectory(Paths.Root);
                string tmp = Paths.State + ".new";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(installed), new UTF8Encoding(false));
                if (File.Exists(Paths.State)) File.Delete(Paths.State);
                File.Move(tmp, Paths.State);
            }
        }

        static Process[] Running(AppEntry a) { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Exe)); }

        public static RunState GetRunState(AppEntry a)
        {
            RunState r = new RunState();
            string ours = ExePath(a);
            foreach (Process p in Running(a))
                using (p)
                {
                    string path = "";
                    try { path = p.MainModule.FileName; } catch (Exception) { }
                    if (string.Equals(path, ours, StringComparison.OrdinalIgnoreCase)) r.Ours = true;
                    else r.ElsewherePath = path;
                }
            return r;
        }

        // Closes every running copy. Returns true if there was one.
        public static bool Stop(AppEntry a)
        {
            bool any = false;
            foreach (Process p in Running(a))
                using (p)
                {
                    any = true;
                    try { p.Kill(); }
                    catch (InvalidOperationException) { continue; }   // already gone
                    catch (Exception ex) { throw new UserException("Windows wouldn't close " + a.Name + ". Exit it from its tray icon, then try again.", ex); }
                    if (!p.WaitForExit(5000)) throw new UserException(a.Name + " is still closing. Try again in a moment.");
                }
            return any;
        }

        public static void Start(AppEntry a)
        {
            string exe = ExePath(a);
            if (!File.Exists(exe)) throw new UserException(a.Exe + " is missing. Your antivirus may have removed it.");
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(exe);
                si.WorkingDirectory = Path.GetDirectoryName(exe);
                si.UseShellExecute = true;
                using (Process p = Process.Start(si)) { }
            }
            catch (System.ComponentModel.Win32Exception ex) { throw new UserException("Windows couldn't start " + a.Name + ": " + ex.Message, ex); }
        }

        // Fetch a package (from the catalog's own folder or the web) and check it against the catalog.
        public static string Fetch(Package p, Catalog c, Action<long> progress, CancelFlag cancel)
        {
            Directory.CreateDirectory(Paths.Temp);
            string dest = Path.Combine(Paths.Temp, Guid.NewGuid().ToString("N") + Path.GetExtension(p.File));
            try
            {
                string local = c.LocalDir == null ? null : Path.Combine(c.LocalDir, p.File);
                if (local != null && File.Exists(local))
                    using (FileStream s = File.OpenRead(local)) Net.Copy(s, dest, p.Size, progress, cancel);
                else if (!string.IsNullOrEmpty(p.Url)) Net.ToFile(p.Url, dest, p.Size, progress, cancel);
                else throw new UserException(p.File + " isn't next to Small Apps. Unzip the whole download first.");

                string sha;
                using (SHA256 h = SHA256.Create())
                using (FileStream f = File.OpenRead(dest))
                    sha = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "");
                if (!string.Equals(sha, p.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new UserException("The download was damaged, so it wasn't installed. Try again.");
                return dest;
            }
            catch (WebException ex)
            {
                TryDelete(dest);
                if (cancel.Set) throw new CancelledException();
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) throw new UserException("This download has moved. Choose Check for updates, then try again.", ex);
                throw new UserException("The download didn't finish. Check your connection and try again.", ex);
            }
            catch (IOException ex)
            {
                TryDelete(dest);
                if (cancel.Set) throw new CancelledException();
                if ((ex.HResult & 0xFFFF) == 112) throw new UserException("There isn't enough free disk space.", ex);
                throw new UserException("The download didn't finish. Check your connection and try again.", ex);
            }
            catch (Exception) { TryDelete(dest); throw; }
        }

        // Install or update. Closes the running copy, swaps the folder, then starts it again if it was running.
        public void Install(AppEntry a, Catalog c, Action<long> progress, CancelFlag cancel)
        {
            string pkg = Fetch(a, c, progress, cancel);
            string stage = Path.Combine(Paths.Temp, Guid.NewGuid().ToString("N"));
            string dir = Paths.AppDir(a.Id), old = dir + ".old";
            try
            {
                Directory.CreateDirectory(stage);
                if (pkg.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) Unzip(pkg, stage);
                else File.Copy(pkg, Path.Combine(stage, a.Exe));
                if (!File.Exists(Path.Combine(stage, a.Exe))) throw new UserException("The download doesn't contain " + a.Exe + ", so it wasn't installed.");

                bool wasRunning = Stop(a);
                Directory.CreateDirectory(Paths.Apps);
                DeleteDir(old);
                bool had = Directory.Exists(dir);
                try
                {
                    if (had) Retry(delegate { Directory.Move(dir, old); });
                    Retry(delegate { Directory.Move(stage, dir); });
                }
                catch (Exception ex)
                {
                    if (had && !Directory.Exists(dir) && Directory.Exists(old)) Directory.Move(old, dir);   // put the old version back
                    if (wasRunning && had) try { Start(a); } catch (UserException) { }
                    throw new UserException("Windows is still using " + a.Name + "'s files. Try again in a moment.", ex);
                }
                Remember(a.Id, a.Version);
                if (!string.IsNullOrEmpty(a.RunValue)) Startup.Repoint(a.RunValue, ExePath(a));
                try { DeleteDir(old); } catch (Exception) { }
                if (wasRunning) Start(a);
            }
            finally
            {
                TryDelete(pkg);
                try { DeleteDir(stage); } catch (Exception) { }
            }
        }

        public void Uninstall(AppEntry a)
        {
            string exe = ExePath(a);
            if (GetRunState(a).Ours) Stop(a);
            try { Retry(delegate { DeleteDir(Paths.AppDir(a.Id)); }); }
            catch (Exception ex) { throw new UserException("Windows is still using " + a.Name + "'s files. Try again in a moment.", ex); }
            if (!string.IsNullOrEmpty(a.RunValue) && string.Equals(Startup.Target(a.RunValue), exe, StringComparison.OrdinalIgnoreCase))
                Startup.Set(a.RunValue, exe, false);
            Remember(a.Id, null);
        }

        static void Unzip(string zip, string dir)
        {
            string root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
            using (FileStream f = File.OpenRead(zip))
            using (ZipArchive z = new ZipArchive(f, ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(dir, e.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new UserException("The download contains an unsafe file path, so it wasn't installed.");
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (Stream s = e.Open())
                    using (FileStream o = File.Create(target)) s.CopyTo(o);
                }
        }

        static void Retry(Action act)
        {
            for (int i = 0; ; i++)
            {
                try { act(); return; }
                catch (Exception ex)
                {
                    if (i >= 12 || !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    Thread.Sleep(250);    // antivirus and the closing process can hold files briefly
                }
            }
        }

        static void DeleteDir(string d) { if (Directory.Exists(d)) Directory.Delete(d, true); }
        static void TryDelete(string f) { try { File.Delete(f); } catch (Exception) { } }
    }

    // ------------------------------------------------------------------ Updating this app
    static class SelfUpdate
    {
        public static void CleanUp(string exe) { try { if (File.Exists(exe + ".old")) File.Delete(exe + ".old"); } catch (Exception) { } }

        // A running exe can't be overwritten, but it can be renamed.
        public static void Apply(Package p, Catalog c, string exe, Action<long> progress, CancelFlag cancel)
        {
            string file = Installer.Fetch(p, c, progress, cancel);
            string old = exe + ".old";
            try
            {
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);
                try { File.Copy(file, exe); }
                catch (Exception) { if (File.Exists(exe)) File.Delete(exe); File.Move(old, exe); throw; }
            }
            catch (Exception ex) { throw new UserException("Small Apps couldn't replace its own file. Move it to a folder you can write to, then try again.", ex); }
            finally { try { File.Delete(file); } catch (Exception) { } }
        }
    }
}
