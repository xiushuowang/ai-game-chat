using Newtonsoft.Json;

namespace AIGameChat.Core
{
    /// <summary>双通道输出的结构化部分（给程序看）。emotion 用于表情；action/data 为二期"AI 操作游戏"预留。</summary>
    public class ChatMeta
    {
        [JsonProperty("emotion")]
        public string Emotion { get; set; } = "normal";

        [JsonProperty("action")]
        public string Action { get; set; } = "";

        [JsonProperty("data")]
        public System.Collections.Generic.Dictionary<string, object> Data { get; set; } = new System.Collections.Generic.Dictionary<string, object>();
    }

    /// <summary>一次对话的最终输出：可见文本 + 结构化元数据。</summary>
    public class ChatOutput
    {
        public string Text { get; set; }
        public ChatMeta Meta { get; set; } = new ChatMeta();
    }
}
