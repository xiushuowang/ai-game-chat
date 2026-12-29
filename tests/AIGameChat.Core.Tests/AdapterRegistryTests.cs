using AIGameChat.Adapters;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class AdapterRegistryTests
    {
        [Fact]
        public void HasExpectedGames()
        {
            // 7 个实测游戏 + Ren'Py / RPG Maker / UE 存档 3 个通用适配器
            Assert.Equal(10, AdapterRegistry.All.Count);
            Assert.NotNull(AdapterRegistry.Find("renpy"));
            Assert.NotNull(AdapterRegistry.Find("rpgmv"));
            Assert.NotNull(AdapterRegistry.Find("uesave"));
        }

        [Theory]
        [InlineData("hikikomori")]
        [InlineData("otousan")]
        [InlineData("romantic")]
        [InlineData("natsunooto")]
        [InlineData("dongri")]
        [InlineData("xiari")]
        [InlineData("rpgmv")]
        [InlineData("wolf")]
        [InlineData("renpy")]
        [InlineData("uesave")]
        public void Create_EachKey_YieldsAdapter(string key)
        {
            var adapter = AdapterRegistry.Create(key, "");
            Assert.NotNull(adapter);
        }

        [Fact]
        public void Create_UnknownKey_ReturnsNull()
        {
            Assert.Null(AdapterRegistry.Create("does-not-exist", ""));
        }
    }
}
