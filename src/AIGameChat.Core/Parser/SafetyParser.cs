using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Core
{
    /// <summary>
    /// 双通道输出解析：从模型原始返回里拆出"可见正文"与"&lt;META&gt; 元数据"，并剥离思考块。
    /// 元数据协议（一期）：正文末尾可附 <META>{"emotion":"normal|shy|nervous|guilty|aroused|cold"}</META>。
    /// </summary>
    public class SafetyParser : IOutputParser
    {
        private const string MetaOpen = "<META>";
        private const string MetaClose = "</META>";

        private static readonly Regex ThinkRegex = new Regex("<think>[\\s\\S]*?</think>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly string[] AllowedEmotions = { "normal", "shy", "nervous", "guilty", "aroused", "cold" };

        private readonly string[] _stripPrefixes;

        public SafetyParser(string[] stripPrefixes = null)
        {
            _stripPrefixes = stripPrefixes ?? new string[0];
        }

        public string ExtractStreamingText(string accumulated)
        {
            if (string.IsNullOrEmpty(accumulated)) return "";
            string text = StripThinkBlocks(accumulated);
            int idx = text.IndexOf(MetaOpen, StringComparison.OrdinalIgnoreCase);
            text = idx < 0 ? TrimPartialOpenTag(text, MetaOpen) : text.Substring(0, idx);
            return text.Trim();
        }

        public ChatOutput Parse(string raw)
        {
            ChatOutput output = new ChatOutput();
            if (string.IsNullOrWhiteSpace(raw)) { output.Text = ""; return output; }

            string text = StripThinkBlocks(raw);
            int idx = text.IndexOf(MetaOpen, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int start = idx + MetaOpen.Length;
                int end = text.IndexOf(MetaClose, start, StringComparison.OrdinalIgnoreCase);
                string payload = end >= 0 ? text.Substring(start, end - start) : text.Substring(start);
                output.Meta = ParseMeta(payload);
                text = (text.Substring(0, idx) + (end >= 0 ? text.Substring(end + MetaClose.Length) : "")).Trim();
            }
            output.Text = Sanitize(text);
            return output;
        }

        private static ChatMeta ParseMeta(string payload)
        {
            ChatMeta meta = new ChatMeta();
            if (string.IsNullOrWhiteSpace(payload)) return meta;
            try
            {
                JObject obj = JObject.Parse(payload);
                meta.Emotion = ParseEmotionValue((string)obj["emotion"]);
                meta.Action = (string)obj["action"] ?? "";
                if (obj["data"] is JObject dataObj)
                {
                    Dictionary<string, object> dict = dataObj.ToObject<Dictionary<string, object>>();
                    if (dict != null) meta.Data = dict;
                }
            }
            catch
            {
                // 元数据损坏时回退默认值
            }
            return meta;
        }

        private static string ParseEmotionValue(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "normal";
            string e = raw.Trim().ToLowerInvariant();
            for (int i = 0; i < AllowedEmotions.Length; i++)
                if (e == AllowedEmotions[i]) return AllowedEmotions[i];
            return "normal";
        }

        private static string StripThinkBlocks(string text)
        {
            string t = ThinkRegex.Replace(text, "");
            int i = t.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) return t.Substring(0, i);
            return TrimPartialOpenTag(t, "<think>");
        }

        private static string TrimPartialOpenTag(string text, string tag)
        {
            for (int n = Math.Min(tag.Length - 1, text.Length); n >= 1; n--)
            {
                string suffix = text.Substring(text.Length - n);
                if (tag.StartsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return text.Substring(0, text.Length - n);
            }
            return text;
        }

        private string Sanitize(string text)
        {
            string t = (text ?? "").Trim();
            for (int i = 0; i < _stripPrefixes.Length; i++)
            {
                string p = _stripPrefixes[i];
                if (!string.IsNullOrEmpty(p) && t.StartsWith(p, StringComparison.Ordinal))
                    t = t.Substring(p.Length).TrimStart();
            }
            return t;
        }
    }
}
