using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 封面三级兜底：
    ///   1) SteamGridDB（BYOK，可选）— 在线抓 600×900 竖版封面（纯黑占位图会被拒绝）
    ///   2) exe 图标 — 本地提取高清图标，画在渐变色板上
    ///   3) 主色渐变 + 首字 + 星点 — 纯本地生成，永不缺图
    /// 不内置任何素材；在线抓取失败自动降级。
    /// </summary>
    internal static class CoverProvider
    {
        public const int CoverW = 600;
        public const int CoverH = 900;

        private static readonly object FileLock = new object();
        private static readonly HttpClient Http = CreateHttp();

        private static readonly Color[] Palette =
        {
            Color.FromArgb(255, 143, 171), // 粉
            Color.FromArgb(201, 167, 255), // 紫
            Color.FromArgb(127, 179, 255), // 蓝
            Color.FromArgb(134, 224, 168), // 绿
            Color.FromArgb(255, 194, 127), // 橙
            Color.FromArgb(255, 159, 127), // 珊瑚
            Color.FromArgb(111, 199, 214), // 青
            Color.FromArgb(182, 166, 255)  // 靛
        };

        private static HttpClient CreateHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            try { c.DefaultRequestHeaders.UserAgent.ParseAdd("AIGameChatOverlay/1.0"); } catch { }
            return c;
        }

        // ================= 本地兜底（同步、永远成功） =================

        /// <summary>确保本地封面存在（不存在则生成：exe 图标 → 主色首字兜底）。返回封面路径。</summary>
        public static string EnsureLocalCover(GameEntry e, bool force = false)
        {
            if (e == null) return "";
            string path = GameConfigStore.CoverPath(e.Id);
            lock (FileLock)
            {
                try
                {
                    if (!force && File.Exists(path) && new FileInfo(path).Length > 1000)
                    {
                        e.CoverPath = path;
                        return path;
                    }
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    Bitmap bmp = null;
                    try { bmp = TryRenderFromExe(e.LaunchExe, e.Label); } catch { bmp = null; }
                    if (bmp == null) bmp = RenderGenerated(e.Label, null);
                    bmp.Save(path, ImageFormat.Png);
                    bmp.Dispose();
                    e.CoverPath = path;
                    return path;
                }
                catch { return ""; }
            }
        }

        private static Bitmap TryRenderFromExe(string exe, string label)
        {
            Bitmap icon = null;
            try { icon = ExtractExeIcon(exe); } catch { }
            if (icon == null) return null;
            try { return RenderGenerated(label, icon); }
            finally { icon.Dispose(); }
        }

        private static Bitmap RenderGenerated(string label, Bitmap icon)
        {
            var bmp = new Bitmap(CoverW, CoverH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                Color baseColor = Palette[StableHash(label ?? "") % Palette.Length];
                Color top = Ui.Mix(baseColor, Color.Black, 0.08f);
                Color bottom = Ui.Mix(baseColor, Color.Black, 0.52f);
                using (var lg = new LinearGradientBrush(new Rectangle(0, 0, CoverW, CoverH), top, bottom, LinearGradientMode.Vertical))
                    g.FillRectangle(lg, 0, 0, CoverW, CoverH);

                // 细星点（噪点质感）
                var rnd = new Random(StableHash(label ?? ""));
                using (var dot = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                {
                    for (int i = 0; i < 70; i++)
                    {
                        float r = rnd.Next(1, 4);
                        g.FillEllipse(dot, rnd.Next(0, CoverW), rnd.Next(0, CoverH), r, r);
                    }
                }

                if (icon != null)
                {
                    // 半透明深色圆角底板 + 高清图标
                    float plate = 380f;
                    var pr = new RectangleF((CoverW - plate) / 2f, (CoverH - plate) / 2f - 24f, plate, plate);
                    using (GraphicsPath path = Ui.RoundRect(pr, 68f))
                    using (var bg = new SolidBrush(Color.FromArgb(58, 0, 0, 0)))
                        g.FillPath(bg, path);
                    float isz = 256f;
                    g.DrawImage(icon, new RectangleF((CoverW - isz) / 2f, (CoverH - isz) / 2f - 24f, isz, isz));
                }
                else
                {
                    string glyph = FirstGlyph(label);
                    using (var font = new Font("Microsoft YaHei UI", 250f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var br = new SolidBrush(Color.FromArgb(236, 255, 255, 255)))
                        g.DrawString(glyph, font, br, new RectangleF(0, -26f, CoverW, CoverH), sf);
                }

                using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), 2f))
                    g.DrawRectangle(pen, 1, 1, CoverW - 2, CoverH - 2);
            }
            return bmp;
        }

        private static string FirstGlyph(string label)
        {
            string s = (label ?? "").Trim();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c))
                {
                    if (c >= 'a' && c <= 'z') return char.ToUpperInvariant(c).ToString();
                    return c.ToString();
                }
            }
            return "?";
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                string t = s ?? "";
                for (int i = 0; i < t.Length; i++) { h ^= t[i]; h *= 16777619; }
                return (int)(h & 0x7fffffff);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string lpszFile, int nIconIndex, int cxIcon, int cyIcon,
            IntPtr[] phicon, uint[] piconid, uint nIcons, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static Bitmap ExtractExeIcon(string exe)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            try
            {
                IntPtr[] handles = new IntPtr[1];
                uint[] ids = new uint[1];
                uint n = PrivateExtractIcons(exe, 0, 256, 256, handles, ids, 1, 0);
                if (n > 0 && handles[0] != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ic = Icon.FromHandle(handles[0]))
                            return ic.ToBitmap();
                    }
                    finally { DestroyIcon(handles[0]); }
                }
            }
            catch { }
            try
            {
                using (Icon ic = Icon.ExtractAssociatedIcon(exe))
                {
                    if (ic == null) return null;
                    return ic.ToBitmap();
                }
            }
            catch { return null; }
        }

        // ================= 在线抓取（SteamGridDB，BYOK） =================

        /// <summary>用 SteamGridDB 抓一张 600×900 竖版封面覆盖本地封面。成功返回 true。</summary>
        public static async Task<bool> TryFetchOnlineAsync(GameEntry e, string apiKey, CancellationToken ct = default(CancellationToken))
        {
            if (e == null || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(e.Label)) return false;
            try
            {
                string name = CleanQuery(e.Label);
                string id = await FindGameIdAsync(name, apiKey, ct).ConfigureAwait(false);
                if (id == null && !string.Equals(name, e.Label, StringComparison.Ordinal))
                    id = await FindGameIdAsync(e.Label, apiKey, ct).ConfigureAwait(false);
                if (id == null) return false;

                string url = await FindCoverUrlAsync(id, apiKey, ct).ConfigureAwait(false);
                if (url == null) return false;

                byte[] bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                using (Bitmap cover = CoverCrop(img, CoverW, CoverH))
                {
                    if (IsMostlyBlack(cover)) return false; // SteamGridDB 缺图时会给纯黑占位
                    string path = GameConfigStore.CoverPath(e.Id);
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    lock (FileLock)
                    {
                        string tmp = path + ".tmp";
                        cover.Save(tmp, ImageFormat.Png);
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(tmp, path);
                    }
                    e.CoverPath = path;
                    return true;
                }
            }
            catch { return false; }
        }

        private static string CleanQuery(string label)
        {
            string s = (label ?? "").Trim();
            int cut = s.IndexOfAny(new[] { '～', '~' });
            if (cut >= 4) s = s.Substring(0, cut).Trim();
            if (s.Length > 48) s = s.Substring(0, 48).Trim();
            return s;
        }

        private static async Task<string> FindGameIdAsync(string name, string key, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string url = "https://www.steamgriddb.com/api/v2/search/autocomplete/" + Uri.EscapeDataString(name);
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                using (HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        JsonElement root = doc.RootElement;
                        JsonElement ok;
                        if (!root.TryGetProperty("success", out ok) || !ok.GetBoolean()) return null;
                        JsonElement data;
                        if (!root.TryGetProperty("data", out data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0) return null;
                        JsonElement first = data[0];
                        JsonElement idEl;
                        if (first.TryGetProperty("id", out idEl)) return idEl.ToString();
                    }
                }
            }
            return null;
        }

        private static async Task<string> FindCoverUrlAsync(string id, string key, CancellationToken ct)
        {
            string url = "https://www.steamgriddb.com/api/v2/grids/game/" + Uri.EscapeDataString(id) + "?types=static&dimensions=600x900,342x482";
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                using (HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        JsonElement root = doc.RootElement;
                        JsonElement ok;
                        if (!root.TryGetProperty("success", out ok) || !ok.GetBoolean()) return null;
                        JsonElement data;
                        if (!root.TryGetProperty("data", out data) || data.ValueKind != JsonValueKind.Array) return null;
                        string fallback = null;
                        for (int i = 0; i < data.GetArrayLength(); i++)
                        {
                            JsonElement g = data[i];
                            JsonElement u;
                            if (!g.TryGetProperty("url", out u)) continue;
                            string s = u.GetString();
                            if (string.IsNullOrEmpty(s)) continue;
                            if (fallback == null) fallback = s;
                            int w = 0, h = 0;
                            JsonElement wEl, hEl;
                            if (g.TryGetProperty("width", out wEl)) w = wEl.GetInt32();
                            if (g.TryGetProperty("height", out hEl)) h = hEl.GetInt32();
                            if (w == 600 && h == 900) return s;
                        }
                        return fallback;
                    }
                }
            }
        }

        private static Bitmap CoverCrop(Image src, int w, int h)
        {
            var dest = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                float targetRatio = (float)w / h;
                float srcRatio = (float)src.Width / src.Height;
                RectangleF srcRect;
                if (srcRatio > targetRatio)
                {
                    float nw = src.Height * targetRatio;
                    srcRect = new RectangleF((src.Width - nw) / 2f, 0, nw, src.Height);
                }
                else
                {
                    float nh = src.Width / targetRatio;
                    srcRect = new RectangleF(0, (src.Height - nh) / 2f, src.Width, nh);
                }
                g.DrawImage(src, new Rectangle(0, 0, w, h), srcRect, GraphicsUnit.Pixel);
            }
            return dest;
        }

        private static bool IsMostlyBlack(Bitmap bmp)
        {
            long sum = 0;
            int n = 0;
            int stepX = Math.Max(1, bmp.Width / 16);
            int stepY = Math.Max(1, bmp.Height / 24);
            for (int y = 0; y < bmp.Height; y += stepY)
            {
                for (int x = 0; x < bmp.Width; x += stepX)
                {
                    Color c = bmp.GetPixel(x, y);
                    sum += (c.R + c.G + c.B) / 3;
                    n++;
                }
            }
            return n > 0 && sum / n < 10;
        }
    }
}
