using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AIGameChat.Adapters
{
    /// <summary>引擎识别结果（纯数据，只来自文件名/目录结构）。</summary>
    public sealed class EngineInfo
    {
        /// <summary>引擎名：Unity / Unreal Engine / Wolf RPG / RPG Maker MV / RPG Maker MZ / Ren'Py / Unknown。</summary>
        public string Engine = "Unknown";
        /// <summary>适配器 key（空 = 引擎认出来了但还没有对应适配器 / 需要手动选）。</summary>
        public string Key = "";
        /// <summary>显示名（exe 产品名 &gt; 文件夹名）。</summary>
        public string Label = "";
        /// <summary>游戏根目录。</summary>
        public string Root = "";
        /// <summary>主启动 exe（可能为空）。</summary>
        public string LaunchExe = "";
        /// <summary>传给适配器的路径（默认 = Root；部分引擎是数据/存档路径）。</summary>
        public string AdapterPath = "";
        /// <summary>识别依据（排障/日志用）。</summary>
        public List<string> Notes = new List<string>();

        public bool Recognized
        {
            get { return !string.IsNullOrEmpty(Engine) && Engine != "Unknown"; }
        }

        public bool Supported
        {
            get { return !string.IsNullOrEmpty(Key); }
        }
    }

    /// <summary>
    /// 引擎自动识别（纯函数，只读文件名与目录结构，绝不打开任何文件内容）。
    /// 规则表按主流引擎特征签名：Wolf RPG / RPG Maker MV·MZ / Ren'Py / Unity / Unreal；
    /// 识别不出返回 Unknown（调用方兜底：手动选适配器，不猜）。
    /// </summary>
    public static class EngineDetector
    {
        public static EngineInfo Detect(string inputPath)
        {
            if (string.IsNullOrWhiteSpace(inputPath)) return Unknown("");
            string full;
            try { full = Path.GetFullPath(inputPath.Trim().Trim('"')); }
            catch { return Unknown(inputPath); }

            string root;
            string explicitExe = null;
            if (File.Exists(full))
            {
                explicitExe = full;
                root = Path.GetDirectoryName(full);
            }
            else if (Directory.Exists(full))
            {
                root = TrimEndSep(full);
            }
            else
            {
                return Unknown(full);
            }

            // 拖入的是 exe（可能深在子目录，如 UE 的 Binaries/Win64）：从所在目录向上最多找 3 层
            if (explicitExe != null)
            {
                string dir = root;
                for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++)
                {
                    EngineInfo r = DetectAt(dir, i == 0 ? explicitExe : null);
                    if (r.Recognized) return r;
                    dir = Path.GetDirectoryName(dir);
                }
                return Unknown(root, explicitExe);
            }

            EngineInfo direct = DetectAt(root, null);
            if (direct.Recognized) return direct;

            // 拖入的是上层包装目录（里面就一个游戏文件夹）：往下一层找，唯一命中才采用；多个命中不猜
            List<EngineInfo> hits = new List<EngineInfo>();
            try
            {
                string[] subs = Directory.GetDirectories(root);
                for (int i = 0; i < subs.Length; i++)
                {
                    EngineInfo sub = DetectAt(subs[i], null);
                    if (sub.Recognized) hits.Add(sub);
                }
            }
            catch { }
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1)
            {
                EngineInfo amb = Unknown(root);
                amb.Notes.Add("多个子目录都像游戏（" + hits.Count + " 个），不猜");
                return amb;
            }
            return direct;
        }

        private static EngineInfo DetectAt(string root, string explicitExe)
        {
            root = TrimEndSep(root);
            var info = new EngineInfo
            {
                Root = root,
                Label = FolderName(root),
                AdapterPath = root,
                LaunchExe = explicitExe
            };

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(root);
            }
            catch { return info; }

            // 1) Wolf RPG：Data/*.wolf（+ Game.exe / Game.ini）
            string dataDir = Path.Combine(root, "Data");
            if (Directory.Exists(dataDir) && HasFiles(dataDir, "*.wolf"))
            {
                info.Engine = "Wolf RPG";
                info.Key = "wolf";
                info.LaunchExe = PickExisting(info.LaunchExe, Path.Combine(root, "Game.exe")) ?? PickExe(root);
                info.Label = LabelFromExe(info.LaunchExe, info.Label);
                info.AdapterPath = root;
                info.Notes.Add("Data/*.wolf");
                return info;
            }

            // 2) RPG Maker MV / MZ
            string www = Path.Combine(root, "www");
            string mvData = Path.Combine(www, "data");
            bool isMv = Directory.Exists(www) && (File.Exists(Path.Combine(www, "package.json"))
                || Directory.Exists(Path.Combine(www, "js")) || Directory.Exists(mvData));
            bool isMz = File.Exists(Path.Combine(root, "js", "rmmz_core.js"));
            if (isMv || isMz)
            {
                string dataPath = isMv ? mvData : Path.Combine(root, "data");
                info.Engine = isMv ? "RPG Maker MV" : "RPG Maker MZ";
                info.Key = "rpgmv";
                info.LaunchExe = PickExisting(info.LaunchExe, Path.Combine(root, "Game.exe"),
                    Path.Combine(root, "nw.exe")) ?? PickExe(root);
                info.Label = LabelFromExe(info.LaunchExe, info.Label);
                info.AdapterPath = Directory.Exists(dataPath) ? dataPath : root;
                info.Notes.Add(isMv ? "www/ 数据目录" : "js/rmmz_core.js");
                return info;
            }

            // 3) Ren'Py：renpy/ + game/（*.rpyc / *.rpa）
            string gameDir = Path.Combine(root, "game");
            if (Directory.Exists(gameDir)
                && (Directory.Exists(Path.Combine(root, "renpy")) || HasFiles(gameDir, "*.rpyc") || HasFiles(gameDir, "*.rpa")))
            {
                info.Engine = "Ren'Py";
                info.Key = "renpy";
                info.LaunchExe = PickExisting(info.LaunchExe) ?? PickExe(root);
                info.Label = LabelFromExe(info.LaunchExe, info.Label);
                info.AdapterPath = root;
                info.Notes.Add("renpy/ + game/");
                return info;
            }

            // 4) Unity：<Name>_Data + (UnityPlayer.dll / GameAssembly.dll / 同名 exe)
            string unityData = FindDirEnding(dirs, "_Data");
            if (unityData != null)
            {
                string dataName = Path.GetFileName(unityData);
                string product = dataName.Substring(0, dataName.Length - "_Data".Length);
                bool unity = File.Exists(Path.Combine(root, "UnityPlayer.dll"))
                    || File.Exists(Path.Combine(root, "GameAssembly.dll"))
                    || (!string.IsNullOrEmpty(product) && File.Exists(Path.Combine(root, product + ".exe")));
                if (unity)
                {
                    info.Engine = "Unity";
                    info.Notes.Add("数据目录 " + dataName);
                    string exe = !string.IsNullOrEmpty(product) && File.Exists(Path.Combine(root, product + ".exe"))
                        ? Path.Combine(root, product + ".exe") : null;
                    string launch = PickExisting(info.LaunchExe, exe) ?? PickExe(root);
                    info.LaunchExe = launch;

                    // 已知 Unity 适配器：按数据目录/存档签名（表驱动，不散落 if）
                    if (string.Equals(product, "RisoHiki", StringComparison.OrdinalIgnoreCase))
                    {
                        info.Key = "hikikomori";
                        info.AdapterPath = FindLatestFile(Path.Combine(unityData, "SaveData"), "SaveData1.json", 2) ?? root;
                        info.Notes.Add("存档 RisoHiki_Data/SaveData");
                    }
                    else if (product.IndexOf("おとうさん", StringComparison.Ordinal) >= 0)
                    {
                        info.Key = "otousan";
                        string save = OtousanSavePath();
                        info.AdapterPath = save ?? root;
                        info.Notes.Add("数据目录名含 おとうさん");
                    }
                    else if (string.Equals(product, "RE", StringComparison.OrdinalIgnoreCase))
                    {
                        info.Key = "romantic";
                        info.AdapterPath = FindFile(root, "GameFrameworkSetting.dat", 2) ?? RomanticSavePath() ?? root;
                        info.Notes.Add("数据目录 RE_Data");
                    }
                    info.Label = LabelFromExe(launch, info.Label);
                    return info;
                }
            }

            // 5) Unreal Engine：Engine/ 或 <Proj>/Binaries/Win64/*-Win64-Shipping.exe
            string shipping = FindUeShippingExe(root);
            if (shipping != null || Directory.Exists(Path.Combine(root, "Engine")))
            {
                info.Engine = "Unreal Engine";
                string launch = PickExisting(info.LaunchExe, shipping) ?? shipping ?? PickExe(root);
                // 工程名：从 Xxx-Win64-Shipping.exe 取（GalHome / ThreeGals …）
                string project = "";
                if (shipping != null)
                {
                    string n = Path.GetFileNameWithoutExtension(shipping);
                    const string suffix = "-Win64-Shipping";
                    project = n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                        ? n.Substring(0, n.Length - suffix.Length) : n;
                }
                if (!string.IsNullOrEmpty(project))
                {
                    // 工程根目录下如果有同名启动器（如 ThreeGals.exe），优先用它启动（更稳）
                    string rootLauncher = Path.Combine(root, project + ".exe");
                    if (info.LaunchExe == null && File.Exists(rootLauncher)) launch = rootLauncher;
                }
                info.LaunchExe = launch;
                if (string.Equals(project, "GalHome", StringComparison.OrdinalIgnoreCase))
                {
                    info.Key = "natsunooto";
                    info.Notes.Add("GalHome-Win64-Shipping.exe");
                }
                else
                {
                    info.Key = "uesave";
                    info.Notes.Add("UE 存档（GVAS 通用适配器）" + (project.Length > 0 ? "：" + project : ""));
                }
                // exe 产品名是 "UnrealGame" 这类通用名（或读不到）时，用工程名当显示名
                string label = LabelFromExe(launch, null);
                if (string.IsNullOrEmpty(label) || IsGenericName(label, launch))
                    label = project.Length > 0 ? project : info.Label;
                info.Label = label;
                info.AdapterPath = root;
                return info;
            }

            // 未知：给出文件夹名 + 猜一个 exe（调用方兜底手动选适配器）
            info.LaunchExe = info.LaunchExe ?? PickExe(root);
            info.Label = LabelFromExe(info.LaunchExe, info.Label);
            return info;
        }

        // ================= 辅助（全部只读文件名/目录结构） =================

        private static EngineInfo Unknown(string root, string explicitExe = null)
        {
            root = TrimEndSep(root ?? "");
            var info = new EngineInfo { Root = root, Label = FolderName(root), AdapterPath = root, LaunchExe = explicitExe ?? "" };
            if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
            {
                if (string.IsNullOrEmpty(info.LaunchExe)) info.LaunchExe = PickExe(root);
                info.Label = LabelFromExe(info.LaunchExe, info.Label);
            }
            return info;
        }

        private static string TrimEndSep(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string r = p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (r.Length == 2 && r[1] == ':') r += Path.DirectorySeparatorChar;
            return r;
        }

        private static string FolderName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "未命名游戏";
            try
            {
                string n = Path.GetFileName(TrimEndSep(path));
                return string.IsNullOrEmpty(n) ? path : n;
            }
            catch { return path; }
        }

        private static bool HasFiles(string dir, string pattern)
        {
            try { return Directory.Exists(dir) && Directory.GetFiles(dir, pattern).Length > 0; }
            catch { return false; }
        }

        private static string FindDirEnding(string[] dirs, string suffix)
        {
            for (int i = 0; i < dirs.Length; i++)
            {
                string name = Path.GetFileName(dirs[i]);
                if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return dirs[i];
            }
            return null;
        }

        private static string PickExisting(params string[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            }
            return null;
        }

        /// <summary>猜一个主 exe：排除卸载/运行库/崩溃上报，取体积最大的那个。</summary>
        private static string PickExe(string root)
        {
            try
            {
                string[] exes = Directory.GetFiles(root, "*.exe");
                string best = null;
                long bestSize = -1;
                for (int i = 0; i < exes.Length; i++)
                {
                    string lower = Path.GetFileName(exes[i]).ToLowerInvariant();
                    if (lower.StartsWith("unins") || lower.StartsWith("vcredist") || lower.StartsWith("crash")
                        || lower.StartsWith("unitycrashhandler") || lower.StartsWith("dxsetup") || lower.StartsWith("setup")
                        || lower.StartsWith("install") || lower.Contains("easyanticheat") || lower.Contains("battleye"))
                        continue;
                    long size = 0;
                    try { size = new FileInfo(exes[i]).Length; } catch { }
                    if (size > bestSize) { bestSize = size; best = exes[i]; }
                }
                return best;
            }
            catch { return null; }
        }

        private static string LabelFromExe(string exe, string fallback)
        {
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                try
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                    string name = CleanName(v.ProductName);
                    if (name.Length == 0) name = CleanName(v.FileDescription);
                    if (name.Length > 0 && !IsGenericName(name, exe)) return name;
                }
                catch { }
            }
            return fallback;
        }

        private static string CleanName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int nl = s.IndexOfAny(new[] { '\r', '\n' });
            if (nl >= 0) s = s.Substring(0, nl);
            s = s.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            if (s.Length > 60) s = s.Substring(0, 60);
            return s;
        }

        private static bool IsGenericName(string name, string exe)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string lower = name.ToLowerInvariant();
            if (lower == "game" || lower == "unity" || lower == "unityplayer" || lower == "nw" || lower == "nw.js"
                || lower == "unreal engine" || lower == "unrealgame" || lower == "bootstrappackagedgame"
                || lower == "mono" || lower == "electron"
                || lower == "wolf rpg editor" || lower == "wolf rpg") return true;
            try
            {
                if (!string.IsNullOrEmpty(exe)
                    && string.Equals(name, Path.GetFileNameWithoutExtension(exe), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }
            return false;
        }

        private static string FindUeShippingExe(string root)
        {
            try
            {
                string[] dirs = Directory.GetDirectories(root);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string n = Path.GetFileName(dirs[i]);
                    if (string.Equals(n, "Engine", StringComparison.OrdinalIgnoreCase)) continue;
                    string bin = Path.Combine(dirs[i], "Binaries", "Win64");
                    if (!Directory.Exists(bin)) continue;
                    string[] exes = Directory.GetFiles(bin, "*-Win64-Shipping.exe");
                    if (exes.Length > 0) return exes[0];
                }
                string rootBin = Path.Combine(root, "Binaries", "Win64");
                if (Directory.Exists(rootBin))
                {
                    string[] exes = Directory.GetFiles(rootBin, "*-Win64-Shipping.exe");
                    if (exes.Length > 0) return exes[0];
                }
            }
            catch { }
            return null;
        }

        private static string FindFile(string dir, string fileName, int maxDepth)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || maxDepth < 0) return null;
            try
            {
                string direct = Path.Combine(dir, fileName);
                if (File.Exists(direct)) return direct;
                if (maxDepth == 0) return null;
                string[] subs = Directory.GetDirectories(dir);
                for (int i = 0; i < subs.Length; i++)
                {
                    string hit = FindFile(subs[i], fileName, maxDepth - 1);
                    if (hit != null) return hit;
                }
            }
            catch { }
            return null;
        }

        /// <summary>在目录树里找同名文件，取最新修改的那个（如 Wolf 存档槽 / 多份 SaveData1.json）。</summary>
        private static string FindLatestFile(string dir, string fileName, int maxDepth)
        {
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            FindLatestFileRec(dir, fileName, maxDepth, ref best, ref bestTime);
            return best;
        }

        private static void FindLatestFileRec(string dir, string fileName, int maxDepth, ref string best, ref DateTime bestTime)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || maxDepth < 0) return;
            try
            {
                string direct = Path.Combine(dir, fileName);
                if (File.Exists(direct))
                {
                    DateTime t = File.GetLastWriteTimeUtc(direct);
                    if (best == null || t > bestTime) { best = direct; bestTime = t; }
                }
                if (maxDepth == 0) return;
                string[] subs = Directory.GetDirectories(dir);
                for (int i = 0; i < subs.Length; i++)
                    FindLatestFileRec(subs[i], fileName, maxDepth - 1, ref best, ref bestTime);
            }
            catch { }
        }

        private static string OtousanSavePath()
        {
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(profile)) return null;
                return Path.Combine(profile, "AppData", "LocalLow", "猫3", "理想のおとうさん", "SaveData_Option.json");
            }
            catch { return null; }
        }

        private static string RomanticSavePath()
        {
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(profile)) return null;
                return Path.Combine(profile, "AppData", "LocalLow", "Salamander", "RE", "GameFrameworkSetting.dat");
            }
            catch { return null; }
        }
    }
}
