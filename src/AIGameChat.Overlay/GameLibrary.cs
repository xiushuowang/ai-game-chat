using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIGameChat.Adapters;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>游戏库里的一个条目（只存入口，不含 API Key；Key 在 data/&lt;id&gt;/config.json）。</summary>
    public sealed class GameEntry
    {
        public string Id = "";
        public string Key = "";
        public string Engine = "";
        public string Label = "";
        public string Path = "";
        public string LaunchExe = "";
        public string AdapterPath = "";
        public string CoverPath = "";
        public string LastPlayed = "";
        public string AddedAt = "";
    }

    /// <summary>
    /// 游戏库：data/games.json。纯 IO + JSON，不含 UI。
    /// 目录：data/games.json + data/&lt;id&gt;/config.json + data/&lt;id&gt;/memory.json + data/covers/&lt;id&gt;.png
    /// </summary>
    public sealed class GameLibrary
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        public static string DataDir
        {
            get { return Path.Combine(AppContext.BaseDirectory, "data"); }
        }

        public static string GamesFile
        {
            get { return Path.Combine(DataDir, "games.json"); }
        }

        public List<GameEntry> Games = new List<GameEntry>();

        public static GameLibrary Load()
        {
            var lib = new GameLibrary();
            try
            {
                if (File.Exists(GamesFile))
                {
                    List<GameEntry> loaded = JsonSerializer.Deserialize<List<GameEntry>>(File.ReadAllText(GamesFile), Opts);
                    if (loaded != null) lib.Games = loaded;
                }
            }
            catch { /* 损坏就当空库，不崩溃 */ }
            return lib;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(GamesFile, JsonSerializer.Serialize(Games, Opts));
            }
            catch { }
        }

        public GameEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Games.Count; i++)
                if (Games[i] != null && Games[i].Id == id) return Games[i];
            return null;
        }

        /// <summary>按路径找条目（相同、或在条目目录/适配器路径/启动 exe 之下都算）。</summary>
        public GameEntry FindByPath(string path)
        {
            string norm = NormalizePath(path);
            if (string.IsNullOrEmpty(norm)) return null;
            for (int i = 0; i < Games.Count; i++)
            {
                GameEntry g = Games[i];
                if (g == null) continue;
                if (SameOrInside(norm, g.Path) || SameOrInside(norm, g.AdapterPath) || SameOrInside(norm, g.LaunchExe)) return g;
            }
            return null;
        }

        public GameEntry FindByExe(string exe)
        {
            string norm = NormalizePath(exe);
            if (string.IsNullOrEmpty(norm)) return null;
            for (int i = 0; i < Games.Count; i++)
            {
                GameEntry g = Games[i];
                if (g != null && string.Equals(NormalizePath(g.LaunchExe), norm, StringComparison.OrdinalIgnoreCase)) return g;
            }
            return null;
        }

        public GameEntry FindEntryFor(string key, string path)
        {
            return FindByPath(path);
        }

        /// <summary>把一次引擎识别结果加入库（去重：同路径/同 exe 已存在就更新）。</summary>
        public GameEntry AddFromInfo(EngineInfo info, string rawPath, string fallbackKey = null)
        {
            if (info == null) return null;
            string rootRaw = !string.IsNullOrEmpty(info.Root) ? info.Root : rawPath;
            if (string.IsNullOrEmpty(rootRaw)) return null;
            string root = NormalizePath(rootRaw);
            if (string.IsNullOrEmpty(root)) return null;

            string key = !string.IsNullOrEmpty(info.Key) ? info.Key : (fallbackKey ?? "");
            string engine = string.IsNullOrEmpty(info.Engine) ? "Unknown" : info.Engine;
            if (engine == "Unknown" && !string.IsNullOrEmpty(key)) engine = "自定义适配器";
            string label = !string.IsNullOrEmpty(info.Label) ? info.Label : Path.GetFileName(root);
            string exe = info.LaunchExe ?? "";
            string adapterPath = !string.IsNullOrEmpty(info.AdapterPath) ? info.AdapterPath : root;

            GameEntry existing = FindByPath(root);
            if (existing == null && !string.IsNullOrEmpty(exe)) existing = FindByExe(exe);
            if (existing != null)
            {
                if (!string.IsNullOrEmpty(key)) existing.Key = key;
                if (!string.IsNullOrEmpty(engine)) existing.Engine = engine;
                if (!string.IsNullOrEmpty(info.Label)) existing.Label = info.Label;
                existing.Path = root;
                if (!string.IsNullOrEmpty(exe)) existing.LaunchExe = exe;
                existing.AdapterPath = adapterPath;
                Save();
                return existing;
            }

            var e = new GameEntry
            {
                Id = MakeId(label, root),
                Key = key,
                Engine = engine,
                Label = label,
                Path = root,
                LaunchExe = exe,
                AdapterPath = adapterPath,
                AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };
            string baseId = e.Id;
            int n = 2;
            while (Find(e.Id) != null) { e.Id = baseId + "-" + n; n++; }
            Games.Add(e);
            Save();
            return e;
        }

        public bool Remove(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            int n = Games.RemoveAll(g => g != null && g.Id == id);
            if (n > 0) Save();
            return n > 0;
        }

        public static string MakeId(string label, string path)
        {
            string source = !string.IsNullOrEmpty(label) ? label : Path.GetFileName(NormalizePath(path));
            var sb = new StringBuilder();
            for (int i = 0; i < source.Length && sb.Length < 16; i++)
            {
                char c = source[i];
                if (c >= 'a' && c <= 'z') sb.Append(c);
                else if (c >= 'A' && c <= 'Z') sb.Append(char.ToLowerInvariant(c));
                else if (c >= '0' && c <= '9') sb.Append(c);
            }
            // 纯中文名归一到 exe 文件名再看一眼（没有就 game）
            if (sb.Length == 0 && !string.IsNullOrEmpty(path))
            {
                string n = Path.GetFileNameWithoutExtension(path) ?? "";
                for (int i = 0; i < n.Length && sb.Length < 16; i++)
                {
                    char c = n[i];
                    if (c >= 'a' && c <= 'z') sb.Append(c);
                    else if (c >= 'A' && c <= 'Z') sb.Append(char.ToLowerInvariant(c));
                    else if (c >= '0' && c <= '9') sb.Append(c);
                }
            }
            string slug = sb.Length > 0 ? sb.ToString() : "game";
            return slug + "-" + ShortHash(NormalizePath(path).ToLowerInvariant());
        }

        private static string ShortHash(string s)
        {
            try
            {
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                    var sb = new StringBuilder();
                    for (int i = 0; i < 4; i++) sb.Append(bytes[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return "00000000"; }
        }

        public static string NormalizePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            try
            {
                string full = Path.GetFullPath(p.Trim().Trim('"'));
                return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch { return p.Trim().Trim('"'); }
        }

        private static bool SameOrInside(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            string p = NormalizePath(path);
            string r = NormalizePath(root);
            if (p.Length == 0 || r.Length == 0) return false;
            if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return true;
            return p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// 每游戏独立配置（隔离）：data/&lt;id&gt;/config.json 与 memory.json、data/covers/&lt;id&gt;.png。
    /// 新游戏的连接字段从最近一份配置播种（不用重填 key），但「启用 AI」强制默认关。
    /// </summary>
    public static class GameConfigStore
    {
        public static string ConfigPath(string id)
        {
            return Path.Combine(GameLibrary.DataDir, id ?? "", "config.json");
        }

        public static string MemoryPath(string id)
        {
            return Path.Combine(GameLibrary.DataDir, id ?? "", "memory.json");
        }

        public static string CoverPath(string id)
        {
            return Path.Combine(GameLibrary.DataDir, "covers", (id ?? "") + ".png");
        }

        public static ChatUiSettings Load(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                string path = ConfigPath(id);
                if (File.Exists(path)) return OverlayConfig.Load(path);
            }
            ChatUiSettings seed = FindSeed();
            ChatUiSettings result = seed != null ? seed.Clone() : new ChatUiSettings();
            if (seed != null) result.Enabled = false; // 新游戏默认关：去设置页开启后才生效
            result.Game = "";
            result.GamePath = "";
            result.Normalize();
            return result;
        }

        public static void Save(string id, ChatUiSettings s)
        {
            if (string.IsNullOrEmpty(id) || s == null) return;
            try
            {
                string path = ConfigPath(id);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                OverlayConfig.Save(path, s);
            }
            catch { }
        }

        public static void ResetMemoryFile(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            try
            {
                string p = MemoryPath(id);
                if (File.Exists(p)) File.Delete(p);
            }
            catch { }
        }

        private static ChatUiSettings FindSeed()
        {
            ChatUiSettings best = null;
            DateTime bestTime = DateTime.MinValue;
            try
            {
                if (Directory.Exists(GameLibrary.DataDir))
                {
                    foreach (string dir in Directory.GetDirectories(GameLibrary.DataDir))
                    {
                        string cfg = Path.Combine(dir, "config.json");
                        if (!File.Exists(cfg)) continue;
                        DateTime t = File.GetLastWriteTimeUtc(cfg);
                        if (t <= bestTime) continue;
                        ChatUiSettings s = OverlayConfig.Load(cfg);
                        if (s != null) { best = s; bestTime = t; }
                    }
                }
            }
            catch { }
            if (best != null) return best;

            // 兼容旧版：overlay.config.json（只当它填过接口/密钥时拿来当种子）
            try
            {
                if (File.Exists(OverlayConfig.DefaultPath))
                {
                    ChatUiSettings legacy = OverlayConfig.Load(OverlayConfig.DefaultPath);
                    if (legacy != null && (legacy.IsConfigured() || !string.IsNullOrEmpty(legacy.ApiKey)))
                        return legacy;
                }
            }
            catch { }
            return null;
        }
    }
}
