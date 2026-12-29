namespace AIGameChat.Core
{
    /// <summary>上下文适配器（每游戏实现一次）：读取游戏状态，翻译成标准 GameContext。</summary>
    public interface IContextAdapter
    {
        GameContext ReadState();
    }

    /// <summary>
    /// 可选能力：多角色适配器按「当前选中的目标 NPC」重读上下文（关系/好感/位置跟着换目标）。
    /// 前端只会在用户明确选中了某个 NPC 时调用；不实现则回退到 ReadState() + 前端覆盖角色名/色。
    /// </summary>
    public interface ITargetAwareAdapter
    {
        GameContext ReadStateFor(string npcId);
    }
}
