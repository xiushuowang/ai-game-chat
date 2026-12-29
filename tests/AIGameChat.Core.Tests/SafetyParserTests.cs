using AIGameChat.Core;
using Xunit;

public class SafetyParserTests
{
    [Fact]
    public void Parse_ExtractsTextAndEmotion()
    {
        var p = new SafetyParser();
        ChatOutput output = p.Parse("你好呀\n<META>{\"emotion\":\"shy\"}</META>");
        Assert.Equal("你好呀", output.Text);
        Assert.Equal("shy", output.Meta.Emotion);
    }

    [Fact]
    public void Parse_StripsThinkBlocks()
    {
        var p = new SafetyParser();
        Assert.Equal("正文内容", p.Parse("<think>内心独白</think>正文内容").Text);
    }

    [Fact]
    public void Parse_InvalidEmotionFallsBackToNormal()
    {
        var p = new SafetyParser();
        Assert.Equal("normal", p.Parse("文本<META>{\"emotion\":\"weird\"}</META>").Meta.Emotion);
    }

    [Fact]
    public void Parse_NoMetaDefaultsToNormal()
    {
        var p = new SafetyParser();
        Assert.Equal("normal", p.Parse("纯文本").Meta.Emotion);
    }

    [Fact]
    public void ExtractStreamingText_CutsPartialMeta()
    {
        var p = new SafetyParser();
        Assert.Equal("部分", p.ExtractStreamingText("部分<MET"));
    }

    [Fact]
    public void Parse_StripsConfiguredPrefix()
    {
        var p = new SafetyParser(new[] { "角色：" });
        Assert.Equal("你好", p.Parse("角色：你好").Text);
    }

    [Fact]
    public void Parse_ExtractsActionAndData()
    {
        var p = new SafetyParser();
        ChatOutput output = p.Parse("好的<META>{\"emotion\":\"shy\",\"action\":\"nude\",\"data\":{\"x\":1}}");
        Assert.Equal("好的", output.Text);
        Assert.Equal("nude", output.Meta.Action);
        Assert.True(output.Meta.Data.ContainsKey("x"));
    }
}
