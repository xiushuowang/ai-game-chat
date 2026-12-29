using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace AIGameChat.Core
{
    [Serializable]
    public class MemorySession
    {
        public List<MemoryRecord> Recent { get; set; } = new List<MemoryRecord>();
        public List<string> Facts { get; set; } = new List<string>();
        public int UnconsolidatedRounds { get; set; }
    }

    /// <summary>
    /// JSON 文件记忆存储：按角色 id 分组。
    /// 短期 = 最近原文窗口；长期 = 事实条目列表（抽取而非模糊摘要，记得清楚、防污染）。
    /// 线程安全（多角色并行共用同一实例时加锁）。
    /// </summary>
    public class JsonMemoryStore : IMemoryStore
    {
        public const int MaxStored = 30;               // 短期原文窗口上限
        public const int MaxFacts = 100;               // 长期事实条数上限
        public const int ConsolidateTriggerRounds = 8; // 每攒满多少轮触发一次事实抽取

        private readonly object _lock = new object();
        private readonly Dictionary<string, MemorySession> _sessions = new Dictionary<string, MemorySession>();

        public void AppendRound(string characterId, string user, string assistant, string emotion)
        {
            lock (_lock)
            {
                MemorySession s = GetOrCreate(characterId);
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (!string.IsNullOrWhiteSpace(user))
                    s.Recent.Add(new MemoryRecord { Role = "user", Content = user, UnixTime = now });
                if (!string.IsNullOrWhiteSpace(assistant))
                    s.Recent.Add(new MemoryRecord { Role = "assistant", Content = assistant, Emotion = emotion ?? "normal", UnixTime = now });

                s.UnconsolidatedRounds++;
                if (s.Recent.Count > MaxStored)
                    s.Recent.RemoveRange(0, s.Recent.Count - MaxStored);
            }
        }

        public List<ChatMessage> GetRecent(string characterId, int max)
        {
            lock (_lock)
            {
                MemorySession s = TryGet(characterId);
                if (s == null || s.Recent == null || s.Recent.Count == 0) return new List<ChatMessage>();

                int start = s.Recent.Count > max ? s.Recent.Count - max : 0;
                List<ChatMessage> result = new List<ChatMessage>();
                for (int i = start; i < s.Recent.Count; i++)
                    result.Add(new ChatMessage(s.Recent[i].Role, s.Recent[i].Content));
                return result;
            }
        }

        public List<string> GetFacts(string characterId)
        {
            lock (_lock)
            {
                MemorySession s = TryGet(characterId);
                return s == null ? new List<string>() : new List<string>(s.Facts);
            }
        }

        public void AddFacts(string characterId, List<string> facts)
        {
            lock (_lock)
            {
                if (facts == null || facts.Count == 0) return;
                MemorySession s = GetOrCreate(characterId);
                for (int i = 0; i < facts.Count; i++)
                {
                    string t = (facts[i] ?? "").Trim();
                    if (t.Length == 0) continue;
                    if (!s.Facts.Contains(t)) s.Facts.Add(t);
                }
                s.UnconsolidatedRounds = 0;
                if (s.Facts.Count > MaxFacts)
                    s.Facts.RemoveRange(0, s.Facts.Count - MaxFacts);
            }
        }

        public bool NeedsConsolidate(string characterId)
        {
            lock (_lock)
            {
                MemorySession s = TryGet(characterId);
                return s != null && s.UnconsolidatedRounds >= ConsolidateTriggerRounds;
            }
        }

        public void Reset(string characterId)
        {
            lock (_lock)
            {
                _sessions.Remove(characterId);
            }
        }

        public void Save(string path)
        {
            lock (_lock)
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string json = JsonConvert.SerializeObject(_sessions, Formatting.Indented);
                File.WriteAllText(path, json);
            }
        }

        public void Load(string path)
        {
            lock (_lock)
            {
                if (!File.Exists(path)) return;
                try
                {
                    string json = File.ReadAllText(path);
                    Dictionary<string, MemorySession> loaded = JsonConvert.DeserializeObject<Dictionary<string, MemorySession>>(json);
                    if (loaded != null)
                    {
                        _sessions.Clear();
                        foreach (KeyValuePair<string, MemorySession> kv in loaded)
                            _sessions[kv.Key] = kv.Value;
                    }
                }
                catch
                {
                    // 存档损坏：保持空记忆、不崩溃，避免扩大影响（数据损坏优先处理但绝不扩散）
                }
            }
        }

        private MemorySession GetOrCreate(string characterId)
        {
            if (!_sessions.TryGetValue(characterId, out MemorySession s))
            {
                s = new MemorySession();
                _sessions[characterId] = s;
            }
            return s;
        }

        private MemorySession TryGet(string characterId)
        {
            _sessions.TryGetValue(characterId, out MemorySession s);
            return s;
        }
    }
}
