using System;
using System.Collections.Generic;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「理想のひきこもり生活 ～父娘イチャイチャ同棲～」存档适配器（L0 存档级，纯 C#，不依赖引擎）。
    /// 游戏存档是明文 JSON（RisoHiki_Data/SaveData/SaveSlot*/SaveData1.json），直接读字段填 GameContext。
    /// 字段缺失一律降级为默认值，不抛异常。
    /// </summary>
    public class HikikomoriContextAdapter : IContextAdapter
    {
        private readonly string _json;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;

        /// <param name="saveJson">存档 JSON 原文（便于测试直接注入）。</param>
        /// <param name="characterName">角色名（存档里没有名字字段，由调用方/配置传入）。</param>
        /// <param name="playerName">玩家名。</param>
        public HikikomoriContextAdapter(string saveJson, string characterName = "她", string playerName = "玩家", string characterId = "mai")
        {
            _json = saveJson ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "mai" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
        }

        public static HikikomoriContextAdapter FromFile(string path, string characterName = "她", string playerName = "玩家", string characterId = "mai")
        {
            string json = "";
            try { json = System.IO.File.ReadAllText(path); }
            catch { /* 读不到就空，走默认值 */ }
            return new HikikomoriContextAdapter(json, characterName, playerName, characterId);
        }

        public GameContext ReadState()
        {
            GameContext ctx = new GameContext
            {
                CharacterId = _characterId,
                Language = "zh",
                CharacterName = _characterName,
                PlayerName = _playerName,
                RelationshipTier = 1
            };

            ctx.CharacterColor = "#c9a7ff";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            JObject o = null;
            try { if (!string.IsNullOrWhiteSpace(_json)) o = JObject.Parse(_json); }
            catch { }

            if (o == null) return ctx;

            // 好感度 → 关系档位 1..4（游戏上限 1000）
            int like = GetInt(o, "Mai_Status_Like");
            int tier = LikeToTier(like);
            ctx.RelationshipTier = tier;
            ctx.Relationship = DescribeRelationship(tier, like);
            ctx.Mood = DescribeMood(tier);

            // 时间
            int month = GetInt(o, "currentMonth");
            int day = GetInt(o, "currentDay");
            int hour = GetInt(o, "currentHour");
            int minute = GetInt(o, "currentMinute");
            ctx.GameTime = month > 0 && day > 0
                ? month + "月" + day + "日 " + hour.ToString("00") + ":" + minute.ToString("00")
                : "";

            // 场景/位置：游戏是同居题材，主要在"家"里；区域码我们暂无中文映射，就如实给出
            int area = GetInt(o, "Mai_Status_Area");
            ctx.Scene = "同居的家";
            ctx.Location = area > 0 ? "家里的区域 " + area : "家里";

            // 活动：睡眠标记
            bool sleeping = GetBool(o, "Mai_Status_Sleep");
            ctx.CurrentActivity = sleeping ? "正在睡觉" : "就在家里";

            // 穿着（码值暂无映射，给通用描述）
            ctx.Outfit = "日常居家穿着";

            // 玩家侧信息
            int money = GetInt(o, "Player_Status_Money");
            ctx.PlayerContext = "家里生活费结余 " + money + " 元";

            // 进度：成就/事件旗标
            int ach = CountTrueFlags(o, "AchieveFlags");
            int ev = CountTrueEventPrefix(o, "Complete_Event");
            if (ach > 0 || ev > 0)
                ctx.PlayerContext += "；已达成成就 " + ach + " 项、完成事件 " + ev + " 个";

            // 在场角色
            int present = CountPresentCharacters(o);
            ctx.Tags.Add(present > 1 ? "有其他人在场" : "只有你们两人");

            ctx.Extra["like"] = like;
            ctx.Extra["area"] = area;
            ctx.Extra["money"] = money;
            ctx.Extra["achievements"] = ach;
            ctx.Extra["events_completed"] = ev;
            ctx.Extra["characters_present"] = present;

            ctx.WorldBackground = "父女同居生活的模拟养成游戏，日常在同一个屋檐下相处。";

            return ctx;
        }

        // ================= 纯函数（可单测） =================

        /// <summary>好感度(0..1000) → 关系档位 1..4。</summary>
        public static int LikeToTier(int like)
        {
            if (like >= 750) return 4;
            if (like >= 500) return 3;
            if (like >= 250) return 2;
            return 1;
        }

        public static string DescribeRelationship(int tier, int like)
        {
            string baseText;
            switch (tier)
            {
                case 1: baseText = "关系还很生疏"; break;
                case 2: baseText = "关系渐渐亲近"; break;
                case 3: baseText = "关系相当亲密"; break;
                case 4: baseText = "关系非常亲密、十分依赖你"; break;
                default: baseText = "关系档位 " + tier + "/4"; break;
            }
            return baseText + "（好感 " + like + "/1000）";
        }

        public static string DescribeMood(int tier)
        {
            switch (tier)
            {
                case 1: return "有些拘谨";
                case 2: return "放松";
                case 3: return "亲近、依赖";
                case 4: return "很黏你";
                default: return "平静";
            }
        }

        // ================= 内部工具 =================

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

        private static int CountTrueFlags(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null || t.Type != JTokenType.Object) return 0;
            int n = 0;
            foreach (JProperty p in ((JObject)t).Properties())
                if (p.Value.Type == JTokenType.Boolean && (bool)p.Value) n++;
            return n;
        }

        private static int CountTrueEventPrefix(JObject o, string prefix)
        {
            int n = 0;
            foreach (JProperty p in o.Properties())
                if (p.Name.StartsWith(prefix, StringComparison.Ordinal) && p.Value.Type == JTokenType.Boolean && (bool)p.Value) n++;
            return n;
        }

        private static int CountPresentCharacters(JObject o)
        {
            JToken t = o["CharacterPosition"];
            if (t == null || t.Type != JTokenType.Array) return 0;
            int n = 0;
            foreach (JToken item in (JArray)t)
            {
                JToken active = item["activeSelf"];
                if (active != null && active.Type == JTokenType.Boolean && (bool)active) n++;
            }
            return n;
        }
    }
}
