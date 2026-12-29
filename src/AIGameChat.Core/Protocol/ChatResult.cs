namespace AIGameChat.Core
{
    public enum ChatErrorCode
    {
        None = 0,
        NotConfigured = 1,
        Unauthorized = 2,
        NotFound = 3,
        QuotaOrRateLimit = 4,
        Timeout = 5,
        NetworkError = 6,
        Cancelled = 7,
        InvalidResponse = 8,
        ServerError = 9
    }

    public class ChatResult
    {
        public bool Success { get; set; }
        public ChatErrorCode ErrorCode { get; set; }
        public string ErrorDetail { get; set; }
        public string ReplyText { get; set; }
        public ChatMeta Meta { get; set; }
        public long LatencyMs { get; set; }
    }

    public class ChatTestResult
    {
        public bool Success { get; set; }
        public ChatErrorCode ErrorCode { get; set; }
        public string Message { get; set; }
        public long LatencyMs { get; set; }
    }
}
