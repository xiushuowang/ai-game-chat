using System.Collections.Generic;
using System.Threading.Tasks;

namespace AIGameChat.Core
{
    /// <summary>可选事实抽取器：从近期对话抽取"需要长期记住的关键事实"（关系/约定/经历/状态变化），逐条输出。默认不启用。</summary>
    public interface IFactExtractor
    {
        Task<List<string>> ExtractAsync(string characterId, List<ChatMessage> recent);
    }
}
