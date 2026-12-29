using System;
using System.IO;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class UeStateAdapterTests
    {
        private static string TempJson(string content)
        {
            string p = Path.Combine(Path.GetTempPath(), "ue_state_" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(p, content);
            return p;
        }

        private static string SampleJson =
            "{\"source\":\"ue4ss\",\"game\":\"GalHome\",\"favorability\":42.5,\"favorabilityLevel\":3," +
            "\"ecchiLevel\":2,\"totalEcchiValue\":10.0,\"zecchoValue\":0.0,\"otokoLevel\":1," +
            "\"vitalityStatus\":1,\"money\":1200,\"time\":35,\"storyTag\":\"\",\"weather\":\"1\"," +
            "\"timePhase\":\"2\",\"ts\":1735392000}";

        [Fact]
        public void ReadState_MapsLuaJsonToContext()
        {
            string f = TempJson(SampleJson);
            try
            {
                UeStateFileAdapter a = new UeStateFileAdapter(f);
                GameContext c = a.ReadState();

                Assert.NotNull(c);
                Assert.Equal(3, c.RelationshipTier);
                Assert.Contains("42.5", c.Relationship);
                Assert.Contains("莲华", c.CharacterName);
                Assert.Equal(1200L, Convert.ToInt64(c.Extra["money"]));
                Assert.Equal("10", Convert.ToString(c.Extra["ecchi_value"]));
                Assert.Contains("游戏内时间计数 35", c.GameTime);
                Assert.Contains("UE4SS 运行时", c.Tags);
            }
            finally { try { File.Delete(f); } catch { } }
        }

        [Fact]
        public void ReadState_MissingOrBroken_ReturnsNullForFallback()
        {
            Assert.Null(new UeStateFileAdapter(Path.Combine(Path.GetTempPath(), "no_such_ue_state.json")).ReadState());

            string bad = TempJson("not json at all");
            try { Assert.Null(new UeStateFileAdapter(bad).ReadState()); }
            finally { try { File.Delete(bad); } catch { } }
        }

        [Fact]
        public void ReadState_DirectoryWithUe4ssStateFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ue_game_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "ue4ss"));
                File.WriteAllText(Path.Combine(dir, "ue4ss", "AIGameChat_state.json"), SampleJson);

                GameContext c = new UeStateFileAdapter(dir).ReadState();
                Assert.NotNull(c);
                Assert.Equal(3, c.RelationshipTier);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void Fallback_WhenNoStateFile_UsesL0Save()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ue_fb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string sav = Path.Combine(dir, "SaveSlot.sav");
            File.WriteAllBytes(sav, new byte[] { (byte)'G', (byte)'V', (byte)'A', (byte)'S', 0, 0, 0, 0 });
            try
            {
                var chain = new FallbackContextAdapter(
                    new UeStateFileAdapter(dir + "\\ue4ss\\AIGameChat_state.json"),
                    NatsuNoOtoAdapter.FromFile(sav, "莲华", "你"));
                GameContext c = chain.ReadState();

                Assert.NotNull(c);
                Assert.Equal("NatsuNoOtoAdapter", c.Extra["context_source"]);   // 退回 L0
                Assert.True(Convert.ToBoolean(c.Extra["save_exists"]));

                // 写入状态文件后，回退链优先用 L2 状态文件
                Directory.CreateDirectory(Path.Combine(dir, "ue4ss"));
                File.WriteAllText(Path.Combine(dir, "ue4ss", "AIGameChat_state.json"), SampleJson);
                GameContext c2 = chain.ReadState();
                Assert.Equal("UeStateFileAdapter", c2.Extra["context_source"]);
                Assert.Equal(3, c2.RelationshipTier);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void WeatherAndTimePhase_NamesMappedToChinese()
        {
            Assert.Equal("晴天", UeStateFileAdapter.WeatherToZh("Sunny"));
            Assert.Equal("雷雨", UeStateFileAdapter.WeatherToZh("Thunder"));
            Assert.Equal("夜晚", UeStateFileAdapter.TimePhaseToZh("Night"));
            Assert.Equal("", UeStateFileAdapter.WeatherToZh("Default"));
            Assert.Equal("unknown", UeStateFileAdapter.WeatherToZh("unknown"));

            string f = TempJson(SampleJson.Replace("\"weather\":\"1\"", "\"weather\":\"Sunny\"")
                                          .Replace("\"timePhase\":\"2\"", "\"timePhase\":\"Night\""));
            try
            {
                GameContext c = new UeStateFileAdapter(f).ReadState();
                Assert.Equal("晴天", c.Extra["weather"]);
                Assert.Equal("夜晚", c.Extra["time_phase"]);
            }
            finally { try { File.Delete(f); } catch { } }
        }

        [Fact]
        public void ResolveStateFile_IgnoresNonJsonFile()
        {
            string sav = Path.Combine(Path.GetTempPath(), "x_" + Guid.NewGuid().ToString("N") + ".sav");
            File.WriteAllBytes(sav, new byte[] { 1, 2, 3 });
            try { Assert.Null(UeStateFileAdapter.ResolveStateFile(sav)); }
            finally { try { File.Delete(sav); } catch { } }
        }
    }
}
