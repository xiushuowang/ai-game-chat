using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class NpcRefTests
    {
        [Fact]
        public void NpcRef_Defaults_AreSane()
        {
            var n = new NpcRef();
            Assert.Null(n.Id);
            Assert.Null(n.Name);
            Assert.Null(n.Color);
            Assert.True(n.CanAiChat);
        }

        [Fact]
        public void GameContext_AvailableNpcs_DefaultsEmpty()
        {
            var c = new GameContext();
            Assert.NotNull(c.AvailableNpcs);
            Assert.Empty(c.AvailableNpcs);
            Assert.Null(c.CharacterColor);
        }

        [Fact]
        public void NullGameHost_SingleNpc_DegradesToEmpty()
        {
            var host = new NullGameHost("妹妹");
            Assert.Empty(host.GetAvailableNpcs());
            Assert.Null(host.CurrentTarget);
            Assert.Equal("妹妹", host.CharacterName);
        }

        [Fact]
        public void GameContext_WithNpcs_RoundTrips()
        {
            var c = new GameContext
            {
                CharacterId = "girlfriend",
                CharacterName = "铃音",
                CharacterColor = "#ff6b9d",
                AvailableNpcs = new List<NpcRef>
                {
                    new NpcRef { Id = "girlfriend", Name = "铃音", Color = "#ff6b9d" },
                    new NpcRef { Id = "servant", Name = "小夜", Color = "#7b6bff" },
                    new NpcRef { Id = "hoodlum", Name = "路人", CanAiChat = false }
                }
            };
            Assert.Equal(3, c.AvailableNpcs.Count);
            Assert.False(c.AvailableNpcs[2].CanAiChat);
            Assert.Equal("铃音", c.AvailableNpcs[0].Name);
        }
    }
}
