using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

public sealed class MockResponse
{
    public int StatusCode { get; set; } = 200;
    public string ContentType { get; set; } = "application/json";
    public string Body { get; set; } = "";
}

/// <summary>本地 mock OpenAI 兼容服务器：用于不依赖真实 API 的确定性测试。</summary>
public sealed class MockOpenAiServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly Func<string, MockResponse> _handler;

    public string BaseUrl { get; }
    public int RequestCount { get; private set; }
    public string LastRequestBody { get; private set; } = "";

    public MockOpenAiServer(Func<string, MockResponse> handler)
    {
        _handler = handler;
        int port = FreePort();
        BaseUrl = "http://127.0.0.1:" + port + "/v1";
        _listener = new HttpListener();
        _listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        _listener.Start();
        Task.Run(Loop);
    }

    private static int FreePort()
    {
        TcpListener l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private async Task Loop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch { break; }

            RequestCount++;
            using (StreamReader r = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding ?? Encoding.UTF8))
                LastRequestBody = r.ReadToEnd();

            MockResponse resp = _handler(LastRequestBody);
            ctx.Response.StatusCode = resp.StatusCode;
            ctx.Response.ContentType = resp.ContentType;
            byte[] bytes = Encoding.UTF8.GetBytes(resp.Body ?? "");
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
            ctx.Response.OutputStream.Close();
        }
    }

    public void Dispose()
    {
        try { _listener.Stop(); } catch { }
        try { _listener.Close(); } catch { }
    }
}
