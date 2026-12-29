using System;
using System.IO;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class RenpyAdapterTests
    {
        private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

        [Theory]
        [InlineData("renpy_sample_v4.save")]
        [InlineData("renpy_sample_v2.save")]
        public void Read_ParsesStoreAndPersistent(string file)
        {
            RpySaveData d = RpySaveReader.Read(Data(file));

            Assert.NotNull(d);
            Assert.Equal(72L, Convert.ToInt64(d.Store["affection"]));
            Assert.Equal(12L, Convert.ToInt64(d.Store["day"]));
            Assert.Equal("悠真", d.Store["player_name"]);
            Assert.True(d.Persistent.ContainsKey("unlocked_gallery"));
            Assert.Contains("第二章", d.JsonMeta);
        }

        [Fact]
        public void Adapter_MapsStoreFieldsToContext()
        {
            RenpyContextAdapter a = RenpyContextAdapter.FromPath(Data("renpy_sample_v4.save"), "她", "你", "renpy", "测试游戏");
            GameContext c = a.ReadState();

            Assert.Equal("测试游戏", c.Scene);
            Assert.Equal(3, c.RelationshipTier);                         // 72/100 → 0.72 → tier 3
            Assert.Contains("affection=72", c.Relationship);
            Assert.Contains("stats.love=40", c.Relationship);            // 嵌套字典也被展平
            Assert.Contains("day=12", c.GameTime);
            Assert.Contains("图书馆", c.Location);
            Assert.Equal("校服", c.Outfit);
            Assert.Contains("第二章", c.Location + c.Extra["rpy_save_name"]);
            Assert.Equal("第二章 放学后", c.Extra["rpy_save_name"]);
            Assert.Equal("1.2", c.Extra["rpy_game_version"]);
        }

        [Fact]
        public void Adapter_FindsNewestSaveInDirectory()
        {
            string dir = Path.Combine(Path.GetTempPath(), "rpy_game_" + Guid.NewGuid().ToString("N"));
            string saves = Path.Combine(dir, "game", "saves");
            try
            {
                Directory.CreateDirectory(saves);
                File.Copy(Data("renpy_sample_v4.save"), Path.Combine(saves, "1-1-LT1.save"));
                File.Copy(Data("renpy_sample_v4.save"), Path.Combine(saves, "2-1-LT1.save"));
                File.SetLastWriteTime(Path.Combine(saves, "1-1-LT1.save"), new DateTime(2020, 1, 1));
                File.SetLastWriteTime(Path.Combine(saves, "2-1-LT1.save"), new DateTime(2025, 1, 1));

                string found = RpySaveReader.FindSaveFile(dir);
                Assert.EndsWith("2-1-LT1.save", found);

                RenpyContextAdapter a = RenpyContextAdapter.FromPath(dir);
                GameContext c = a.ReadState();
                Assert.Equal(3, c.RelationshipTier);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Fact]
        public void Adapter_MissingOrBroken_DegradesWithoutThrowing()
        {
            RenpyContextAdapter missing = RenpyContextAdapter.FromPath(Data("no_such_file.save"));
            GameContext c1 = missing.ReadState();
            Assert.Equal(1, c1.RelationshipTier);
            Assert.False(string.IsNullOrEmpty(c1.CurrentActivity));

            RenpyContextAdapter broken = RenpyContextAdapter.FromPath(Data("renpy_broken.save"));
            GameContext c2 = broken.ReadState();
            Assert.Equal(1, c2.RelationshipTier);
            Assert.False(string.IsNullOrEmpty(c2.CurrentActivity));
        }

        [Theory]
        [InlineData(0.0, 1)]
        [InlineData(0.24, 1)]
        [InlineData(0.25, 2)]
        [InlineData(0.49, 2)]
        [InlineData(0.50, 3)]
        [InlineData(0.74, 3)]
        [InlineData(0.75, 4)]
        [InlineData(1.0, 4)]
        public void TierFromFraction_Boundaries(double frac, int expected)
        {
            Assert.Equal(expected, RenpyContextAdapter.TierFromFraction(frac));
        }

        [Fact]
        public void FindMax_UsesScaleHeuristicAndMaxVariable()
        {
            var vars100 = new System.Collections.Generic.Dictionary<string, object> { ["affection"] = 72L };
            Assert.Equal(100, RenpyContextAdapter.FindMaxFor(vars100, "affection", 72));

            var vars1000 = new System.Collections.Generic.Dictionary<string, object> { ["love"] = 600L };
            Assert.Equal(1000, RenpyContextAdapter.FindMaxFor(vars1000, "love", 600));

            var varsWithMax = new System.Collections.Generic.Dictionary<string, object>
            {
                ["love"] = 30L,
                ["love_max"] = 50L
            };
            Assert.Equal(50, RenpyContextAdapter.FindMaxFor(varsWithMax, "love", 30));
        }

        [Fact]
        public void Registry_HasRenpyEntry()
        {
            Assert.NotNull(AdapterRegistry.Find("renpy"));
            Assert.NotNull(AdapterRegistry.Create("renpy", Data("renpy_sample_v4.save")));
        }
    }
}
