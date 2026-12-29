using System.Collections.Generic;

namespace AIGameChat.Core
{
    /// <summary>提示词组装：把上下文 + 长期事实 + 历史 + 用户输入拼成发给模型的消息列表。</summary>
    public interface IPromptComposer
    {
        List<ChatMessage> Compose(GameContext context, List<string> facts, List<ChatMessage> history, string userText);
    }
}
