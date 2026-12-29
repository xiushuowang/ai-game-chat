using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace AIGameChat.BepInEx
{
    /// <summary>把后台线程的回调（流式 chunk / 完成回调）切回 Unity 主线程执行。UI 只能在主线程改。</summary>
    public class MainThreadDispatcher : MonoBehaviour
    {
        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();

        public static void Enqueue(Action action)
        {
            if (action != null) Queue.Enqueue(action);
        }

        private void Update()
        {
            while (Queue.TryDequeue(out Action action))
            {
                try { action(); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}
