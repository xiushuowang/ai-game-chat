using System;
using System.Collections.Generic;
using System.Text;

namespace AIGameChat.Adapters.Wolf
{
    /// <summary>存档里的一个「自定义类型变量」记录（可理解为数据库的一行）。</summary>
    public sealed class WolfVariableRecord
    {
        public int Index;
        public Dictionary<int, int> Numbers = new Dictionary<int, int>();
        public Dictionary<int, string> Strings = new Dictionary<int, string>();
    }

    /// <summary>存档里的「变量类型」（如：数值变量数组 / 字符串变量数组 / 自定义结构…）。</summary>
    public sealed class WolfVariableType
    {
        public int Index;
        public int UnknownFlag;
        public int Dis;
        public List<uint> TypeConfig = new List<uint>();
        public List<WolfVariableRecord> Records = new List<WolfVariableRecord>();
    }

    /// <summary>存档解析结果（只放对上层有用的部分）。</summary>
    public sealed class WolfSaveData
    {
        public int FileVersion;
        public string GameTitle = "";
        public bool IsUtf8;

        /// <summary>解析是否覆盖到文件末尾（结尾 0x19 校验通过）。</summary>
        public bool Complete;
        public string Error;

        public List<WolfVariableType> VariableTypes = new List<WolfVariableType>();
        /// <summary>Part3 的第三组列表（第 0 组在本样本里承载 HUD 状态：天数/时间/金钱/行动力…）。</summary>
        public List<int[]> Part3Groups = new List<int[]>();
        /// <summary>各段起始偏移（排障用）。</summary>
        public List<string> Sections = new List<string>();
    }

    /// <summary>
    /// WOLF RPG Editor 存档正文解析（结构对照 WolfSave · MIT · Sinflower）。
    /// 只负责"读"：把 Part1~7 + VariableDatabase 的顺序读一遍，产出变量表。
    /// 版本支持：0x8E 及以下（含本样本 0x8C）。
    /// </summary>
    public static class WolfSaveParser
    {
        private const int HighestSupported = 0x8E;

        /// <summary>从「已解密」的存档字节解析正文（不含解密；解密见 WolfSaveFile.TryDecrypt）。</summary>
        public static bool TryParse(byte[] plain, out WolfSaveData data)
        {
            data = new WolfSaveData();
            if (plain == null || plain.Length < 0x40) { data.Error = "数据太短"; return false; }
            try
            {
                var r = new WolfBin(plain, 0);
                data.IsUtf8 = plain[6] == 0x55;

                // ---- 头部（与 WolfSaveFile 的头部解析一致） ----
                r.Pos = 0x14;
                if (r.U8() != 0x19) { data.Error = "缺少 0x19 起始标记"; return false; }
                int nameLen = r.U16();
                byte[] nameBytes = r.Bytes(nameLen);
                data.FileVersion = r.U16();
                data.GameTitle = DecodeName(nameBytes, data.IsUtf8);
                if (data.FileVersion > HighestSupported)
                {
                    data.Error = "存档版本 0x" + data.FileVersion.ToString("X") + " 超出支持范围";
                    return false;
                }

                int ver = data.FileVersion;
                data.Sections.Add("head@" + r.Pos.ToString("X"));

                data.Sections.Add("p1@" + r.Pos.ToString("X"));
                if (!ParsePart1(r, ver)) { data.Error = "Part1 解析失败"; return false; }

                data.Sections.Add("p2@" + r.Pos.ToString("X"));
                if (!ParsePart2(r, ver)) { data.Error = "Part2 解析失败"; return false; }

                data.Sections.Add("p3@" + r.Pos.ToString("X"));
                if (!ParsePart3(r, ver, data)) { data.Error = "Part3 解析失败"; return false; }

                data.Sections.Add("p4@" + r.Pos.ToString("X"));
                if (!ParsePart4(r, ver)) { data.Error = "Part4 解析失败"; return false; }

                data.Sections.Add("p5@" + r.Pos.ToString("X"));
                if (!ParsePart5(r, ver)) { data.Error = "Part5 解析失败"; return false; }

                data.Sections.Add("vars@" + r.Pos.ToString("X"));
                if (!ParseVariableDatabase(r, data)) { data.Error = "变量区解析失败"; return false; }

                data.Sections.Add("p7@" + r.Pos.ToString("X"));
                if (!ParsePart7(r)) { data.Error = "Part7 解析失败"; return false; }

                if (r.Pos + 1 != plain.Length)
                {
                    data.Error = "解析结束偏移 0x" + r.Pos.ToString("X") + " 未对齐文件长度 0x" + plain.Length.ToString("X");
                    return false;
                }
                byte end = r.U8();
                if (end != 0x19) { data.Error = "结尾标记不是 0x19"; return false; }

                data.Complete = true;
                return true;
            }
            catch (Exception ex)
            {
                data.Error = "越界/结构异常：" + ex.Message;
                return false;
            }
        }

        private static string DecodeName(byte[] bytes, bool isUtf8)
        {
            int n = bytes.Length;
            while (n > 0 && bytes[n - 1] == 0) n--;
            if (n <= 0) return "";
            try
            {
                if (isUtf8) return Encoding.UTF8.GetString(bytes, 0, n);
                try { return Encoding.GetEncoding(932).GetString(bytes, 0, n); }
                catch { return Encoding.UTF8.GetString(bytes, 0, n); }
            }
            catch { return ""; }
        }

        // ===================== Part1 =====================

        private static bool ParsePart1(WolfBin r, int ver)
        {
            r.U32(); r.U32(); r.U32();
            if (ver >= 0x69)
            {
                uint v4 = r.U32(), v5 = r.U32(), v6 = r.U32();
                if (v6 != 0xFFFFFFFF)
                {
                    r.Pos -= 4;
                    long total = 3L * v4 * v5;
                    if (v4 > 0x100000 || v5 > 0x100000 || total > 100_000_000) return false;
                    for (long i = 0; i < total; i++) r.U32();
                }
            }
            r.SkipMem4(); // md1 (MemData<DWORD>)
            int mdsCount = ver >= 0x8A ? 31 : (ver >= 0x73 ? 15 : 7);
            for (int i = 0; i < mdsCount; i++) r.SkipMem4();

            uint v7 = r.U32();
            if ((int)v7 > 0)
            {
                if (v7 > 10_000_000) return false;
                if (ver >= 0x64) for (uint i = 0; i < v7; i++) r.U32();
                else for (uint i = 0; i < v7; i++) r.U8();
            }
            uint v8 = r.U32();
            if ((int)v8 > 0)
            {
                if (v8 > 0x10000) return false;
                for (uint i = 0; i < v8; i++) if (!ParsePart1_1(r, ver)) return false;
            }
            if (ver >= 0x72) for (int i = 0; i < 11; i++) r.U32();
            uint v20 = r.U32();
            if ((int)v20 > 0)
            {
                if (v20 > 10_000_000) return false;
                for (uint i = 0; i < v20; i++) r.U32();
            }
            return true;
        }

        private static bool ParsePart1_1(WolfBin r, int ver)
        {
            r.U32(); r.U32(); r.U32(); r.U32();
            r.U8();
            r.U32();
            r.SkipMem2(); // md1 (MemData<WORD>)
            r.U16(); r.U16(); r.U16(); r.U16();
            r.U8(); r.U8();
            if (!ParsePart1_1_1(r)) return false;
            if (!ParsePart1_1_1(r)) return false;
            r.U16(); r.U16(); r.U16(); r.U16(); r.U16(); r.U16();
            r.U8(); r.U8(); r.U8();
            uint v22 = r.U32();
            if ((int)v22 > 0)
            {
                if (v22 > 10_000_000) return false;
                for (uint i = 0; i < v22; i++) r.U32();
            }
            if (ver >= 0x70) { r.U8(); r.U8(); }
            if (ver >= 0x73) { r.U32(); r.U32(); r.U32(); r.U32(); }
            if (ver >= 0x78) r.U32();
            if (ver >= 0x85) { r.U32(); r.U32(); r.U32(); }
            if (ver >= 0x8A)
            {
                ushort v33 = r.U16();
                if ((short)v33 > 0)
                {
                    for (int i = 0; i < v33; i++) r.SkipMem2();
                }
                r.U32(); r.U8(); r.U32(); r.U32();
            }
            if (ver >= 0x8B) r.U32();
            if (ver >= 0x8C) r.U32();
            return true;
        }

        private static bool ParsePart1_1_1(WolfBin r)
        {
            r.U8(); r.U8(); r.U8(); r.U8(); r.U8(); r.U8();
            uint v7 = r.U32();
            if (v7 > 0x10000) return false;
            for (uint i = 0; i < v7; i++)
            {
                r.U8();
                byte v2 = r.U8();
                for (int j = 0; j < v2; j++) r.U32();
                byte v3 = r.U8();
                for (int k = 0; k < v3; k++) r.U8();
            }
            return true;
        }

        // ===================== Part2 =====================

        private static bool ParsePart2(WolfBin r, int ver)
        {
            r.U8(); r.U8();
            for (int i = 0; i < 19; i++) r.U32(); // var3..var21
            r.U16(); r.U16(); r.U16();             // 22..24
            r.U32();                               // 25
            r.U16(); r.U16(); r.U16();             // 26..28
            for (int i = 0; i < 9; i++) r.U32();   // 29..37
            r.U8();                                // 38
            r.U16();                               // 39
            r.U32(); r.U32();                      // 40,41
            r.U16(); r.U16(); r.U16(); r.U16();    // 42..45
            r.U32(); r.U32(); r.U32();             // 46..48
            r.U8();                                // 49
            if (ver <= 96) r.U32();
            r.U32();                               // 51
            if (ver >= 98) { r.U32(); r.U32(); }
            if (ver >= 100)
            {
                r.U32(); r.U32(); r.U8();
                uint v57 = r.U32();
                if ((int)v57 > 0)
                {
                    if (v57 > 1_000_000) return false;
                    for (uint i = 0; i < v57; i++) r.SkipMem4();
                }
                uint v58 = r.U32();
                if ((int)v58 > 0)
                {
                    if (v58 > 10_000_000) return false;
                    for (uint i = 0; i < v58; i++) r.U32();
                }
                for (int i = 0; i < 5; i++) r.U32(); // 59..63
            }
            if (ver >= 101) for (int i = 0; i < 6; i++) r.U32();
            if (ver >= 102) r.U16();
            if (ver >= 103) { r.SkipMem2(); r.SkipMem2(); }
            if (ver >= 104) r.U32();
            if (ver >= 106) { r.U32(); r.U32(); r.U32(); }
            if (ver >= 108)
            {
                r.SkipMem2();
                r.U32(); r.U32(); r.U32();
                r.SkipMem2();
                r.U32(); r.U32(); r.U32();
            }
            if (ver >= 109) { r.SkipMem2(); r.SkipMem2(); r.U8(); }
            if (ver >= 110) r.U8();
            if (ver >= 119) { r.SkipMem2(); r.SkipMem2(); r.SkipMem2(); }
            if (ver >= 121) r.U32();
            if (ver >= 122) r.U32();
            if (ver >= 124) r.U32();
            if (ver >= 126) r.U32();
            if (ver >= 128) r.U32();
            if (ver >= 129) { r.U32(); r.U32(); }
            if (ver >= 130) r.U32();
            if (ver >= 131) r.U32();
            if (ver >= 132) { r.U32(); r.U32(); r.U32(); r.U32(); }
            if (ver >= 134) r.U8();
            if (ver >= 136) r.U8();
            if (ver >= 137)
            {
                for (int i = 0; i < 4; i++) r.U32();
                for (int i = 0; i < 24; i++) r.U32();
            }
            if (ver >= 0x8A)
            {
                for (int i = 0; i < 4; i++) r.U32();
                r.SkipMem4(); // md10 (MemData<DWORD>)
                uint v106 = r.U32();
                if ((int)v106 > 0)
                {
                    if (v106 > 1_000_000) return false;
                    for (uint i = 0; i < v106; i++) r.SkipMem4();
                }
            }
            if (ver < 0x8D) return true;
            for (int i = 0; i < 14; i++) r.U8();
            r.Skip(0x100);
            r.U8(); r.U8();
            if (ver < 0x8E) return true;
            r.U32();
            return true;
        }

        // ===================== Part3 =====================

        private static bool ParsePart3(WolfBin r, int ver, WolfSaveData data)
        {
            r.U32();
            uint v2 = r.U32();
            if ((int)v2 >= 0)
            {
                if (v2 > 100_000) return false;
                for (uint i = 0; i < v2; i++)
                {
                    uint s1 = r.U32();
                    if ((int)s1 < 0 || s1 > 100_000) return false;
                    for (uint j = 0; j < s1; j++)
                    {
                        byte s2 = r.U8();
                        for (int k = 0; k < s2; k++) r.U32();
                    }
                }
                uint v3 = r.U32();
                if (v3 <= 0x270F)
                {
                    if ((int)v3 > 0)
                    {
                        for (uint i = 0; i < v3; i++)
                        {
                            uint s = r.U32();
                            if ((int)s < 0 || s > 1_000_000) return false;
                            int[] group = new int[s];
                            for (uint j = 0; j < s; j++) group[j] = r.I32();
                            data.Part3Groups.Add(group);
                        }
                    }
                    uint v4 = r.U32();
                    if ((int)v4 >= 0)
                    {
                        if (v4 > 100_000) return false;
                        for (uint i = 0; i < v4; i++)
                        {
                            if (ver < 0x6F) r.SkipMem2(); else r.SkipMem4();
                        }
                        uint v5 = r.U32();
                        if ((int)v5 < 0 || v5 > 10000) return false;
                        for (uint i = 0; i < v5; i++)
                        {
                            byte s = r.U8();
                            for (int j = 0; j < s; j++) r.U32();
                        }
                        uint v6 = r.U32();
                        if (v6 <= 10000)
                        {
                            if ((int)v6 <= 0) return false;
                            for (uint i = 0; i < v6; i++)
                            {
                                byte s = r.U8();
                                if (s != 0)
                                {
                                    for (int j = 0; j < s; j++)
                                    {
                                        if (ver < 0x6F) r.SkipMem2(); else r.SkipMem4();
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return true;
        }

        // ===================== Part4 =====================

        private static bool ParsePart4(WolfBin r, int ver)
        {
            ParsePart1_1(r, ver);
            uint v1 = r.U32();
            if (v1 > 100_000) return false;
            for (uint i = 0; i < v1; i++) ParsePart1_1(r, ver);
            r.U8(); r.U8();
            uint v4 = r.U32();
            if ((int)v4 > 0)
            {
                if (v4 > 10_000_000) return false;
                for (uint i = 0; i < v4; i++) r.U32();
            }
            if (ver < 0x8A) return true;
            uint v5 = r.U32();
            if ((int)v5 > 0)
            {
                if (v5 > 10_000_000) return false;
                for (uint i = 0; i < v5; i++) r.U64();
            }
            return true;
        }

        // ===================== Part5 =====================

        private static bool ParsePart5(WolfBin r, int ver)
        {
            ushort v1 = r.U16();
            if ((v1 & 0x8000) == 0)
            {
                for (int i = 0; i < v1; i++) if (!ParsePart5_1(r, ver)) return false;
            }
            return true;
        }

        private static bool ParsePart5_1(WolfBin r, int ver)
        {
            r.U32();
            r.U8(); r.U8(); r.U16(); r.U8(); r.U8();
            r.SkipMem2(); // md1 (MemData<WORD>)
            r.U32(); r.U32();
            r.U32(); r.U32();
            for (int i = 0; i < 8; i++) r.U32();
            for (int i = 0; i < 6; i++) r.U32();
            if (ver >= 0x69) for (int i = 0; i < 18; i++) r.U32();
            if (ver >= 0x6B) r.U8();
            if (ver >= 0x72) { r.U8(); r.U8(); for (int i = 0; i < 8; i++) r.U32(); }
            if (ver >= 0x73)
            {
                for (int i = 0; i < 4; i++) r.U32();
                if (ver >= 0x74) for (int i = 0; i < 5; i++) r.U32();
                if (ver >= 0x75) for (int i = 0; i < 6; i++) r.U32();
                for (int i = 0; i < 6; i++) r.U32();
            }
            if (ver >= 0x76) for (int i = 0; i < 3; i++) r.U32();
            if (ver < 0x81) return true;
            for (int i = 0; i < 21; i++) r.U32(); // 64..69 (6) + 70..84 (15)
            if (ver >= 0x87) for (int i = 0; i < 5; i++) r.U32(); // 85..89
            if (ver >= 0x89)
            {
                uint v90 = r.U32();
                if ((int)v90 > 0)
                {
                    if (v90 > 100_000) return false;
                    for (uint i = 0; i < v90; i++)
                    {
                        uint v = r.U32();
                        if ((int)v > 0)
                        {
                            if (v > 10_000_000) return false;
                            for (uint j = 0; j < v; j++) r.U32();
                        }
                    }
                }
                for (int i = 0; i < 7; i++) r.U32();
            }
            return true;
        }

        // ===================== Part7 =====================

        private static bool ParsePart7(WolfBin r)
        {
            byte v1 = r.U8();
            if (v1 != 1) return true;
            uint v2 = r.U32();
            if (v2 > 1_000_000) return false;
            for (uint i = 0; i < v2; i++)
            {
                byte v = r.U8();
                if (v < 0xFA) r.U8(); else r.U32();
            }
            return true;
        }

        // ===================== VariableDatabase =====================

        private static bool ParseVariableDatabase(WolfBin r, WolfSaveData data)
        {
            r.U8(); // unknown（版本标记？）
            uint typeCount = r.U32();
            if (typeCount > 1000) return false;
            for (uint t = 0; t < typeCount; t++)
            {
                var vt = new WolfVariableType { Index = (int)t };
                int unknown = r.I32();
                vt.UnknownFlag = unknown;
                int fieldCount;
                if (unknown <= -1)
                {
                    if (unknown <= -2) vt.Dis = r.I32();
                    fieldCount = (int)r.U32();
                }
                else
                {
                    fieldCount = unknown;
                }
                if (fieldCount < 0 || fieldCount > 10000) return false;
                for (int i = 0; i < fieldCount; i++) vt.TypeConfig.Add(r.U32());
                uint dataCount = r.U32();
                if (dataCount > 1_000_000) return false;

                for (uint i = 0; i < dataCount; i++)
                {
                    var rec = new WolfVariableRecord { Index = (int)i };
                    // 先读所有数值字段，再读所有字符串字段（与 WolfSave 一致）
                    for (int f = 0; f < vt.TypeConfig.Count; f++)
                    {
                        if (vt.TypeConfig[f] < 2000)
                            rec.Numbers[f] = r.I32();
                    }
                    for (int f = 0; f < vt.TypeConfig.Count; f++)
                    {
                        if (vt.TypeConfig[f] >= 2000)
                            rec.Strings[f] = r.ReadMemString4(data.IsUtf8);
                    }
                    vt.Records.Add(rec);
                }
                data.VariableTypes.Add(vt);
            }
            return true;
        }
    }

    /// <summary>带越界检查的小端二进制读取器。</summary>
    internal sealed class WolfBin
    {
        private readonly byte[] _d;
        public int Pos;

        public WolfBin(byte[] d, int pos) { _d = d; Pos = pos; }
        public int Length => _d.Length;

        private void Need(long n)
        {
            if (n < 0 || Pos + n > _d.Length)
                throw new InvalidOperationException("读取越界：pos=" + Pos + " len=" + n + " size=" + _d.Length);
        }
        public byte U8() { Need(1); return _d[Pos++]; }
        public ushort U16() { Need(2); ushort v = (ushort)(_d[Pos] | (_d[Pos + 1] << 8)); Pos += 2; return v; }
        public uint U32()
        {
            Need(4);
            uint v = (uint)(_d[Pos] | (_d[Pos + 1] << 8) | (_d[Pos + 2] << 16) | (_d[Pos + 3] << 24));
            Pos += 4;
            return v;
        }
        public int I32() { return (int)U32(); }
        public ulong U64()
        {
            ulong lo = U32();
            ulong hi = U32();
            return lo | (hi << 32);
        }
        public byte[] Bytes(int n)
        {
            Need(n);
            var b = new byte[n];
            Buffer.BlockCopy(_d, Pos, b, 0, n);
            Pos += n;
            return b;
        }
        public void Skip(long n) { Need(n); Pos += (int)n; }
        public void SkipMem2() { int n = U16(); Skip(n); }
        public void SkipMem4() { long n = U32(); Skip(n); }

        /// <summary>读 MemData&lt;DWORD&gt;（u32 长度 + 内容），按文本解码。</summary>
        public string ReadMemString4(bool utf8)
        {
            int n = (int)U32();
            if (n < 0 || n > 10_000_000) throw new InvalidOperationException("字符串长度异常：" + n);
            byte[] b = Bytes(n);
            int len = n;
            while (len > 0 && b[len - 1] == 0) len--;
            if (len <= 0) return "";
            try
            {
                if (utf8) return Encoding.UTF8.GetString(b, 0, len);
                try { return Encoding.GetEncoding(932).GetString(b, 0, len); }
                catch { return Encoding.UTF8.GetString(b, 0, len); }
            }
            catch { return ""; }
        }
    }
}
