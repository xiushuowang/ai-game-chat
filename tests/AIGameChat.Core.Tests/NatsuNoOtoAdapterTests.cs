using System.Text;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class NatsuNoOtoAdapterTests
    {
        private static readonly byte[] GvasHeader = BuildGvasHeader();

        private static byte[] BuildGvasHeader()
        {
            // 构造一个最小 GVAS 头：GVAS + 版本 + "++UE5+Release-5.2" FString
            string fmt = "++UE5+Release-5.2";
            var sb = new StringBuilder();
            sb.Append("GVAS");
            return Encoding.ASCII.GetBytes("GVAS" + "\x03\x00\x00\x00" + "\x0a\x02\x00\x00" + fmt + "\x00");
        }

        [Fact]
        public void IsGvasSave_DetectsMagic()
        {
            Assert.True(NatsuNoOtoAdapter.IsGvasSave(GvasHeader));
            Assert.False(NatsuNoOtoAdapter.IsGvasSave(Encoding.ASCII.GetBytes("GVBS")));
            Assert.False(NatsuNoOtoAdapter.IsGvasSave(new byte[0]));
            Assert.False(NatsuNoOtoAdapter.IsGvasSave(null));
        }

        [Fact]
        public void DetectEngineVersion_FindsUE5()
        {
            Assert.Equal("UE5", NatsuNoOtoAdapter.DetectEngineVersion(GvasHeader));
        }

        [Fact]
        public void DetectEngineVersion_UE4Header()
        {
            byte[] ue4 = Encoding.ASCII.GetBytes("GVASxxxx++UE4+Release-4.27\x00");
            Assert.Equal("UE4", NatsuNoOtoAdapter.DetectEngineVersion(ue4));
        }

        [Fact]
        public void ReadState_ReportsEngineAndNoProgress()
        {
            var adapter = new NatsuNoOtoAdapter(GvasHeader, "小夏", "玩家", "heroine", "夏日小镇的故事");
            GameContext c = adapter.ReadState();
            Assert.Equal("小夏", c.CharacterName);
            Assert.Equal("UE5", (string)c.Extra["engine"]);
            Assert.True((bool)c.Extra["save_exists"]);
            Assert.Equal(1, c.RelationshipTier);
            Assert.Contains("无法直接读取关系进度", c.Relationship);
        }

        [Fact]
        public void ReadState_NoData_FallsBack()
        {
            var adapter = new NatsuNoOtoAdapter(new byte[0], "小夏", "玩家");
            GameContext c = adapter.ReadState();
            Assert.Equal("小夏", c.CharacterName);
            Assert.False((bool)c.Extra["save_exists"]);
            Assert.Equal(1, c.RelationshipTier);
        }
    }
}
