using System;
using System.Collections.Concurrent;

namespace AIGameChat.Il2Cpp
{
    /// <summary>
    /// 把后台线程的回调（流式 chunk / 完成回调）切回 Unity 主线程执行。
    /// 放在普通静态类里（不是注入类），避免 Il2Cpp 注入类静态字段的坑。
    /// </summary>
    internal static class MainThreadQueue
    {
        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();

        public static void Enqueue(Action action)
        {
            if (action != null) Queue.Enqueue(action);
        }

        public static void Drain()
        {
            Action action;
            while (Queue.TryDequeue(out action))
            {
                try { action(); }
                catch (Exception ex) { UnityEngine.Debug.LogError("AIGameChat: " + ex); }
            }
        }
    }
}
