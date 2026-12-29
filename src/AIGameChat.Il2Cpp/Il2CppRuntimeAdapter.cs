using System;
using System.Reflection;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AIGameChat.Il2Cpp
{
    /// <summary>
    /// L2 运行时适配器（IL2CPP，反射 interop 类型读游戏对象实时状态）。
    /// 找不到游戏对象/字段时返回 null（让 FallbackContextAdapter 回退到 L0 存档）。
    /// 游戏相关名字集中在 TargetTypes，后续要支持别的 IL2CPP 游戏时可参数化。
    /// </summary>
    public class Il2CppRuntimeAdapter : IContextAdapter
    {
        private readonly string _characterId;
        private readonly string _defaultCharacterName;
        private readonly string _defaultPlayerName;

        public Il2CppRuntimeAdapter(string characterId = "mai", string characterName = "舞", string playerName = "爸爸")
        {
            _characterId = string.IsNullOrEmpty(characterId) ? "mai" : characterId;
            _defaultCharacterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _defaultPlayerName = string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
        }

        // 目标类型名（游戏侧）
        private const string NpcTypeName = "NpcStatusController2";
        private const string TimeTypeName = "GameTimeManager";
        private const string PlayerTypeName = "PlayerStatusController";

        private static Assembly _gameAsm;
        private static bool _asmResolved;
        private static bool _diagLogged;
        private static bool _lastFound;

        public GameContext ReadState()
        {
            try
            {
                if (!_asmResolved)
                {
                    _asmResolved = true;
                    try { _gameAsm = Assembly.Load("Assembly-CSharp"); }
                    catch { _gameAsm = null; }
                }
                if (_gameAsm == null) return null;

                Type npcType = _gameAsm.GetType(NpcTypeName);
                Type timeType = _gameAsm.GetType(TimeTypeName);
                Type playerType = _gameAsm.GetType(PlayerTypeName);
                if (npcType == null && timeType == null && playerType == null) return null;

                var npcs = FindInstances(npcType);
                var times = FindInstances(timeType);
                var players = FindInstances(playerType);
                object npc = PickNpc(npcs);
                object time = PickTime(times);
                object player = PickPlayer(players);
                bool found = npc != null || time != null || player != null;
                if (!_diagLogged || found != _lastFound)
                {
                    _diagLogged = true;
                    _lastFound = found;
                    Plugin.Logger?.LogInfo("[l2] diag: asm=" + (_gameAsm != null)
                        + " npc=" + npcs.Count + " time=" + times.Count + " player=" + players.Count
                        + " picked n/t/p=" + (npc != null) + "/" + (time != null) + "/" + (player != null));
                    for (int i = 0; i < npcs.Count; i++)
                    {
                        object o = npcs[i];
                        Plugin.Logger?.LogInfo("[l2] npc[" + i + "] type=" + o.GetType().Name
                            + " name=" + Str(GetProp(o, "Character_Name"))
                            + " like=" + Int(GetProp(o, "Status_Like")) + " area=" + Int(GetProp(o, "Status_Area"))
                            + " active=" + Active(o));
                    }
                }
                if (npc == null && time == null && player == null) return null;

                GameContext ctx = new GameContext
                {
                    CharacterId = _characterId,
                    Language = "zh",
                    CharacterName = _defaultCharacterName,
                    PlayerName = _defaultPlayerName,
                    RelationshipTier = 1,
                    Scene = "同居的家"
                };

                // ---- 角色（NpcStatusController2）----
                if (npc != null)
                {
                    string name = Str(GetProp(npc, "Character_Name"));
                    if (!string.IsNullOrEmpty(name)) ctx.CharacterName = name;

                    int like = Int(GetProp(npc, "Status_Like"));
                    ctx.RelationshipTier = HikikomoriContextAdapter.LikeToTier(like);
                    ctx.Relationship = HikikomoriContextAdapter.DescribeRelationship(ctx.RelationshipTier, like);
                    ctx.Mood = HikikomoriContextAdapter.DescribeMood(ctx.RelationshipTier);

                    int area = Int(GetProp(npc, "Status_Area"));
                    ctx.Location = area > 0 ? "家里的区域 " + area : "家里";

                    bool sleeping = Bool(GetProp(npc, "Status_Sleep"));
                    ctx.CurrentActivity = sleeping ? "正在睡觉" : "就在家里";

                    ctx.Extra["like"] = like;
                    ctx.Extra["area"] = area;
                    ctx.Extra["sleep"] = sleeping;
                    ctx.Extra["kenko"] = Int(GetProp(npc, "Status_Kenko"));
                }

                // ---- 时间（GameTimeManager）----
                if (time != null)
                {
                    int month = Int(GetProp(time, "currentMonth"));
                    int day = Int(GetProp(time, "currentDay"));
                    int hour = Int(GetProp(time, "currentHour"));
                    int minute = Int(GetProp(time, "currentMinute"));
                    if (month > 0 && day > 0)
                        ctx.GameTime = month + "月" + day + "日 " + hour.ToString("00") + ":" + minute.ToString("00");
                    ctx.Extra["elapsed_days"] = Int(GetProp(time, "ElapsedDays"));
                }

                // ---- 玩家（PlayerStatusController）----
                if (player != null)
                {
                    int money = Int(GetProp(player, "Status_Money"));
                    ctx.PlayerContext = "家里生活费结余 " + money + " 元";
                    ctx.Extra["money"] = money;
                }

                ctx.Outfit = "日常居家穿着";
                ctx.WorldBackground = "父女同居生活的模拟养成游戏，日常在同一个屋檐下相处。";

                if (found)
                {
                    Plugin.Logger?.LogInfo("[l2] read: " + ctx.CharacterName + " | " + ctx.GameTime
                        + " | " + ctx.Location + " | " + ctx.CurrentActivity + " | " + ctx.Relationship
                        + " | " + ctx.PlayerContext);
                }

                return ctx;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning("[l2] runtime read failed: " + ex.Message);
                return null;
            }
        }

        // ================= 反射工具 =================

        private static System.Collections.Generic.List<object> FindInstances(Type t)
        {
            var list = new System.Collections.Generic.List<object>();
            if (t == null) return list;
            try
            {
                Il2CppSystem.Type il2cppType = Il2CppType.From(t);
                if (il2cppType == null) return list;
                var arr = UnityEngine.Object.FindObjectsOfType(il2cppType, true);
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        if (o == null) continue;
                        // FindObjectsOfType 返回的是基类 Object 包装，需用指针重包成具体 interop 类型才能读字段
                        if (o.GetType() == t) { list.Add(o); continue; }
                        try
                        {
                            var baseObj = o as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase;
                            if (baseObj != null)
                                list.Add(Activator.CreateInstance(t, new object[] { baseObj.Pointer }));
                            else
                                list.Add(o);
                        }
                        catch { list.Add(o); }
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>从多个 NpcStatusController2 里挑一个有意义的（名字非空、好感非 0 优先）。</summary>
        private static object PickNpc(System.Collections.Generic.List<object> list)
        {
            if (list.Count == 0) return null;
            object best = null;
            int bestScore = -1;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                int score = 0;
                if (!string.IsNullOrEmpty(Str(GetProp(o, "Character_Name")))) score += 1;
                if (Int(GetProp(o, "Status_Like")) > 0) score += 2;
                if (Active(o)) score += 1;
                if (score > bestScore) { bestScore = score; best = o; }
            }
            return best;
        }

        private static object PickTime(System.Collections.Generic.List<object> list)
        {
            if (list.Count == 0) return null;
            object best = null;
            int bestScore = -1;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                int score = 0;
                if (Int(GetProp(o, "currentMonth")) > 0) score += 2;
                if (Active(o)) score += 1;
                if (score > bestScore) { bestScore = score; best = o; }
            }
            return best;
        }

        private static object PickPlayer(System.Collections.Generic.List<object> list)
        {
            if (list.Count == 0) return null;
            object best = null;
            int bestScore = -1;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                int score = 0;
                if (Int(GetProp(o, "Status_Money")) > 0) score += 2;
                if (Active(o)) score += 1;
                if (score > bestScore) { bestScore = score; best = o; }
            }
            return best;
        }

        private static bool Active(object obj)
        {
            try
            {
                object go = GetProp(obj, "gameObject");
                if (go == null) return false;
                object act = GetProp(go, "activeInHierarchy");
                return Convert.ToBoolean(act);
            }
            catch { return false; }
        }

        private static object GetProp(object obj, string name)
        {
            if (obj == null) return null;
            try
            {
                PropertyInfo p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (p != null) return p.GetValue(obj);
                FieldInfo f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (f != null) return f.GetValue(obj);
            }
            catch { }
            return null;
        }

        private static int Int(object o)
        {
            if (o == null) return 0;
            try { return Convert.ToInt32(o); } catch { return 0; }
        }

        private static bool Bool(object o)
        {
            if (o == null) return false;
            try { return Convert.ToBoolean(o); } catch { return false; }
        }

        private static string Str(object o)
        {
            return o == null ? null : o.ToString();
        }
    }
}
