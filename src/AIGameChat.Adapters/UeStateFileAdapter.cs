using System;
using System.Collections.Generic;
using System.IO;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「夏之音」（GalHome，UE5.2）运行时状态适配器（UE 引擎的 L2 桥）。
    ///
    /// 数据来源：UE4SS 注入游戏后，由 Lua 模组（framework/src/AIGameChat.Ue4ss）通过 UE 反射读
    /// StatusManagerSubsystem / GameTimeSubsystem / EnvironmentControlSubsystem 等，周期性写出
    /// <c>AIGameChat_state.json</c>。本适配器读这份 JSON → 映射成标准 GameContext。
    ///
    /// 文件不存在 / 解析失败 → 返回 null，交给 FallbackContextAdapter 走下一层（L0 存档）。
    /// </summary>
    public class UeStateFileAdapter : IContextAdapter
    {
        private readonly string _path;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;

        public UeStateFileAdapter(string path, string characterName = "莲华", string playerName = "你",
            string characterId = "heroine")
        {
            _path = path ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "heroine" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "你" : playerName;
        }

        public static UeStateFileAdapter FromPath(string path, string characterName = "莲华", string playerName = "你",
            string characterId = "heroine")
        {
            return new UeStateFileAdapter(path, characterName, playerName, characterId);
        }

        public GameContext ReadState()
        {
            string file = ResolveStateFile(_path);
            if (file == null) return null;

            JObject o;
            try
            {
                string json = File.ReadAllText(file);
                if (string.IsNullOrWhiteSpace(json)) return null;
                o = JObject.Parse(json);
            }
            catch
            {
                return null;
            }

            double fav = GetDouble(o, "favorability", 0);
            int level = Math.Max(1, Math.Min(4, GetInt(o, "favorabilityLevel", 1)));
            int ecchiLevel = GetInt(o, "ecchiLevel", 1);
            double ecchiVal = GetDouble(o, "totalEcchiValue", 0);
            double zeccho = GetDouble(o, "zecchoValue", 0);
            int otokoLevel = GetInt(o, "otokoLevel", 1);
            int money = GetInt(o, "money", 0);
            double time = GetDouble(o, "time", 0);
            string storyTag = GetString(o, "storyTag");
            if (storyTag == "None" || storyTag == "null") storyTag = "";
            string weather = GetString(o, "weather");
            string timePhase = GetString(o, "timePhase");
            long ts = GetLong(o, "ts", 0);

            GameContext ctx = new GameContext
            {
                CharacterId = _characterId,
                Language = "zh",
                CharacterName = _characterName,
                PlayerName = _playerName,
                RelationshipTier = level,
                Scene = "夏之音的世界",
                Location = "就在你身边",
                CurrentActivity = string.IsNullOrEmpty(storyTag) ? "和你在一起" : "剧情：" + storyTag,
                Outfit = "夏日穿着",
                Mood = MoodForLevel(level),
                Relationship = "好感度 " + Fmt(fav) + "（好感等级 " + level + "/4；情色等级 " + ecchiLevel + "；乙女等级 " + otokoLevel + "）",
                WorldBackground = "夏日海边小镇的恋爱视觉小说世界。"
            };

            ctx.CharacterColor = "#ff9fb2";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            ctx.GameTime = time > 0 ? "游戏内时间计数 " + Fmt(time) : "";
            string weatherZh = WeatherToZh(weather);
            string phaseZh = TimePhaseToZh(timePhase);
            if (!string.IsNullOrEmpty(weatherZh)) ctx.Extra["weather"] = weatherZh;
            if (!string.IsNullOrEmpty(phaseZh)) ctx.Extra["time_phase"] = phaseZh;
            if (!string.IsNullOrEmpty(storyTag)) ctx.Extra["story_tag"] = storyTag;
            ctx.Extra["favorability"] = fav;
            ctx.Extra["favorability_level"] = level;
            ctx.Extra["ecchi_level"] = ecchiLevel;
            ctx.Extra["ecchi_value"] = ecchiVal;
            ctx.Extra["zeccho_value"] = zeccho;
            ctx.Extra["otoko_level"] = otokoLevel;
            ctx.Extra["money"] = money;
            ctx.Extra["ue_ts"] = ts;

            ctx.Tags.Add("UE4SS 运行时");
            return ctx;
        }

        /// <summary>解析状态文件路径：支持直接给 .json、给目录（自动找 ue4ss/AIGameChat_state.json 等）。</summary>
        public static string ResolveStateFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (File.Exists(path))
                    return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? path : null;

                if (!Directory.Exists(path)) return null;

                string[] candidates =
                {
                    Path.Combine(path, "AIGameChat_state.json"),
                    Path.Combine(path, "ue4ss", "AIGameChat_state.json"),
                    Path.Combine(path, "Binaries", "Win64", "AIGameChat_state.json"),
                    Path.Combine(path, "Binaries", "Win64", "ue4ss", "AIGameChat_state.json"),
                    Path.Combine(path, "GalHome", "Binaries", "Win64", "AIGameChat_state.json"),
                    Path.Combine(path, "GalHome", "Binaries", "Win64", "ue4ss", "AIGameChat_state.json")
                };
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                foreach (string c in candidates)
                {
                    if (!File.Exists(c)) continue;
                    DateTime t = File.GetLastWriteTimeUtc(c);
                    if (t > bestTime) { bestTime = t; best = c; }
                }
                if (best != null) return best;
            }
            catch { }
            return null;
        }

        /// <summary>EWeatherTag → 中文（Unknown 原样返回）。</summary>
        public static string WeatherToZh(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw == "Default" || raw == "0") return "";
            switch (raw)
            {
                case "Sunny": return "晴天";
                case "Rainy": return "下雨";
                case "Thunder": return "雷雨";
                default: return raw;
            }
        }

        /// <summary>ETimeTag → 中文（Unknown 原样返回）。</summary>
        public static string TimePhaseToZh(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw == "Default" || raw == "0") return "";
            switch (raw)
            {
                case "Morning": return "早上";
                case "Noon": return "中午";
                case "Evening": return "傍晚";
                case "Night": return "夜晚";
                default: return raw;
            }
        }

        public static string MoodForLevel(int level)
        {
            switch (level)
            {
                case 1: return "有些拘谨";
                case 2: return "渐渐放松";
                case 3: return "亲近";
                case 4: return "非常亲密";
                default: return "平静";
            }
        }

        private static string Fmt(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9) return Math.Round(v).ToString("0");
            return v.ToString("0.##");
        }

        private static double GetDouble(JObject o, string key, double def)
        {
            JToken t = o[key];
            if (t == null) return def;
            try { return (double)t; } catch { return def; }
        }

        private static int GetInt(JObject o, string key, int def)
        {
            JToken t = o[key];
            if (t == null) return def;
            try { return (int)t; } catch { return def; }
        }

        private static long GetLong(JObject o, string key, long def)
        {
            JToken t = o[key];
            if (t == null) return def;
            try { return (long)t; } catch { return def; }
        }

        private static string GetString(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null) return "";
            return t.ToString();
        }
    }
}
