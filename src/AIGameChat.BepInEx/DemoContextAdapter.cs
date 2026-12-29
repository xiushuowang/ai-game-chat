using AIGameChat.Core;

namespace AIGameChat.BepInEx
{
    /// <summary>M2 演示用适配器：返回固定上下文，用于验证"弹窗 + 收发"。M3 换成真正的游戏适配器。</summary>
    public class DemoContextAdapter : IContextAdapter
    {
        private readonly string _characterName;
        private readonly string _playerName;
        private readonly string _scene;

        public DemoContextAdapter(string characterName, string playerName, string scene)
        {
            _characterName = characterName;
            _playerName = playerName;
            _scene = scene;
        }

        public GameContext ReadState()
        {
            return new GameContext
            {
                CharacterId = "demo",
                CharacterName = _characterName,
                PlayerName = _playerName,
                Language = "zh",
                Scene = _scene,
                Location = "示例场景",
                GameTime = "白天",
                RelationshipTier = 1,
                Outfit = "日常",
                CurrentActivity = "正在聊天",
                Mood = "平静"
            };
        }
    }
}
