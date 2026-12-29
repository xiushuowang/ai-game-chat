using System;
using System.Collections;
using System.Collections.Generic;
using AIGameChat.Core;

namespace AIGameChat.BepInEx
{
    /// <summary>
    /// NTR Master 适配器：用反射读游戏实时状态 → 填标准 GameContext。
    /// 设计要点：
    ///  - 不引用 Assembly-CSharp，全部走类型名反射；任何字段读不到都降级为默认值，不抛异常。
    ///  - 枚举 → 自然语言 的翻译放在这里（这是"适配层"的本职工作），核心底座只认 GameContext。
    ///  - 文案是自写的（净室），不搬运原作提示词/台词。
    /// </summary>
    public class NtrContextAdapter : IContextAdapter
    {
        private readonly string _characterId;
        private readonly string _fallbackCharacterName;

        public NtrContextAdapter(string characterId = "girlfriend", string fallbackCharacterName = "她")
        {
            _characterId = string.IsNullOrEmpty(characterId) ? "girlfriend" : characterId;
            _fallbackCharacterName = string.IsNullOrEmpty(fallbackCharacterName) ? "她" : fallbackCharacterName;
        }

        public GameContext ReadState()
        {
            GameContext ctx = new GameContext
            {
                CharacterId = _characterId,
                Language = "zh",
                CharacterName = _fallbackCharacterName
            };

            object player = Static("PlayerData", "Self");
            object sceneMgmt = Static("SceneManagement", "Self");
            object gf = Static("GirlfriendControl", "Self");
            object bf = Static("BoyfriendControl", "Self");
            object pc = Static("PlayerControl", "Self");

            // ---------- 玩家 ----------
            string playerName = ReflectionUtil.Get(player, "Name") as string;
            ctx.PlayerName = string.IsNullOrEmpty(playerName) ? "主角" : playerName;

            int level = ReflectionUtil.ToInt(ReflectionUtil.Call(player, "GetCurrentLevel"), 1);
            int ntr = ReflectionUtil.ToInt(ReflectionUtil.Get(player, "NtrIntensity"));
            int avCount = CountOf(ReflectionUtil.Get(player, "AVDatas"));

            // ---------- 时间 ----------
            string gt = ReflectionUtil.EnumName(ReflectionUtil.Get(player, "CurrentGameTime"));
            ctx.GameTime = gt == "Night" ? "夜晚" : (gt == "Day" ? "白天" : "");

            // ---------- 场景 / 位置 ----------
            string sceneName = ReflectionUtil.EnumName(ReflectionUtil.Get(sceneMgmt, "SceneType"));
            ctx.Scene = DescribeScene(sceneName);

            string playerArea = ReflectionUtil.EnumName(ReflectionUtil.Get(pc, "AreaType"));
            ctx.Location = DescribeArea(playerArea);

            // ---------- 关系档位 ----------
            int tier = TierFromIntensity(ntr);          // 1..4
            ctx.RelationshipTier = tier;
            ctx.Relationship = DescribeRelationship(tier);
            ctx.Mood = DescribeMood(tier);

            // ---------- 女友 ----------
            bool gfInScene = false;
            if (gf != null)
            {
                string displayName = ReflectionUtil.Get(ReflectionUtil.Get(gf, "Setting"), "DisplayName") as string;
                if (!string.IsNullOrEmpty(displayName)) ctx.CharacterName = displayName;

                string gfArea = ReflectionUtil.EnumName(ReflectionUtil.Get(gf, "AreaType"));
                gfInScene = IsActive(gf) && !string.IsNullOrEmpty(gfArea) && gfArea != "None";
                Verbose("gf area=" + (gfArea ?? "null") + " active=" + IsActive(gf) + " nude=" + ReflectionUtil.ToBool(ReflectionUtil.Get(gf, "Nude")));

                ctx.Outfit = DescribeOutfit(gf);
                ctx.CurrentActivity = DescribeActivity(gf, gfInScene);
            }
            else
            {
                ctx.Outfit = "日常穿着";
                ctx.CurrentActivity = "不在你眼前，正用手机和你联系";
            }

            // ---------- 男友（其他角色） ----------
            float bfAlert = -1f;
            bool bfInScene = false;
            if (bf != null)
            {
                string bfArea = ReflectionUtil.EnumName(ReflectionUtil.Get(bf, "AreaType"));
                bfInScene = IsActive(bf) && !string.IsNullOrEmpty(bfArea) && bfArea != "None";
                bfAlert = ReflectionUtil.ToFloat(ReflectionUtil.Get(bf, "Alert"), -1f);
                Verbose("bf area=" + (bfArea ?? "null") + " active=" + IsActive(bf) + " alert=" + bfAlert);
                bool watchingTv = ReflectionUtil.ToBool(ReflectionUtil.Get(bf, "WatchTVing"));

                string state;
                if (!bfInScene) state = "不在场";
                else if (watchingTv) state = "在场，正看电视";
                else state = "在场";

                if (bfInScene && bfAlert >= 0.5f) state += "（已经起疑）";

                ctx.Others.Add(new OtherCharacter
                {
                    Name = "男友",
                    Relation = "她的男友",
                    InScene = bfInScene,
                    State = state,
                    Alert = bfAlert >= 0f ? (float?)bfAlert : null
                });
            }

            // ---------- 其它上下文 ----------
            ctx.WorldBackground = "现代都市背景的互动剧情游戏。玩家与女主角在多处场景相处，关系会随互动逐步变化。";
            ctx.PlayerContext = "玩家等级 Lv." + level + "；已解锁影像 " + avCount + " 段";
            ctx.Tags.Add(string.IsNullOrEmpty(ctx.Scene) ? "场景未知" : "场景:" + ctx.Scene);
            ctx.Tags.Add(gfInScene ? "她在场" : "她不在场");
            ctx.Tags.Add(bfInScene ? "男友在场" : "男友不在场");

            ctx.Extra["ntr_intensity"] = ntr;
            ctx.Extra["level"] = level;
            ctx.Extra["av_count"] = avCount;
            ctx.Extra["girlfriend_in_scene"] = gfInScene;
            ctx.Extra["boyfriend_in_scene"] = bfInScene;
            if (bfAlert >= 0f) ctx.Extra["boyfriend_alert"] = bfAlert;

            return ctx;
        }

        // ================= 纯函数映射（可单测） =================

        /// <summary>NTR 强度 → 关系档位 1..4（阈值参考游戏内档位：0/400/1200/3000/5000）。</summary>
        public static int TierFromIntensity(int ntrIntensity)
        {
            if (ntrIntensity >= 3000) return 4;
            if (ntrIntensity >= 1200) return 3;
            if (ntrIntensity >= 400) return 2;
            return 1;
        }

        public static string DescribeScene(string sceneType)
        {
            switch (sceneType)
            {
                case "Room": return "主角的住处";
                case "City": return "街道";
                case "Lzakaya": return "居酒屋";
                case "Urban": return "市中心";
                case "House": return "同居公寓";
                case "Gym": return "健身房";
                case "AV": return "拍摄片场";
                default: return sceneType ?? "";
            }
        }

        public static string DescribeArea(string areaType)
        {
            switch (areaType)
            {
                case "Room": return "房间里";
                case "City": return "街道上";
                case "Car": return "车厢里";
                case "Lzakaya": return "居酒屋门外";
                case "Bar": return "吧台";
                case "Kitchen": return "后厨";
                case "Toilet": return "卫生间";
                case "Urban": return "街头";
                case "Hotel": return "旅馆房间";
                case "Brige": return "天桥";
                case "FrontOfCityCar": return "街边车前";
                case "House": return "公寓内";
                case "Gym": return "健身房大厅";
                case "YogaRoom": return "瑜伽室";
                case "MassageRoom": return "按摩室";
                case "Pool": return "泳池";
                case "Restroom": return "厕所";
                case "Train": return "车厢";
                case "None":
                case null:
                    return "不在场";
                default: return areaType;
            }
        }

        public static string DescribeRelationship(int tier)
        {
            switch (tier)
            {
                case 1: return "关系档位 1/4：对你还很客气，保持着距离";
                case 2: return "关系档位 2/4：对你有些在意，态度开始松动";
                case 3: return "关系档位 3/4：对你相当依赖，容易顺着你的话";
                case 4: return "关系档位 4/4：几乎完全顺从你";
                default: return "关系档位 " + tier + "/4";
            }
        }

        public static string DescribeMood(int tier)
        {
            switch (tier)
            {
                case 1: return "平静";
                case 2: return "有些动摇";
                case 3: return "心神不宁";
                case 4: return "顺从";
                default: return "平静";
            }
        }

        // ================= 内部工具 =================

        private static object Static(string typeName, string member)
        {
            return ReflectionUtil.GetStatic(ReflectionUtil.FindType(typeName), member);
        }

        /// <summary>仅当 Debug/Verbose = true 时输出，用于排查字段读取。</summary>
        private static void Verbose(string msg)
        {
            if (Plugin.Settings != null && Plugin.Settings.Verbose)
                Plugin.Log?.LogInfo("[ntr] " + msg);
        }

        private static bool IsActive(object component)
        {
            if (component == null) return false;
            object go = ReflectionUtil.Get(component, "gameObject");
            return ReflectionUtil.ToBool(ReflectionUtil.Get(go, "activeInHierarchy"));
        }

        private static int CountOf(object list)
        {
            if (list == null) return 0;
            object c = ReflectionUtil.Get(list, "Count");
            return ReflectionUtil.ToInt(c);
        }

        private static string DescribeOutfit(object gf)
        {
            if (gf == null) return "日常穿着";
            if (ReflectionUtil.ToBool(ReflectionUtil.Get(gf, "Nude"))) return "未着衣物";

            object cloth = ReflectionUtil.Get(gf, "clothControl");
            if (cloth == null) return "日常穿着";

            object suit = ReflectionUtil.Get(cloth, "bindSuit");
            if (suit != null)
            {
                string display = ResolveClothName(suit);
                if (!string.IsNullOrEmpty(display)) return display;
            }

            object parts = ReflectionUtil.Get(cloth, "bindCloths");
            if (parts is IEnumerable en)
            {
                List<string> names = new List<string>();
                foreach (object p in en)
                {
                    if (names.Count >= 3) break;
                    if (p == null) continue;
                    string n = ResolveClothName(p);
                    if (string.IsNullOrEmpty(n)) n = MapPartName(p);
                    if (!string.IsNullOrEmpty(n) && !names.Contains(n)) names.Add(n);
                }
                if (names.Count > 0) return string.Join("、", names);
            }
            return "日常穿着";
        }

        /// <summary>把 ClothSettingBase 解析成可读名称：优先查 GameMainAsset.Items 里的中文 Name，其次资源名（仅当不是纯 ASCII 内部名）。</summary>
        private static string ResolveClothName(object clothSetting)
        {
            if (clothSetting == null) return null;

            string raw = ReflectionUtil.Get(clothSetting, "name") as string;
            string cached;
            // 空字符串也可能是"查过但没找到"，所以用 TryGetValue 区分
            if (!string.IsNullOrEmpty(raw) && ClothNameCache.TryGetValue(raw, out cached)) return cached;

            object asset = Static("GameMainAsset", "Self");
            object items = ReflectionUtil.Get(asset, "Items");
            string found = null;
            int scanned = 0, clothItems = 0;
            if (items is IEnumerable en)
            {
                foreach (object item in en)
                {
                    scanned++;
                    if (item == null) continue;
                    object cloth = ReflectionUtil.Get(item, "Cloth");
                    if (cloth == null) continue;
                    clothItems++;

                    // 先按引用比（同一实例）；运行期克隆过就退化为按资源名比
                    bool match = ReferenceEquals(cloth, clothSetting);
                    if (!match && !string.IsNullOrEmpty(raw))
                    {
                        string otherName = ReflectionUtil.Get(cloth, "name") as string;
                        match = string.Equals(NormalizeAssetName(otherName), NormalizeAssetName(raw), StringComparison.OrdinalIgnoreCase);
                    }
                    if (!match) continue;

                    object nameObj = ReflectionUtil.Get(item, "Name");
                    string txt = ReflectionUtil.Get(nameObj, "txt") as string;
                    if (!string.IsNullOrEmpty(txt)) { found = txt; break; }
                }
            }
            Verbose("cloth raw=" + (raw ?? "null") + " assetNull=" + (asset == null) + " items=" + scanned + " clothItems=" + clothItems + " found=" + (found ?? "null"));
            if (!ItemSampleLogged && items is IEnumerable en2)
            {
                ItemSampleLogged = true;
                string sample = "";
                int n = 0;
                foreach (object it in en2)
                {
                    if (it == null) continue;
                    object clo = ReflectionUtil.Get(it, "Cloth");
                    object nm = ReflectionUtil.Get(it, "Name");
                    sample += " [" + (clo != null ? (ReflectionUtil.Get(clo, "name") as string) : "null") + "/" + (ReflectionUtil.Get(nm, "txt") as string) + "]";
                    if (++n >= 8) break;
                }
                Verbose("items sample:" + sample);
            }

            if (found == null && !string.IsNullOrEmpty(raw))
            {
                // 纯 ASCII 的是内部资源名（如 NormalAll），不给玩家看；含中文的直接用
                for (int i = 0; i < raw.Length; i++)
                    if (raw[i] > 127) { found = raw; break; }
            }

            if (!string.IsNullOrEmpty(raw)) ClothNameCache[raw] = found;
            return found;
        }

        private static readonly Dictionary<string, string> ClothNameCache = new Dictionary<string, string>();
        private static bool ItemSampleLogged;

        /// <summary>通用服装部件词表（英文资源名 → 中文通称）。非游戏文案，属于通用服装词汇。</summary>
        private static readonly Dictionary<string, string> PartNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Bra", "内衣" }, { "Dress", "连衣裙" }, { "Panties", "底裤" },
            { "Shoe", "鞋" }, { "Skirt", "短裙" }, { "Sock", "袜子" }, { "Sweater", "毛衣" },
            { "Shirt", "衬衫" }, { "Coat", "外套" }, { "Jacket", "外套" }, { "Stocking", "丝袜" },
            { "Glasses", "眼镜" }, { "EyeMask", "眼罩" }, { "Necklace", "项链" }, { "Hat", "帽子" },
            { "Glove", "手套" }, { "Bikini", "泳装" }, { "Swimsuit", "泳装" }, { "Tie", "领带" },
            { "Belt", "腰带" }, { "Apron", "围裙" }
        };

        /// <summary>部件资源名 → 通用中文名（识别不了返回 null）。</summary>
        private static string MapPartName(object part)
        {
            string raw = ReflectionUtil.Get(part, "name") as string;
            if (string.IsNullOrEmpty(raw)) return null;
            string key = NormalizeAssetName(raw).Replace("_", "").Replace("-", "");
            string val;
            return PartNameMap.TryGetValue(key, out val) ? val : null;
        }

        /// <summary>去掉 Unity 运行期克隆后缀（"Foo (Clone)" → "Foo"）。</summary>
        private static string NormalizeAssetName(string n)
        {
            if (string.IsNullOrEmpty(n)) return n;
            int i = n.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) n = n.Substring(0, i);
            return n.Trim();
        }

        private static string DescribeActivity(object gf, bool inScene)
        {
            if (!inScene) return "不在你眼前，正用手机和你联系";

            object fsm = ReflectionUtil.Get(gf, "CurrentFsm");
            string fsmName = fsm != null ? fsm.GetType().Name : null;
            // 用状态类名精确匹配（原先是 IndexOf("AV") 这类子串匹配，容易误伤同名片段）
            switch (fsmName)
            {
                case "RoleComeState": return "正朝你走过来";
                case "CharacterActionState":
                case "CharacterNormalActionState": return "正和你亲密互动";
                case "CharacterTrainingState": return "正在训练互动中";
                case "CharacterAVState": return "正在片场配合拍摄";
                case "CharacterEggTopState": return "身体发软，站不太稳";
                case "CharacterRavishState": return "正被陌生人缠着，处境混乱";
                case "CharacterAssaultState": return "正被人纠缠";
                case "CharacterFollowState": return "正跟在你身后";
                case "CharacterPreviewState": return "正被你近距离打量";
                default: return "就在你身边";
            }
        }
    }
}
