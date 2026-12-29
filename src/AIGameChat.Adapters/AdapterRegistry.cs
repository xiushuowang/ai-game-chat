using System;
using System.Collections.Generic;
using AIGameChat.Core;

namespace AIGameChat.Adapters
{
    /// <summary>单个游戏的适配器描述：名称、路径含义、以及"路径 → 适配器"的工厂。</summary>
    public sealed class GameAdapterInfo
    {
        public string Key;
        public string Label;
        public string PathLabel;
        public Func<string, IContextAdapter> Factory;

        public override string ToString() { return Label ?? Key ?? ""; }
    }

    /// <summary>
    /// 7 个游戏的统一入口（命令行 / 外部悬浮窗 / 将来游戏内窗口共用）。
    /// 加新游戏只需在这里登记一行。
    /// </summary>
    public static class AdapterRegistry
    {
        private static readonly List<GameAdapterInfo> Games = new List<GameAdapterInfo>
        {
            new GameAdapterInfo
            {
                Key = "hikikomori",
                Label = "理想のひきこもり生活",
                PathLabel = "存档 JSON 路径（SaveData1.json）",
                Factory = p => HikikomoriContextAdapter.FromFile(p, "舞", "爸爸")
            },
            new GameAdapterInfo
            {
                Key = "otousan",
                Label = "理想のおとうさん",
                PathLabel = "SaveData_Option.json 路径",
                Factory = p => OtousanContextAdapter.FromFile(p, "小悠", "爸爸")
            },
            new GameAdapterInfo
            {
                Key = "romantic",
                Label = "Romantic Escapades（极品采花郎）",
                PathLabel = "GameFrameworkSetting.dat 路径",
                Factory = p => RomanticEscapadesAdapter.FromFile(p, "青衫", "主角")
            },
            new GameAdapterInfo
            {
                Key = "natsunooto",
                Label = "夏之音（UE5）",
                PathLabel = "UE4SS 状态 JSON / .sav 存档路径 / 游戏目录",
                Factory = p => new FallbackContextAdapter(
                    new UeStateFileAdapter(p),
                    NatsuNoOtoAdapter.FromFile(p, "莲华", "你"))
            },
            new GameAdapterInfo
            {
                Key = "dongri",
                Label = "冬日狂想曲（RPG Maker MV）",
                PathLabel = "data 目录",
                Factory = p => RpgMakerMvAdapter.FromDir(p, "结衣", "主角")
            },
            new GameAdapterInfo
            {
                Key = "xiari",
                Label = "夏日狂想曲+（RPG Maker MV）",
                PathLabel = "data 目录",
                Factory = p => RpgMakerMvAdapter.FromDir(p, "结衣", "主角")
            },
            new GameAdapterInfo
            {
                Key = "rpgmv",
                Label = "RPG Maker MV/MZ（通用）",
                PathLabel = "游戏目录 / www/data 目录",
                Factory = p => RpgMakerMvAdapter.FromDir(p, "", "主角")
            },
            new GameAdapterInfo
            {
                Key = "wolf",
                Label = "妹相随（Wolf RPG）",
                PathLabel = "游戏目录（含 save 文件夹）或 save 目录 / .sav 文件",
                Factory = p => WolfRpgAdapter.FromPath(p, "妹妹", "哥哥")
            },
            new GameAdapterInfo
            {
                Key = "renpy",
                Label = "Ren'Py 游戏（存档级，通用）",
                PathLabel = ".save 存档路径 或 游戏目录",
                Factory = p => RenpyContextAdapter.FromPath(p)
            },
            new GameAdapterInfo
            {
                Key = "uesave",
                Label = "Unreal 引擎游戏（GVAS 存档级，通用）",
                PathLabel = "游戏目录 / 存档目录 / .sav 文件",
                Factory = p => UeSaveAdapter.FromPath(p)
            }
        };

        public static IReadOnlyList<GameAdapterInfo> All => Games;

        public static GameAdapterInfo Find(string key)
        {
            for (int i = 0; i < Games.Count; i++)
                if (Games[i].Key == key) return Games[i];
            return null;
        }

        /// <summary>按 key + 路径创建适配器；未知 key 返回 null。</summary>
        public static IContextAdapter Create(string key, string path)
        {
            GameAdapterInfo info = Find(key);
            return info == null ? null : info.Factory(path ?? "");
        }
    }
}
