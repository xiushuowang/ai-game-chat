using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AIGameChat.Core
{
    /// <summary>默认事实抽取器：用一次 LLM 调用，把近期对话抽成"关键事实"列表（一行一条）。</summary>
    public class LlmFactExtractor : IFactExtractor
    {
        private const string DefaultPrompt =
            "请从下面的对话中抽取需要长期记住的关键事实（人物关系、约定、经历、状态变化等）。" +
            "每条只写一句明确事实，不要重复、不要编造，不确定的略过。直接输出，每行一条：\n\n{history}";

        private static readonly Regex MarkerRegex = new Regex(@"^[\s\-*•·\d]+[.、)）]?\s*");

        private readonly ILLMProvider _provider;
        private readonly string _promptTemplate;

        public LlmFactExtractor(ILLMProvider provider, string promptTemplate = null)
        {
            _provider = provider;
            _promptTemplate = promptTemplate ?? DefaultPrompt;
        }

        public async Task<List<string>> ExtractAsync(string characterId, List<ChatMessage> recent)
        {
            string history = BuildHistory(recent);
            if (string.IsNullOrWhiteSpace(history)) return new List<string>();

            string prompt = _promptTemplate.Replace("{history}", history);
            ChatResult result = await _provider.SendChatAsync(new ChatRequest
            {
                Messages = new List<ChatMessage> { new ChatMessage("user", prompt) },
                Stream = false,
                Temperature = 0.2f,
                MaxTokens = 300,
                TimeoutSeconds = 30
            }, null, CancellationToken.None).ConfigureAwait(false);

            if (!result.Success || string.IsNullOrWhiteSpace(result.ReplyText)) return new List<string>();
            return ParseLines(result.ReplyText);
        }

        private static string BuildHistory(List<ChatMessage> recent)
        {
            if (recent == null) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < recent.Count; i++)
            {
                ChatMessage m = recent[i];
                sb.AppendLine((m.Role == "assistant" ? "角色" : "玩家") + "：" + m.Content);
            }
            return sb.ToString();
        }

        private static List<string> ParseLines(string text)
        {
            List<string> list = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = MarkerRegex.Replace(lines[i], "").Trim();
                if (line.Length == 0) continue;
                if (!list.Contains(line)) list.Add(line);
            }
            return list;
        }
    }
}
