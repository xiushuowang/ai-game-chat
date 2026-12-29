using AIGameChat.Adapters;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class RpgMakerMvAdapterTests
    {
        private static readonly JToken Sys = JToken.Parse(@"{""gameTitle"": ""冬日狂想曲 v1.04"", ""elements"": ["""",""物理""]}");
        private static readonly JToken Actors = JToken.Parse(@"[{""id"":1,""name"":""弟弟"",""nickname"":""""},{""id"":2,""name"":"""",""nickname"":""""}]");
        private static readonly JToken Maps = JToken.Parse(@"[null,null,null,{""id"":4,""name"":""Diary""},{""id"":8,""name"":""结衣【EVENT】""},{""id"":12,""name"":""莉音【EVENT】""}]");

        [Fact]
        public void BuildContext_ExtractsTitleAndActor()
        {
            GameContext c = RpgMakerMvAdapter.BuildContext(Sys, Actors, Maps, "", "主角", "hero");
            Assert.Equal("冬日狂想曲 v1.04", c.Scene);
            Assert.Equal("弟弟", c.CharacterName);       // 未显式指定时取第一个有名字的 Actor
            Assert.Contains("冬日狂想曲", c.WorldBackground);
            Assert.Contains("弟弟", c.WorldBackground);
            Assert.Equal(1, (int)c.Extra["actor_count"]);
            Assert.Equal(3, (int)c.Extra["map_count"]);
        }

        [Fact]
        public void BuildContext_ExplicitNameWinsOverActor()
        {
            GameContext c = RpgMakerMvAdapter.BuildContext(Sys, Actors, Maps, "结衣", "主角", "hero");
            Assert.Equal("结衣", c.CharacterName);       // 显式名字优先
        }

        [Fact]
        public void BuildContext_NoActor_FallsBackToConfigName()
        {
            GameContext c = RpgMakerMvAdapter.BuildContext(Sys, JToken.Parse("[]"), Maps, "结衣", "主角", "hero");
            Assert.Equal("结衣", c.CharacterName);
        }

        [Fact]
        public void BuildContext_NullInput_FallsBack()
        {
            GameContext c = RpgMakerMvAdapter.BuildContext(null, null, null, "", "主角", "hero");
            Assert.Equal(1, c.RelationshipTier);
            Assert.Equal("她", c.CharacterName);         // 空配置名回退默认
        }
    }
}
