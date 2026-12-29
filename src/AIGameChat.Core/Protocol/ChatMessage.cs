using Newtonsoft.Json;

namespace AIGameChat.Core
{
    /// <summary>一条聊天消息（role ∈ system/user/assistant）。序列化时强制小写键，匹配 OpenAI 兼容协议。</summary>
    public class ChatMessage
    {
        [JsonProperty("role")]
        public string Role { get; set; }

        [JsonProperty("content")]
        public string Content { get; set; }

        public ChatMessage() { }

        public ChatMessage(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }
}
