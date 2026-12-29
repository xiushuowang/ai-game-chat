using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class HikikomoriAdapterTests
    {
        private const string Fixture = @"
        {
            ""Mai_Status_Like"": 1000,
            ""Mai_Status_Area"": 2,
            ""Player_Status_Money"": 114445,
            ""Mai_Status_Sleep"": false,
            ""currentMonth"": 7, ""currentDay"": 24, ""currentHour"": 12, ""currentMinute"": 15,
            ""AchieveFlags"": { ""Achieve_Cooking"": true, ""Achieve_CraneGet"": true, ""Achieve_Satsuei"": false },
            ""Complete_Event01"": true, ""Complete_Event02"": false,
            ""CharacterPosition"": [
                { ""activeSelf"": true }, { ""activeSelf"": false }, { ""activeSelf"": true }
            ]
        }";

        [Fact]
        public void LikeToTier_MapsCorrectly()
        {
            Assert.Equal(1, HikikomoriContextAdapter.LikeToTier(100));
            Assert.Equal(2, HikikomoriContextAdapter.LikeToTier(300));
            Assert.Equal(3, HikikomoriContextAdapter.LikeToTier(600));
            Assert.Equal(4, HikikomoriContextAdapter.LikeToTier(800));
            Assert.Equal(4, HikikomoriContextAdapter.LikeToTier(1000));
        }

        [Fact]
        public void ReadState_ParsesFixture()
        {
            var adapter = new HikikomoriContextAdapter(Fixture, "舞", "爸爸");
            GameContext c = adapter.ReadState();

            Assert.Equal("舞", c.CharacterName);
            Assert.Equal("爸爸", c.PlayerName);
            Assert.Equal(4, c.RelationshipTier);
            Assert.Equal("7月24日 12:15", c.GameTime);
            Assert.Equal("同居的家", c.Scene);
            Assert.Equal("家里的区域 2", c.Location);
            Assert.Equal("就在家里", c.CurrentActivity);
            Assert.Contains("114445", c.PlayerContext);
        }

        [Fact]
        public void ReadState_EmptyJson_FallsBack()
        {
            var adapter = new HikikomoriContextAdapter("", "舞", "爸爸");
            GameContext c = adapter.ReadState();
            Assert.Equal("舞", c.CharacterName);
            Assert.Equal(1, c.RelationshipTier); // 无数据 → 档位 1
        }

        [Fact]
        public void ReadState_MalformedJson_DoesNotThrow()
        {
            var adapter = new HikikomoriContextAdapter("{ not valid json ", "舞", "爸爸");
            GameContext c = adapter.ReadState();
            Assert.NotNull(c);
            Assert.Equal(1, c.RelationshipTier);
        }
    }
}
