using System;
using System.Collections.Generic;
using System.Globalization;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// Ren'Py 游戏适配器（L0 存档级，纯 C#，不依赖 Ren'Py 运行时）。
    ///
    /// 适配方式：读 .save（zip + Python pickle）里的 store 变量，按「变量名启发式」映射到 GameContext：
    ///  - 名字含 love/affection/like/favor/trust/obey/好感 → 关系档位与关系描述
    ///  - 名字含 day/hour/time/chapter/route/scene → 时间/进度
    ///  - 名字含 outfit/cloth → 穿着；含 action/activity → 当前活动
    /// 其余标量变量原样放进 Extra（rpy.*），供提示词模板 {extra} 使用。
    ///
    /// 不同游戏的变量命名千差万别，启发式是「尽力而为」；读不到就回退默认值，绝不抛异常。
    /// </summary>
    public class RenpyContextAdapter : IContextAdapter
    {
        private readonly string _path;          // .save 文件，或搜索存档的目录
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;
        private readonly string _gameTitle;

        public RenpyContextAdapter(string path, string characterName = "她", string playerName = "你",
            string characterId = "renpy", string gameTitle = null)
        {
            _path = path ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "renpy" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "你" : playerName;
            _gameTitle = gameTitle;
        }

        public static RenpyContextAdapter FromPath(string path, string characterName = "她", string playerName = "你",
            string characterId = "renpy", string gameTitle = null)
        {
            return new RenpyContextAdapter(path, characterName, playerName, characterId, gameTitle);
        }

        public GameContext ReadState()
        {
            GameContext ctx = new GameContext
            {
                CharacterId = _characterId,
                Language = "zh",
                CharacterName = _characterName,
                PlayerName = _playerName,
                RelationshipTier = 1,
                Scene = _gameTitle ?? "Ren'Py 游戏",
                WorldBackground = "Ren'Py 视觉小说游戏" + (string.IsNullOrEmpty(_gameTitle) ? "" : "《" + _gameTitle + "》")
            };

            ctx.CharacterColor = "#a8e6cf";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });


            string savePath = RpySaveReader.FindSaveFile(_path);
            if (savePath == null)
            {
                ctx.CurrentActivity = "还没有找到存档，先按默认设定相处";
                ctx.Mood = "平静";
                return ctx;
            }

            RpySaveData data = RpySaveReader.Read(savePath);
            ctx.Extra["rpy_save_file"] = System.IO.Path.GetFileName(savePath);
            if (!string.IsNullOrEmpty(data.RenpyVersion)) ctx.Extra["rpy_version"] = data.RenpyVersion.Trim();

            // 存档元数据（明文 JSON）：章节名、游戏版本
            string saveName = TryGetJsonString(data.JsonMeta, "_save_name");
            string gameVersion = TryGetJsonString(data.JsonMeta, "_version");
            if (!string.IsNullOrEmpty(saveName)) ctx.Extra["rpy_save_name"] = saveName;
            if (!string.IsNullOrEmpty(gameVersion)) ctx.Extra["rpy_game_version"] = gameVersion;

            // 展平 store / persistent 里的标量变量（含一层嵌套）
            Dictionary<string, object> vars = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            Flatten(data.Store, "", vars, 0);
            Flatten(data.Persistent, "persistent.", vars, 0);

            if (vars.Count == 0)
            {
                ctx.CurrentActivity = !string.IsNullOrEmpty(saveName) ? "进度：" + saveName : "在游戏中";
                ctx.Mood = "平静";
                return ctx;
            }

            // ---------- 关系 / 好感 ----------
            List<string> affParts = new List<string>();
            double mainVal = double.NaN;
            string mainName = null;
            double mainMax = double.NaN;
            foreach (KeyValuePair<string, object> kv in vars)
            {
                if (!IsNumber(kv.Value)) continue;
                string n = kv.Key;
                if (n.IndexOf("max", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("min", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!LooksLikeAffection(n)) continue;

                double v = ToDouble(kv.Value);
                affParts.Add(n + "=" + Fmt(v));
                if (mainName == null || AffectionScore(n) > AffectionScore(mainName))
                {
                    mainName = n;
                    mainVal = v;
                }
            }
            if (mainName != null)
            {
                mainMax = FindMaxFor(vars, mainName, mainVal);
                ctx.RelationshipTier = TierFromFraction(mainVal / mainMax);
                ctx.Relationship = "好感类数值：" + string.Join("，", affParts) + "（" + mainName + " 相对上限 " + Fmt(mainMax) + " → 关系档位 " + ctx.RelationshipTier + "/4）";
                ctx.Mood = MoodForTier(ctx.RelationshipTier);
            }
            else
            {
                ctx.Mood = "平静";
            }

            // ---------- 时间 / 进度 / 地点 ----------
            List<string> timeParts = new List<string>();
            List<string> placeParts = new List<string>();
            List<string> outfitParts = new List<string>();
            List<string> actParts = new List<string>();

            foreach (KeyValuePair<string, object> kv in vars)
            {
                string n = kv.Key;
                if (!IsScalar(kv.Value)) continue;
                string s = ToText(kv.Value);
                if (string.IsNullOrEmpty(s)) continue;

                if (LooksLikeTime(n)) timeParts.Add(n + "=" + s);
                else if (LooksLikePlace(n)) placeParts.Add(n + "=" + s);
                else if (LooksLikeOutfit(n)) outfitParts.Add(s);
                else if (LooksLikeActivity(n)) actParts.Add(n + "=" + s);
            }

            ctx.GameTime = timeParts.Count > 0 ? string.Join("，", timeParts) : "";
            ctx.Location = placeParts.Count > 0 ? string.Join("，", placeParts)
                : (!string.IsNullOrEmpty(saveName) ? "存档进度：" + saveName : "");
            if (string.IsNullOrEmpty(ctx.Location)) ctx.Location = "游戏世界里";
            ctx.Outfit = outfitParts.Count > 0 ? string.Join("，", outfitParts) : "日常穿着";
            ctx.CurrentActivity = actParts.Count > 0 ? string.Join("，", actParts) : "在游戏中";

            // ---------- 其它标量变量进 Extra（限量，避免提示词爆炸） ----------
            int added = 0;
            foreach (KeyValuePair<string, object> kv in vars)
            {
                if (added >= 24) break;
                if (kv.Key.StartsWith("_", StringComparison.Ordinal)) continue;   // Ren'Py 内部变量，噪音多
                if (!IsScalar(kv.Value)) continue;
                string s = ToText(kv.Value);
                if (string.IsNullOrEmpty(s) || s.Length > 80) continue;
                ctx.Extra["rpy." + kv.Key] = s;
                added++;
            }

            ctx.Tags.Add("Ren'Py");
            return ctx;
        }

        // ================= 纯函数（可单测） =================

        public static int TierFromFraction(double fraction)
        {
            if (double.IsNaN(fraction)) return 1;
            if (fraction < 0.25) return 1;
            if (fraction < 0.50) return 2;
            if (fraction < 0.75) return 3;
            return 4;
        }

        public static string MoodForTier(int tier)
        {
            switch (tier)
            {
                case 1: return "有些拘谨";
                case 2: return "放松";
                case 3: return "亲近";
                case 4: return "很亲密";
                default: return "平静";
            }
        }

        /// <summary>根据好感变量名与其数值，猜一个合理的上限（100 / 1000 / 10000 三档）。</summary>
        public static double FindMaxFor(Dictionary<string, object> vars, string name, double value)
        {
            // 先找同名 + max 上限变量
            foreach (KeyValuePair<string, object> kv in vars)
            {
                if (!IsNumber(kv.Value)) continue;
                string n = kv.Key;
                if (n.IndexOf("max", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string stem = n.Replace("max", "").Replace("_", "").Replace(".", "");
                string target = name.Replace("_", "").Replace(".", "");
                if (stem.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    target.IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    double m = ToDouble(kv.Value);
                    if (m > 0) return m;
                }
            }
            // 其次按数值量级猜
            if (value <= 100) return 100;
            if (value <= 1000) return 1000;
            if (value <= 10000) return 10000;
            return value * 1.25;
        }

        // ================= 名字启发式 =================

        private static bool LooksLikeAffection(string n)
        {
            string s = n.ToLowerInvariant();
            return s.Contains("love") || s.Contains("affect") || s.Contains("affec") || s.Contains("favor")
                || s.Contains("favour") || s.Contains("like") || s.Contains("relation") || s.Contains("trust")
                || s.Contains("obey") || s.Contains("corrupt") || s.Contains("affinity")
                || n.Contains("好感") || n.Contains("爱情") || n.Contains("亲密");
        }

        private static int AffectionScore(string n)
        {
            string s = n.ToLowerInvariant();
            int score = 0;
            if (s.EndsWith("love") || s.EndsWith("affection") || s.EndsWith("好感") || s.EndsWith("好感度")) score += 3;
            if (s.Contains("love") || s.Contains("affection")) score += 2;
            if (s.Contains("好感")) score += 2;
            if (s.Contains("like")) score += 1;
            score -= s.Length / 10;
            return score;
        }

        private static bool LooksLikeTime(string n)
        {
            string s = n.ToLowerInvariant();
            if (s.Contains("time") && (s.Contains("play") || s.Contains("total"))) return false;
            return s.Contains("day") || s.Contains("hour") || s.Contains("minute") || s.Contains("date")
                || s.Contains("week") || s.Contains("month") || s.Contains("year") || s.Contains("time")
                || n.Contains("时间") || n.Contains("日期");
        }

        private static bool LooksLikePlace(string n)
        {
            string s = n.ToLowerInvariant();
            return s.Contains("chapter") || s.Contains("scene") || s.Contains("location") || s.Contains("place")
                || s.Contains("area") || s.Contains("route") || s.Contains("map") || s.Contains("stage")
                || n.Contains("章节") || n.Contains("场景") || n.Contains("地点");
        }

        private static bool LooksLikeOutfit(string n)
        {
            string s = n.ToLowerInvariant();
            return s.Contains("outfit") || s.Contains("cloth") || s.Contains("dress") || s.Contains("costume")
                || n.Contains("服装") || n.Contains("穿着");
        }

        private static bool LooksLikeActivity(string n)
        {
            string s = n.ToLowerInvariant();
            return s.Contains("action") || s.Contains("activity") || s.Contains("doing") || s.Contains("status")
                || n.Contains("状态") || n.Contains("活动");
        }

        // ================= 展平与取值 =================

        private static void Flatten(Dictionary<string, object> source, string prefix,
            Dictionary<string, object> target, int depth)
        {
            if (source == null) return;
            foreach (KeyValuePair<string, object> kv in source)
            {
                string name = prefix + kv.Key;
                object v = kv.Value;
                if (IsScalar(v))
                {
                    target[name] = v;
                    continue;
                }
                if (depth >= 1) continue;

                Dictionary<object, object> d = v as Dictionary<object, object>;
                if (d != null)
                {
                    if (d.Count > 60) continue; // 太大的是数据结构，不是状态
                    foreach (KeyValuePair<object, object> dkv in d)
                    {
                        string k = dkv.Key as string;
                        if (k == null) continue;
                        string sub = name + "." + k;
                        if (IsScalar(dkv.Value)) target[sub] = dkv.Value;
                    }
                    continue;
                }

                RpyStub stub = v as RpyStub;
                if (stub != null && stub.State.Count > 0 && stub.State.Count <= 60)
                {
                    foreach (KeyValuePair<object, object> dkv in stub.State)
                    {
                        string k = dkv.Key as string;
                        if (k == null) continue;
                        string sub = name + "." + k;
                        if (IsScalar(dkv.Value)) target[sub] = dkv.Value;
                    }
                }
            }
        }

        private static bool IsScalar(object v)
        {
            return v is string || v is long || v is int || v is double || v is float || v is bool || v is byte || v is short;
        }

        private static bool IsNumber(object v)
        {
            return v is long || v is int || v is double || v is float || v is byte || v is short;
        }

        private static double ToDouble(object v)
        {
            try
            {
                if (v is string s) return double.Parse(s, CultureInfo.InvariantCulture);
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }
            catch { return 0; }
        }

        private static string Fmt(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string ToText(object v)
        {
            if (v == null) return "";
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return Fmt(d);
            if (v is float f) return Fmt(f);
            return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        }

        private static string TryGetJsonString(string json, string key)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                JObject o = JObject.Parse(json);
                JToken t = o[key];
                if (t == null) return null;
                return t.Type == JTokenType.String ? (string)t : t.ToString();
            }
            catch { return null; }
        }
    }
}
