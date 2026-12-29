using System;
using System.Collections.Generic;
using System.Text;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「Romantic Escapades（极品采花郎）」存档适配器（L0 存档级，纯 C#）。
    /// 存档是自定义 GFS 容器（GameFrameworkSetting.dat）：二进制头 + 若干内嵌 JSON 对象。
    /// 关系数据在含 "Girls" 数组的那个 JSON 里：每个角色有 Favorability/FavorabilityStar(0..5)/Obey。
    /// </summary>
    public class RomanticEscapadesAdapter : IContextAdapter
    {
        private readonly byte[] _data;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;

        public RomanticEscapadesAdapter(byte[] data, string characterName = "她", string playerName = "主角", string characterId = "girl0")
        {
            _data = data ?? new byte[0];
            _characterId = string.IsNullOrEmpty(characterId) ? "girl0" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "主角" : playerName;
        }

        public static RomanticEscapadesAdapter FromFile(string path, string characterName = "她", string playerName = "主角", string characterId = "girl0")
        {
            byte[] data = new byte[0];
            try { data = System.IO.File.ReadAllBytes(path); }
            catch { }
            return new RomanticEscapadesAdapter(data, characterName, playerName, characterId);
        }

        public GameContext ReadState()
        {
            JObject main = FindMainObject(_data);
            return BuildContext(main, _characterName, _playerName, _characterId);
        }

        // ================= 可单测的纯逻辑 =================

        /// <summary>从 GFS 二进制里抽出所有 `{...}` JSON 对象文本（字符串感知，能跳过字符串里的括号）。</summary>
        public static List<string> ExtractJsonObjects(byte[] data)
        {
            List<string> result = new List<string>();
            if (data == null || data.Length == 0) return result;

            int n = data.Length;
            int i = 0;
            while (i < n)
            {
                if (data[i] != (byte)'{') { i++; continue; }
                int depth = 0;
                bool inString = false;
                bool escape = false;
                int start = i;
                while (i < n)
                {
                    byte c = data[i];
                    if (inString)
                    {
                        if (escape) escape = false;
                        else if (c == (byte)'\\') escape = true;
                        else if (c == (byte)'"') inString = false;
                    }
                    else
                    {
                        if (c == (byte)'"') inString = true;
                        else if (c == (byte)'{') depth++;
                        else if (c == (byte)'}')
                        {
                            depth--;
                            if (depth == 0)
                            {
                                result.Add(Encoding.UTF8.GetString(data, start, i - start + 1));
                                i++;
                                break;
                            }
                        }
                    }
                    i++;
                }
            }
            return result;
        }

        /// <summary>找到含 "Girls" 数组的主对象；找不到返回 null。</summary>
        public static JObject FindMainObject(byte[] data)
        {
            foreach (string s in ExtractJsonObjects(data))
            {
                try
                {
                    JObject o = JObject.Parse(s);
                    if (o["Girls"] != null) return o;
                }
                catch { }
            }
            return null;
        }

        public static GameContext BuildContext(JObject main, string characterName, string playerName, string characterId)
        {
            GameContext ctx = new GameContext
            {
                CharacterId = characterId,
                Language = "zh",
                CharacterName = string.IsNullOrEmpty(characterName) ? "她" : characterName,
                PlayerName = string.IsNullOrEmpty(playerName) ? "主角" : playerName,
                RelationshipTier = 1
            };

            ctx.CharacterColor = "#8fd3ff";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            if (main == null) return ctx;

            // 主角（第一个角色）的好感星级 / 顺从度
            int star = 0;
            int obey = 0;
            int girlsCount = 0;
            JToken girls = main["Girls"];
            if (girls != null && girls.Type == JTokenType.Array)
            {
                JArray arr = (JArray)girls;
                girlsCount = arr.Count;
                if (arr.Count > 0)
                {
                    JObject g0 = arr[0] as JObject;
                    if (g0 != null)
                    {
                        star = GetInt(g0, "FavorabilityStar");
                        obey = GetInt(g0, "Obey");
                    }
                }
            }

            int tier = StarToTier(star);
            ctx.RelationshipTier = tier;
            ctx.Relationship = "好感星级 " + star + "/5（顺从度 " + obey + "）";
            ctx.Mood = DescribeMood(tier);

            // 天数
            int day = GetInt(main, "Day");
            ctx.GameTime = day > 0 ? "第 " + day + " 天" : "";

            // 章节进度
            bool pass = GetBool(main, "IsPass");
            bool passS2 = GetBool(main, "IsPass_S2");
            string chapter = passS2 ? "已通关全部章节（二周目）" : (pass ? "主线已通关" : "主线进行中");

            ctx.Scene = "采花郎的世界";
            ctx.Location = "你身边";
            ctx.CurrentActivity = "就在你身边";
            ctx.Outfit = "日常穿着";

            ctx.PlayerContext = chapter + "；可互动的角色 " + girlsCount + " 位";

            ctx.WorldBackground = "古代仙侠题材的养成经营世界，你在其中修行、经营，并和多位角色相处。";

            ctx.Tags.Add(girlsCount > 0 ? "有 " + girlsCount + " 位角色" : "暂无角色");
            ctx.Extra["day"] = day;
            ctx.Extra["star"] = star;
            ctx.Extra["obey"] = obey;
            ctx.Extra["girls_count"] = girlsCount;
            ctx.Extra["is_pass"] = pass;
            ctx.Extra["is_pass_s2"] = passS2;

            return ctx;
        }

        /// <summary>好感星级(0..5) → 关系档位 1..4。</summary>
        public static int StarToTier(int star)
        {
            if (star >= 4) return 4;
            if (star >= 2) return 3;
            if (star >= 1) return 2;
            return 1;
        }

        public static string DescribeMood(int tier)
        {
            switch (tier)
            {
                case 1: return "还有些陌生";
                case 2: return "渐渐熟络";
                case 3: return "关系亲近";
                case 4: return "与你亲密无间";
                default: return "平静";
            }
        }

        private static int GetInt(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null) return 0;
            try { return (int)t; }
            catch { try { return (int)(double)t; } catch { return 0; } }
        }

        private static bool GetBool(JObject o, string key)
        {
            JToken t = o[key];
            return t != null && t.Type == JTokenType.Boolean && (bool)t;
        }
    }
}
