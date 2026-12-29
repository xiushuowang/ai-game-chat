using System.Collections.Generic;

namespace AIGameChat.Core
{
    /// <summary>屏幕矩形（不依赖 System.Drawing，Core 保持引擎无关）。</summary>
    public struct ScreenRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public ScreenRect(int x, int y, int width, int height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public int Right => X + Width;
        public int Bottom => Y + Height;
        public bool IsEmpty => Width <= 0 || Height <= 0;
    }

    /// <summary>
    /// 「薄适配层」：接一款新游戏时唯一需要实现的东西。
    /// 呈现层（字幕/输入框/呼出键）与内核都只依赖这个接口；每个成员都有默认值（见 NullGameHost），
    /// 没写的项自动退化，适配者只补差异。
    /// </summary>
    public interface IGameHost
    {
        /// <summary>当前对话对象的名字（字幕上显示）。</summary>
        string CharacterName { get; }

        /// <summary>字幕/输入框应贴在哪个矩形里（通常是游戏窗口）；返回 false 表示用屏幕默认位置。</summary>
        bool TryGetAnchor(out ScreenRect anchor);

        /// <summary>现在能不能开聊（是否靠近 NPC、是否在过场/别的界面）。</summary>
        bool IsChatAvailable();

        /// <summary>本游戏占用、希望我们避让的按键名（如 "Enter"、"Z"）。可为空。</summary>
        IReadOnlyList<string> OccupiedKeys { get; }

        /// <summary>游戏此刻是否正在输入文字（是的话我们不抢键盘）。</summary>
        bool IsGameTypingNow();

        /// <summary>游戏窗口是否在前台（全局呼出键只在游戏前台时生效）。</summary>
        bool IsForeground();

        /// <summary>当前可聊的 NPC 列表（多角色）；空 = 单 NPC（退化到 CharacterName）。</summary>
        IReadOnlyList<NpcRef> GetAvailableNpcs();

        /// <summary>当前目标 NPC（适配器推断：玩家正在交互/最近的）；null = 由呈现层取列表第一个或 CharacterName。</summary>
        NpcRef CurrentTarget { get; }

        /// <summary>读当前游戏状态（喂给提示词）。</summary>
        GameContext ReadContext();
    }

    /// <summary>
    /// 什么都不写的默认宿主：角色名可配，锚点用呈现层默认（屏幕），永远可聊，无占用键，永远在前台。
    /// 演示 / 无适配场景直接用这个就能跑。
    /// </summary>
    public class NullGameHost : IGameHost
    {
        private readonly string _characterName;
        private readonly IContextAdapter _context;

        public NullGameHost(string characterName = "她", IContextAdapter context = null)
        {
            _characterName = string.IsNullOrEmpty(characterName) ? "她" : characterName;
            _context = context;
        }

        public string CharacterName => _characterName;
        public bool TryGetAnchor(out ScreenRect anchor) { anchor = default; return false; }
        public bool IsChatAvailable() => true;
        public IReadOnlyList<string> OccupiedKeys => EmptyKeys;
        public bool IsGameTypingNow() => false;
        public bool IsForeground() => true;
        public IReadOnlyList<NpcRef> GetAvailableNpcs() => EmptyNpcs;
        public NpcRef CurrentTarget => null;
        public GameContext ReadContext() => _context != null ? _context.ReadState() : new GameContext
        {
            CharacterId = "default",
            CharacterName = _characterName,
            Language = "zh"
        };

        private static readonly string[] EmptyKeys = new string[0];
        private static readonly NpcRef[] EmptyNpcs = new NpcRef[0];
    }
}
