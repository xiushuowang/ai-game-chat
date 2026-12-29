using AIGameChat.Core;
using Xunit;

public class ReplyLengthPolicyTests
{
    [Fact]
    public void Decide_SeriousQuestion_Expanded()
    {
        Assert.Equal(ReplyLength.Expanded, ReplyLengthPolicy.Decide("你觉得这件事怎么样，能详细说说你的想法吗？", new GameContext()));
    }

    [Fact]
    public void Decide_LongText_Expanded()
    {
        Assert.Equal(ReplyLength.Expanded, ReplyLengthPolicy.Decide(new string('长', 50), new GameContext()));
    }

    [Fact]
    public void Decide_SituationRestricted_Short()
    {
        var ctx = new GameContext { CurrentActivity = "正在互动中" };
        Assert.Equal(ReplyLength.Short, ReplyLengthPolicy.Decide("你觉得怎么样？", ctx));
    }

    [Fact]
    public void Decide_Casual_Normal()
    {
        Assert.Equal(ReplyLength.Normal, ReplyLengthPolicy.Decide("你好呀", new GameContext()));
    }

    [Fact]
    public void ResolveMaxTokens_Bounds()
    {
        Assert.True(ReplyLengthPolicy.ResolveMaxTokens(ReplyLength.Short, 600) <= 220);
        Assert.True(ReplyLengthPolicy.ResolveMaxTokens(ReplyLength.Normal, 600) <= 360);
        Assert.Equal(600, ReplyLengthPolicy.ResolveMaxTokens(ReplyLength.Expanded, 600));
    }
}
