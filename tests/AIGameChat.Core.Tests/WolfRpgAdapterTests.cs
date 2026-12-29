using System;
using System.IO;
using System.Text;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class WolfRpgAdapterTests
    {
        // ================= 合成存档工具 =================

        /// <summary>造一份「明文存档头 + 负载」并加密，返回 .sav 字节。</summary>
        private static byte[] BuildSave(string title, int version = 0x8C, bool utf8 = true, int payload = 64)
        {
            byte[] name = (utf8 ? Encoding.UTF8 : Encoding.ASCII).GetBytes(title + "\0");
            using (var ms = new MemoryStream())
            {
                byte[] head = new byte[0x14];
                head[6] = (byte)(utf8 ? 0x55 : 0x00);
                head[0] = 0x46; head[3] = 0xF8; head[9] = 0x5B;
                ms.Write(head, 0, head.Length);
                ms.WriteByte(0x19);
                ms.WriteByte((byte)(name.Length & 0xFF));
                ms.WriteByte((byte)((name.Length >> 8) & 0xFF));
                ms.Write(name, 0, name.Length);
                ms.WriteByte((byte)(version & 0xFF));
                ms.WriteByte((byte)((version >> 8) & 0xFF));
                for (int i = 0; i < payload; i++) ms.WriteByte((byte)(i * 37 + 11));
                return WolfSaveFile.Transform(ms.ToArray());
            }
        }

        private static string NewTempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "aigc_wolf_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        // ================= WolfSaveFile =================

        [Fact]
        public void Decrypt_ThenHeaderParse_ReadsTitleAndVersion()
        {
            byte[] sav = BuildSave("妹相随～黑白世界的缤纷冒险～", 0x8C);
            byte[] plain;
            Assert.True(WolfSaveFile.TryDecrypt(sav, out plain));
            Assert.Equal(0x19, plain[0x14]);

            WolfSaveHeader h;
            Assert.True(WolfSaveFile.TryParseHeader(plain, "x.sav", out h));
            Assert.Equal("妹相随～黑白世界的缤纷冒险～", h.GameTitle);
            Assert.Equal(0x8C, h.FileVersion);
            Assert.True(h.IsUtf8);
            Assert.True(h.Supported);
        }

        [Fact]
        public void Decrypt_IsSymmetric_RoundTrips()
        {
            byte[] plain = BuildSave("round trip");
            byte[] again = WolfSaveFile.Transform(WolfSaveFile.Transform(plain));
            Assert.Equal(plain, again);
        }

        [Fact]
        public void TryDecrypt_InvalidData_ReturnsFalse()
        {
            byte[] junk = new byte[64];
            byte[] plain;
            Assert.False(WolfSaveFile.TryDecrypt(junk, out plain));
            Assert.Null(plain);
            Assert.False(WolfSaveFile.TryDecrypt(new byte[4], out plain));
            Assert.Null(plain);
        }

        [Fact]
        public void TryReadHeader_FileMissing_ReturnsFalse()
        {
            WolfSaveHeader h;
            Assert.False(WolfSaveFile.TryReadHeader(Path.Combine(Path.GetTempPath(), "nope_123.sav"), out h));
            Assert.Null(h);
        }

        [Fact]
        public void TryParseHeader_Truncated_ReturnsFalse()
        {
            WolfSaveHeader h;
            Assert.False(WolfSaveFile.TryParseHeader(new byte[0x15], "x.sav", out h));
            Assert.Null(h);
        }

        // ================= 路径归一 =================

        [Fact]
        public void ResolveSaveDir_GameDir_FindsSaveSubfolder()
        {
            string root = NewTempDir();
            try
            {
                string save = Path.Combine(root, "save");
                Directory.CreateDirectory(save);
                Assert.Equal(save, WolfRpgAdapter.ResolveSaveDir(root));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void ResolveSaveDir_SaveDirWithSav_ReturnsSelf()
        {
            string root = NewTempDir();
            try
            {
                File.WriteAllBytes(Path.Combine(root, "SaveData1.sav"), new byte[32]);
                Assert.Equal(root, WolfRpgAdapter.ResolveSaveDir(root));
                Assert.Equal(root, WolfRpgAdapter.ResolveSaveDir(Path.Combine(root, "SaveData1.sav")));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void ResolveSaveDir_EmptyOrUnknown_ReturnsNull()
        {
            Assert.Null(WolfRpgAdapter.ResolveSaveDir(null));
            Assert.Null(WolfRpgAdapter.ResolveSaveDir(""));
            Assert.Null(WolfRpgAdapter.ResolveSaveDir(Path.Combine(Path.GetTempPath(), "no_such_dir_" + Guid.NewGuid().ToString("N"))));
        }

        // ================= 适配器 =================

        [Fact]
        public void Adapter_NoPath_ReportsFallbackAndNoSave()
        {
            var adapter = new WolfRpgAdapter("妹妹", "哥哥");
            GameContext c = adapter.ReadState();
            Assert.Equal("妹妹", c.CharacterName);
            Assert.False((bool)c.Extra["data_readable"]);
            Assert.False((bool)c.Extra["save_header_readable"]);
            Assert.Equal("Wolf RPG Editor", (string)c.Extra["engine"]);
            Assert.Contains("未找到可解析的 Wolf 存档", c.Relationship);
        }

        [Fact]
        public void Adapter_FromGameDir_ReadsSaveHeader()
        {
            string root = NewTempDir();
            try
            {
                string save = Path.Combine(root, "save");
                Directory.CreateDirectory(save);
                File.WriteAllBytes(Path.Combine(save, "SaveData1.sav"), BuildSave("妹相随～黑白世界的缤纷冒险～"));

                GameContext c = WolfRpgAdapter.FromPath(root, "妹妹", "哥哥").ReadState();
                Assert.True((bool)c.Extra["save_header_readable"]);
                Assert.Equal("SaveData1.sav", (string)c.Extra["save_file"]);
                Assert.Equal("妹相随～黑白世界的缤纷冒险～", (string)c.Extra["save_title"]);
                Assert.Equal(0x8C, (int)c.Extra["save_version"]);
                Assert.Equal("妹相随～黑白世界的缤纷冒险～", c.Scene);
                Assert.Contains("已识别 Wolf 存档", c.Relationship);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_PrefersPlayerSaveOverSystemSave()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "save"));
                File.WriteAllBytes(Path.Combine(root, "save", "system.sav"), BuildSave("SYSTEM-HEADER"));
                File.WriteAllBytes(Path.Combine(root, "save", "SaveData2.sav"), BuildSave("PLAYER-HEADER"));
                GameContext c = WolfRpgAdapter.FromPath(root).ReadState();
                Assert.Equal("PLAYER-HEADER", (string)c.Extra["save_title"]);
                Assert.Equal("SaveData2.sav", (string)c.Extra["save_file"]);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_OnlySystemSave_StillReadsHeaderAsFallback()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "save"));
                File.WriteAllBytes(Path.Combine(root, "save", "system.sav"), BuildSave("SYS-ONLY"));
                GameContext c = WolfRpgAdapter.FromPath(root).ReadState();
                Assert.Equal("SYS-ONLY", (string)c.Extra["save_title"]);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Adapter_BrokenSave_FallsBackWithoutThrowing()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "save"));
                File.WriteAllBytes(Path.Combine(root, "save", "SaveData1.sav"), new byte[128]);
                GameContext c = WolfRpgAdapter.FromPath(root).ReadState();
                Assert.False((bool)c.Extra["save_header_readable"]);
                Assert.Equal("妹妹", c.CharacterName);
            }
            finally { Directory.Delete(root, true); }
        }

        // ================= HUD 状态（Part3Groups[0] → GameContext） =================

        [Fact]
        public void ApplyState_FillsTimeMoneyAndStats()
        {
            int[] g = new int[200];
            g[160] = 2; g[4] = 18; g[5] = 30; g[7] = 2863;
            g[13] = 90; g[14] = 75; g[15] = 3; g[16] = 3;
            g[18] = 32; g[21] = 14;
            var ctx = new GameContext();
            WolfRpgAdapter.ApplyState(ctx, g);

            Assert.Equal("第 2 天 18:30", ctx.GameTime);
            Assert.Contains("2863", ctx.PlayerContext);
            Assert.Contains("75/90", ctx.PlayerContext);
            Assert.Contains("3/3", ctx.PlayerContext);
            Assert.Contains("32%", ctx.PlayerContext);
            Assert.Contains("信赖 14", ctx.Relationship);
            Assert.Equal(2, (int)ctx.Extra["day"]);
            Assert.True((bool)ctx.Extra["data_readable"]);
            Assert.Equal(2863, (int)ctx.Extra["money"]);
            Assert.Equal(14, (int)ctx.Extra["trust"]);
        }

        [Fact]
        public void ApplyState_TooShort_DoesNothing()
        {
            var ctx = new GameContext();
            WolfRpgAdapter.ApplyState(ctx, new int[5]);
            Assert.Null(ctx.GameTime);
            Assert.Null(ctx.PlayerContext);
            Assert.False(ctx.Extra.ContainsKey("data_readable"));
        }
    }
}
