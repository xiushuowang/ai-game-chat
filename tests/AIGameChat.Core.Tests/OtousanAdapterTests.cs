using AIGameChat.Adapters;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class OtousanAdapterTests
    {
        private const string FreshJson = @"
        {
            ""Character_Status_Like"": null,
            ""EventComplete1"": false, ""EventComplete2"": false, ""EventComplete_Sayu_1"": false,
            ""LastDateTime"": { ""SaveSlot01"": ""-----------"", ""SaveSlot02"": ""-----------"" }
        }";

        private const string PlayedJson = @"
        {
            ""Character_Status_Like"": 800,
            ""EventComplete1"": true, ""EventComplete2"": true, ""EventComplete3"": false, ""EventComplete_Sayu_1"": true,
            ""LastDateTime"": { ""SaveSlot01"": ""2025-07-20 13:00:00"", ""SaveSlot02"": ""-----------"" }
        }";

        [Fact]
        public void ReadState_FreshSave_ShowsNotStarted()
        {
            var adapter = new OtousanContextAdapter(FreshJson, "小悠", "爸爸");
            GameContext c = adapter.ReadState();
            Assert.Equal("小悠", c.CharacterName);
            Assert.Equal(1, c.RelationshipTier);
            Assert.Contains("还没开始", c.Relationship);
            Assert.Contains("尚无存档", c.PlayerContext);
        }

        [Fact]
        public void ReadState_PlayedSave_MapsLikeAndEvents()
        {
            var adapter = new OtousanContextAdapter(PlayedJson, "小悠", "爸爸");
            GameContext c = adapter.ReadState();
            Assert.Equal(4, c.RelationshipTier);          // 800 → 档位 4
            Assert.Contains("已完成事件 3", c.PlayerContext);
            Assert.DoesNotContain("尚无存档", c.PlayerContext);
        }

        [Fact]
        public void HasAnySave_DetectsRealTimestamp()
        {
            Assert.False(OtousanContextAdapter.HasAnySave(JObject.Parse(FreshJson)));
            Assert.True(OtousanContextAdapter.HasAnySave(JObject.Parse(PlayedJson)));
        }

        [Fact]
        public void ReadState_MalformedJson_DoesNotThrow()
        {
            var adapter = new OtousanContextAdapter("{ bad json ", "小悠", "爸爸");
            GameContext c = adapter.ReadState();
            Assert.NotNull(c);
            Assert.Equal(1, c.RelationshipTier);
        }
    }
}
