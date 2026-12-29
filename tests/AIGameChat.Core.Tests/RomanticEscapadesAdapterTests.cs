using System.Collections.Generic;
using System.Text;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class RomanticEscapadesAdapterTests
    {
        private static readonly JObject MainFixture = JObject.Parse(@"
        {
            ""Day"": 105,
            ""IsPass"": true, ""IsPass_S2"": true,
            ""Girls"": [
                { ""ProtoKey"": ""N_QS"", ""FavorabilityStar"": 5, ""Obey"": 150 },
                { ""ProtoKey"": ""N_DT"", ""FavorabilityStar"": 3, ""Obey"": 0 }
            ]
        }");

        [Fact]
        public void ExtractJsonObjects_FindsObjectsInBinary()
        {
            byte[] blob = Encoding.UTF8.GetBytes("GFS\x00\x03garbage::Lang\x01\x30" + "{ \"A\": 1 }" + "\x00more" + "{ \"Girls\": [ {\"FavorabilityStar\": 5} ] }" + "tail");
            List<string> objs = RomanticEscapadesAdapter.ExtractJsonObjects(blob);
            Assert.Equal(2, objs.Count);
            Assert.Contains("A", objs[0]);
            Assert.Contains("Girls", objs[1]);
        }

        [Fact]
        public void ExtractJsonObjects_HandlesBraceInsideString()
        {
            byte[] blob = Encoding.UTF8.GetBytes("{ \"t\": \"a}b{c\" } { \"x\": 1 }");
            List<string> objs = RomanticEscapadesAdapter.ExtractJsonObjects(blob);
            Assert.Equal(2, objs.Count);
        }

        [Fact]
        public void BuildContext_MapsStarAndChapters()
        {
            GameContext c = RomanticEscapadesAdapter.BuildContext(MainFixture, "青衫", "主角", "girl0");
            Assert.Equal(4, c.RelationshipTier);          // star 5 → 4
            Assert.Contains("5/5", c.Relationship);
            Assert.Contains("顺从度 150", c.Relationship);
            Assert.Equal("第 105 天", c.GameTime);
            Assert.Contains("二周目", c.PlayerContext);
            Assert.Contains("2 位", c.PlayerContext);
        }

        [Fact]
        public void BuildContext_NullObject_FallsBack()
        {
            GameContext c = RomanticEscapadesAdapter.BuildContext(null, "她", "主角", "girl0");
            Assert.Equal(1, c.RelationshipTier);
        }

        [Fact]
        public void StarToTier_MapsCorrectly()
        {
            Assert.Equal(1, RomanticEscapadesAdapter.StarToTier(0));
            Assert.Equal(2, RomanticEscapadesAdapter.StarToTier(1));
            Assert.Equal(3, RomanticEscapadesAdapter.StarToTier(2));
            Assert.Equal(3, RomanticEscapadesAdapter.StarToTier(3));
            Assert.Equal(4, RomanticEscapadesAdapter.StarToTier(4));
            Assert.Equal(4, RomanticEscapadesAdapter.StarToTier(5));
        }
    }
}
