using System;
using System.IO;
using System.Text;

namespace AIGameChat.Adapters
{
    /// <summary>Wolf RPG 存档（解密后）的头部信息。</summary>
    public sealed class WolfSaveHeader
    {
        /// <summary>存档文件完整路径。</summary>
        public string FilePath { get; set; }
        /// <summary>游戏名（存档头部内嵌，UTF-8 或 Shift-JIS）。</summary>
        public string GameTitle { get; set; }
        /// <summary>存档格式版本（头部里的 WORD，例如 0x8C = 140）。</summary>
        public int FileVersion { get; set; }
        /// <summary>存档文本是否为 UTF-8（否则为 Shift-JIS）。</summary>
        public bool IsUtf8 { get; set; }
        /// <summary>当前解析器覆盖的格式版本上限（0x8E）；超出则只读头部。</summary>
        public bool Supported { get; set; }
    }

    /// <summary>
    /// WOLF RPG Editor 存档（.sav）解密 + 头部解析（纯 C#，无外部依赖）。
    /// 加密算法参照 WolfSave（MIT，Sinflower）：第 0/3/9 字节是三个种子，
    /// 从偏移 0x14 起分别按步长 1/2/5 与 MSVC rand() 的 (rand()>>12) 异或。
    /// 这里只解头部（游戏名 / 格式版本），进度数值的解析另行实现。
    /// </summary>
    public static class WolfSaveFile
    {
        private const int StartOffset = 0x14;
        private static readonly int[] Steps = { 1, 2, 5 };

        /// <summary>加密 / 解密同一算法（异或流，对称）。输入原始字节，返回新数组。</summary>
        public static byte[] Transform(byte[] raw)
        {
            if (raw == null) return null;
            byte[] buf = (byte[])raw.Clone();
            if (buf.Length <= StartOffset) return buf;
            int[] seeds = { buf[0], buf[3], buf[9] };
            for (int i = 0; i < seeds.Length; i++)
            {
                uint state = (uint)seeds[i];
                int step = Steps[i];
                for (int j = StartOffset; j < buf.Length; j += step)
                {
                    state = unchecked(state * 214013u + 2531011u);
                    buf[j] ^= (byte)((state >> 28) & 0x7);
                }
            }
            return buf;
        }

        /// <summary>解密存档字节；成功条件：长度足够且 0x14 处为 0x19 起始标记。</summary>
        public static bool TryDecrypt(byte[] raw, out byte[] plain)
        {
            plain = null;
            if (raw == null || raw.Length < StartOffset + 4) return false;
            byte[] buf = Transform(raw);
            if (buf[StartOffset] != 0x19) return false;
            plain = buf;
            return true;
        }

        /// <summary>从文件读取并解析存档头部。</summary>
        public static bool TryReadHeader(string filePath, out WolfSaveHeader header)
        {
            header = null;
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
                byte[] plain;
                if (!TryDecrypt(File.ReadAllBytes(filePath), out plain)) return false;
                return TryParseHeader(plain, filePath, out header);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>解析已解密存档的头部（可单测）。</summary>
        public static bool TryParseHeader(byte[] plain, string filePath, out WolfSaveHeader header)
        {
            header = null;
            if (plain == null || plain.Length < StartOffset + 4) return false;
            if (plain[StartOffset] != 0x19) return false;

            bool isUtf8 = plain[6] == 0x55;
            int len = plain[StartOffset + 1] | (plain[StartOffset + 2] << 8);
            int nameStart = StartOffset + 3;
            if (len < 0 || nameStart + len + 2 > plain.Length) return false;

            string title = DecodeTitle(plain, nameStart, len, isUtf8);
            int verOff = nameStart + len;
            int version = plain[verOff] | (plain[verOff + 1] << 8);

            header = new WolfSaveHeader
            {
                FilePath = filePath,
                GameTitle = title,
                FileVersion = version,
                IsUtf8 = isUtf8,
                Supported = version <= 0x8E
            };
            return true;
        }

        private static string DecodeTitle(byte[] data, int offset, int len, bool isUtf8)
        {
            int n = len;
            while (n > 0 && data[offset + n - 1] == 0) n--;
            if (n <= 0) return "";
            try
            {
                if (isUtf8) return Encoding.UTF8.GetString(data, offset, n);
                try { return Encoding.GetEncoding(932).GetString(data, offset, n); }
                catch { return Encoding.UTF8.GetString(data, offset, n); }
            }
            catch
            {
                return "";
            }
        }
    }
}
