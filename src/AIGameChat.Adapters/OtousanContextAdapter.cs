using System;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「理想のおとうさん ～愛娘との同棲生活～」存档适配器（L0 存档级，纯 C#，不依赖引擎）。
    /// 存档是选项+元数据 JSON（LocalLow/猫3/理想のおとうさん/SaveData_Option.json），信息较薄：
    /// 只有好感值（可能为 null）+ 事件旗标 + 各槽位时间戳。字段缺失/未开局一律降级，不抛异常。
    /// </summary>
    public class OtousanContextAdapter : IContextAdapter
    {
        private readonly string _json;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;

        public OtousanContextAdapter(string saveJson, string characterName = "她", string playerName = "爸爸", string characterId = "sayu")
        {
            _json = saveJson ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "sayu" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "爸爸" : playerName;
        }

        public static OtousanContextAdapter FromFile(string path, string characterName = "她", string playerName = "爸爸", string characterId = "sayu")
        {
            string json = "";
            try { json = System.IO.File.ReadAllText(path); }
            catch { }
            return new OtousanContextAdapter(json, characterName, playerName, characterId);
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

            ctx.CharacterColor = "#ffb3c7";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            JObject o = null;
            try { if (!string.IsNullOrWhiteSpace(_json)) o = JObject.Parse(_json); }
            catch { }

            if (o == null) return ctx;

            // 好感（可能 null = 未开局）
            JToken likeToken = o["Character_Status_Like"];
            bool hasLike = likeToken != null && likeToken.Type == JTokenType.Integer;
            int like = hasLike ? (int)likeToken : 0;
            int tier = HikikomoriContextAdapter.LikeToTier(like); // 复用同一档位映射
            ctx.RelationshipTier = tier;
            ctx.Relationship = hasLike
                ? "关系档位 " + tier + "/4（好感 " + like + "/1000）"
                : "故事还没开始，你们之间还很陌生";

            // 场景
            ctx.Scene = "同居的家";
            ctx.Location = "家里";
            ctx.CurrentActivity = "就在家里";
            ctx.Outfit = "日常居家穿着";
            ctx.GameTime = "";

            // 进度：事件旗标
            int events = CountTrueEvent(o);
            ctx.PlayerContext = "已完成事件 " + events + " 个";

            // 是否根本没开过档
            if (!HasAnySave(o))
                ctx.PlayerContext += "（尚无存档，故事还未开始）";

            ctx.Extra["like"] = like;
            ctx.Extra["events_completed"] = events;
            ctx.Extra["has_save"] = HasAnySave(o);

            ctx.WorldBackground = "父女同居生活的养成游戏，日常在同一个屋檐下相处。";
            return ctx;
        }

        /// <summary>统计所有 EventComplete 开头的布尔旗标为 true 的数量。</summary>
        public static int CountTrueEvent(JObject o)
        {
            if (o == null) return 0;
            int n = 0;
            foreach (JProperty p in o.Properties())
                if (p.Name.StartsWith("EventComplete", StringComparison.Ordinal) && p.Value.Type == JTokenType.Boolean && (bool)p.Value) n++;
            return n;
        }

        /// <summary>是否至少有一个槽位有存档（LastDateTime 里出现真实时间而非占位符）。</summary>
        public static bool HasAnySave(JObject o)
        {
            JToken last = o?["LastDateTime"];
            if (last == null || last.Type != JTokenType.Object) return false;
            foreach (JProperty p in ((JObject)last).Properties())
            {
                string v = p.Value.Type == JTokenType.String ? (string)p.Value : null;
                if (!string.IsNullOrEmpty(v) && v != "-----------") return true;
            }
            return false;
        }
    }
}
