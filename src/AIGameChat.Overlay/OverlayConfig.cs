using System;
using System.IO;
using System.Text.Json;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>覆盖层配置（overlay.config.json）的读写工具，入口引导页与控制器共用同一份格式。</summary>
    internal static class OverlayConfig
    {
        public static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        public static string DefaultPath
        {
            get { return Path.Combine(AppContext.BaseDirectory, "overlay.config.json"); }
        }

        /// <summary>读配置；不存在/损坏时返回默认值（默认 Enabled=false，仍需去设置页开启）。</summary>
        public static ChatUiSettings Load(string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    if (File.Exists(path))
                    {
                        ChatUiSettings loaded = JsonSerializer.Deserialize<ChatUiSettings>(File.ReadAllText(path), Opts);
                        if (loaded != null)
                        {
                            loaded.Normalize();
                            return loaded;
                        }
                    }
                }
                catch { /* 配置损坏就用默认 */ }
            }
            var d = new ChatUiSettings();
            d.Normalize();
            return d;
        }

        public static void Save(string path, ChatUiSettings s)
        {
            if (string.IsNullOrEmpty(path) || s == null) return;
            try { File.WriteAllText(path, JsonSerializer.Serialize(s, Opts)); }
            catch { /* 写不了就算了，不影响对话 */ }
        }
    }
}
