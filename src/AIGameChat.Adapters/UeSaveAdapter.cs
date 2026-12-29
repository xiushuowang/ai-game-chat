using System;
using System.Collections.Generic;
using System.IO;
using AIGameChat.Adapters.Ue;
using AIGameChat.Core;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// Unreal Engine「GVAS 存档」通用适配器（存档级读取，纯 C#）。
    ///
    /// 数据来源：UE 的 SaveGame 文件（*.sav，GVAS 格式）。GvasReader 解析出属性树后，
    /// 用「常见字段名」做启发式映射（Day / Chapter / Money / Progress 角色表 / Plans 计划表 /
    /// Summary 摘要），把结果翻译成标准 GameContext。
    ///
    /// 对《ThreeGals》（UE 5.8）的 GalSaveGame 做了完整字段映射（Reia / Nico / Yua 三位角色、
    /// 好感、心之等级、同住计划、Otoko 点数等）；其它 UE 游戏若没有这些字段，退化为默认人设。
    /// 读不到 / 解析失败 / 版本不支持 → 返回默认上下文（不抛异常）。
    ///
    /// 路径参数支持：游戏目录（自动找 %LOCALAPPDATA%\&lt;工程&gt;\Saved\SaveGames 或随包的「存档」目录）、
    /// 存档目录、或任意 .sav 文件。
    /// </summary>
    public class UeSaveAdapter : IContextAdapter, ITargetAwareAdapter
    {
        private static readonly string[] Palette =
        {
            "#ff9fb2", "#8fd3ff", "#ffc27a", "#c9a7ff", "#a8e6cf", "#9ad0ff"
        };

        private readonly string _path;
        private readonly string _playerName;

        public UeSaveAdapter(string path = null, string playerName = "你")
        {
            _path = path ?? "";
            _playerName = string.IsNullOrEmpty(playerName) ? "你" : playerName;
        }

        public static UeSaveAdapter FromPath(string path, string playerName = "你")
        {
            return new UeSaveAdapter(path, playerName);
        }

        public GameContext ReadState()
        {
            return ReadStateFor(null);
        }

        public GameContext ReadStateFor(string npcId)
        {
            GameContext ctx = new GameContext
            {
                CharacterId = "heroine",
                CharacterName = "她",
                PlayerName = _playerName,
                Language = "zh",
                RelationshipTier = 1,
                Scene = "Unreal 引擎游戏",
                Location = "",
                CurrentActivity = "就在你身边",
                Outfit = "",
                Mood = "平静",
                WorldBackground = "由 Unreal Engine 构建的游戏世界。",
                Relationship = "关系档位 1/4（未找到可解析的 UE 存档，使用默认人设）"
            };
            ctx.Extra["engine"] = "Unreal Engine";
            ctx.Extra["save_readable"] = false;

            string savePath = ResolveSaveFile(_path);
            if (savePath == null) return ctx;

            GvasSave save;
            try
            {
                if (!GvasReader.TryParse(File.ReadAllBytes(savePath), out save)) return ctx;
            }
            catch
            {
                return ctx;
            }

            ctx.Extra["save_file"] = Path.GetFileName(savePath);
            ctx.Extra["save_class"] = save.ClassName ?? "";
            ctx.Extra["engine_version"] = save.EngineMajor + "." + save.EngineMinor + "." + save.EnginePatch;
            ctx.Extra["save_readable"] = true;

            GvasStruct root = save.Root;
            GvasStruct state = root.GetStruct("State") ?? root;
            GvasStruct summary = root.GetStruct("Summary");

            long? day = First(state.GetInt("Day"), summary != null ? summary.GetInt("Day") : null);
            long? chapter = First(state.GetInt("Chapter"), summary != null ? summary.GetInt("Chapter") : null);
            long? money = First(state.GetInt("Money"), summary != null ? summary.GetInt("Money") : null);
            string chapterTitle = summary != null ? (summary.GetString("ChapterTitle") ?? "") : "";
            if (chapterTitle == "None") chapterTitle = "";

            // 工程名（/Script/ThreeGals.GalSaveGame → ThreeGals）作为游戏场景名
            string project = ProjectFromClass(save.ClassName);
            if (!string.IsNullOrEmpty(project))
            {
                ctx.Scene = project;
                ctx.WorldBackground = "《" + project + "》的世界。";
            }

            // ---- 角色表（Progress）----
            List<CharState> chars = ReadCharacters(state, summary);

            // ---- 目标角色 ----
            CharState target = null;
            if (chars.Count > 0)
            {
                if (!string.IsNullOrEmpty(npcId))
                {
                    for (int i = 0; i < chars.Count; i++)
                    {
                        CharState c = chars[i];
                        if (string.Equals(c.Id, npcId, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(c.Name, npcId, StringComparison.OrdinalIgnoreCase))
                        {
                            target = c;
                            break;
                        }
                    }
                }
                if (target == null) target = chars[0];

                ctx.CharacterId = target.Id;
                ctx.CharacterName = target.Name;
                ctx.CharacterColor = target.Color;
                ctx.AvailableNpcs.Clear();
                for (int i = 0; i < chars.Count; i++)
                    ctx.AvailableNpcs.Add(new NpcRef { Id = chars[i].Id, Name = chars[i].Name, Color = chars[i].Color });
            }

            // ---- 时间 ----
            if (day.HasValue)
            {
                string t = "第 " + day.Value + " 天";
                if (chapter.HasValue) t += " · 第 " + chapter.Value + " 章";
                if (!string.IsNullOrEmpty(chapterTitle)) t += "「" + chapterTitle + "」";
                ctx.GameTime = t;
            }

            // ---- 玩家状态 ----
            var pc = new List<string>();
            if (money.HasValue) pc.Add("持有金钱 " + money.Value);
            long? otoko = state.GetInt("OtokoPoints");
            if (otoko.HasValue) pc.Add("Otoko 点数 " + otoko.Value);
            long? stock = state.GetInt("OtokoStock");
            if (stock.HasValue) pc.Add("Otoko 库存 " + stock.Value);
            double? charge = state.GetDouble("OtokoCharge");
            if (charge.HasValue) pc.Add("Otoko 充能 " + Fmt(charge.Value));
            ctx.PlayerContext = string.Join("；", pc);

            // ---- 目标角色状态 / 关系 ----
            if (target != null)
            {
                string spot = SpotToZh(target.HomeSpot);
                string activity;
                if (target.Gone) activity = "暂时出门了";
                else if (spot.Length > 0) activity = "在" + spot + (target.Pajama ? "，穿着睡衣" : "");
                else activity = target.Pajama ? "在家里，穿着睡衣" : "在家里";

                ctx.Location = spot;
                ctx.CurrentActivity = activity;
                ctx.Outfit = target.Pajama ? "睡衣" : "居家便服";
                ctx.Mood = MoodForHearts(target.Hearts);
                int tier = TierForHearts(target.Hearts);
                ctx.RelationshipTier = tier;

                var rel = new List<string>();
                rel.Add(target.Name + "对玩家的好感（Affection）" + target.Affection);
                if (target.Hearts > 0) rel.Add("心之等级 " + target.Hearts + "/6");
                if (target.ClearedAdvs.Count > 0) rel.Add("已通关个人剧情 " + target.ClearedAdvs.Count + " 段");
                if (target.AbsentDays > 0) rel.Add("已缺席 " + target.AbsentDays + " 天");
                if (!string.IsNullOrEmpty(target.StayLevel)) rel.Add("同住等级 " + target.StayLevel);
                ctx.Relationship = string.Join("；", rel) + "（关系档位 " + tier + "/4）";

                ctx.Extra["affection"] = target.Affection;
                ctx.Extra["hearts"] = target.Hearts;

                // 身边的人
                for (int i = 0; i < chars.Count; i++)
                {
                    CharState c = chars[i];
                    if (ReferenceEquals(c, target)) continue;
                    string cSpot = SpotToZh(c.HomeSpot);
                    ctx.Others.Add(new OtherCharacter
                    {
                        Name = c.Name,
                        Relation = "好感 " + c.Affection + (c.Hearts > 0 ? "（心之等级 " + c.Hearts + "）" : ""),
                        InScene = c.Visitor,
                        State = c.Gone ? "出门了" : cSpot
                    });
                }
            }

            // ---- Extra（透传数值）----
            if (day.HasValue) ctx.Extra["day"] = day.Value;
            if (chapter.HasValue) ctx.Extra["chapter"] = chapter.Value;
            if (!string.IsNullOrEmpty(chapterTitle)) ctx.Extra["chapter_title"] = chapterTitle;
            if (money.HasValue) ctx.Extra["money"] = money.Value;
            if (otoko.HasValue) ctx.Extra["otoko_points"] = otoko.Value;
            ctx.Tags.Add("UE 存档（GVAS）");
            return ctx;
        }

        // ================= 角色表解析 =================

        private sealed class CharState
        {
            public string Id;
            public string Name;
            public string Color = "";
            public long Affection;
            public long Hearts;
            public long AbsentDays;
            public readonly List<string> ClearedAdvs = new List<string>();
            public string StayLevel = "";
            public string HomeSpot = "";
            public string NightDuty = "";
            public bool Gone;
            public bool Pajama;
            public bool Visitor;
        }

        private static List<CharState> ReadCharacters(GvasStruct state, GvasStruct summary)
        {
            var order = new List<CharState>();

            // Progress：Map<Enum(角色ID), Struct(Affection / AbsentDays / ClearedAdvs ...)>
            MapPairs(state, "Progress", (rawKey, val) =>
            {
                string name = CleanEnum(rawKey);
                if (name.Length == 0) return;
                CharState cs = FindOrAdd(order, name);
                GvasStruct p = val != null ? val.AsStruct() : null;
                if (p == null) return;
                cs.Affection = p.GetInt("Affection") ?? 0;
                cs.AbsentDays = p.GetInt("AbsentDays") ?? 0;
                GvasValue cleared = p.Get("ClearedAdvs");
                if (cleared != null && cleared.Items != null)
                {
                    for (int i = 0; i < cleared.Items.Count; i++)
                    {
                        string s = cleared.Items[i].AsString();
                        if (!string.IsNullOrEmpty(s)) cs.ClearedAdvs.Add(s);
                    }
                }
            });

            // Plans：Map<Enum(角色ID), Struct(StayLevel / HomeSpot / NightDuty / bGone / bPajama ...)>
            MapPairs(state, "Plans", (rawKey, val) =>
            {
                string name = CleanEnum(rawKey);
                if (name.Length == 0) return;
                GvasStruct p = val != null ? val.AsStruct() : null;
                if (p == null) return;
                CharState cs = FindOrAdd(order, name);
                cs.StayLevel = CleanEnum(p.GetString("StayLevel") ?? "");
                cs.HomeSpot = CleanEnum(p.GetString("HomeSpot") ?? "");
                cs.NightDuty = CleanEnum(p.GetString("NightDuty") ?? "");
                GvasValue gone = p.Get("bGone");
                cs.Gone = gone != null && gone.Bool;
                GvasValue pajama = p.Get("bPajama");
                cs.Pajama = pajama != null && pajama.Bool;
            });

            // Visitors：Array<Enum(角色ID)>
            if (state != null)
            {
                GvasValue visitors = state.Get("Visitors");
                if (visitors != null && visitors.Items != null)
                {
                    for (int i = 0; i < visitors.Items.Count; i++)
                    {
                        string name = CleanEnum(visitors.Items[i].AsString() ?? "");
                        if (name.Length == 0) continue;
                        FindOrAdd(order, name).Visitor = true;
                    }
                }
            }

            // 心之等级：Summary.Hearts<Name>（如 HeartsReia）
            for (int i = 0; i < order.Count; i++)
            {
                CharState cs = order[i];
                cs.Id = cs.Name.ToLowerInvariant();
                cs.Color = Palette[i % Palette.Length];
                if (summary != null)
                {
                    long? h = summary.GetInt("Hearts" + cs.Name);
                    if (h.HasValue) cs.Hearts = h.Value;
                }
            }
            return order;
        }

        private delegate void MapVisitor(string key, GvasValue value);

        private static void MapPairs(GvasStruct s, string name, MapVisitor visit)
        {
            if (s == null) return;
            GvasValue v = s.Get(name);
            if (v == null || v.Map == null) return;
            for (int i = 0; i < v.Map.Count; i++)
            {
                GvasPair pair = v.Map[i];
                string key = pair.Key != null ? (pair.Key.AsString() ?? "") : "";
                visit(key, pair.Value);
            }
        }

        private static CharState FindOrAdd(List<CharState> list, string name)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase)) return list[i];
            var cs = new CharState { Name = name };
            list.Add(cs);
            return cs;
        }

        /// <summary>"EGalCharId::Reia" / "EGalSpot::Sofa" → "Reia" / "Sofa"（无前缀原样返回）。</summary>
        public static string CleanEnum(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            int i = raw.LastIndexOf("::", StringComparison.Ordinal);
            string s = i >= 0 ? raw.Substring(i + 2) : raw;
            return s == "None" ? "" : s;
        }

        /// <summary>"/Script/ThreeGals.GalSaveGame" → "ThreeGals"。</summary>
        public static string ProjectFromClass(string className)
        {
            if (string.IsNullOrEmpty(className)) return "";
            string s = className;
            const string script = "/Script/";
            int p = s.IndexOf(script, StringComparison.OrdinalIgnoreCase);
            if (p >= 0) s = s.Substring(p + script.Length);
            int dot = s.IndexOf('.');
            if (dot > 0) s = s.Substring(0, dot);
            return s.Trim();
        }

        // ================= 枚举 → 中文（未知值原样返回） =================

        public static string SpotToZh(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            switch (raw)
            {
                case "Sofa": return "沙发";
                case "LowTable": return "矮桌边";
                case "Bed": return "床边";
                case "Bath": return "浴室";
                case "Toilet": return "洗手间";
                case "Kitchen": return "厨房";
                case "Living": return "客厅";
                case "Entrance": return "玄关";
                case "Garden": return "院子";
                case "None": return "";
                default: return raw;
            }
        }

        public static int TierForHearts(long hearts)
        {
            if (hearts >= 5) return 4;
            if (hearts >= 3) return 3;
            if (hearts >= 1) return 2;
            return 1;
        }

        public static string MoodForHearts(long hearts)
        {
            if (hearts >= 5) return "非常亲密";
            if (hearts >= 3) return "亲近";
            if (hearts >= 1) return "渐渐放松";
            return "有些拘谨";
        }

        private static long? First(long? a, long? b)
        {
            return a.HasValue ? a : b;
        }

        private static string Fmt(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9) return Math.Round(v).ToString("0");
            return v.ToString("0.##");
        }

        // ================= 存档定位（可单测的纯逻辑） =================

        /// <summary>
        /// 把用户填的路径归一成一份 GVAS .sav 存档文件：
        ///   - 直接是 .sav → 用它；
        ///   - 存档目录 → 目录里最新修改的非 Global 存档；
        ///   - 游戏目录 → 优先 %LOCALAPPDATA%\&lt;工程&gt;\Saved\SaveGames（最新进度），
        ///     其次游戏目录下常见存档子目录（含随包的「存档\存档」），最后有限深度扫描。
        /// 找不到返回 null。
        /// </summary>
        public static string ResolveSaveFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                if (File.Exists(path))
                {
                    return string.Equals(Path.GetExtension(path), ".sav", StringComparison.OrdinalIgnoreCase) ? path : null;
                }
                if (!Directory.Exists(path)) return null;

                // 1) 目录里直接就有存档
                string best = PickBestSave(path);
                if (best != null) return best;

                // 2) 游戏运行后的最新进度一般在 %LOCALAPPDATA%\<工程名>\Saved\SaveGames
                string localDir = LocalAppDataSaveDir(path);
                best = PickBestSave(localDir);
                if (best != null) return best;

                // 3) 游戏目录里常见的存档子目录（含随包附带的「存档\存档」）
                string[] rels = { "SaveGames", "Saved\\SaveGames", "save", "Save", "存档\\存档", "存档" };
                for (int i = 0; i < rels.Length; i++)
                {
                    best = PickBestSave(Path.Combine(path, rels[i]));
                    if (best != null) return best;
                }

                // 4) 有限深度扫描（跳过引擎/资源这类大目录）
                return FindSaveRecursive(path, 3);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>在目录里挑最新的进度存档（跳过 Global 这样的设置类存档）。</summary>
        private static string PickBestSave(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            string[] files;
            try { files = Directory.GetFiles(dir, "*.sav"); }
            catch { return null; }
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (name.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                DateTime t = File.GetLastWriteTimeUtc(files[i]);
                if (best == null || t > bestTime) { best = files[i]; bestTime = t; }
            }
            return best;
        }

        private static string LocalAppDataSaveDir(string path)
        {
            string project = GuessProjectName(path);
            if (string.IsNullOrEmpty(project)) return null;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) return null;
            string dir = Path.Combine(local, project, "Saved", "SaveGames");
            return Directory.Exists(dir) ? dir : null;
        }

        /// <summary>猜 UE 工程名：优先从 *-Win64-Shipping.exe 的文件名取，退回目录名。</summary>
        public static string GuessProjectName(string path)
        {
            try
            {
                string exe = FindShippingExe(path, 4);
                if (!string.IsNullOrEmpty(exe))
                {
                    string n = Path.GetFileNameWithoutExtension(exe);
                    const string suffix = "-Win64-Shipping";
                    if (n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        return n.Substring(0, n.Length - suffix.Length);
                    return n;
                }
                if (!string.IsNullOrEmpty(path))
                {
                    string leaf = Path.GetFileName(path.TrimEnd('\\', '/'));
                    if (!string.IsNullOrEmpty(leaf)) return leaf;
                }
            }
            catch { }
            return "";
        }

        private static string FindShippingExe(string dir, int depth)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || depth < 0) return null;
            try
            {
                string[] direct = Directory.GetFiles(dir, "*-Win64-Shipping.exe");
                if (direct.Length > 0) return direct[0];
                if (depth == 0) return null;
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string leaf = Path.GetFileName(sub);
                    if (string.Equals(leaf, "Content", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(leaf, "Engine", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(leaf, "Plugins", StringComparison.OrdinalIgnoreCase)) continue;
                    string hit = FindShippingExe(sub, depth - 1);
                    if (hit != null) return hit;
                }
            }
            catch { }
            return null;
        }

        private static string FindSaveRecursive(string dir, int depth)
        {
            if (depth < 0 || !Directory.Exists(dir)) return null;
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.sav"))
                {
                    string name = Path.GetFileName(f);
                    if (name.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    DateTime t = File.GetLastWriteTimeUtc(f);
                    if (best == null || t > bestTime) { best = f; bestTime = t; }
                }
                if (best != null || depth == 0) return best;
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string leaf = Path.GetFileName(sub);
                    if (string.Equals(leaf, "Engine", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(leaf, "Content", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(leaf, "Plugins", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(leaf, "Binaries", StringComparison.OrdinalIgnoreCase)) continue;
                    string hit = FindSaveRecursive(sub, depth - 1);
                    if (hit == null) continue;
                    DateTime t = File.GetLastWriteTimeUtc(hit);
                    if (best == null || t > bestTime) { best = hit; bestTime = t; }
                }
            }
            catch { }
            return best;
        }
    }
}
