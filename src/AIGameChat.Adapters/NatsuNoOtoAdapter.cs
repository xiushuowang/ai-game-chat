using System;
using System.Text;
using AIGameChat.Core;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 「夏之音」（GalHome，虚幻引擎 **UE5.2**）存档适配器（L0 存档级，纯 C#）。
    /// 该游戏存档是 UE5 的 GvasSave 二进制（GVAS 魔数），无可读明文；剧情文本在 IoStore 加密压缩的 .ucas 里。
    /// 因此 L0 只能拿到"这是 UE5 存档 / 引擎版本"这类极少信息；角色名/世界观/人设由配置提供。
    /// 这是"极端降级"样本：验证框架在完全陌生引擎、几乎无状态可读时仍能正常对话、不崩溃。
    /// </summary>
    public class NatsuNoOtoAdapter : IContextAdapter
    {
        private readonly byte[] _data;
        private readonly string _characterId;
        private readonly string _characterName;
        private readonly string _playerName;
        private readonly string _worldBackground;

        public NatsuNoOtoAdapter(byte[] data, string characterName = "她", string playerName = "玩家",
            string characterId = "heroine", string worldBackground = "夏日海滨小镇的恋爱视觉小说世界")
        {
            _data = data ?? new byte[0];
            _characterId = string.IsNullOrEmpty(characterId) ? "heroine" : characterId;
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _playerName = string.IsNullOrEmpty(playerName) ? "玩家" : playerName;
            _worldBackground = worldBackground;
        }

        public static NatsuNoOtoAdapter FromFile(string path, string characterName = "她", string playerName = "玩家",
            string characterId = "heroine", string worldBackground = "夏日海滨小镇的恋爱视觉小说世界")
        {
            byte[] data = new byte[0];
            try { data = System.IO.File.ReadAllBytes(path); }
            catch { }
            return new NatsuNoOtoAdapter(data, characterName, playerName, characterId, worldBackground);
        }

        public GameContext ReadState()
        {
            bool isSave = IsGvasSave(_data);
            string engine = DetectEngineVersion(_data);

            GameContext ctx = new GameContext
            {
                CharacterId = _characterId,
                Language = "zh",
                CharacterName = _characterName,
                PlayerName = _playerName,
                RelationshipTier = 1,
                Scene = "夏之音的世界",
                Location = "这里",
                CurrentActivity = "就在你身边",
                Outfit = "夏日穿着",
                Mood = "平静",
                WorldBackground = _worldBackground,
                Relationship = isSave
                    ? "存档是 " + engine + " 二进制，无法直接读取关系进度（需要运行时注入才能拿到实时状态）"
                    : "还没读取到存档"
            };

            ctx.CharacterColor = "#ff9fb2";
            ctx.AvailableNpcs.Add(new NpcRef { Id = ctx.CharacterId, Name = ctx.CharacterName, Color = ctx.CharacterColor });

            ctx.Extra["engine"] = engine ?? "unknown";
            ctx.Extra["save_exists"] = isSave;
            ctx.Extra["save_bytes"] = _data != null ? _data.Length : 0;

            ctx.Tags.Add(isSave ? "有存档（二进制）" : "无存档");
            return ctx;
        }

        // ================= 可单测的纯逻辑 =================

        /// <summary>UE 存档头四字节 "GVAS"。</summary>
        public static bool IsGvasSave(byte[] data)
        {
            return data != null && data.Length >= 4
                && data[0] == (byte)'G' && data[1] == (byte)'V' && data[2] == (byte)'A' && data[3] == (byte)'S';
        }

        /// <summary>从存档头里识别引擎版本（如 "UE5+Release-5.2"）。</summary>
        public static string DetectEngineVersion(byte[] data)
        {
            if (data == null || data.Length < 4) return null;
            int n = Math.Min(data.Length, 512);
            string head = Encoding.ASCII.GetString(data, 0, n);
            int idx = head.IndexOf("+Release-", StringComparison.Ordinal);
            if (idx < 0) return null;
            int start = Math.Max(0, idx - 4);
            string seg = head.Substring(start, idx + 8 - start);
            if (seg.IndexOf("UE5", StringComparison.Ordinal) >= 0) return "UE5";
            if (seg.IndexOf("UE4", StringComparison.Ordinal) >= 0) return "UE4";
            return "UE";
        }
    }
}
