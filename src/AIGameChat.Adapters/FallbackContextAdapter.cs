using System;
using System.Collections.Generic;
using AIGameChat.Core;

namespace AIGameChat.Adapters
{
    /// <summary>
    /// 冗余回退链：按顺序尝试多个适配器，前一个返回 null 或抛异常就自动试下一个。
    /// 典型用法：L2 运行时 → L1 资源 → L0 存档。任一环失败都不影响整体对话。
    /// </summary>
    public class FallbackContextAdapter : IContextAdapter
    {
        private readonly IContextAdapter[] _chain;
        private readonly string[] _names;

        /// <summary>最后一次成功返回的适配器名（诊断用）。</summary>
        public string LastUsed { get; private set; }

        public FallbackContextAdapter(params IContextAdapter[] chain)
        {
            _chain = chain ?? new IContextAdapter[0];
            _names = new string[_chain.Length];
            for (int i = 0; i < _chain.Length; i++)
                _names[i] = _chain[i] == null ? "(null)" : _chain[i].GetType().Name;
        }

        public IContextAdapter[] Chain => _chain;
        public string[] ChainNames => _names;

        public GameContext ReadState()
        {
            for (int i = 0; i < _chain.Length; i++)
            {
                if (_chain[i] == null) continue;
                try
                {
                    GameContext ctx = _chain[i].ReadState();
                    if (ctx != null)
                    {
                        LastUsed = _names[i];
                        ctx.Extra["context_source"] = _names[i];
                        return ctx;
                    }
                }
                catch
                {
                    // 该层失败 → 试下一层
                }
            }
            LastUsed = null;
            return new GameContext { Extra = new Dictionary<string, object> { ["context_source"] = "none" } };
        }
    }
}
