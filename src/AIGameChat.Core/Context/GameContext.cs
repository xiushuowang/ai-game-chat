using System.Collections.Generic;

namespace AIGameChat.Core
{
    /// <summary>场景中的其他角色（在场/状态/距离/警惕），用于让 AI 感知"还有谁在身边"。</summary>
    public class OtherCharacter
    {
        public string Name { get; set; }
        public string Relation { get; set; }
        public bool InScene { get; set; }
        public string State { get; set; }
        public float? Distance { get; set; }
        public float? Alert { get; set; }
    }

    /// <summary>
    /// 标准上下文 Schema：核心底座唯一认的数据结构。
    /// 任何游戏的适配器（IContextAdapter）都要把自家状态"翻译"成这个结构。
    /// Scene/Location/Outfit/CurrentActivity 等是自然语言字段（由适配器负责枚举→句子的翻译）。
    /// </summary>
    public class GameContext
    {
        public string CharacterId { get; set; }
        public string CharacterName { get; set; }
        public string PlayerName { get; set; }
        public string Language { get; set; } = "zh";

        public string Scene { get; set; }
        public string Location { get; set; }
        public string GameTime { get; set; }
        public int RelationshipTier { get; set; }

        public string Outfit { get; set; }
        public string CurrentActivity { get; set; }

        /// <summary>当前心情/情绪。</summary>
        public string Mood { get; set; }
        /// <summary>关系描述（自然语言，比 RelationshipTier 更丰富）。</summary>
        public string Relationship { get; set; }
        /// <summary>世界观/背景设定文本（让上下文更长更完整）。</summary>
        public string WorldBackground { get; set; }
        /// <summary>玩家当前状态/描述。</summary>
        public string PlayerContext { get; set; }
        /// <summary>角色标签/特征。</summary>
        public List<string> Tags { get; set; } = new List<string>();

        /// <summary>角色代表色 #RRGGBB（字幕竖条优先用这个，空则用全局主题色）。</summary>
        public string CharacterColor { get; set; }

        /// <summary>可聊 NPC 列表（多角色）；空 = 单 NPC（沿用 CharacterName/CharacterId）。</summary>
        public List<NpcRef> AvailableNpcs { get; set; } = new List<NpcRef>();

        public List<OtherCharacter> Others { get; set; } = new List<OtherCharacter>();
        public List<string> RecentEvents { get; set; } = new List<string>();
        public List<string> KnownFacts { get; set; } = new List<string>();

        /// <summary>游戏自定义扩展（透传，底座不解析；object 支持数值/嵌套结构，供适配器塞任意状态）。</summary>
        public Dictionary<string, object> Extra { get; set; } = new Dictionary<string, object>();
    }
}
