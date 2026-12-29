using System.Collections.Generic;

namespace AIGameChat.Core
{
    public class MemoryRecord
    {
        public string Role { get; set; }
        public string Content { get; set; }
        public string Emotion { get; set; }
        public long UnixTime { get; set; }
    }

    /// <summary>记忆存取（按角色 id 分组；短期原文 + 长期事实条目 + 可持久化）。</summary>
    public interface IMemoryStore
    {
        void AppendRound(string characterId, string user, string assistant, string emotion);

        List<ChatMessage> GetRecent(string characterId, int max);

        List<string> GetFacts(string characterId);

        void AddFacts(string characterId, List<string> facts);

        bool NeedsConsolidate(string characterId);

        void Reset(string characterId);

        void Save(string path);

        void Load(string path);
    }
}
