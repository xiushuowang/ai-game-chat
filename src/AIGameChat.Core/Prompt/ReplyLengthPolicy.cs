namespace AIGameChat.Core
{
    public enum ReplyLength
    {
        Short,
        Normal,
        Expanded
    }

    /// <summary>回复长度与 token 决策：根据用户输入与情境决定回复多长、给多少 token（冗余、可调）。</summary>
    public static class ReplyLengthPolicy
    {
        private static readonly string[] SeriousKeywords =
        {
            "为什么", "为啥", "凭什么", "怎么", "如何", "详细", "具体", "展开", "解释",
            "你觉得", "你认为", "想法", "感受", "告诉我", "回忆", "经历", "故事", "计划", "打算",
            "描述", "形容", "原因", "到底", "认真", "说说", "讲讲", "聊聊",
            "why", "how", "tell me", "explain", "describe", "what do you think", "feel about"
        };

        public static ReplyLength Decide(string userText, GameContext context)
        {
            string t = (userText ?? "").Trim();
            if (t.Length == 0) return ReplyLength.Short;

            if (context != null && IsSituationRestricted(context)) return ReplyLength.Short;
            if (LooksLikeSeriousQuestion(t)) return ReplyLength.Expanded;
            return ReplyLength.Normal;
        }

        public static int ResolveMaxTokens(ReplyLength length, int configuredMax)
        {
            int max = configuredMax <= 0 ? 600 : configuredMax;
            switch (length)
            {
                case ReplyLength.Expanded: return Clamp(max, 64, 1024);
                case ReplyLength.Normal: return Clamp(System.Math.Min(max, 360), 64, 1024);
                default: return Clamp(System.Math.Min(max, 220), 64, 1024);
            }
        }

        private static bool IsSituationRestricted(GameContext ctx)
        {
            string a = ctx.CurrentActivity ?? "";
            return a.Contains("互动中") || a.Contains("忙碌") || a.Contains("紧张") || a.Contains("危险");
        }

        private static bool LooksLikeSeriousQuestion(string t)
        {
            if (t.Length >= 45) return true;
            string lower = t.ToLowerInvariant();
            for (int i = 0; i < SeriousKeywords.Length; i++)
                if (lower.Contains(SeriousKeywords[i])) return true;
            return false;
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
