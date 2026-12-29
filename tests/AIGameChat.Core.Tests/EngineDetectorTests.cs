using System;
using System.IO;
using AIGameChat.Adapters;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class EngineDetectorTests
    {
        private static string NewTempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "aigc-detect-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        private static string Touch(string path)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, "");
            return path;
        }

        [Fact]
        public void Detect_Wolf_FindsKeyAndExe()
        {
            string root = NewTempDir();
            try
            {
                Touch(Path.Combine(root, "Game.ini"));
                Touch(Path.Combine(root, "Game.exe"));
                Touch(Path.Combine(root, "Data", "BasicData.wolf"));
                Touch(Path.Combine(root, "Data", "word.wolf"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Wolf RPG", info.Engine);
                Assert.Equal("wolf", info.Key);
                Assert.Equal(Path.Combine(root, "Game.exe"), info.LaunchExe);
                Assert.Equal(root, info.AdapterPath);
                Assert.True(info.Supported);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_RpgMakerMv_FindsKeyAndDataDir()
        {
            string root = NewTempDir();
            try
            {
                Touch(Path.Combine(root, "Game.exe"));
                Touch(Path.Combine(root, "www", "package.json"));
                Touch(Path.Combine(root, "www", "data", "System.json"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("RPG Maker MV", info.Engine);
                Assert.Equal("rpgmv", info.Key);
                Assert.Equal(Path.Combine(root, "www", "data"), info.AdapterPath);
                Assert.Equal(Path.Combine(root, "Game.exe"), info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_RenPy_FindsKey()
        {
            string root = NewTempDir();
            try
            {
                Touch(Path.Combine(root, "MyGame.exe"));
                Touch(Path.Combine(root, "renpy", "renpy.py"));
                Touch(Path.Combine(root, "game", "script.rpyc"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Ren'Py", info.Engine);
                Assert.Equal("renpy", info.Key);
                Assert.Equal(root, info.AdapterPath);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnityHikikomori_FindsAdapterAndLatestSave()
        {
            string root = NewTempDir();
            try
            {
                Touch(Path.Combine(root, "RisoHiki.exe"));
                Touch(Path.Combine(root, "UnityPlayer.dll"));
                string oldSave = Touch(Path.Combine(root, "RisoHiki_Data", "SaveData", "SaveSlot1", "SaveData1.json"));
                string newSave = Touch(Path.Combine(root, "RisoHiki_Data", "SaveData", "SaveSlot2", "SaveData1.json"));
                File.SetLastWriteTimeUtc(oldSave, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                File.SetLastWriteTimeUtc(newSave, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Unity", info.Engine);
                Assert.Equal("hikikomori", info.Key);
                Assert.Equal(newSave, info.AdapterPath);
                Assert.Equal(Path.Combine(root, "RisoHiki.exe"), info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnityGeneric_EngineOnlyNoKey()
        {
            string root = NewTempDir();
            try
            {
                Touch(Path.Combine(root, "SomeGame.exe"));
                Touch(Path.Combine(root, "UnityPlayer.dll"));
                Directory.CreateDirectory(Path.Combine(root, "SomeGame_Data"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Unity", info.Engine);
                Assert.Equal("", info.Key);
                Assert.False(info.Supported);
                Assert.True(info.Recognized);
                Assert.Equal(Path.Combine(root, "SomeGame.exe"), info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnrealGalHome_KeyNatsunooto()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Engine"));
                string exe = Touch(Path.Combine(root, "GalHome", "Binaries", "Win64", "GalHome-Win64-Shipping.exe"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Unreal Engine", info.Engine);
                Assert.Equal("natsunooto", info.Key);
                Assert.Equal(exe, info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnrealOtherProject_UsesUeSaveAdapter()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Engine"));
                string exe = Touch(Path.Combine(root, "ThreeGals", "Binaries", "Win64", "ThreeGals-Win64-Shipping.exe"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Unreal Engine", info.Engine);
                Assert.Equal("uesave", info.Key);
                Assert.Equal(exe, info.LaunchExe);
                Assert.Equal("ThreeGals", info.Label);   // 工程名（exe 产品名是通用 UnrealGame 时）
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnrealWithRootLauncher_PrefersRootExe()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Engine"));
                string shipping = Touch(Path.Combine(root, "ThreeGals", "Binaries", "Win64", "ThreeGals-Win64-Shipping.exe"));
                string launcher = Touch(Path.Combine(root, "ThreeGals.exe"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("uesave", info.Key);
                Assert.Equal(launcher, info.LaunchExe);
                Assert.NotEqual(shipping, info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_WrapperFolder_UsesSingleChildGame()
        {
            string parent = NewTempDir();
            try
            {
                string child = Path.Combine(parent, "MyWolfGame");
                Touch(Path.Combine(child, "Game.exe"));
                Touch(Path.Combine(child, "Data", "A.wolf"));

                EngineInfo info = EngineDetector.Detect(parent);

                Assert.Equal("wolf", info.Key);
                Assert.Equal(child, info.Root);
                Assert.Equal(Path.Combine(child, "Game.exe"), info.LaunchExe);
            }
            finally { Directory.Delete(parent, true); }
        }

        [Fact]
        public void Detect_ExeInput_NormalizesToGameRoot()
        {
            string root = NewTempDir();
            try
            {
                string exe = Touch(Path.Combine(root, "Game.exe"));
                Touch(Path.Combine(root, "Data", "A.wolf"));

                EngineInfo info = EngineDetector.Detect(exe);

                Assert.Equal("wolf", info.Key);
                Assert.Equal(root, info.Root);
                Assert.Equal(exe, info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnrealExeDeep_WalksUpToProjectDir()
        {
            string root = NewTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Engine"));
                string exe = Touch(Path.Combine(root, "Proj", "Binaries", "Win64", "Proj-Win64-Shipping.exe"));

                EngineInfo info = EngineDetector.Detect(exe);

                Assert.Equal("Unreal Engine", info.Engine);
                Assert.Equal(Path.Combine(root, "Proj"), info.Root);
                Assert.Equal(exe, info.LaunchExe);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_UnknownFolder_ReturnsUnknownWithGuessedExe()
        {
            string root = NewTempDir();
            try
            {
                string exe = Touch(Path.Combine(root, "Whatever.exe"));
                Touch(Path.Combine(root, "readme.txt"));

                EngineInfo info = EngineDetector.Detect(root);

                Assert.Equal("Unknown", info.Engine);
                Assert.Equal("", info.Key);
                Assert.False(info.Recognized);
                Assert.Equal(exe, info.LaunchExe);
                Assert.Equal(Path.GetFileName(root), info.Label);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void Detect_NonExistentPath_ReturnsUnknownWithoutThrowing()
        {
            EngineInfo info = EngineDetector.Detect(Path.Combine(Path.GetTempPath(), "no-such-dir-" + Guid.NewGuid().ToString("N")));
            Assert.Equal("Unknown", info.Engine);
            Assert.False(info.Recognized);
        }
    }
}
