using System;
using System.Collections.Generic;
using System.IO;
using AIGameChat.Adapters.Wolf;
using AIGameChat.Core;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「妹相随」（WOLF RPG Editor 引擎）适配器（纯 C#）。
    ///   - L0 存档：解密 save/*.sav，完整解析结构（WolfSaveParser），从 Part3 的状态数组里
    ///     读出天数/时间/金钱/行动力/精力/性欲/信赖等，填入 GameContext；
    ///   - 找不到 / 损坏 / 版本超出支持范围时逐级降级：先只读头部（游戏名/格式版本），
    ///     再退回「人设 + 世界观」默认值，不抛异常。
    /// 路径参数支持：游戏目录（含 save 子目录）/ save 目录 / 任意 .sav 文件。
    /// </summary>
    public class WolfRpgAdapter : IContextAdapter
    {
        private const string DefaultWorld = "和妹妹一起生活的日式同居冒险世界";

        // ---- 妹相随 v2.02：HUD 状态在 Part3Groups[0] 里的下标 ----
        // 两次不同进度的存档对照游戏 HUD 验证过（天数 1→2、金钱 2963→2863、行动力 90/90→75/90、
        // 性欲 20→32、信赖 15→14 全部对上）；行动力/精力是「上限在前、当前在后」。
        private const int IdxDay = 160;
        private const int IdxHour = 4;
        private const int IdxMinute = 5;
        private const int IdxMoney = 7;
        private const int IdxActionMax = 13;
        private const int IdxAction = 14;
        private const int IdxEnergyMax = 15;
        private const int IdxEnergy = 16;
        private const int IdxLust = 18;
        private const int IdxTrust = 21;

        private readonly string _path;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;
        private readonly string _worldBackground;

        public WolfRpgAdapter(string characterName = "妹妹", string playerName = "哥哥",
            string characterId = "imouto", string worldBackground = DefaultWorld, string path = null)
        {
            _path = path ?? "";
            _characterId = string.IsNullOrEmpty(characterId) ? "imouto" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "妹妹" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "哥哥" : playerName;
            _worldBackground = string.IsNullOrEmpty(worldBackground) ? DefaultWorld : worldBackground;
        }

        /// <summary>按路径（游戏目录 / save 目录 / .sav 文件）创建适配器。</summary>
        public static WolfRpgAdapter FromPath(string path, string characterName = "妹妹", string playerName = "哥哥")
        {
            return new WolfRpgAdapter(characterName, playerName, "imouto", DefaultWorld, path);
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
                Scene = "和妹妹一起生活的家",
                Location = "家里",
                CurrentActivity = "就在你身边",
                Outfit = "日常穿着",
                Mood = "平静",
                WorldBackground = _worldBackground,
                Relationship = "关系档位 1/4（未找到可解析的 Wolf 存档，使用默认人设）"
            };

            ctx.Extra["engine"] = "Wolf RPG Editor";
            ctx.Extra["data_readable"] = false;
            ctx.Extra["save_header_readable"] = false;

            // 目标 NPC：妹相随是单女主，直接给一个（单 NPC 时覆盖层自动指定）
            ctx.CharacterColor = "#ff8fab";
            ctx.AvailableNpcs.Add(new NpcRef { Id = _characterId, Name = _characterName, Color = "#ff8fab" });

            string savePath = FindSaveFile(_path);
            if (savePath == null) return ctx;

            byte[] plain;
            try
            {
                plain = WolfSaveFile.Transform(File.ReadAllBytes(savePath));
                if (plain.Length <= 0x14 || plain[0x14] != 0x19) return ctx;
            }
            catch
            {
                return ctx;
            }

            WolfSaveHeader header;
            if (!WolfSaveFile.TryParseHeader(plain, savePath, out header)) return ctx;

            ctx.Extra["save_header_readable"] = true;
            ctx.Extra["save_file"] = Path.GetFileName(savePath);
            ctx.Extra["save_title"] = header.GameTitle;
            ctx.Extra["save_version"] = header.FileVersion;

            if (!string.IsNullOrEmpty(header.GameTitle))
            {
                ctx.Scene = header.GameTitle;
                ctx.WorldBackground = "《" + header.GameTitle + "》的世界，你正和" + _characterName + "一起生活。";
            }
            ctx.Relationship = "关系档位 1/4（已识别 Wolf 存档《" + header.GameTitle + "》格式 v0x"
                + header.FileVersion.ToString("X2") + "，进度数值待解析）";

            // 完整解析（结构解析失败不影响上面的头部降级结果）
            WolfSaveData data;
            if (WolfSaveParser.TryParse(plain, out data) && data.Complete && data.Part3Groups.Count > 0)
            {
                ApplyState(ctx, data.Part3Groups[0]);
                ctx.Extra["parse_complete"] = true;
            }
            return ctx;
        }

        /// <summary>把 Part3Groups[0] 的 HUD 状态数值填进上下文（可单测的纯逻辑）。</summary>
        public static void ApplyState(GameContext ctx, int[] g)
        {
            if (ctx == null || g == null || g.Length <= Math.Max(IdxDay, IdxTrust)) return;

            int day = g[IdxDay], hour = g[IdxHour], minute = g[IdxMinute], money = g[IdxMoney];
            int act = g[IdxAction], actMax = g[IdxActionMax];
            int energy = g[IdxEnergy], energyMax = g[IdxEnergyMax];
            int lust = g[IdxLust], trust = g[IdxTrust];

            ctx.GameTime = "第 " + day + " 天 " + hour.ToString("00") + ":" + minute.ToString("00");
            ctx.PlayerContext = "所持金 " + money + " G；行动力 " + act + "/" + actMax
                + "；精力 " + energy + "/" + energyMax + "；性欲 " + lust + "%";
            ctx.Relationship = "妹妹对哥哥的信赖 " + trust + "（关系档位 1/4）";

            ctx.Extra["data_readable"] = true;
            ctx.Extra["day"] = day;
            ctx.Extra["hour"] = hour;
            ctx.Extra["minute"] = minute;
            ctx.Extra["money"] = money;
            ctx.Extra["action"] = act;
            ctx.Extra["action_max"] = actMax;
            ctx.Extra["energy"] = energy;
            ctx.Extra["energy_max"] = energyMax;
            ctx.Extra["lust"] = lust;
            ctx.Extra["trust"] = trust;
        }

        // ================= 存档定位（可单测的纯逻辑） =================

        /// <summary>
        /// 把用户填的路径归一成存档目录：支持「游戏目录（含 save 子目录）/ save 目录 / 任意 .sav 文件」。
        /// 找不到返回 null。
        /// </summary>
        public static string ResolveSaveDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (File.Exists(path))
                {
                    return string.Equals(Path.GetExtension(path), ".sav", StringComparison.OrdinalIgnoreCase)
                        ? Path.GetDirectoryName(path)
                        : null;
                }
                if (!Directory.Exists(path)) return null;

                if (Directory.GetFiles(path, "*.sav").Length > 0) return path;

                foreach (string sub in new[] { "save", "Save" })
                {
                    string d = Path.Combine(path, sub);
                    if (Directory.Exists(d)) return d;
                }

                string leaf = Path.GetFileName(path.TrimEnd('\\', '/')).ToLowerInvariant();
                if (leaf == "save" || leaf == "savedata") return path;
            }
            catch
            {
                return null;
            }
            return null;
        }

        /// <summary>在存档目录里挑一个玩家存档（非 system、最新修改）；没有玩家存档才退回 system.sav。</summary>
        private static string FindSaveFile(string path)
        {
            string dir = ResolveSaveDir(path);
            if (dir == null) return null;
            try
            {
                string best = null, fallback = null;
                DateTime bestTime = DateTime.MinValue, fallbackTime = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(dir, "*.sav"))
                {
                    DateTime t = File.GetLastWriteTimeUtc(f);
                    bool isSystem = Path.GetFileName(f).ToLowerInvariant().IndexOf("system", StringComparison.Ordinal) >= 0;
                    if (isSystem)
                    {
                        if (t > fallbackTime) { fallback = f; fallbackTime = t; }
                    }
                    else
                    {
                        if (t > bestTime) { best = f; bestTime = t; }
                    }
                }
                return best ?? fallback;
            }
            catch
            {
                return null;
            }
        }
    }
}
