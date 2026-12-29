namespace AIGameChat.Core
{
    /// <summary>输出解析：从模型原始返回里拆出"可见文本"与"隐藏元数据"，并剥离思考块。</summary>
    public interface IOutputParser
    {
        string ExtractStreamingText(string accumulated);

        ChatOutput Parse(string raw);
    }
}
