using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AIGameChat.Adapters;
using AIGameChat.Adapters.Ue;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class UeSaveAdapterTests
    {
        // ================= 合成 GVAS（UE 5.4+ 新属性标签格式）构建工具 =================

        private sealed class B
        {
            private readonly MemoryStream _ms = new MemoryStream();
            public int Len { get { return (int)_ms.Length; } }
            public void U8(byte v) { _ms.WriteByte(v); }
            public void U16(ushort v) { _ms.WriteByte((byte)v); _ms.WriteByte((byte)(v >> 8)); }
            public void U32(uint v)
            {
                _ms.WriteByte((byte)v); _ms.WriteByte((byte)(v >> 8));
                _ms.WriteByte((byte)(v >> 16)); _ms.WriteByte((byte)(v >> 24));
            }
            public void I32(int v) { U32((uint)v); }
            public void F32(float v) { byte[] b = BitConverter.GetBytes(v); _ms.Write(b, 0, 4); }
            public void Bytes(byte[] b) { _ms.Write(b, 0, b.Length); }
            public void FString(string s)
            {
                if (string.IsNullOrEmpty(s)) { I32(0); return; }
                byte[] b = Encoding.UTF8.GetBytes(s);
                I32(b.Length + 1);
                Bytes(b);
                _ms.WriteByte(0);
            }
            public byte[] ToArray() { return _ms.ToArray(); }
        }

        private static void Node(B b, string name, uint childCount, Action<B>? children)
        {
            b.FString(name);
            b.U32(childCount);
            if (children != null) children(b);
        }

        private static byte[] Cat(params byte[][] parts)
        {
            var ms = new MemoryStream();
            foreach (byte[] p in parts) if (p != null) ms.Write(p, 0, p.Length);
            return ms.ToArray();
        }

        private static byte[] TagInt(string name, int value)
        {
            var b = new B();
            b.FString(name);
            Node(b, "IntProperty", 0, null);
            b.U32(4); b.U8(0);
            b.I32(value);
            return b.ToArray();
        }

        private static byte[] TagFloat(string name, float value)
        {
            var b = new B();
            b.FString(name);
            Node(b, "FloatProperty", 0, null);
            b.U32(4); b.U8(0);
            b.F32(value);
            return b.ToArray();
        }

        private static byte[] TagBool(string name, bool value)
        {
            var b = new B();
            b.FString(name);
            Node(b, "BoolProperty", 0, null);
            b.U32(0); b.U8((byte)(value ? 0x10 : 0x00));
            return b.ToArray();
        }

        private static byte[] TagStr(string name, string value)
        {
            var d = new B(); d.FString(value);
            var b = new B();
            b.FString(name);
            Node(b, "StrProperty", 0, null);
            b.U32((uint)d.Len); b.U8(0);
            b.Bytes(d.ToArray());
            return b.ToArray();
        }

        private static byte[] TagEnum(string name, string value)
        {
            var d = new B(); d.FString(value);
            var b = new B();
            b.FString(name);
            Node(b, "EnumProperty", 2, x =>
            {
                Node(x, "EGalCharId", 1, y => Node(y, "/Script/ThreeGals", 0, null));
                Node(x, "EGalCharId", 0, null);
            });
            b.U32((uint)d.Len); b.U8(0);
            b.Bytes(d.ToArray());
            return b.ToArray();
        }

        private static byte[] StructBody(params byte[][] props)
        {
            var b = new B();
            foreach (byte[] p in props) if (p != null) b.Bytes(p);
            b.FString("None");
            return b.ToArray();
        }

        private static byte[] TagStruct(string name, string structName, string package, byte[] body)
        {
            var b = new B();
            b.FString(name);
            Node(b, "StructProperty", 1, x =>
                Node(x, structName, 1, y => Node(y, package, 0, null)));
            b.U32((uint)body.Length); b.U8(0);
            b.Bytes(body);
            return b.ToArray();
        }

        private static void TypeNode(B b, string kind, string? structName = null)
        {
            if (kind == "StructProperty")
                Node(b, "StructProperty", 1, x => Node(x, structName ?? "Struct", 1, y => Node(y, "/Script/ThreeGals", 0, null)));
            else
                Node(b, kind, 0, null);
        }

        private static byte[] TagArray(string name, string elemKind, byte[] data)
        {
            var b = new B();
            b.FString(name);
            Node(b, "ArrayProperty", 1, x => TypeNode(x, elemKind));
            b.U32((uint)data.Length); b.U8(0);
            b.Bytes(data);
            return b.ToArray();
        }

        private static byte[] TagMap(string name, string keyKind, string valKind, string valStruct, byte[] data)
        {
            var b = new B();
            b.FString(name);
            Node(b, "MapProperty", 2, x =>
            {
                TypeNode(x, keyKind);
                TypeNode(x, valKind, valStruct);
            });
            b.U32((uint)data.Length); b.U8(0);
            b.Bytes(data);
            return b.ToArray();
        }

        private static byte[] StrArray(params string[] items)
        {
            var d = new B();
            d.U32((uint)items.Length);
            foreach (string s in items) d.FString(s);
            return d.ToArray();
        }

        /// <summary>造一份迷你 GalSaveGame（2 个角色、进度/计划/访客/摘要）。</summary>
        private static byte[] BuildSyntheticSave()
        {
            byte[] charProgressReia = StructBody(
                TagInt("Affection", 120),
                TagInt("AbsentDays", 0),
                TagArray("ClearedAdvs", "StrProperty", StrArray("A1", "A2")));
            byte[] charProgressNiko = StructBody(
                TagInt("Affection", 80),
                TagInt("AbsentDays", 2),
                TagArray("ClearedAdvs", "StrProperty", StrArray()));

            var progressData = new B();
            progressData.U32(0);   // keys to remove
            progressData.U32(2);   // count
            progressData.FString("EGalCharId::Reia"); progressData.Bytes(charProgressReia);
            progressData.FString("EGalCharId::Niko"); progressData.Bytes(charProgressNiko);

            byte[] planReia = StructBody(
                TagEnum("StayLevel", "EGalStayLevel::Lv3"),
                TagEnum("HomeSpot", "EGalSpot::Sofa"),
                TagBool("bGone", false),
                TagBool("bPajama", true));
            byte[] planNiko = StructBody(
                TagEnum("StayLevel", "EGalStayLevel::Lv1"),
                TagEnum("HomeSpot", "EGalSpot::Bed"),
                TagBool("bGone", true),
                TagBool("bPajama", false));

            var plansData = new B();
            plansData.U32(0);
            plansData.U32(2);
            plansData.FString("EGalCharId::Reia"); plansData.Bytes(planReia);
            plansData.FString("EGalCharId::Niko"); plansData.Bytes(planNiko);

            byte[] state = StructBody(
                TagInt("Day", 3),
                TagInt("Chapter", 1),
                TagInt("Money", 500),
                TagMap("Progress", "EnumProperty", "StructProperty", "GalCharProgress", progressData.ToArray()),
                TagMap("Plans", "EnumProperty", "StructProperty", "GalDailyPlan", plansData.ToArray()),
                TagArray("Visitors", "EnumProperty", StrArray("EGalCharId::Reia")),
                TagInt("OtokoPoints", 1095),
                TagInt("OtokoStock", 2),
                TagFloat("OtokoCharge", 40.5f));

            byte[] summary = StructBody(
                TagInt("Day", 3),
                TagInt("Chapter", 1),
                TagStr("ChapterTitle", "第一话"),
                TagInt("HeartsReia", 4),
                TagInt("HeartsNiko", 2),
                TagInt("Money", 500));

            var root = new B();
            root.Bytes(TagStruct("State", "GalSaveState", "/Script/ThreeGals", state));
            root.Bytes(TagStruct("Summary", "GalSaveSummary", "/Script/ThreeGals", summary));
            root.FString("None");

            var h = new B();
            h.Bytes(Encoding.ASCII.GetBytes("GVAS"));
            h.I32(3);            // save game version
            h.I32(522);          // package ue4
            h.I32(1018);         // package ue5
            h.U16(5); h.U16(8); h.U16(2);
            h.U32(56702186);
            h.FString("++UE5+Release-5.8");
            h.I32(3);            // custom version format
            h.I32(0);            // custom version count
            h.FString("/Script/ThreeGals.GalSaveGame");
            h.U8(0);             // UE 5.4+ 根属性表前的固定字节
            h.Bytes(root.ToArray());
            return h.ToArray();
        }

        private static string NewTempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "aigc_ue_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        // ================= GvasReader =================

        [Fact]
        public void GvasReader_ParsesHeaderAndProperties()
        {
            GvasSave save;
            Assert.True(GvasReader.TryParse(BuildSyntheticSave(), out save));

            Assert.Equal(5, save.EngineMajor);
            Assert.Equal(8, save.EngineMinor);
            Assert.Equal("/Script/ThreeGals.GalSaveGame", save.ClassName);

            GvasStruct state = save.Root.GetStruct("State");
            Assert.NotNull(state);
            Assert.Equal(3L, state.GetInt("Day") ?? -1);
            Assert.Equal(1L, state.GetInt("Chapter") ?? -1);
            Assert.Equal(500L, state.GetInt("Money") ?? -1);
            Assert.Equal(40.5, state.GetDouble("OtokoCharge") ?? 0, 3);

            GvasValue progress = state.Get("Progress");
            Assert.Equal(GvasKind.Map, progress.Kind);
            Assert.Equal(2, progress.Map.Count);
            Assert.Equal("EGalCharId::Reia", progress.Map[0].Key.AsString());
            Assert.Equal(120L, progress.Map[0].Value.AsStruct().GetInt("Affection") ?? -1);
            Assert.Equal(2, progress.Map[0].Value.AsStruct().Get("ClearedAdvs").Items.Count);
            Assert.Equal("A2", progress.Map[0].Value.AsStruct().Get("ClearedAdvs").Items[1].AsString());

            GvasValue plans = state.Get("Plans");
            Assert.Equal(GvasKind.Map, plans.Kind);
            Assert.Equal(2, plans.Map.Count);
            Assert.Equal("EGalCharId::Reia", plans.Map[0].Key.AsString());
            GvasStruct planReia = plans.Map[0].Value.AsStruct();
            Assert.Equal("EGalSpot::Sofa", planReia.GetString("HomeSpot"));
            Assert.True(planReia.Get("bPajama").Bool);
            Assert.False(planReia.Get("bGone").Bool);
            Assert.True(plans.Map[1].Value.AsStruct().Get("bGone").Bool);

            GvasValue visitors = state.Get("Visitors");
            Assert.Equal(GvasKind.Array, visitors.Kind);
            Assert.Single(visitors.Items);
            Assert.Equal("EGalCharId::Reia", visitors.Items[0].AsString());

            GvasStruct summary = save.Root.GetStruct("Summary");
            Assert.Equal("第一话", summary.GetString("ChapterTitle"));
            Assert.Equal(4L, summary.GetInt("HeartsReia") ?? -1);
        }

        [Fact]
        public void GvasReader_NotGvas_ReturnsFalse()
        {
            GvasSave save;
            Assert.False(GvasReader.TryParse(new byte[64], out save));
            Assert.False(GvasReader.TryParse(null, out save));
            Assert.False(GvasReader.TryParse(new byte[] { (byte)'G', (byte)'V', (byte)'A', (byte)'S', 1, 2, 3 }, out save));
        }

        [Fact]
        public void GvasReader_LegacyUeVersion_ReturnsFalse()
        {
            // UE 4.27 旧属性标签格式：明确不支持（返回 false，调用方降级）
            var h = new B();
            h.Bytes(Encoding.ASCII.GetBytes("GVAS"));
            h.I32(2);
            h.I32(522);
            h.U16(4); h.U16(27); h.U16(2);
            h.U32(0);
            h.FString("++UE4+Release-4.27");
            h.I32(3); h.I32(0);
            h.FString("/Script/Test.TestSaveGame");
            GvasSave save;
            Assert.False(GvasReader.TryParse(h.ToArray(), out save));
        }

        // ================= UeSaveAdapter =================

        [Fact]
        public void Adapter_ReadStateFor_Target_ReadsWhoLeAffectionAndPlan()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "save"));
                File.WriteAllBytes(Path.Combine(root, "save", "GalSlot01.sav"), BuildSyntheticSave());

                var adapter = UeSaveAdapter.FromPath(root);
                GameContext reia = adapter.ReadStateFor("reia");
                GameContext niko = adapter.ReadStateFor("niko");

                // Reia
                Assert.Equal("reia", reia.CharacterId);
                Assert.Equal("Reia", reia.CharacterName);
                Assert.True((bool)reia.Extra["save_readable"]);
                Assert.Equal("第 3 天 · 第 1 章「第一话」", reia.GameTime);
                Assert.Contains("持有金钱 500", reia.PlayerContext);
                Assert.Contains("Otoko 点数 1095", reia.PlayerContext);
                Assert.Contains("充能 40.5", reia.PlayerContext);
                Assert.Equal("沙发", reia.Location);
                Assert.Contains("睡衣", reia.CurrentActivity);
                Assert.Equal("睡衣", reia.Outfit);
                Assert.Equal(3, reia.RelationshipTier);            // 心之等级 4 → 档位 3
                Assert.Contains("Affection）120", reia.Relationship);
                Assert.Contains("心之等级 4/6", reia.Relationship);
                Assert.Contains("已通关个人剧情 2 段", reia.Relationship);
                Assert.Equal(2, reia.AvailableNpcs.Count);
                Assert.Equal("Niko", reia.AvailableNpcs[1].Name);
                Assert.Equal("#ff9fb2", reia.CharacterColor);
                Assert.Single(reia.Others);
                Assert.Equal("Niko", reia.Others[0].Name);
                Assert.True(reia.Others[0].InScene == false);
                Assert.Equal("ThreeGals", reia.Scene);

                // Niko（好感/位置/穿搭/心情跟着换）
                Assert.Equal("niko", niko.CharacterId);
                Assert.Equal("Niko", niko.CharacterName);
                Assert.Equal("床边", niko.Location);
                Assert.Equal("暂时出门了", niko.CurrentActivity);
                Assert.Equal("居家便服", niko.Outfit);
                Assert.Equal(2, niko.RelationshipTier);            // 心之等级 2 → 档位 2
                Assert.Contains("Affection）80", niko.Relationship);
                Assert.Contains("已缺席 2 天", niko.Relationship);
                Assert.Equal("#8fd3ff", niko.CharacterColor);
                Assert.Equal("Reia", niko.Others[0].Name);
                Assert.True(niko.Others[0].InScene);               // Visitors 里有 Reia
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_ReadState_DefaultsToFirstCharacter()
        {
            string root = NewTempDir();
            try
            {
                File.WriteAllBytes(Path.Combine(root, "GalSlot01.sav"), BuildSyntheticSave());
                GameContext c = UeSaveAdapter.FromPath(root).ReadState();
                Assert.Equal("reia", c.CharacterId);
                Assert.Equal("Reia", c.CharacterName);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_NoSave_FallsBackToDefaultPersona()
        {
            string root = NewTempDir();
            try
            {
                GameContext c = UeSaveAdapter.FromPath(root).ReadState();
                Assert.NotNull(c);
                Assert.Equal("她", c.CharacterName);
                Assert.False((bool)c.Extra["save_readable"]);
                Assert.Equal("Unreal Engine", (string)c.Extra["engine"]);
                Assert.Empty(c.AvailableNpcs);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_BrokenSave_FallsBackWithoutThrowing()
        {
            string root = NewTempDir();
            try
            {
                File.WriteAllBytes(Path.Combine(root, "GalSlot01.sav"), new byte[128]);
                GameContext c = UeSaveAdapter.FromPath(root).ReadState();
                Assert.False((bool)c.Extra["save_readable"]);
                Assert.Equal("她", c.CharacterName);
            }
            finally { Directory.Delete(root, true); }
        }

        // ================= 存档定位 / 枚举映射 =================

        [Fact]
        public void ResolveSaveFile_PicksNewestNonGlobal()
        {
            string root = NewTempDir();
            try
            {
                string g = Path.Combine(root, "GalGlobal.sav");
                string s1 = Path.Combine(root, "GalSlot01.sav");
                string s2 = Path.Combine(root, "GalSlot02.sav");
                File.WriteAllBytes(g, new byte[8]);
                File.WriteAllBytes(s1, new byte[8]);
                File.WriteAllBytes(s2, new byte[8]);
                File.SetLastWriteTimeUtc(g, new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));
                File.SetLastWriteTimeUtc(s1, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                File.SetLastWriteTimeUtc(s2, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

                Assert.Equal(s2, UeSaveAdapter.ResolveSaveFile(root));
                Assert.Equal(s2, UeSaveAdapter.ResolveSaveFile(s2));
                Assert.Null(UeSaveAdapter.ResolveSaveFile(Path.Combine(root, "not-save.txt")));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void ResolveSaveFile_UsesProjectSaveSubdir()
        {
            string root = NewTempDir();
            try
            {
                string saveDir = Path.Combine(root, "存档", "存档");
                Directory.CreateDirectory(saveDir);
                string save = Path.Combine(saveDir, "GalSlot03.sav");
                File.WriteAllBytes(save, new byte[8]);
                Assert.Equal(save, UeSaveAdapter.ResolveSaveFile(root));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void GuessProjectName_FromShippingExeOrFolder()
        {
            string root = NewTempDir();
            try
            {
                string binDir = Path.Combine(root, "ThreeGals", "Binaries", "Win64");
                Directory.CreateDirectory(binDir);
                File.WriteAllText(Path.Combine(binDir, "ThreeGals-Win64-Shipping.exe"), "");
                Assert.Equal("ThreeGals", UeSaveAdapter.GuessProjectName(root));
            }
            finally { Directory.Delete(root, true); }
        }

        [Theory]
        [InlineData("EGalCharId::Reia", "Reia")]
        [InlineData("EGalSpot::Sofa", "Sofa")]
        [InlineData("EGalSpot::None", "")]
        [InlineData("", "")]
        public void CleanEnum_StripsPrefixAndNone(string raw, string expected)
        {
            Assert.Equal(expected, UeSaveAdapter.CleanEnum(raw));
        }

        [Theory]
        [InlineData("/Script/ThreeGals.GalSaveGame", "ThreeGals")]
        [InlineData("/Script/MyGame.MySave", "MyGame")]
        [InlineData("", "")]
        public void ProjectFromClass_ExtractsProjectName(string cls, string expected)
        {
            Assert.Equal(expected, UeSaveAdapter.ProjectFromClass(cls));
        }

        [Fact]
        public void SpotToZh_KnownValues()
        {
            Assert.Equal("沙发", UeSaveAdapter.SpotToZh("Sofa"));
            Assert.Equal("矮桌边", UeSaveAdapter.SpotToZh("LowTable"));
            Assert.Equal("浴室", UeSaveAdapter.SpotToZh("Bath"));
            Assert.Equal("", UeSaveAdapter.SpotToZh("None"));
            Assert.Equal("UnknownSpot", UeSaveAdapter.SpotToZh("UnknownSpot"));
        }
    }
}
