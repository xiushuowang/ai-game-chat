using System;
using AIGameChat.Adapters;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 标题补全：有些引擎的 exe 产品名是通用运行时名（如 Wolf 的 Game.exe = "WOLF RPG Editor"），
    /// 这里在导入/迁移后让适配器读一次存档，用存档里的真实游戏名补全显示名。
    /// 读不到 / 抛异常一律忽略（保持原 label）。
    /// </summary>
    internal static class LabelEnricher
    {
        /// <summary>尝试用适配器读到的存档标题补全 entry.Label。返回 label 是否变了。</summary>
        public static bool TryEnrich(GameEntry e)
        {
            if (e == null || string.IsNullOrEmpty(e.Key)) return false;
            try
            {
                string adapterPath = string.IsNullOrEmpty(e.AdapterPath) ? e.Path : e.AdapterPath;
                IContextAdapter adapter = AdapterRegistry.Create(e.Key, adapterPath);
                if (adapter == null) return false;
                GameContext c = adapter.ReadState();
                if (c == null) return false;

                string title = null;
                if (c.Extra != null)
                {
                    object v;
                    if (c.Extra.TryGetValue("save_title", out v)) title = v as string;   // Wolf：存档头里的游戏名
                    if (string.IsNullOrEmpty(title) && c.Extra.TryGetValue("title", out v)) title = v as string; // RPG Maker：System.json 的 gameTitle
                }
                title = (title ?? "").Trim();
                if (title.Length < 2) return false;
                if (string.Equals(title, e.Label, StringComparison.Ordinal)) return false;
                e.Label = title;
                return true;
            }
            catch { return false; }
        }
    }
}
