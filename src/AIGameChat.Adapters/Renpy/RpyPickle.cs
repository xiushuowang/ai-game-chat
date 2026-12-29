using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AIGameChat.Adapters
{
    /// <summary>反序列化时遇到的未知 Python 类（保留类名与属性状态，供上层按需取值）。</summary>
    public sealed class RpyStub
    {
        public string TypeName = "";
        public List<object> Args = new List<object>();
        public Dictionary<object, object> State = new Dictionary<object, object>();

        public override string ToString()
        {
            return "<" + TypeName + ">" + (State.Count > 0 ? "(" + State.Count + " fields)" : "");
        }
    }

    /// <summary>
    /// 受限的 Python pickle 解析器（协议 0~5 的常用指令 + protocol 4/5 容器）。
    ///
    /// 用途：读取 Ren'Py 的存档（log / persistent），它们都是 Python pickle。
    /// 设计取向：
    ///  - **不执行任何代码**：GLOBAL / STACK_GLOBAL 只生成 <see cref="RpyStub"/> 占位对象，REDUCE 只对白名单内建函数求值。
    ///  - 容错：遇到未知指令直接抛异常，由调用方决定降级（绝不把异常抛进聊天链路）。
    ///  - 只需要「读」，不追求完整还原（Rollback log 等富对象会被解析成 stub，不影响取 store 变量）。
    /// </summary>
    public static class RpyPickle
    {
        private sealed class Mark { }

        public static object Load(byte[] data)
        {
            string err;
            return Load(data, out err);
        }

        public static object Load(byte[] data, out string error)
        {
            error = null;
            if (data == null || data.Length == 0) return null;

            List<object> stack = new List<object>();
            Dictionary<int, object> memo = new Dictionary<int, object>();
            Stack<int> marks = new Stack<int>();
            int pos = 0;

            try
            {
                while (pos < data.Length)
                {
                    byte op = data[pos++];
                    switch (op)
                    {
                        // ---------- 框架/助记 ----------
                        case 0x80: pos += 1; break;                              // PROTO
                        case 0x95: pos += 8; break;                              // FRAME
                        case 0x94:                                               // MEMOIZE
                            memo[memo.Count] = Top(stack);
                            break;
                        case 0x71:                                               // BINPUT
                            memo[data[pos++]] = Top(stack);
                            break;
                        case 0x72:                                               // LONG_BINPUT
                            memo[ReadInt32LE(data, ref pos)] = Top(stack);
                            break;
                        case 0x70:                                               // PUT
                            memo[ReadLineInt(data, ref pos)] = Top(stack);
                            break;
                        case 0x68:                                               // BINGET
                            stack.Add(memo[data[pos++]]);
                            break;
                        case 0x6a:                                               // LONG_BINGET
                            stack.Add(memo[ReadInt32LE(data, ref pos)]);
                            break;
                        case 0x67:                                               // GET
                            stack.Add(memo[ReadLineInt(data, ref pos)]);
                            break;
                        case 0x28: marks.Push(stack.Count); break;               // MARK
                        case 0x30: stack.RemoveAt(stack.Count - 1); break;      // POP
                        case 0x31:                                               // POP_MARK
                            {
                                int m = marks.Pop();
                                stack.RemoveRange(m, stack.Count - m);
                                break;
                            }
                        case 0x32: stack.Add(Top(stack)); break;                 // DUP
                        case 0x2e: goto Done;                                    // STOP

                        // ---------- 常量 ----------
                        case 0x4e: stack.Add(null); break;                       // NONE
                        case 0x88: stack.Add(true); break;                       // NEWTRUE
                        case 0x89: stack.Add(false); break;                      // NEWFALSE
                        case 0x4b: stack.Add((long)data[pos++]); break;          // BININT1
                        case 0x4d:                                               // BININT2
                            {
                                long v = (long)(data[pos] | (data[pos + 1] << 8));
                                pos += 2;
                                stack.Add(v);
                                break;
                            }
                        case 0x4a:                                               // BININT
                            stack.Add((long)ReadInt32LE(data, ref pos));
                            break;
                        case 0x8a:                                               // LONG1
                            {
                                int n = data[pos++];
                                stack.Add(ReadLongLE(data, ref pos, n));
                                break;
                            }
                        case 0x8b:                                               // LONG4
                            {
                                int n = ReadInt32LE(data, ref pos);
                                stack.Add(ReadLongLE(data, ref pos, n));
                                break;
                            }
                        case 0x47:                                               // BINFLOAT
                            {
                                byte[] b = new byte[8];
                                Array.Copy(data, pos, b, 0, 8);
                                pos += 8;
                                Array.Reverse(b);
                                stack.Add(BitConverter.ToDouble(b, 0));
                                break;
                            }
                        case 0x46:                                               // FLOAT
                            stack.Add(double.Parse(ReadLine(data, ref pos), CultureInfo.InvariantCulture));
                            break;
                        case 0x49:                                               // INT
                            {
                                string s = ReadLine(data, ref pos);
                                if (s == "00") stack.Add(false);
                                else if (s == "01") stack.Add(true);
                                else stack.Add(long.Parse(s, CultureInfo.InvariantCulture));
                                break;
                            }
                        case 0x4c:                                               // LONG
                            {
                                string s = ReadLine(data, ref pos).TrimEnd('L', 'l');
                                stack.Add(long.Parse(s, CultureInfo.InvariantCulture));
                                break;
                            }

                        // ---------- 字符串/字节 ----------
                        case 0x55:                                               // SHORT_BINSTRING (py2)
                            {
                                int n = data[pos++];
                                stack.Add(Encoding.UTF8.GetString(data, pos, n));
                                pos += n;
                                break;
                            }
                        case 0x54:                                               // BINSTRING (py2)
                            {
                                int n = ReadInt32LE(data, ref pos);
                                stack.Add(Encoding.UTF8.GetString(data, pos, n));
                                pos += n;
                                break;
                            }
                        case 0x58:                                               // BINUNICODE
                            {
                                int n = ReadInt32LE(data, ref pos);
                                stack.Add(Encoding.UTF8.GetString(data, pos, n));
                                pos += n;
                                break;
                            }
                        case 0x8c:                                               // SHORT_BINUNICODE
                            {
                                int n = data[pos++];
                                stack.Add(Encoding.UTF8.GetString(data, pos, n));
                                pos += n;
                                break;
                            }
                        case 0x8d:                                               // BINUNICODE8
                            {
                                int n = (int)ReadInt64LE(data, ref pos);
                                stack.Add(Encoding.UTF8.GetString(data, pos, n));
                                pos += n;
                                break;
                            }
                        case 0x43:                                               // SHORT_BINBYTES
                            {
                                int n = data[pos++];
                                byte[] b = new byte[n];
                                Array.Copy(data, pos, b, 0, n);
                                pos += n;
                                stack.Add(b);
                                break;
                            }
                        case 0x42:                                               // BINBYTES
                            {
                                int n = ReadInt32LE(data, ref pos);
                                byte[] b = new byte[n];
                                Array.Copy(data, pos, b, 0, n);
                                pos += n;
                                stack.Add(b);
                                break;
                            }
                        case 0x8e:                                               // BINBYTES8
                        case 0x96:                                               // BYTEARRAY8
                            {
                                int n = (int)ReadInt64LE(data, ref pos);
                                byte[] b = new byte[n];
                                Array.Copy(data, pos, b, 0, n);
                                pos += n;
                                stack.Add(b);
                                break;
                            }
                        case 0x56:                                               // UNICODE (py2)
                            stack.Add(ReadLine(data, ref pos));
                            break;
                        case 0x53:                                               // STRING
                            {
                                string s = ReadLine(data, ref pos);
                                stack.Add(Unquote(s));
                                break;
                            }
                        case 0x97:                                               // NEXT_BUFFER
                        case 0x98:                                               // READONLY_BUFFER
                            break;

                        // ---------- 容器 ----------
                        case 0x5d: stack.Add(new List<object>()); break;         // EMPTY_LIST
                        case 0x7d: stack.Add(new Dictionary<object, object>()); break; // EMPTY_DICT
                        case 0x29: stack.Add(new object[0]); break;              // EMPTY_TUPLE
                        case 0x8f: stack.Add(new HashSet<object>()); break;      // EMPTY_SET
                        case 0x6c:                                               // LIST
                            {
                                int m = marks.Pop();
                                List<object> l = new List<object>();
                                for (int i = m; i < stack.Count; i++) l.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(l);
                                break;
                            }
                        case 0x74:                                               // TUPLE
                            {
                                int m = marks.Pop();
                                object[] t = new object[stack.Count - m];
                                for (int i = 0; i < t.Length; i++) t[i] = stack[m + i];
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(t);
                                break;
                            }
                        case 0x85:                                               // TUPLE1
                            stack.Add(TakeTuple(stack, 1));
                            break;
                        case 0x86:                                               // TUPLE2
                            stack.Add(TakeTuple(stack, 2));
                            break;
                        case 0x87:                                               // TUPLE3
                            stack.Add(TakeTuple(stack, 3));
                            break;
                        case 0x64:                                               // DICT
                            {
                                int m = marks.Pop();
                                Dictionary<object, object> d = new Dictionary<object, object>();
                                for (int i = m; i + 1 < stack.Count; i += 2) d[stack[i]] = stack[i + 1];
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(d);
                                break;
                            }
                        case 0x61:                                               // APPEND
                            {
                                object item = stack[stack.Count - 1];
                                stack.RemoveAt(stack.Count - 1);
                                List<object> l = Top(stack) as List<object>;
                                if (l != null) l.Add(item);
                                break;
                            }
                        case 0x65:                                               // APPENDS
                            {
                                int m = marks.Pop();
                                List<object> l = m > 0 ? stack[m - 1] as List<object> : null;
                                if (l != null)
                                    for (int i = m; i < stack.Count; i++) l.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                break;
                            }
                        case 0x73:                                               // SETITEM
                            {
                                object v = stack[stack.Count - 1];
                                object k = stack[stack.Count - 2];
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                Dictionary<object, object> d = Top(stack) as Dictionary<object, object>;
                                if (d != null && k != null) d[k] = v;
                                break;
                            }
                        case 0x75:                                               // SETITEMS
                            {
                                int m = marks.Pop();
                                Dictionary<object, object> d = m > 0 ? stack[m - 1] as Dictionary<object, object> : null;
                                if (d != null)
                                {
                                    for (int i = m; i + 1 < stack.Count; i += 2)
                                    {
                                        object k = stack[i];
                                        if (k != null) d[k] = stack[i + 1];
                                    }
                                }
                                stack.RemoveRange(m, stack.Count - m);
                                break;
                            }
                        case 0x90:                                               // ADDITEMS (set)
                            {
                                int m = marks.Pop();
                                HashSet<object> set = m > 0 ? stack[m - 1] as HashSet<object> : null;
                                if (set != null)
                                    for (int i = m; i < stack.Count; i++) set.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                break;
                            }
                        case 0x91:                                               // FROZENSET
                            {
                                int m = marks.Pop();
                                HashSet<object> set = new HashSet<object>();
                                for (int i = m; i < stack.Count; i++) set.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(set);
                                break;
                            }

                        // ---------- 对象构造 ----------
                        case 0x63:                                               // GLOBAL
                            {
                                string mod = ReadLine(data, ref pos);
                                string name = ReadLine(data, ref pos);
                                stack.Add(new RpyStub { TypeName = mod + "." + name });
                                break;
                            }
                        case 0x93:                                               // STACK_GLOBAL
                            {
                                object name = stack[stack.Count - 1];
                                object mod = stack[stack.Count - 2];
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                stack.Add(new RpyStub { TypeName = Convert.ToString(mod) + "." + Convert.ToString(name) });
                                break;
                            }
                        case 0x52:                                               // REDUCE
                            {
                                object args = stack[stack.Count - 1];
                                object callable = stack[stack.Count - 2];
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                stack.Add(Reduce(callable, args));
                                break;
                            }
                        case 0x62:                                               // BUILD
                            {
                                object state = stack[stack.Count - 1];
                                stack.RemoveAt(stack.Count - 1);
                                ApplyState(Top(stack), state);
                                break;
                            }
                        case 0x81:                                               // NEWOBJ
                            {
                                object args = stack[stack.Count - 1];
                                object cls = stack[stack.Count - 2];
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                stack.Add(NewStub(cls, args));
                                break;
                            }
                        case 0x92:                                               // NEWOBJ_EX
                            {
                                object kwargs = stack[stack.Count - 1];
                                object args = stack[stack.Count - 2];
                                object cls = stack[stack.Count - 3];
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                stack.RemoveAt(stack.Count - 1);
                                stack.Add(NewStub(cls, args));
                                break;
                            }
                        case 0x69:                                               // INST
                            {
                                string mod = ReadLine(data, ref pos);
                                string name = ReadLine(data, ref pos);
                                int m = marks.Pop();
                                List<object> args = new List<object>();
                                for (int i = m; i < stack.Count; i++) args.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(new RpyStub { TypeName = mod + "." + name, Args = args });
                                break;
                            }
                        case 0x6f:                                               // OBJ
                            {
                                int m = marks.Pop();
                                object cls = m < stack.Count ? stack[m] : null;
                                RpyStub stub = new RpyStub();
                                if (cls is RpyStub cs) stub.TypeName = cs.TypeName;
                                for (int i = m + 1; i < stack.Count; i++) stub.Args.Add(stack[i]);
                                stack.RemoveRange(m, stack.Count - m);
                                stack.Add(stub);
                                break;
                            }
                        case 0x51:                                               // BINPERSID
                        case 0x50:                                               // PERSID
                            {
                                if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                                stack.Add(null);
                                break;
                            }
                        default:
                            throw new InvalidOperationException("unsupported pickle opcode 0x" + op.ToString("X2") + " at " + (pos - 1));
                    }
                }
            Done:
                return stack.Count > 0 ? stack[stack.Count - 1] : null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                // 容错：返回目前栈里最「像结果」的对象（栈底第一个容器），供上层尽力提取
                for (int i = 0; i < stack.Count; i++)
                    if (stack[i] is Dictionary<object, object> || stack[i] is object[] || stack[i] is List<object>)
                        return stack[i];
                return null;
            }
        }

        // ================= 内建函数白名单 =================

        private static object Reduce(object callable, object args)
        {
            string name = callable is RpyStub s ? s.TypeName : Convert.ToString(callable);
            object[] a = args as object[] ?? (args is List<object> l ? l.ToArray() : new[] { args });

            switch (name)
            {
                case "_codecs.encode":
                case "codecs.encode":
                    if (a.Length >= 1 && a[0] is string s0)
                    {
                        string enc = a.Length >= 2 ? Convert.ToString(a[1]) : "latin1";
                        if (enc.StartsWith("latin", StringComparison.OrdinalIgnoreCase))
                            return Latin1Bytes(s0);
                        return Encoding.UTF8.GetBytes(s0);
                    }
                    break;
                case "builtins.bytes":
                case "__builtin__.bytes":
                    if (a.Length >= 1 && a[0] is string sb) return Latin1Bytes(sb);
                    if (a.Length >= 1 && a[0] is List<object> lb)
                    {
                        byte[] bb = new byte[lb.Count];
                        for (int i = 0; i < bb.Length; i++) bb[i] = Convert.ToByte(lb[i]);
                        return bb;
                    }
                    break;
                case "builtins.set":
                case "__builtin__.set":
                case "builtins.frozenset":
                case "__builtin__.frozenset":
                    {
                        HashSet<object> set = new HashSet<object>();
                        if (args is List<object> sl) foreach (object o in sl) set.Add(o);
                        else if (args is object[] sa) foreach (object o in sa) set.Add(o);
                        return set;
                    }
                case "builtins.list":
                case "__builtin__.list":
                    {
                        List<object> lst = new List<object>();
                        if (args is object[] la) foreach (object o in la) lst.Add(o);
                        else if (args is List<object> ll) lst.AddRange(ll);
                        return lst;
                    }
                case "builtins.tuple":
                case "__builtin__.tuple":
                    {
                        if (args is List<object> tl) return tl.ToArray();
                        if (args is object[] ta) return ta;
                        return new object[0];
                    }
                case "builtins.dict":
                case "__builtin__.dict":
                case "collections.OrderedDict":
                    {
                        Dictionary<object, object> d = new Dictionary<object, object>();
                        if (args is List<object> dl)
                            for (int i = 0; i + 1 < dl.Count; i += 2)
                                if (dl[i] != null) d[dl[i]] = dl[i + 1];
                        return d;
                    }
            }

            // 其它一律当未知类
            return new RpyStub { TypeName = name, Args = a.Length > 0 ? new List<object>(a) : new List<object>() };
        }

        private static RpyStub NewStub(object cls, object args)
        {
            RpyStub stub = new RpyStub();
            if (cls is RpyStub cs) stub.TypeName = cs.TypeName;
            if (args is List<object> l) stub.Args.AddRange(l);
            else if (args is object[] arr) stub.Args.AddRange(arr);
            return stub;
        }

        private static void ApplyState(object target, object state)
        {
            if (!(target is RpyStub stub) || state == null) return;

            Dictionary<object, object> d = state as Dictionary<object, object>;
            if (d != null)
            {
                foreach (KeyValuePair<object, object> kv in d) stub.State[kv.Key] = kv.Value;
                return;
            }

            object[] t = state as object[];
            if (t != null)
            {
                // (dict, slots) 或 (dict, slots, auto)
                for (int i = 0; i < t.Length && i < 2; i++)
                {
                    Dictionary<object, object> part = t[i] as Dictionary<object, object>;
                    if (part != null)
                        foreach (KeyValuePair<object, object> kv in part) stub.State[kv.Key] = kv.Value;
                }
            }
        }

        // ================= 小工具 =================

        private static object Top(List<object> stack)
        {
            return stack.Count > 0 ? stack[stack.Count - 1] : null;
        }

        private static object[] TakeTuple(List<object> stack, int n)
        {
            object[] arr = new object[n];
            for (int i = 0; i < n; i++) arr[i] = stack[stack.Count - n + i];
            stack.RemoveRange(stack.Count - n, n);
            return arr;
        }

        private static string ReadLine(byte[] data, ref int pos)
        {
            int start = pos;
            while (pos < data.Length && data[pos] != (byte)'\n') pos++;
            string s = Encoding.UTF8.GetString(data, start, pos - start);
            if (pos < data.Length) pos++; // skip '\n'
            return s;
        }

        private static int ReadLineInt(byte[] data, ref int pos)
        {
            return int.Parse(ReadLine(data, ref pos), CultureInfo.InvariantCulture);
        }

        private static int ReadInt32LE(byte[] data, ref int pos)
        {
            int v = data[pos] | (data[pos + 1] << 8) | (data[pos + 2] << 16) | (data[pos + 3] << 24);
            pos += 4;
            return v;
        }

        private static long ReadInt64LE(byte[] data, ref int pos)
        {
            long lo = (uint)ReadInt32LE(data, ref pos);
            long hi = (uint)ReadInt32LE(data, ref pos);
            return lo | (hi << 32);
        }

        private static object ReadLongLE(byte[] data, ref int pos, int n)
        {
            if (n == 0) return 0L;
            // 小端补码 → long（仅覆盖 8 字节以内）
            if (n <= 8)
            {
                long v = 0;
                for (int i = 0; i < n; i++) v |= (long)data[pos + i] << (8 * i);
                if ((data[pos + n - 1] & 0x80) != 0 && n < 8) v |= -1L << (8 * n);
                pos += n;
                return v;
            }
            pos += n;
            return 0L;
        }

        private static byte[] Latin1Bytes(string s)
        {
            byte[] b = new byte[s.Length];
            for (int i = 0; i < s.Length; i++) b[i] = (byte)(s[i] & 0xFF);
            return b;
        }

        private static string Unquote(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            // 形如 'abc' 或 "abc"（含转义）
            char q = s[0];
            if ((q == '\'' || q == '"') && s.Length >= 2 && s[s.Length - 1] == q) s = s.Substring(1, s.Length - 2);
            return s.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\'", "'").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }
    }
}
