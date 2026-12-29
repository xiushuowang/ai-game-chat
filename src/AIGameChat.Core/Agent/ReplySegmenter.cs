using System;
using System.Collections.Generic;
using System.Text;

namespace AIGameChat.Core
{
    /// <summary>
    /// 回复分句器：把一段回复切成适合「字幕分页 / 逐句气泡」的小段。
    /// 规则（净室自写）：按换行拆 → 清掉前导编号与成对包裹引号 → 超长段再按句末标点切。
    /// 纯函数、无状态，方便单测。
    /// </summary>
    public static class ReplySegmenter
    {
        /// <summary>超过这个长度才按句子再切（短句不拆，保留语气）。</summary>
        public const int LongSegmentThreshold = 70;

        /// <summary>清洗一行：去首尾空白、去前导编号/项目符号、去整段包裹的引号。</summary>
        public static string Clean(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return "";
            string s = line.Trim();
            s = StripLeadingMarker(s).Trim();

            if (s.Length >= 2)
            {
                char first = s[0];
                char last = s[s.Length - 1];
                bool paired =
                    (first == '“' && last == '”') ||
                    (first == '「' && last == '」') ||
                    (first == '『' && last == '』') ||
                    (first == '‘' && last == '’') ||
                    (first == '"' && last == '"') ||
                    (first == '\'' && last == '\'');
                if (paired)
                {
                    string inner = s.Substring(1, s.Length - 2);
                    if (inner.IndexOf(first) < 0 && inner.IndexOf(last) < 0)
                        s = inner.Trim();
                }
            }
            return s;
        }

        /// <summary>把整段回复切成字幕/气泡用的小段。</summary>
        public static List<string> Split(string text)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string seg = Clean(lines[i]);
                if (seg.Length == 0) continue;
                if (seg.Length > LongSegmentThreshold) SplitBySentence(seg, result);
                else result.Add(seg);
            }
            return result;
        }

        /// <summary>把多段重新拼回一整段文本（用于日志/记忆）。</summary>
        public static string Join(IEnumerable<string> segments)
        {
            if (segments == null) return "";
            var sb = new StringBuilder();
            foreach (string s in segments)
            {
                if (string.IsNullOrEmpty(s)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(s);
            }
            return sb.ToString();
        }

        private static void SplitBySentence(string s, List<string> output)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                sb.Append(c);

                // 连续的「……」只在最后一个省略号处断开
                if (c == '…' && i + 1 < s.Length && s[i + 1] == '…') continue;

                bool isEnd = c == '。' || c == '！' || c == '？' || c == '!' || c == '?' || c == '…' || c == '；' || c == ';';
                if (!isEnd) continue;

                string piece = sb.ToString().Trim();
                if (piece.Length > 0) output.Add(piece);
                sb.Length = 0;
            }
            string tail = sb.ToString().Trim();
            if (tail.Length > 0) output.Add(tail);
        }

        private static string StripLeadingMarker(string s)
        {
            if (s.Length == 0) return s;

            // 1) 括号编号： （1） / (1) / 【1】
            int i = 0;
            char open = s[0];
            char close = open == '(' ? ')' : open == '（' ? '）' : open == '[' ? ']' : open == '【' ? '】' : '\0';
            if (close != '\0')
            {
                int j = 1;
                while (j < s.Length && char.IsDigit(s[j])) j++;
                if (j > 1 && j < s.Length && s[j] == close)
                {
                    i = j + 1;
                    while (i < s.Length && (s[i] == ' ' || s[i] == '\u3000')) i++;
                    if (i < s.Length) return s.Substring(i);
                }
            }

            // 2) 数字 + 点/顿号/右括号/冒号（后面不能紧跟数字，避免把 1.5 米 当成编号）
            int k = 0;
            while (k < s.Length && char.IsDigit(s[k])) k++;
            if (k >= 1 && k <= 2 && k < s.Length)
            {
                char m = s[k];
                bool isMarker = m == '.' || m == '、' || m == ')' || m == '）' || m == ':' || m == '：';
                bool nextIsDigit = (k + 1 < s.Length) && char.IsDigit(s[k + 1]);
                if (isMarker && !nextIsDigit)
                {
                    int p = k + 1;
                    while (p < s.Length && (s[p] == ' ' || s[p] == '\u3000')) p++;
                    if (p < s.Length) return s.Substring(p);
                }
            }

            // 3) 项目符号： - * • · 后面跟空白
            if (s.Length >= 2 && (s[0] == '-' || s[0] == '*' || s[0] == '•' || s[0] == '·') && (s[1] == ' ' || s[1] == '\u3000'))
            {
                int p = 1;
                while (p < s.Length && (s[p] == ' ' || s[p] == '\u3000')) p++;
                if (p < s.Length) return s.Substring(p);
            }

            return s;
        }
    }
}
