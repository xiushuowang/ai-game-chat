using System;
using System.Collections.Generic;
using System.IO;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// RPG Maker MV 适配器（NW.js 打包，纯 C#，读数据文件，不依赖引擎）。
    /// RPG Maker MV 的数据都是明文 JSON（data/System.json、Actors.json、MapInfos.json），
    /// 从中能拿到游戏标题、角色名、地图/地点名，用于构建人设与世界。
    /// 同一个适配器覆盖所有 RPG Maker MV 游戏（如「冬日狂想曲」「夏日狂想曲」）。
    /// </summary>
    public class RpgMakerMvAdapter : IContextAdapter
    {
        private readonly string _dataDir;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;

        public RpgMakerMvAdapter(string dataDir, string characterName = "她", string playerName = "主角", string characterId = "hero")
        {
            _dataDir = dataDir ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "hero" : characterId;
            _characterName = characterName ?? "";
            _playerName = string.IsNullOrEmpty(playerName) ? "主角" : playerName;
        }

        public static RpgMakerMvAdapter FromDir(string dataDir, string characterName = "她", string playerName = "主角", string characterId = "hero")
        {
            return new RpgMakerMvAdapter(ResolveDataDir(dataDir), characterName, playerName, characterId);
        }

        /// <summary>把「游戏目录 / www 目录 / data 目录」统一解析成数据目录（含 System.json 的那一层）。</summary>
        public static string ResolveDataDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try
            {
                if (File.Exists(Path.Combine(path, "System.json"))) return path;
                string p1 = Path.Combine(path, "data");
                if (File.Exists(Path.Combine(p1, "System.json"))) return p1;
                string p2 = Path.Combine(path, "www", "data");
                if (File.Exists(Path.Combine(p2, "System.json"))) return p2;
                string p3 = Path.Combine(path, "www");
                if (File.Exists(Path.Combine(p3, "System.json"))) return p3;
            }
            catch { }
            return path;
        }

        public GameContext ReadState()
        {
            JToken sys = ReadJson("System.json");
            JToken actors = ReadJson("Actors.json");
            JToken maps = ReadJson("MapInfos.json");
            return BuildContext(sys, actors, maps, _characterName, _playerName, _characterId);
        }

        // ================= 可单测的纯逻辑 =================

        public static GameContext BuildContext(JToken sys, JToken actors, JToken maps, string characterName, string playerName, string characterId)
        {
            GameContext ctx = new GameContext
            {
                CharacterId = string.IsNullOrEmpty(characterId) ? "hero" : characterId,
                Language = "zh",
                PlayerName = string.IsNullOrEmpty(playerName) ? "主角" : playerName,
                RelationshipTier = 1
            };

            string title = GetString(sys, "gameTitle");
            List<string> actorNames = GetNamedList(actors, "name");
            List<string> mapNames = GetNamedList(maps, "name");

            // 角色名：显式传入的名字优先；否则取第一个有名字的 Actor；最后回退默认
            string firstActor = actorNames.Count > 0 ? actorNames[0] : "";
            if (!string.IsNullOrEmpty(characterName))
                ctx.CharacterName = characterName;
            else if (!string.IsNullOrEmpty(firstActor))
                ctx.CharacterName = firstActor;
            else
                ctx.CharacterName = "她";

            ctx.Scene = string.IsNullOrEmpty(title) ? "RPG 世界" : title;
            ctx.Location = "游戏世界里";
            ctx.CurrentActivity = "就在你身边";
            ctx.Outfit = "日常穿着";
            ctx.Mood = "平静";
            ctx.Relationship = "冒险伙伴（关系档位 1/4）";

            string people = actorNames.Count > 0 ? string.Join("、", actorNames) : "伙伴";
            ctx.WorldBackground = "RPG 冒险游戏《" + (title ?? "冒险") + "》的世界，你和 " + people + " 一起生活、冒险。";

            if (mapNames.Count > 0)
            {
                ctx.PlayerContext = "可前往的地点：" + string.Join("、", mapNames.GetRange(0, Math.Min(8, mapNames.Count)));
                ctx.Tags.Add("有 " + mapNames.Count + " 个地点");
            }
            else
            {
                ctx.PlayerContext = "RPG 冒险旅程进行中";
            }

            ctx.CharacterColor = "#ffc27a";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            ctx.Extra["title"] = title ?? "";
            ctx.Extra["actor_count"] = actorNames.Count;
            ctx.Extra["map_count"] = mapNames.Count;

            return ctx;
        }

        private JToken ReadJson(string fileName)
        {
            if (string.IsNullOrEmpty(_dataDir)) return null;
            try
            {
                string path = Path.Combine(_dataDir, fileName);
                if (!File.Exists(path)) return null;
                return JToken.Parse(File.ReadAllText(path));
            }
            catch { return null; }
        }

        private static string GetString(JToken o, string key)
        {
            JToken t = o?[key];
            if (t == null || t.Type != JTokenType.String) return null;
            string s = (string)t;
            return string.IsNullOrEmpty(s) ? null : s;
        }

        /// <summary>从 JSON 数组里收集非空的 name 字段。</summary>
        private static List<string> GetNamedList(JToken arr, string field)
        {
            List<string> names = new List<string>();
            if (arr == null || arr.Type != JTokenType.Array) return names;
            foreach (JToken item in (JArray)arr)
            {
                if (item == null || item.Type != JTokenType.Object) continue;
                JToken name = item[field];
                if (name != null && name.Type == JTokenType.String)
                {
                    string s = (string)name;
                    if (!string.IsNullOrEmpty(s) && !names.Contains(s)) names.Add(s);
                }
            }
            return names;
        }
    }
}
