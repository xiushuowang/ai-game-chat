using System.Collections.Generic;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class ReplySegmenterTests
    {
        [Fact]
        public void Split_EmptyOrNull_ReturnsEmpty()
        {
            Assert.Empty(ReplySegmenter.Split(null));
            Assert.Empty(ReplySegmenter.Split(""));
            Assert.Empty(ReplySegmenter.Split("   \n  "));
        }

        [Fact]
        public void Split_SplitsByNewLine()
        {
            List<string> segs = ReplySegmenter.Split("第一句\n第二句\r\n第三句");
            Assert.Equal(new[] { "第一句", "第二句", "第三句" }, segs);
        }

        [Fact]
        public void Clean_StripsLeadingNumbering()
        {
            Assert.Equal("你好", ReplySegmenter.Clean("1. 你好"));
            Assert.Equal("你好", ReplySegmenter.Clean("1、你好"));
            Assert.Equal("你好", ReplySegmenter.Clean("(2) 你好"));
            Assert.Equal("你好", ReplySegmenter.Clean("（2）你好"));
            Assert.Equal("你好", ReplySegmenter.Clean("- 你好"));
            Assert.Equal("你好", ReplySegmenter.Clean("• 你好"));
        }

        [Fact]
        public void Clean_KeepsDecimalsAndNormalText()
        {
            Assert.Equal("1.5米左右", ReplySegmenter.Clean("1.5米左右"));
            Assert.Equal("普通的一句话", ReplySegmenter.Clean("普通的一句话"));
        }

        [Fact]
        public void Clean_StripsWrappingQuotesOnlyWhenPaired()
        {
            Assert.Equal("你好呀", ReplySegmenter.Clean("“你好呀”"));
            Assert.Equal("你好呀", ReplySegmenter.Clean("「你好呀」"));
            Assert.Equal("你“好”呀", ReplySegmenter.Clean("你“好”呀"));
        }

        [Fact]
        public void Split_LongSegment_SplitsBySentence()
        {
            string longLine = "这是一个很长的句子，用来测试按句号切分的行为是否正常工作，确保不会超过长度阈值而卡在一起。" +
                              "第二句话也写在这里，让它超过七十个字符的长度，看看会不会被切开。" +
                              "第三句话结束。";
            List<string> segs = ReplySegmenter.Split(longLine);
            Assert.True(segs.Count >= 2);
            Assert.EndsWith("。", segs[0]);
            Assert.All(segs, s => Assert.True(s.Length <= ReplySegmenter.LongSegmentThreshold + 4));
        }

        [Fact]
        public void Split_ShortLine_NotSplitBySentence()
        {
            List<string> segs = ReplySegmenter.Split("你好！今天过得怎么样？");
            Assert.Single(segs);
            Assert.Equal("你好！今天过得怎么样？", segs[0]);
        }

        [Fact]
        public void Split_Ellipsis_NotSplitInside()
        {
            string longLine = new string('啊', 60) + "……" + new string('呀', 10);
            List<string> segs = ReplySegmenter.Split(longLine);
            Assert.Equal(2, segs.Count);
            Assert.EndsWith("……", segs[0]);
            Assert.Equal(new string('呀', 10), segs[1]);
        }
    }

    public class ChatUiSettingsTests
    {
        [Fact]
        public void Defaults_AreDeepSeekAndTransparent()
        {
            var s = new ChatUiSettings();
            s.Normalize();
            Assert.False(s.Enabled);
            Assert.Equal("deepseek", s.Preset);
            Assert.Equal("", s.ThemeColor);     // 默认透明
            Assert.Equal("F9", s.Hotkey);
            Assert.Equal("natural", s.LengthMode);
            Assert.True(s.IsConfigured() == false); // 默认没有 key
        }

        [Fact]
        public void Normalize_ClampsRanges()
        {
            var s = new ChatUiSettings { Temperature = 9f, MaxTokens = 99999, TimeoutSeconds = 1, LengthMode = "bogus", Hotkey = "" };
            s.Normalize();
            Assert.Equal(ChatUiSettings.TemperatureMax, s.Temperature);
            Assert.Equal(ChatUiSettings.MaxTokensMax, s.MaxTokens);
            Assert.Equal(ChatUiSettings.TimeoutMin, s.TimeoutSeconds);
            Assert.Equal("natural", s.LengthMode);
            Assert.Equal("F9", s.Hotkey);
        }

        [Fact]
        public void IsConfigured_RespectsPresetKeyRequirement()
        {
            var s = new ChatUiSettings { Preset = "ollama", BaseUrl = "http://127.0.0.1:11434/v1", Model = "qwen2.5:14b", ApiKey = "" };
            Assert.True(s.IsConfigured());

            s.Preset = "deepseek";
            s.ApiKey = "";
            Assert.False(s.IsConfigured());
            s.ApiKey = "sk-test";
            Assert.True(s.IsConfigured());

            s.BaseUrl = "";
            Assert.False(s.IsConfigured());
        }

        [Fact]
        public void ResolveConfiguredMaxTokens_MapsLengthMode()
        {
            Assert.Equal(220, new ChatUiSettings { LengthMode = "concise" }.ResolveConfiguredMaxTokens());
            Assert.Equal(1024, new ChatUiSettings { LengthMode = "detailed" }.ResolveConfiguredMaxTokens());
            Assert.Equal(600, new ChatUiSettings { LengthMode = "natural", MaxTokens = 600 }.ResolveConfiguredMaxTokens());
        }

        [Fact]
        public void Presets_ContainsExpectedAndFindable()
        {
            Assert.Equal(6, ChatUiPresets.All.Count);
            Assert.NotNull(ChatUiPresets.Find("deepseek"));
            Assert.Null(ChatUiPresets.Find("nope"));
            Assert.False(ChatUiPresets.Find("ollama").RequiresKey);
            Assert.True(ChatUiPresets.Find("openai").RequiresKey);
        }
    }
}
