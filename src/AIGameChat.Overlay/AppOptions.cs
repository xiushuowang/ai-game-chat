using System;
using System.IO;
using System.Text.Json;

namespace AIGameChat.Overlay
{
    /// <summary>启动器级设置（data/app.json，不含 AI key）。</summary>
    public sealed class AppOptions
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        /// <summary>SteamGridDB API Key（可选，用户自备；填了才会尝试在线抓竖版封面）。</summary>
        public string SteamGridDbKey = "";

        public static string FilePath
        {
            get { return Path.Combine(GameLibrary.DataDir, "app.json"); }
        }

        public static AppOptions Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    AppOptions o = JsonSerializer.Deserialize<AppOptions>(File.ReadAllText(FilePath), Opts);
                    if (o != null) return o;
                }
            }
            catch { }
            return new AppOptions();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(GameLibrary.DataDir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts));
            }
            catch { }
        }
    }
}
