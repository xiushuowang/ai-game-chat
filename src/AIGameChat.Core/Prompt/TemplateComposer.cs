using System.Collections.Generic;
using System.Text;

namespace AIGameChat.Core
{
    /// <summary>
    /// 占位符模板组装器。系统提示词模板支持 {character_name}/{player_name}/{language}/{scene}/{location}/
    /// {game_time}/{relationship_tier}/{outfit}/{current_activity}/{mood}/{relationship}/{world_background}/
    /// {player_context}/{tags}/{others}/{recent_events}/{known_facts}/{facts}/{extra}。
    /// 用户模板默认 {user_text}。
    /// </summary>
    public class TemplateComposer : IPromptComposer
    {
        private readonly string _systemTemplate;
        private readonly string _userTemplate;

        public TemplateComposer(string systemTemplate, string userTemplate = "{user_text}")
        {
            _systemTemplate = systemTemplate ?? "";
            _userTemplate = userTemplate ?? "{user_text}";
        }

        public List<ChatMessage> Compose(GameContext context, List<string> facts, List<ChatMessage> history, string userText)
        {
            Dictionary<string, string> vars = BuildVars(context, facts);

            List<ChatMessage> messages = new List<ChatMessage>();
            messages.Add(new ChatMessage("system", Render(_systemTemplate, vars)));

            if (history != null)
            {
                for (int i = 0; i < history.Count; i++)
                    messages.Add(history[i]);
            }

            messages.Add(new ChatMessage("user", RenderUser(_userTemplate, userText)));
            return messages;
        }

        private static Dictionary<string, string> BuildVars(GameContext ctx, List<string> facts)
        {
            Dictionary<string, string> vars = new Dictionary<string, string>
            {
                ["character_name"] = ctx.CharacterName ?? "",
                ["player_name"] = ctx.PlayerName ?? "",
                ["language"] = ctx.Language ?? "zh",
                ["scene"] = ctx.Scene ?? "",
                ["location"] = ctx.Location ?? "",
                ["game_time"] = ctx.GameTime ?? "",
                ["relationship_tier"] = ctx.RelationshipTier.ToString(),
                ["outfit"] = ctx.Outfit ?? "",
                ["current_activity"] = ctx.CurrentActivity ?? "",
                ["mood"] = ctx.Mood ?? "",
                ["relationship"] = ctx.Relationship ?? "",
                ["world_background"] = ctx.WorldBackground ?? "",
                ["player_context"] = ctx.PlayerContext ?? "",
                ["tags"] = Join(ctx.Tags, "、"),
                ["others"] = RenderOthers(ctx.Others),
                ["recent_events"] = Join(ctx.RecentEvents, "；"),
                ["known_facts"] = Join(ctx.KnownFacts, "、"),
                ["facts"] = Join(facts, "；"),
                ["extra"] = RenderExtra(ctx.Extra)
            };
            return vars;
        }

        private static string RenderOthers(List<OtherCharacter> others)
        {
            if (others == null || others.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < others.Count; i++)
            {
                OtherCharacter o = others[i];
                if (string.IsNullOrEmpty(o.Name)) continue;
                sb.Append("- ").Append(o.Name);
                if (!string.IsNullOrEmpty(o.State)) sb.Append("：").Append(o.State);
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }

        private static string Join(List<string> items, string separator)
        {
            if (items == null || items.Count == 0) return "";
            return string.Join(separator, items);
        }

        private static string Render(string template, Dictionary<string, string> vars)
        {
            string s = template ?? "";
            foreach (KeyValuePair<string, string> kv in vars)
                s = s.Replace("{" + kv.Key + "}", kv.Value ?? "");
            return s;
        }

        private static string RenderUser(string template, string userText)
        {
            return (template ?? "").Replace("{user_text}", userText ?? "");
        }

        private static string RenderExtra(Dictionary<string, object> extra)
        {
            if (extra == null || extra.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, object> kv in extra)
            {
                if (kv.Value == null) continue;
                sb.Append("- ").Append(kv.Key).Append("：").Append(kv.Value).AppendLine();
            }
            return sb.ToString().TrimEnd();
        }
    }
}
