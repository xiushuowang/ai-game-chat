using System;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// AI 游戏启动器（默认：无参数） + 命令行直连覆盖层（带 --game）。
    /// 默认启动：打开启动器主界面（游戏库封面墙 / 拖拽导入 / 自动识别 / 一键启动 / 按游戏隔离设置）。
    /// 命令行（调试/脚本用，绕过启动器）：
    ///   --game &lt;key&gt;      适配器 key（wolf / hikikomori / ...）
    ///   --path &lt;path&gt;    适配器路径（游戏目录 / 存档）
    ///   --window &lt;title&gt;  游戏窗口标题包含的字符串（可选）
    ///   --settings        启动后直接打开 AI 设置页
    ///   --demo            演示模式（不连游戏）
    ///   --add &lt;path&gt;      启动器启动时先把该游戏（文件夹/exe）导入游戏库
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            Ui.InitScale();

            bool demo = Has(args, "--demo");
            bool openSettings = Has(args, "--settings");
            string game = ArgValue(args, "--game") ?? "";
            string path = ArgValue(args, "--path") ?? "";
            string window = ArgValue(args, "--window");

            if (demo)
            {
                var controller = new ChatOverlayController(game, path, window, true);
                controller.Start();
                if (openSettings) controller.OpenSettings();
                Application.ApplicationExit += (s, e) => controller.Dispose();
                Application.Run(new ApplicationContext());
                return;
            }

            if (!string.IsNullOrEmpty(game))
            {
                // 直连模式：不经过启动器；若该游戏已在库中，用它的每游戏配置与记忆
                GameLibrary lib = GameLibrary.Load();
                GameEntry entry = lib.FindEntryFor(game, path);
                ChatOverlayController controller;
                if (entry != null)
                {
                    controller = new ChatOverlayController(entry.Key,
                        string.IsNullOrEmpty(entry.AdapterPath) ? entry.Path : entry.AdapterPath,
                        window ?? "", false,
                        GameConfigStore.ConfigPath(entry.Id), GameConfigStore.MemoryPath(entry.Id));
                }
                else
                {
                    controller = new ChatOverlayController(game, path, window, false);
                }
                controller.Start();
                if (openSettings) controller.OpenSettings();
                Application.ApplicationExit += (s, e) => controller.Dispose();
                Application.Run(new ApplicationContext());
                return;
            }

            // 默认：启动器主界面；--add <路径> 启动时先把该游戏导入库
            string addPath = ArgValue(args, "--add");
            Application.Run(new LauncherForm(addPath));
        }

        private static bool Has(string[] args, string name)
        {
            return args != null && Array.IndexOf(args, name) >= 0;
        }

        private static string ArgValue(string[] args, string name)
        {
            if (args == null) return null;
            int i = Array.IndexOf(args, name);
            if (i < 0 || i + 1 >= args.Length) return null;
            return args[i + 1];
        }
    }
}
