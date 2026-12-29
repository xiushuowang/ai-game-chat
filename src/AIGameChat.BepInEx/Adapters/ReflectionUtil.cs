using System;
using System.Collections.Concurrent;
using System.Reflection;

namespace AIGameChat.BepInEx
{
    /// <summary>
    /// 轻量反射工具：按"简单类名"定位游戏类型并读写字段/属性。
    /// 刻意不引用 Assembly-CSharp —— 游戏版本/换游戏时编译期零依赖，字段缺失只降级不崩。
    /// </summary>
    internal static class ReflectionUtil
    {
        private static readonly ConcurrentDictionary<string, Type> TypeCache = new ConcurrentDictionary<string, Type>();

        /// <summary>在已加载程序集里按类型名找 Type（找不到返回 null，不抛）。</summary>
        public static Type FindType(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return TypeCache.GetOrAdd(name, n =>
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type t = null;
                    try { t = asms[i].GetType(n, false); }
                    catch { }
                    if (t != null) return t;
                }
                for (int i = 0; i < asms.Length; i++)
                {
                    Type[] types;
                    try { types = asms[i].GetTypes(); }
                    catch { continue; }
                    for (int j = 0; j < types.Length; j++)
                        if (types[j].Name == n) return types[j];
                }
                return null;
            });
        }

        /// <summary>读静态字段/属性（如 PlayerData.Self）；沿继承链查找。</summary>
        public static object GetStatic(Type type, string member)
        {
            if (type == null || string.IsNullOrEmpty(member)) return null;
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
                Type t = type;
                while (t != null)
                {
                    FieldInfo f = t.GetField(member, flags);
                    if (f != null) return f.GetValue(null);
                    PropertyInfo p = t.GetProperty(member, flags);
                    if (p != null) return p.GetValue(null, null);
                    t = t.BaseType;
                }
            }
            catch { }
            return null;
        }

        /// <summary>读实例字段/属性（会沿继承链向上找非公共成员）。</summary>
        public static object Get(object instance, string member)
        {
            if (instance == null || string.IsNullOrEmpty(member)) return null;
            try
            {
                Type t = instance.GetType();
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                while (t != null)
                {
                    PropertyInfo p = t.GetProperty(member, flags | BindingFlags.DeclaredOnly);
                    if (p != null) return p.GetValue(instance, null);
                    FieldInfo f = t.GetField(member, flags | BindingFlags.DeclaredOnly);
                    if (f != null) return f.GetValue(instance);
                    t = t.BaseType;
                }
            }
            catch { }
            return null;
        }

        /// <summary>调用无参/带参实例方法（找不到返回 null）。</summary>
        public static object Call(object instance, string method, params object[] args)
        {
            if (instance == null || string.IsNullOrEmpty(method)) return null;
            try
            {
                Type t = instance.GetType();
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                int argc = args == null ? 0 : args.Length;
                while (t != null)
                {
                    MethodInfo[] ms = t.GetMethods(flags | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (ms[i].Name != method) continue;
                        if (ms[i].GetParameters().Length != argc) continue;
                        return ms[i].Invoke(instance, args);
                    }
                    t = t.BaseType;
                }
            }
            catch { }
            return null;
        }

        /// <summary>枚举值 → 名字（非枚举返回 null）。</summary>
        public static string EnumName(object value)
        {
            if (value == null) return null;
            Type t = value.GetType();
            return t.IsEnum ? value.ToString() : null;
        }

        public static int ToInt(object value, int fallback = 0)
        {
            if (value == null) return fallback;
            try
            {
                if (value is int i) return i;
                return Convert.ToInt32(value);
            }
            catch { return fallback; }
        }

        public static float ToFloat(object value, float fallback = 0f)
        {
            if (value == null) return fallback;
            try
            {
                if (value is float f) return f;
                return Convert.ToSingle(value);
            }
            catch { return fallback; }
        }

        public static bool ToBool(object value, bool fallback = false)
        {
            if (value == null) return fallback;
            try
            {
                if (value is bool b) return b;
                return Convert.ToBoolean(value);
            }
            catch { return fallback; }
        }
    }
}
