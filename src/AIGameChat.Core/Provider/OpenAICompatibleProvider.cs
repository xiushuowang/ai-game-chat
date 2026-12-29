using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AIGameChat.Core
{
    /// <summary>
    /// OpenAI 兼容 Provider：POST /chat/completions，支持流式（SSE）与非流式。
    /// 纯 HttpClient 实现，不依赖引擎；换模型只需改 ProviderConfig。
    /// </summary>
    public class OpenAICompatibleProvider : ILLMProvider
    {
        private readonly ProviderConfig _config;

        public OpenAICompatibleProvider(ProviderConfig config)
        {
            _config = config;
        }

        public Task<ChatResult> SendChatAsync(ChatRequest request, Action<string> onChunk, CancellationToken cancellationToken)
            => SendAsync(request, onChunk, cancellationToken);

        public Task<ChatTestResult> TestConnectionAsync(ProviderConfig config, CancellationToken cancellationToken)
            => TestAsync(config, cancellationToken);

        private async Task<ChatResult> SendAsync(ChatRequest request, Action<string> onChunk, CancellationToken ct)
        {
            string url = BuildChatCompletionsUrl(_config.BaseUrl);
            if (string.IsNullOrEmpty(url) || string.IsNullOrWhiteSpace(_config.Model))
                return Fail(ChatErrorCode.NotConfigured, "BaseUrl or Model is empty");

            Stopwatch sw = Stopwatch.StartNew();
            ChatResult last = null;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    ChatResult result = await TrySendOnceAsync(url, request, onChunk, ct).ConfigureAwait(false);
                    result.LatencyMs = sw.ElapsedMilliseconds;
                    last = result;

                    if (result.Success || !ShouldRetry(result.ErrorCode))
                        return result;

                    int delayMs = result.ErrorCode == ChatErrorCode.QuotaOrRateLimit ? 2000 : 1000;
                    await Task.Delay(delayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return ct.IsCancellationRequested
                        ? Fail(ChatErrorCode.Cancelled, "Cancelled")
                        : Fail(ChatErrorCode.Timeout, "Request timed out");
                }
                catch (Exception ex)
                {
                    last = Fail(ChatErrorCode.NetworkError, ex.Message);
                    if (attempt == 0)
                    {
                        await Task.Delay(1000, ct).ConfigureAwait(false);
                        continue;
                    }
                    return last;
                }
            }
            return last ?? Fail(ChatErrorCode.NetworkError, "Unknown");
        }

        private async Task<ChatResult> TrySendOnceAsync(string url, ChatRequest request, Action<string> onChunk, CancellationToken ct)
        {
            string body = BuildRequestBody(request);
            using (HttpClient http = NewHttpClient(request.TimeoutSeconds))
            using (HttpRequestMessage httpRequest = new HttpRequestMessage(HttpMethod.Post, url))
            {
                httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
                httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(request.Stream ? "text/event-stream" : "application/json"));
                if (!string.IsNullOrEmpty(_config.ApiKey))
                    httpRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _config.ApiKey);

                using (HttpResponseMessage response = await http.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        string err = await SafeReadAsync(response).ConfigureAwait(false);
                        string detail = ExtractErrorMessage(err);
                        if (string.IsNullOrWhiteSpace(detail))
                            detail = string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase : err;
                        return Fail(Classify((int)response.StatusCode), detail);
                    }

                    if (request.Stream)
                        return await ReadStreamAsync(response, onChunk, ct).ConfigureAwait(false);
                    return await ReadNonStreamAsync(response).ConfigureAwait(false);
                }
            }
        }

        private static bool ShouldRetry(ChatErrorCode code)
        {
            return code == ChatErrorCode.Timeout || code == ChatErrorCode.NetworkError ||
                   code == ChatErrorCode.ServerError || code == ChatErrorCode.QuotaOrRateLimit;
        }

        private async Task<ChatTestResult> TestAsync(ProviderConfig config, CancellationToken ct)
        {
            OpenAICompatibleProvider p = new OpenAICompatibleProvider(config);
            ChatResult r = await p.SendAsync(new ChatRequest
            {
                Messages = new List<ChatMessage> { new ChatMessage("user", "Reply with just OK.") },
                Stream = false,
                Temperature = 0f,
                MaxTokens = 32,
                TimeoutSeconds = 30
            }, null, ct).ConfigureAwait(false);

            return new ChatTestResult
            {
                Success = r.Success,
                ErrorCode = r.ErrorCode,
                Message = r.Success ? r.ReplyText : r.ErrorDetail,
                LatencyMs = r.LatencyMs
            };
        }

        private string BuildRequestBody(ChatRequest request)
        {
            Dictionary<string, object> obj = new Dictionary<string, object>
            {
                ["model"] = _config.Model,
                ["stream"] = request.Stream,
                ["temperature"] = request.Temperature,
                ["max_tokens"] = request.MaxTokens,
                ["messages"] = request.Messages
            };
            return JsonConvert.SerializeObject(obj);
        }

        private async Task<ChatResult> ReadStreamAsync(HttpResponseMessage response, Action<string> onChunk, CancellationToken ct)
        {
            StringBuilder raw = new StringBuilder();
            using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                {
                    if (ct.IsCancellationRequested) return Fail(ChatErrorCode.Cancelled, "Cancelled");
                    if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:")) continue;
                    string data = line.Substring(5).Trim();
                    if (data == "[DONE]") break;
                    string content = ExtractDeltaContent(data);
                    if (!string.IsNullOrEmpty(content))
                    {
                        raw.Append(content);
                        onChunk?.Invoke(raw.ToString());
                    }
                }
            }

            string text = raw.ToString();
            if (string.IsNullOrWhiteSpace(text))
                return Fail(ChatErrorCode.InvalidResponse, "Empty response content");
            return new ChatResult { Success = true, ErrorCode = ChatErrorCode.None, ReplyText = text };
        }

        private async Task<ChatResult> ReadNonStreamAsync(HttpResponseMessage response)
        {
            string json = await SafeReadAsync(response).ConfigureAwait(false);
            string content = ExtractMessageContent(json);
            if (string.IsNullOrWhiteSpace(content))
                return Fail(ChatErrorCode.InvalidResponse, "Response missing assistant message");
            return new ChatResult { Success = true, ErrorCode = ChatErrorCode.None, ReplyText = content };
        }

        private static string ExtractDeltaContent(string json)
        {
            try
            {
                JObject obj = JObject.Parse(json);
                return (string)obj["choices"]?[0]?["delta"]?["content"] ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractMessageContent(string json)
        {
            try
            {
                JObject obj = JObject.Parse(json);
                return (string)obj["choices"]?[0]?["message"]?["content"] ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractErrorMessage(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return "";
            try
            {
                return (string)JObject.Parse(json)["error"]?["message"] ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static async Task<string> SafeReadAsync(HttpResponseMessage response)
        {
            try { return await response.Content.ReadAsStringAsync().ConfigureAwait(false); }
            catch { return ""; }
        }

        private static HttpClient NewHttpClient(int timeoutSeconds)
        {
            HttpClient http = new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(Clamp(timeoutSeconds, 5, 90));
            return http;
        }

        private static string BuildChatCompletionsUrl(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) return "";
            if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out Uri uri)) return "";
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return "";
            string path = uri.AbsolutePath.TrimEnd('/');
            if (!path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                path += "/chat/completions";
            return uri.GetLeftPart(UriPartial.Authority) + path + uri.Query;
        }

        private static ChatErrorCode Classify(int statusCode)
        {
            if (statusCode == 401 || statusCode == 403) return ChatErrorCode.Unauthorized;
            if (statusCode == 404) return ChatErrorCode.NotFound;
            if (statusCode == 402 || statusCode == 429) return ChatErrorCode.QuotaOrRateLimit;
            if (statusCode >= 500) return ChatErrorCode.ServerError;
            return ChatErrorCode.NetworkError;
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static ChatResult Fail(ChatErrorCode code, string detail, long latency = 0)
        {
            return new ChatResult { Success = false, ErrorCode = code, ErrorDetail = detail, LatencyMs = latency };
        }
    }
}
