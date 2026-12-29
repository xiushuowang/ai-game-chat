namespace AIGameChat.Core
{
    /// <summary>
    /// 「目标 NPC」的对象化描述（对应 NTR 的 UnitSettingBase 抽象）。
    /// 覆盖层据此做多角色选择、字幕按角色变色、记忆按角色 ID 分档。
    /// 所有字段都有默认值：单角色游戏不用填，走 CharacterName 退化路径即可。
    /// </summary>
    public class NpcRef
    {
        /// <summary>唯一 ID（= GameContext.CharacterId，记忆按它分档）。</summary>
        public string Id { get; set; }

        /// <summary>显示名（字幕/选择条上显示）。</summary>
        public string Name { get; set; }

        /// <summary>代表色 #RRGGBB（字幕竖条用）；空 = 用全局主题色。</summary>
        public string Color { get; set; }

        /// <summary>是否可 AI 对话（对应 NTR 的 SupportsContact 过滤）。</summary>
        public bool CanAiChat { get; set; } = true;
    }
}
