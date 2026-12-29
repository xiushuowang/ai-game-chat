using System;
using AIGameChat.Adapters;
using AIGameChat.Core;

// 用法:
//   dotnet run --project src/AIGameChat.Cli -- <存档json路径> "你好"
// 环境变量（可选，缺省跳过真实调用）:
//   AI_BASE_URL  AI_MODEL  AI_API_KEY
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("用法: AIGameChat.Cli <存档json路径> <消息>");
            return 2;
        }
        string savePath = args[0];
        string message = args[1];
        string adapterName = args.Length > 2 ? args[2].ToLowerInvariant() : "hikikomori";

        string baseUrl = Environment.GetEnvironmentVariable("AI_BASE_URL") ?? "";
        string model = Environment.GetEnvironmentVariable("AI_MODEL") ?? "";
        string key = Environment.GetEnvironmentVariable("AI_API_KEY") ?? "";

        IContextAdapter adapter;
        if (adapterName == "otousan")
            adapter = OtousanContextAdapter.FromFile(savePath, "小悠", "爸爸", "sayu");
        else if (adapterName == "romantic")
            adapter = RomanticEscapadesAdapter.FromFile(savePath, "青衫", "主角", "girl0");
        else if (adapterName == "natsunooto")
            adapter = AdapterRegistry.Create("natsunooto", savePath);
        else if (adapterName == "rpgmv")
            adapter = RpgMakerMvAdapter.FromDir(savePath, "结衣", "主角", "hero");
        else if (adapterName == "wolf")
            adapter = WolfRpgAdapter.FromPath(savePath, "妹妹", "哥哥");
        else if (adapterName == "renpy")
            adapter = RenpyContextAdapter.FromPath(savePath, "她", "你", "renpy");
        else if (adapterName == "uesave")
            adapter = UeSaveAdapter.FromPath(savePath);
        else
            adapter = HikikomoriContextAdapter.FromFile(savePath, "舞", "爸爸", "mai");

        var provider = new OpenAICompatibleProvider(new ProviderConfig
        {
            BaseUrl = baseUrl,
            Model = model,
            ApiKey = key
        });

        const string template =
            "你是{character_name}，正在和{player_name}相处。\n" +
            "【场景】{scene}（{location}），{game_time}\n" +
            "【你此刻】{current_activity}；穿着：{outfit}；心情：{mood}\n" +
            "【{player_name}的状态】{player_context}\n" +
            "【关系】{relationship}\n" +
            "【你记得的事】{facts}\n" +
            "【其它】{extra}\n" +
            "请始终以角色身份、用{language}自然回答，不要提到你是 AI 或系统。";

        var agent = new ChatAgent(
            provider,
            new TemplateComposer(template),
            new JsonMemoryStore(),
            new SafetyParser(),
            adapter);
        agent.Configure(0.8f, 600, 25);

        GameContext c = adapter.ReadState();
        Console.WriteLine("[ctx] " + c.CharacterName + " | " + c.PlayerName + " | " + c.Scene + " | " + c.Location
            + " | " + c.GameTime + " | tier=" + c.RelationshipTier + " | " + c.Outfit + " | " + c.CurrentActivity
            + " | " + c.Relationship);

        if (string.IsNullOrEmpty(baseUrl))
        {
            Console.WriteLine("[skip] 未配置 AI_BASE_URL，仅打印上下文，不做真实调用。");
            return 0;
        }

        try
        {
            string prev = "";
            ChatOutput output = agent.SendAsync(message, chunk =>
            {
                Console.Write("\r" + chunk + new string(' ', Math.Max(0, prev.Length - chunk.Length)));
                prev = chunk;
            }).GetAwaiter().GetResult();
            Console.WriteLine();
            Console.WriteLine("[reply] " + (output != null ? output.Text : "(空)"));
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[error] " + ex.Message);
            return 1;
        }
    }
}
