using System.Collections.Generic;
using AIGameChat.Core;
using Xunit;

public class TemplateComposerTests
{
    [Fact]
    public void Compose_ReplacesPlaceholders()
    {
        var composer = new TemplateComposer("你是{character_name}，地点{scene}");
        var ctx = new GameContext { CharacterName = "小红", Scene = "客厅", PlayerName = "我" };
        var msgs = composer.Compose(ctx, null, null, "你好");
        Assert.Equal(2, msgs.Count);
        Assert.Equal("system", msgs[0].Role);
        Assert.Equal("你是小红，地点客厅", msgs[0].Content);
        Assert.Equal("你好", msgs[1].Content);
    }

    [Fact]
    public void Compose_IncludesHistoryAndFacts()
    {
        var composer = new TemplateComposer("记忆：{facts}");
        var ctx = new GameContext { CharacterName = "x" };
        var history = new List<ChatMessage> { new ChatMessage("user", "老对话") };
        var facts = new List<string> { "约定周五见面", "主角叫佐藤" };
        var msgs = composer.Compose(ctx, facts, history, "新话");
        Assert.Equal("记忆：约定周五见面；主角叫佐藤", msgs[0].Content);
        Assert.Equal("老对话", msgs[1].Content);
        Assert.Equal(3, msgs.Count);
    }

    [Fact]
    public void Compose_DoesNotSubstitutePlaceholdersInUserText()
    {
        var composer = new TemplateComposer("你是{character_name}");
        var ctx = new GameContext { CharacterName = "小红" };
        var msgs = composer.Compose(ctx, null, null, "我叫{character_name}");
        Assert.Equal("我叫{character_name}", msgs[1].Content);
    }

    [Fact]
    public void Compose_RendersExtra()
    {
        var composer = new TemplateComposer("扩展：{extra}");
        var ctx = new GameContext { CharacterName = "x" };
        ctx.Extra["hp"] = 100;
        var msgs = composer.Compose(ctx, null, null, "hi");
        Assert.Contains("hp：100", msgs[0].Content);
    }
}
