using System;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AIGameChat.Il2Cpp
{
    /// <summary>
    /// IL2CPP 下的 IMGUI 聊天窗（对标 Mono 版 ChatWindow）。
    /// 注意（IL2CPP strip 的坑，均已绕过）：
    ///  - 不用 GUILayout（GUILayoutOption 在 interop 下抛异常），GPS 全用基础 GUI.* + 显式 Rect；
    ///  - 不用 GUI.TextField（TextEditor.set_text 被 strip），输入改为 IMGUI 的 Event.current 收字符；
    ///  - 不用 GUI.DrawTexture（被 strip），窗口背景用默认皮肤。
    /// </summary>
    public class Il2CppChatWindow : MonoBehaviour
    {
        private bool _visible = true;
        private bool _loggedGui;
        private Rect _rect = new Rect(40f, 40f, 460f, 560f);
        private GUIStyle _labelStyle;
        private GUIStyle _inputStyle;
        private float _autoSendTimer;
        private bool _autoSent;

        public Il2CppChatWindow(IntPtr ptr) : base(ptr) { }

        private void Start()
        {
            Plugin.Logger?.LogInfo("[ui] Il2CppChatWindow.Start");
            ChatBridge.WindowFunc = DelegateSupport.ConvertDelegate<GUI.WindowFunction>(new Action<int>(DrawWindow));
            ChatBridge.Init(Plugin.Cfg);
            if (!string.IsNullOrEmpty(Plugin.Cfg.TestMessage))
                _autoSendTimer = 1.5f;
        }

        private void Update()
        {
            MainThreadQueue.Drain();

            if (_autoSendTimer > 0f)
            {
                _autoSendTimer -= Time.deltaTime;
                if (_autoSendTimer <= 0f && !_autoSent)
                {
                    _autoSent = true;
                    string t = Plugin.Cfg.TestMessage;
                    ChatBridge.Input = "";
                    ChatBridge.Send(t);
                }
            }
        }

        private void OnApplicationQuit()
        {
            ChatBridge.SaveMemory();
        }

        private void EnsureStyles()
        {
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle();
                _labelStyle.wordWrap = true;
                _labelStyle.fontSize = 15;
                _labelStyle.normal.textColor = new Color(0.94f, 0.94f, 0.94f);
            }
            if (_inputStyle == null)
            {
                _inputStyle = new GUIStyle();
                _inputStyle.fontSize = 15;
                _inputStyle.normal.textColor = new Color(1f, 0.95f, 0.6f);
            }
        }

        private void OnGUI()
        {
            if (!_loggedGui)
            {
                _loggedGui = true;
                Plugin.Logger?.LogInfo("[ui] OnGUI alive, screen=" + Screen.width + "x" + Screen.height);
            }

            UnityEngine.Event e = UnityEngine.Event.current;
            if (e != null && e.type == UnityEngine.EventType.KeyDown)
            {
                if (e.keyCode == Plugin.Cfg.ToggleKey)
                {
                    _visible = !_visible;
                    e.Use();
                }
                else if (_visible)
                {
                    HandleChar(e.character);
                }
            }

            if (!_visible) return;
            if (ChatBridge.WindowFunc == null) return;
            _rect = GUI.Window(0x41474348, _rect, ChatBridge.WindowFunc, "AIGameChat");
        }

        private void HandleChar(char c)
        {
            if (c == '\b')
            {
                if (ChatBridge.Input.Length > 0)
                    ChatBridge.Input = ChatBridge.Input.Substring(0, ChatBridge.Input.Length - 1);
            }
            else if (c == '\n' || c == '\r')
            {
                string text = ChatBridge.Input;
                ChatBridge.Input = "";
                ChatBridge.Send(text);
            }
            else if (c >= ' ')
            {
                ChatBridge.Input += c;
            }
        }

        private void DrawWindow(int id)
        {
            EnsureStyles();

            float w = _rect.width;
            float h = _rect.height;

            // 聊天记录区（窗口底部留给输入框和按钮）
            Rect logRect = new Rect(8f, 24f, w - 16f, h - 24f - 44f);
            GUI.Label(logRect, ChatBridge.GetDisplayText(), _labelStyle);

            // 输入框（自绘 Box + Label 文本，回车发送）
            Rect inputRect = new Rect(8f, h - 36f, w - 76f, 28f);
            Rect buttonRect = new Rect(w - 68f, h - 36f, 60f, 28f);

            GUI.Box(inputRect, "");
            GUI.Label(new Rect(inputRect.x + 6f, inputRect.y + 4f, inputRect.width - 12f, inputRect.height - 8f),
                ChatBridge.Input, _inputStyle);

            GUI.enabled = !ChatBridge.Busy;
            if (GUI.Button(buttonRect, "发送"))
            {
                string text = ChatBridge.Input;
                ChatBridge.Input = "";
                ChatBridge.Send(text);
            }
            GUI.enabled = true;

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }
    }
}
