using System;
using System.Collections.Generic;
using System.Text;

namespace AIGameChat.Adapters.Ue
{
    /// <summary>GVAS 属性值类型。</summary>
    public enum GvasKind
    {
        Int,
        UInt,
        Float,
        Double,
        Bool,
        String,
        Enum,
        Byte,
        Name,
        Struct,
        Array,
        Map,
        Set,
        Raw
    }

    public sealed class GvasPair
    {
        public GvasValue Key;
        public GvasValue Value;
    }

    /// <summary>一个 GVAS 属性值（Untyped：按 Kind 取对应字段）。</summary>
    public sealed class GvasValue
    {
        public GvasKind Kind;
        public long Int;
        public double Num;
        public bool Bool;
        public string Str;
        public GvasStruct Struct;
        public List<GvasValue> Items;
        public List<GvasPair> Map;
        public byte[] Raw;

        public GvasStruct AsStruct()
        {
            return Kind == GvasKind.Struct ? Struct : null;
        }

        public string AsString()
        {
            switch (Kind)
            {
                case GvasKind.String:
                case GvasKind.Enum:
                case GvasKind.Name:
                    return Str;
                case GvasKind.Byte:
                    return Str; // 带枚举标签的 byte 才存字符串，普通 byte 为 null
                default:
                    return null;
            }
        }

        public long? AsLong()
        {
            switch (Kind)
            {
                case GvasKind.Int:
                case GvasKind.UInt:
                case GvasKind.Byte:
                    return Int;
                case GvasKind.Float:
                case GvasKind.Double:
                    return (long)Num;
                case GvasKind.Bool:
                    return Bool ? 1 : 0;
                default:
                    return null;
            }
        }

        public double? AsDouble()
        {
            switch (Kind)
            {
                case GvasKind.Float:
                case GvasKind.Double:
                    return Num;
                case GvasKind.Int:
                case GvasKind.UInt:
                case GvasKind.Byte:
                    return Int;
                default:
                    return null;
            }
        }
    }

    /// <summary>一个结构体（有序属性表）。</summary>
    public sealed class GvasStruct
    {
        public readonly Dictionary<string, GvasValue> Props = new Dictionary<string, GvasValue>();

        public GvasValue Get(string name)
        {
            if (name == null) return null;
            GvasValue v;
            return Props.TryGetValue(name, out v) ? v : null;
        }

        public GvasStruct GetStruct(string name)
        {
            GvasValue v = Get(name);
            return v != null ? v.AsStruct() : null;
        }

        public string GetString(string name)
        {
            GvasValue v = Get(name);
            return v != null ? v.AsString() : null;
        }

        public long? GetInt(string name)
        {
            GvasValue v = Get(name);
            return v != null ? v.AsLong() : null;
        }

        public double? GetDouble(string name)
        {
            GvasValue v = Get(name);
            return v != null ? v.AsDouble() : null;
        }
    }

    /// <summary>解析结果：GVAS 头 + 根属性表。</summary>
    public sealed class GvasSave
    {
        public int SaveGameVersion;
        public int PackageUe4;
        public int PackageUe5;
        public int EngineMajor;
        public int EngineMinor;
        public int EnginePatch;
        public string EngineBranch = "";
        public string ClassName = "";
        public GvasStruct Root;
        public int EndPos;
    }

    /// <summary>
    /// 受限的 Unreal「GVAS」存档解析器（只读、容错、引擎无关）：
    ///   - 支持 UE 5.4+ 的新属性标签格式（PROPERTY_TAG_COMPLETE_TYPE_NAME，含 5.8 实测）；
    ///   - 逐属性解析，遇到不认识的类型/内嵌原生结构（DateTime 等）按 tag 的 size 跳过记为 Raw，绝不抛异常中断；
    ///   - 只读文件，不修改任何数据。
    /// 参考公开格式与 uesave 的实现（净室重写，不复制其代码）。
    /// </summary>
    public static class GvasReader
    {
        private sealed class GvasException : Exception
        {
            public GvasException(string msg) : base(msg) { }
        }

        // ================= 对外入口 =================

        /// <summary>解析 GVAS 字节。失败（非 GVAS / 版本不支持 / 越界）返回 false。</summary>
        public static bool TryParse(byte[] data, out GvasSave save)
        {
            save = null;
            if (data == null || data.Length < 40) return false;
            try
            {
                save = Parse(data);
                return save != null && save.Root != null;
            }
            catch
            {
                save = null;
                return false;
            }
        }

        // ================= 内部解析 =================

        private sealed class Rd
        {
            public readonly byte[] D;
            public int Pos;

            public Rd(byte[] d) { D = d; Pos = 0; }

            public bool Can(int n)
            {
                return Pos >= 0 && n >= 0 && (long)Pos + n <= D.Length;
            }

            private void Need(int n)
            {
                if (!Can(n)) throw new GvasException("eof");
            }

            public byte U8() { Need(1); byte v = D[Pos]; Pos += 1; return v; }
            public sbyte I8() { Need(1); sbyte v = (sbyte)D[Pos]; Pos += 1; return v; }

            public ushort U16()
            {
                Need(2);
                ushort v = (ushort)(D[Pos] | (D[Pos + 1] << 8));
                Pos += 2;
                return v;
            }

            public short I16() { return (short)U16(); }

            public uint U32()
            {
                Need(4);
                uint v = (uint)(D[Pos] | (D[Pos + 1] << 8) | (D[Pos + 2] << 16) | (D[Pos + 3] << 24));
                Pos += 4;
                return v;
            }

            public int I32() { return (int)U32(); }

            public long I64()
            {
                ulong lo = U32();
                ulong hi = U32();
                return (long)(lo | (hi << 32));
            }

            public float F32()
            {
                Need(4);
                float v = BitConverter.ToSingle(D, Pos);
                Pos += 4;
                return v;
            }

            public double F64()
            {
                Need(8);
                double v = BitConverter.ToDouble(D, Pos);
                Pos += 8;
                return v;
            }

            public string FString()
            {
                int n = I32();
                if (n == 0) return "";
                if (n > 0)
                {
                    if (n > 1_000_000) throw new GvasException("string too long");
                    Need(n);
                    string s = Encoding.UTF8.GetString(D, Pos, n - 1);
                    Pos += n;
                    return s;
                }
                else
                {
                    long chars = -(long)n;
                    if (chars > 1_000_000) throw new GvasException("string too long");
                    long bytes = chars * 2;
                    if (bytes > int.MaxValue) throw new GvasException("string too long");
                    Need((int)bytes);
                    string s = Encoding.Unicode.GetString(D, Pos, (int)bytes - 2);
                    Pos += (int)bytes;
                    return s;
                }
            }
        }

        private sealed class TypeNode
        {
            public string Name;
            public List<TypeNode> Children = new List<TypeNode>();
        }

        private sealed class PType
        {
            public string Kind;   // prim / struct / array / map / set / enum / byte / bool / unknown
            public string Prim;   // i8 i16 i32 i64 u8 u16 u32 u64 f32 f64 str name
            public bool RawStruct;
            public bool ByteHasEnum;
            public PType Elem;
            public PType Key;
            public PType Val;
        }

        private static TypeNode ReadNode(Rd r, int depth)
        {
            if (depth > 8) throw new GvasException("node too deep");
            var n = new TypeNode();
            n.Name = r.FString();
            uint cnt = r.U32();
            if (cnt > 8) throw new GvasException("node children too many");
            for (uint i = 0; i < cnt; i++) n.Children.Add(ReadNode(r, depth + 1));
            return n;
        }

        private static PType FromNode(TypeNode node, byte flags)
        {
            switch (node.Name)
            {
                case "StructProperty":
                    return new PType { Kind = "struct", RawStruct = (flags & 0x08) != 0 };
                case "ArrayProperty":
                    if (node.Children.Count < 1) throw new GvasException("array without inner type");
                    return new PType { Kind = "array", Elem = FromNode(node.Children[0], flags) };
                case "SetProperty":
                    if (node.Children.Count < 1) throw new GvasException("set without inner type");
                    return new PType { Kind = "set", Elem = FromNode(node.Children[0], flags) };
                case "MapProperty":
                    if (node.Children.Count < 2) throw new GvasException("map without key/value type");
                    return new PType
                    {
                        Kind = "map",
                        Key = FromNode(node.Children[0], flags),
                        Val = FromNode(node.Children[1], flags)
                    };
                case "EnumProperty":
                    return new PType { Kind = "enum" };
                case "ByteProperty":
                    return new PType { Kind = "byte", ByteHasEnum = node.Children.Count > 0 };
                case "BoolProperty":
                    return new PType { Kind = "bool" };
                case "Int8Property": return new PType { Kind = "prim", Prim = "i8" };
                case "Int16Property": return new PType { Kind = "prim", Prim = "i16" };
                case "IntProperty": return new PType { Kind = "prim", Prim = "i32" };
                case "Int64Property": return new PType { Kind = "prim", Prim = "i64" };
                case "UInt8Property": return new PType { Kind = "prim", Prim = "u8" };
                case "UInt16Property": return new PType { Kind = "prim", Prim = "u16" };
                case "UInt32Property": return new PType { Kind = "prim", Prim = "u32" };
                case "UInt64Property": return new PType { Kind = "prim", Prim = "u64" };
                case "FloatProperty": return new PType { Kind = "prim", Prim = "f32" };
                case "DoubleProperty": return new PType { Kind = "prim", Prim = "f64" };
                case "StrProperty": return new PType { Kind = "prim", Prim = "str" };
                case "NameProperty": return new PType { Kind = "prim", Prim = "name" };
                default:
                    // TextProperty / SoftObjectProperty / ObjectProperty 等：交给兜底按 size 跳过
                    return new PType { Kind = "unknown" };
            }
        }

        private static GvasSave Parse(byte[] d)
        {
            if (!(d[0] == (byte)'G' && d[1] == (byte)'V' && d[2] == (byte)'A' && d[3] == (byte)'S'))
                throw new GvasException("not GVAS");

            var r = new Rd(d) { Pos = 4 };
            var save = new GvasSave();
            save.SaveGameVersion = r.I32();
            save.PackageUe4 = r.I32();
            if (save.SaveGameVersion >= 3) save.PackageUe5 = r.I32();
            save.EngineMajor = r.U16();
            save.EngineMinor = r.U16();
            save.EnginePatch = r.U16();
            r.U32(); // engine version build (changelist)
            save.EngineBranch = r.FString();

            int customFormat = r.I32();
            int customCount = r.I32();
            if (customCount < 0 || customCount > 100000) throw new GvasException("bad custom version count");
            if (!r.Can(customCount * 20)) throw new GvasException("custom versions out of range");
            r.Pos += customCount * 20;

            save.ClassName = r.FString();

            bool propertyTag = save.EngineMajor > 5 || (save.EngineMajor == 5 && save.EngineMinor >= 4);
            if (!propertyTag)
                throw new GvasException("legacy property tag (UE < 5.4) not supported");

            // UE 5.4+ 新格式：根属性表前有一个固定字节（0）
            r.U8();

            save.Root = ReadStruct(r);
            save.EndPos = r.Pos;
            return save;
        }

        /// <summary>读属性表直到遇到 "None"。</summary>
        private static GvasStruct ReadStruct(Rd r)
        {
            var s = new GvasStruct();
            int guard = 0;
            while (true)
            {
                if (++guard > 200000) throw new GvasException("too many properties");
                string name = r.FString();
                if (name == "None") break;
                if (name.Length == 0) throw new GvasException("empty property name");
                ReadPropertyInto(r, s, name);
            }
            return s;
        }

        private static void ReadPropertyInto(Rd r, GvasStruct target, string name)
        {
            TypeNode node = ReadNode(r, 0);
            uint size = r.U32();
            byte flags = r.U8();

            if ((flags & 0x01) != 0) r.U32();          // HasArrayIndex
            if ((flags & 0x02) != 0) r.Pos += 16;      // HasPropertyGuid
            if ((flags & 0x04) != 0) throw new GvasException("property extensions unsupported");

            PType type = FromNode(node, flags);
            int dataStart = r.Pos;
            GvasValue value;

            try
            {
                value = ReadValue(r, type, flags);
            }
            catch
            {
                // 兜底：这段数据读不懂就按 size 原样记为 Raw
                value = MakeRaw(r.D, dataStart, size);
                r.Pos = dataStart;
            }

            long end = (long)dataStart + size;
            if (end > r.D.Length) end = r.D.Length;
            if (r.Pos != end) r.Pos = (int)end; // 以 tag 的 size 为准重新对齐

            target.Props[name] = value;
        }

        private static GvasValue MakeRaw(byte[] d, int start, uint size)
        {
            var v = new GvasValue { Kind = GvasKind.Raw };
            long len = Math.Min((long)size, d.Length - start);
            if (len > 0 && start >= 0 && start < d.Length)
            {
                byte[] buf = new byte[len];
                Buffer.BlockCopy(d, start, buf, 0, (int)len);
                v.Raw = buf;
            }
            return v;
        }

        private static GvasValue ReadElement(Rd r, PType t)
        {
            if (t.Kind == "struct")
            {
                if (t.RawStruct) throw new GvasException("native struct element unsupported");
                return new GvasValue { Kind = GvasKind.Struct, Struct = ReadStruct(r) };
            }
            return ReadValue(r, t, 0);
        }

        private static GvasValue ReadValue(Rd r, PType t, byte flags)
        {
            switch (t.Kind)
            {
                case "prim":
                    return ReadPrim(r, t.Prim);

                case "enum":
                    return new GvasValue { Kind = GvasKind.Enum, Str = r.FString() };

                case "byte":
                    if (t.ByteHasEnum) return new GvasValue { Kind = GvasKind.Byte, Str = r.FString() };
                    return new GvasValue { Kind = GvasKind.Byte, Int = r.U8() };

                case "bool":
                    return new GvasValue { Kind = GvasKind.Bool, Bool = (flags & 0x10) != 0 };

                case "struct":
                    if (t.RawStruct) throw new GvasException("native struct unsupported");
                    return new GvasValue { Kind = GvasKind.Struct, Struct = ReadStruct(r) };

                case "array":
                {
                    uint count = r.U32();
                    if (count > 5_000_000) throw new GvasException("array too long");
                    var items = new List<GvasValue>((int)Math.Min(count, 4096));
                    for (uint i = 0; i < count; i++) items.Add(ReadElement(r, t.Elem));
                    return new GvasValue { Kind = GvasKind.Array, Items = items };
                }

                case "set":
                {
                    r.U32(); // keys to remove
                    uint count = r.U32();
                    if (count > 5_000_000) throw new GvasException("set too long");
                    var items = new List<GvasValue>((int)Math.Min(count, 4096));
                    for (uint i = 0; i < count; i++) items.Add(ReadElement(r, t.Elem));
                    return new GvasValue { Kind = GvasKind.Set, Items = items };
                }

                case "map":
                {
                    r.U32(); // keys to remove
                    uint count = r.U32();
                    if (count > 5_000_000) throw new GvasException("map too long");
                    var list = new List<GvasPair>((int)Math.Min(count, 4096));
                    for (uint i = 0; i < count; i++)
                    {
                        GvasValue k = ReadElement(r, t.Key);
                        GvasValue v = ReadElement(r, t.Val);
                        list.Add(new GvasPair { Key = k, Value = v });
                    }
                    return new GvasValue { Kind = GvasKind.Map, Map = list };
                }

                default:
                    throw new GvasException("unsupported value type: " + t.Kind);
            }
        }

        private static GvasValue ReadPrim(Rd r, string prim)
        {
            switch (prim)
            {
                case "i8": return new GvasValue { Kind = GvasKind.Int, Int = r.I8() };
                case "i16": return new GvasValue { Kind = GvasKind.Int, Int = r.I16() };
                case "i32": return new GvasValue { Kind = GvasKind.Int, Int = r.I32() };
                case "i64": return new GvasValue { Kind = GvasKind.Int, Int = r.I64() };
                case "u8": return new GvasValue { Kind = GvasKind.UInt, Int = r.U8() };
                case "u16": return new GvasValue { Kind = GvasKind.UInt, Int = r.U16() };
                case "u32": return new GvasValue { Kind = GvasKind.UInt, Int = r.U32() };
                case "u64": return new GvasValue { Kind = GvasKind.UInt, Int = r.I64() };
                case "f32": return new GvasValue { Kind = GvasKind.Float, Num = r.F32() };
                case "f64": return new GvasValue { Kind = GvasKind.Double, Num = r.F64() };
                case "str": return new GvasValue { Kind = GvasKind.String, Str = r.FString() };
                case "name": return new GvasValue { Kind = GvasKind.Name, Str = r.FString() };
                default: throw new GvasException("unknown prim: " + prim);
            }
        }
    }
}
