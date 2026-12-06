using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EarthLiveSharp
{
    public static class Log
    {
        private static readonly object LockObj = new object();

        public static void Init(string logPath)
        {
            try
            {
                if (File.Exists(logPath))
                {
                    FileInfo fi = new FileInfo(logPath);
                    if (fi.Length > 1024 * 1024)
                    {
                        File.Delete(logPath);
                    }
                }
            }
            catch { }

            Trace.Listeners.Add(new TextWriterTraceListener(logPath));
            Trace.AutoFlush = true;
        }

        public static void Write(string message)
        {
            lock (LockObj)
            {
                Trace.WriteLine(string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}", DateTime.Now, message));
            }
        }
    }

    static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static void ConfigureNetwork()
        {
            try
            {
                // Enable TLS 1.2 (3072) and TLS 1.3 (12288) when supported by OS
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            ServicePointManager.DefaultConnectionLimit = 16;
            ServicePointManager.Expect100Continue = false;
        }

        /// <summary>
        /// 应用程序的主入口点。
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            if (Environment.OSVersion.Version.Major >= 6) { SetProcessDPIAware(); }
            ConfigureNetwork();
            Log.Init(Application.StartupPath + @"\trace.log");
            Log.Write("EarthLiveSharp starting (multi-source edition)");

            bool runOnce = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--once", StringComparison.OrdinalIgnoreCase))
                    {
                        runOnce = true;
                    }
                }
            }

            try
            {
                Cfg.Load();
            }
            catch
            {
                return 1;
            }

            Cfg.image_folder = Application.StartupPath + @"\images";
            Cfg.Save();
            Scrap_wrapper.set_scraper();

            if (runOnce)
            {
                bool ok = Scrap_wrapper.UpdateImage();
                if (ok && Cfg.setwallpaper && !string.IsNullOrEmpty(Scrap_wrapper.LastWallpaperPath))
                {
                    Wallpaper.Set(Scrap_wrapper.LastWallpaperPath);
                    Log.Write("[--once] Wallpaper updated: " + Scrap_wrapper.LastWallpaperPath);
                }
                else if (ok)
                {
                    Log.Write("[--once] Image updated: " + Scrap_wrapper.LastWallpaperPath);
                }
                else
                {
                    Log.Write("[--once] All sources failed.");
                }
                return ok ? 0 : 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new mainForm());
            return 0;
        }
    }

    public static class Scrap_wrapper
    {
        public static int SequenceCount = 0;
        public static bool IsFirstRun = true;
        public static string LastActiveSource = "";
        public static string LastWallpaperPath = "";
        private static IScraper scraper;

        public static void set_scraper()
        {
            scraper = new MultiSourceScraper();
        }

        public static bool UpdateImage()
        {
            return scraper.UpdateImage();
        }

        public static void ResetState()
        {
            IsFirstRun = true;
            scraper.ResetState();
        }

        public static void CleanCDN()
        {
            scraper.CleanCDN();
        }
    }

    interface IScraper
    {
        bool UpdateImage();
        void CleanCDN();
        void ResetState();
    }

    internal static class HttpHelper
    {
        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) EarthLiveSharp/3.11";

        private static HttpWebRequest CreateRequest(string url, int timeoutMs, string method)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = UserAgent;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return req;
        }

        public static string GetString(string url, int timeoutMs)
        {
            HttpWebRequest req = CreateRequest(url, timeoutMs, "GET");
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    throw new Exception("HTTP " + (int)resp.StatusCode + " for " + url);
                }
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        public static string GetRemoteTag(string url, int timeoutMs)
        {
            HttpWebRequest req = CreateRequest(url, timeoutMs, "HEAD");
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    throw new Exception("HTTP " + (int)resp.StatusCode + " for " + url);
                }
                string etag = resp.Headers["ETag"];
                if (!string.IsNullOrEmpty(etag)) return etag.Trim('"');
                string lastMod = resp.Headers["Last-Modified"];
                if (!string.IsNullOrEmpty(lastMod)) return lastMod;
                return DateTime.UtcNow.ToString("yyyyMMddHHmm");
            }
        }

        public static void DownloadFileWithRetry(string url, string destPath, int timeoutMs, int maxRetries)
        {
            Exception lastEx = null;
            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                string tmpPath = destPath + ".part";
                try
                {
                    HttpWebRequest req = CreateRequest(url, timeoutMs, "GET");
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (resp.StatusCode != HttpStatusCode.OK)
                        {
                            throw new Exception("HTTP " + (int)resp.StatusCode);
                        }
                        using (Stream src = resp.GetResponseStream())
                        using (FileStream dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            src.CopyTo(dst);
                        }
                    }
                    if (File.Exists(destPath))
                    {
                        File.Delete(destPath);
                    }
                    File.Move(tmpPath, destPath);
                    return;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    if (attempt < maxRetries)
                    {
                        Thread.Sleep(500);
                    }
                }
            }
            throw new Exception("Download failed (" + url + "): " + (lastEx != null ? lastEx.Message : "unknown"));
        }
    }

    public class MultiSourceScraper : IScraper
    {
        private string lastImageKey = "";

        private void InitFolder()
        {
            if (!Directory.Exists(Cfg.image_folder))
            {
                Log.Write("[init] creating folder " + Cfg.image_folder);
                Directory.CreateDirectory(Cfg.image_folder);
            }
        }

        private List<string> GetOrderedSources()
        {
            List<string> list = new List<string>();
            bool hasCustom = !string.IsNullOrWhiteSpace(Cfg.custom_mirror_url);

            string raw = Cfg.source_order ?? "";
            string[] parts = raw.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string s = parts[i].Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(s) && !list.Contains(s))
                {
                    list.Add(s);
                }
            }

            if (hasCustom && !list.Contains("custom_mirror"))
            {
                list.Insert(0, "custom_mirror");
            }

            if (list.Count == 0)
            {
                list.Add("himawari_nict");
                list.Add("himawari_rammb");
                list.Add("goes18_noaa");
                list.Add("goes19_noaa");
            }
            return list;
        }

        public bool UpdateImage()
        {
            InitFolder();
            List<string> sources = GetOrderedSources();
            int timeoutMs = Cfg.request_timeout_sec * 1000;

            for (int i = 0; i < sources.Count; i++)
            {
                string src = sources[i];
                try
                {
                    bool handled = false;
                    if (src == "custom_mirror")
                    {
                        handled = TryCustomMirror(timeoutMs);
                    }
                    else if (src == "himawari_nict")
                    {
                        handled = TryHimawariNict("https://himawari8-dl.nict.go.jp/himawari8/img", "himawari_nict", Cfg.source_selection == 1, timeoutMs);
                    }
                    else if (src == "himawari_rammb")
                    {
                        handled = TryHimawariRammb(timeoutMs);
                    }
                    else if (src == "goes18_noaa")
                    {
                        handled = TryNoaaGoes("GOES18", "goes18_noaa", timeoutMs);
                    }
                    else if (src == "goes19_noaa")
                    {
                        handled = TryNoaaGoes("GOES19", "goes19_noaa", timeoutMs);
                    }
                    else
                    {
                        Log.Write("[skip] unknown source: " + src);
                        continue;
                    }

                    if (handled)
                    {
                        Scrap_wrapper.LastActiveSource = src;
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Log.Write(string.Format("[{0}] failed: {1}", src, ex.Message));
                }
            }

            Log.Write("[error] all configured sources failed.");
            return false;
        }

        private bool TryCustomMirror(int timeoutMs)
        {
            string url = (Cfg.custom_mirror_url ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                return false;
            }
            string lower = url.ToLowerInvariant();
            if (lower.EndsWith(".jpg") || lower.EndsWith(".jpeg") || lower.EndsWith(".png") || lower.EndsWith(".bmp"))
            {
                return TrySingleImageUrl(url, "custom_mirror", timeoutMs);
            }
            return TryHimawariNict(url.TrimEnd('/'), "custom_mirror", false, timeoutMs);
        }

        private bool TryHimawariNict(string baseImgUrl, string sourceName, bool useCloudinary, int timeoutMs)
        {
            string jsonUrl = baseImgUrl + "/FULL_24h/latest.json";
            string json = HttpHelper.GetString(jsonUrl, timeoutMs);
            Match m = Regex.Match(json, "\"date\"\\s*:\\s*\"(\\d{4}-\\d{2}-\\d{2} \\d{2}:\\d{2}:\\d{2})\"");
            if (!m.Success)
            {
                throw new Exception("invalid latest.json response");
            }
            string imageID = m.Groups[1].Value.Replace("-", "/").Replace(" ", "/").Replace(":", "");
            string key = sourceName + ":" + imageID + ":" + Cfg.size + ":" + Cfg.zoom;
            if (key == lastImageKey && File.Exists(GetWallpaperPath()))
            {
                Log.Write(string.Format("[{0}] already up to date ({1})", sourceName, imageID));
                Scrap_wrapper.LastWallpaperPath = GetWallpaperPath();
                return true;
            }

            Log.Write(string.Format("[{0}] latest imageID={1}, downloading {2}x{2} tiles...", sourceName, imageID, Cfg.size));

            string tileRoot = useCloudinary && !string.IsNullOrWhiteSpace(Cfg.cloud_name)
                ? "https://res.cloudinary.com/" + Cfg.cloud_name + "/image/fetch/" + baseImgUrl + "/D531106"
                : baseImgUrl + "/D531106";

            int grid = Cfg.size;
            List<Tuple<int, int>> coords = new List<Tuple<int, int>>(grid * grid);
            for (int x = 0; x < grid; x++)
            {
                for (int y = 0; y < grid; y++)
                {
                    coords.Add(Tuple.Create(x, y));
                }
            }

            ParallelOptions opts = new ParallelOptions();
            opts.MaxDegreeOfParallelism = Cfg.max_concurrency;
            Parallel.ForEach(coords, opts, coord =>
            {
                int x = coord.Item1;
                int y = coord.Item2;
                string url = string.Format("{0}/{1}d/550/{2}_{3}_{4}.png", tileRoot, grid, imageID, x, y);
                string path = Path.Combine(Cfg.image_folder, string.Format("nict_{0}_{1}.png", x, y));
                HttpHelper.DownloadFileWithRetry(url, path, timeoutMs, 1);
            });

            StitchTiles("nict", grid, true);
            lastImageKey = key;
            Log.Write(string.Format("[{0}] updated successfully ({1})", sourceName, imageID));
            return true;
        }

        private bool TryHimawariRammb(int timeoutMs)
        {
            const string jsonUrl = "https://slider.cira.colostate.edu/data/json/himawari/full_disk/geocolor/latest_times.json";
            string json = HttpHelper.GetString(jsonUrl, timeoutMs);
            Match m = Regex.Match(json, "(\\d{14})");
            if (!m.Success)
            {
                throw new Exception("invalid RAMMB latest_times.json response");
            }
            string ts = m.Groups[1].Value; // yyyyMMddHHmmss
            string yyyy = ts.Substring(0, 4);
            string mm = ts.Substring(4, 2);
            string dd = ts.Substring(6, 2);

            int zoomLevel;
            int grid;
            if (Cfg.size <= 1) { zoomLevel = 0; grid = 1; }
            else if (Cfg.size == 2) { zoomLevel = 1; grid = 2; }
            else if (Cfg.size == 4) { zoomLevel = 2; grid = 4; }
            else { zoomLevel = 3; grid = 8; }

            string key = "himawari_rammb:" + ts + ":" + zoomLevel + ":" + Cfg.zoom;
            if (key == lastImageKey && File.Exists(GetWallpaperPath()))
            {
                Log.Write(string.Format("[himawari_rammb] already up to date ({0})", ts));
                Scrap_wrapper.LastWallpaperPath = GetWallpaperPath();
                return true;
            }

            Log.Write(string.Format("[himawari_rammb] latest ts={0}, downloading {1}x{1} tiles (zoom 0{2})...", ts, grid, zoomLevel));

            List<Tuple<int, int>> coords = new List<Tuple<int, int>>(grid * grid);
            for (int row = 0; row < grid; row++)
            {
                for (int col = 0; col < grid; col++)
                {
                    coords.Add(Tuple.Create(row, col));
                }
            }

            ParallelOptions opts = new ParallelOptions();
            opts.MaxDegreeOfParallelism = Cfg.max_concurrency;
            Parallel.ForEach(coords, opts, coord =>
            {
                int row = coord.Item1;
                int col = coord.Item2;
                string url = string.Format(
                    "https://slider.cira.colostate.edu/data/imagery/{0}/{1}/{2}/himawari---full_disk/geocolor/{3}/{4:D2}/{5:D3}_{6:D3}.png",
                    yyyy, mm, dd, ts, zoomLevel, row, col);
                string path = Path.Combine(Cfg.image_folder, string.Format("rammb_{0}_{1}.png", row, col));
                HttpHelper.DownloadFileWithRetry(url, path, timeoutMs, 1);
            });

            // RAMMB filenames are row_col (row=Y, col=X)
            StitchTiles("rammb", grid, false);
            lastImageKey = key;
            Log.Write(string.Format("[himawari_rammb] updated successfully ({0})", ts));
            return true;
        }

        private bool TryNoaaGoes(string satName, string sourceName, int timeoutMs)
        {
            string res = Cfg.size >= 8 ? "5424x5424.jpg" : "1808x1808.jpg";
            string url = string.Format("https://cdn.star.nesdis.noaa.gov/{0}/ABI/FD/GEOCOLOR/{1}", satName, res);
            return TrySingleImageUrl(url, sourceName, timeoutMs);
        }

        private bool TrySingleImageUrl(string url, string sourceName, int timeoutMs)
        {
            string tag = HttpHelper.GetRemoteTag(url, timeoutMs);
            string key = sourceName + ":" + tag + ":" + Cfg.zoom;
            if (key == lastImageKey && File.Exists(GetWallpaperPath()))
            {
                Log.Write(string.Format("[{0}] already up to date ({1})", sourceName, tag));
                Scrap_wrapper.LastWallpaperPath = GetWallpaperPath();
                return true;
            }

            Log.Write(string.Format("[{0}] downloading {1}...", sourceName, url));
            string rawPath = Path.Combine(Cfg.image_folder, sourceName + "_raw.img");
            HttpHelper.DownloadFileWithRetry(url, rawPath, Math.Max(timeoutMs, 20000), 1);

            using (Image raw = Image.FromFile(rawPath))
            using (Bitmap bmp = new Bitmap(raw.Width, raw.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                }
                SaveWallpaperBitmap(bmp);
            }
            try { File.Delete(rawPath); } catch { }

            lastImageKey = key;
            Log.Write(string.Format("[{0}] updated successfully ({1})", sourceName, tag));
            return true;
        }

        private void StitchTiles(string prefix, int grid, bool firstIndexIsX)
        {
            string firstTilePath = Path.Combine(Cfg.image_folder, string.Format("{0}_0_0.png", prefix));
            int tileW;
            int tileH;
            using (Image sample = Image.FromFile(firstTilePath))
            {
                tileW = sample.Width;
                tileH = sample.Height;
            }

            using (Bitmap canvas = new Bitmap(tileW * grid, tileH * grid))
            {
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.Clear(Color.Black);
                    for (int a = 0; a < grid; a++)
                    {
                        for (int b = 0; b < grid; b++)
                        {
                            string path = Path.Combine(Cfg.image_folder, string.Format("{0}_{1}_{2}.png", prefix, a, b));
                            using (Image tile = Image.FromFile(path))
                            {
                                int drawX = firstIndexIsX ? a * tileW : b * tileW;
                                int drawY = firstIndexIsX ? b * tileH : a * tileH;
                                g.DrawImage(tile, drawX, drawY, tileW, tileH);
                            }
                            try { File.Delete(path); } catch { }
                        }
                    }
                }
                SaveWallpaperBitmap(canvas);
            }
        }

        private string GetWallpaperPath()
        {
            return Path.Combine(Cfg.image_folder, "wallpaper." + Cfg.wallpaper_format);
        }

        private ImageFormat GetImageFormat()
        {
            if (Cfg.wallpaper_format == "bmp") return ImageFormat.Bmp;
            if (Cfg.wallpaper_format == "jpg") return ImageFormat.Jpeg;
            return ImageFormat.Png;
        }

        private static void SaveImageWithFormat(Bitmap bmp, string path, ImageFormat fmt)
        {
            if (fmt == ImageFormat.Jpeg)
            {
                ImageCodecInfo jpgEncoder = null;
                ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
                for (int i = 0; i < codecs.Length; i++)
                {
                    if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                    {
                        jpgEncoder = codecs[i];
                        break;
                    }
                }
                if (jpgEncoder != null)
                {
                    using (EncoderParameters ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                        bmp.Save(path, jpgEncoder, ep);
                        return;
                    }
                }
            }
            bmp.Save(path, fmt);
        }

        private void SaveWallpaperBitmap(Bitmap source)
        {
            string outPath = GetWallpaperPath();
            string tmpPath = outPath + ".tmp";
            ImageFormat fmt = GetImageFormat();

            int newW = (Cfg.zoom >= 1 && Cfg.zoom < 100) ? Math.Max(1, source.Width * Cfg.zoom / 100) : source.Width;
            int newH = (Cfg.zoom >= 1 && Cfg.zoom < 100) ? Math.Max(1, source.Height * Cfg.zoom / 100) : source.Height;

            // Use 24bppRgb (no alpha channel) so Windows SystemParametersInfo always transcodes reliably
            using (Bitmap output = new Bitmap(newW, newH, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(output))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(source, 0, 0, newW, newH);
                }
                SaveImageWithFormat(output, tmpPath, fmt);
            }

            if (File.Exists(outPath))
            {
                File.Delete(outPath);
            }
            File.Move(tmpPath, outPath);
            Scrap_wrapper.LastWallpaperPath = outPath;

            if (Cfg.saveTexture && !string.IsNullOrEmpty(Cfg.saveDirectory) && Cfg.saveDirectory != "selected Directory")
            {
                if (Scrap_wrapper.SequenceCount >= Cfg.saveMaxCount)
                {
                    Scrap_wrapper.SequenceCount = 0;
                }
                try
                {
                    if (!Directory.Exists(Cfg.saveDirectory))
                    {
                        Directory.CreateDirectory(Cfg.saveDirectory);
                    }
                    string archivePath = Path.Combine(Cfg.saveDirectory, string.Format("wallpaper_{0}.{1}", Scrap_wrapper.SequenceCount, Cfg.wallpaper_format));
                    File.Copy(outPath, archivePath, true);
                    Scrap_wrapper.SequenceCount++;
                }
                catch (Exception e)
                {
                    Log.Write("[archive] failed to copy wallpaper: " + e.Message);
                }
            }
        }

        public void CleanCDN()
        {
            Cfg.Load();
            if (string.IsNullOrEmpty(Cfg.api_key) || string.IsNullOrEmpty(Cfg.api_secret)) return;
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create("https://api.cloudinary.com/v1_1/" + Cfg.cloud_name + "/resources/image/fetch?prefix=https://himawari8-dl");
                request.Method = "DELETE";
                request.Timeout = Cfg.request_timeout_sec * 1000;
                request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
                string svcCredentials = Convert.ToBase64String(Encoding.ASCII.GetBytes(Cfg.api_key + ":" + Cfg.api_secret));
                request.Headers.Add("Authorization", "Basic " + svcCredentials);
                for (int i = 0; i < 3; i++)
                {
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                    {
                        string result = reader.ReadToEnd();
                        if (result.Contains("\"partial\":false"))
                        {
                            Log.Write("[cdn] clean cache done");
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("[cdn] error when deleting cache: " + e.Message);
            }
        }

        public void ResetState()
        {
            lastImageKey = "";
        }
    }

    public static class Autostart
    {
        static string key = "EarthLiveSharp";
        public static bool Set(bool enabled)
        {
            RegistryKey runKey = null;
            try
            {
                string path = Application.ExecutablePath;
                runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (enabled)
                {
                    runKey.SetValue(key, path);
                }
                else
                {
                    if (runKey.GetValue(key) != null)
                    {
                        runKey.DeleteValue(key);
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                Log.Write("[autostart] " + e.Message);
                return false;
            }
            finally
            {
                if (runKey != null)
                {
                    runKey.Close();
                }
            }
        }
    }
}
