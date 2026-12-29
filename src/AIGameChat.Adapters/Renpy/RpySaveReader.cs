using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace AIGameChat.Adapters
{
    /// <summary>Ren'Py 存档读取结果。</summary>
    public sealed class RpySaveData
    {
        public string SavePath = "";
        public string JsonMeta = "";
        public string ExtraInfo = "";
        public string RenpyVersion = "";
        public Dictionary<string, object> Store = new Dictionary<string, object>();
        public Dictionary<string, object> Persistent = new Dictionary<string, object>();
        public string Error = null;
    }

    /// <summary>
    /// Ren'Py .save 读取器（纯 C#，不依赖 Ren'Py 运行时）。
    ///
    /// .save 是 zip：json（明文元数据）、extra_info、renpy_version、log（pickle，未压缩）。
    /// log 的 pickle 内容是 (roots, rollback_log)，roots 里是 store 变量（键形如 "store.xxx"），
    /// rollback 日志对我们没用，解析成 stub 即可。
    /// </summary>
    public static class RpySaveReader
    {
        public static RpySaveData Read(string path)
        {
            RpySaveData data = new RpySaveData { SavePath = path ?? "" };
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                data.Error = "存档文件不存在";
                return data;
            }

            byte[] logBytes = null;
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(path))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string n = e.Name.ToLowerInvariant();
                        if (n == "json") data.JsonMeta = ReadText(e);
                        else if (n == "extra_info") data.ExtraInfo = ReadText(e);
                        else if (n == "renpy_version") data.RenpyVersion = ReadText(e);
                        else if (n == "log") logBytes = ReadBytes(e);
                    }
                }
            }
            catch (Exception ex)
            {
                data.Error = ex.Message;
                return data;
            }

            if (logBytes == null)
            {
                data.Error = "存档里没有 log 条目";
                return data;
            }

            byte[] pickle = logBytes;
            if (logBytes.Length > 0 && logBytes[0] != 0x80)
            {
                byte[] inflated = TryZlibInflate(logBytes);
                if (inflated != null && inflated.Length > 0) pickle = inflated;
            }

            string err;
            object root = RpyPickle.Load(pickle, out err);
            if (err != null) data.Error = err;

            object rootsObj = ExtractRoots(root);
            Harvest(rootsObj, data);
            return data;
        }

        /// <summary>给定路径是文件就用它，是目录就找最近修改的 .save（优先 game/saves）。</summary>
        public static string FindSaveFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (File.Exists(path)) return path;
                if (!Directory.Exists(path)) return null;

                string best = null;
                DateTime bestTime = DateTime.MinValue;

                string[] dirs = { Path.Combine(path, "game", "saves"), Path.Combine(path, "saves"), path };
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    try
                    {
                        foreach (string f in Directory.GetFiles(d, "*.save", SearchOption.TopDirectoryOnly))
                        {
                            DateTime t = File.GetLastWriteTime(f);
                            if (t > bestTime) { bestTime = t; best = f; }
                        }
                    }
                    catch { }
                }

                if (best != null) return best;

                // 再往下浅搜 3 层（兼容目录结构不同的游戏）
                try
                {
                    foreach (string f in Directory.GetFiles(path, "*.save", SearchOption.AllDirectories))
                    {
                        DateTime t = File.GetLastWriteTime(f);
                        if (t > bestTime) { bestTime = t; best = f; }
                    }
                }
                catch { }
                return best;
            }
            catch
            {
                return null;
            }
        }

        // ================= 内部 =================

        private static string ReadText(ZipArchiveEntry e)
        {
            try
            {
                using (Stream s = e.Open())
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch { return ""; }
        }

        private static byte[] ReadBytes(ZipArchiveEntry e)
        {
            try
            {
                using (Stream s = e.Open())
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private static byte[] TryZlibInflate(byte[] data)
        {
            try
            {
                if (data.Length < 3) return null;
                if ((data[0] & 0x0F) != 8) return null;
                if ((((data[0] << 8) | data[1]) % 31) != 0) return null;
                using (MemoryStream ms = new MemoryStream(data, 2, data.Length - 2))
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (MemoryStream outMs = new MemoryStream())
                {
                    ds.CopyTo(outMs);
                    return outMs.ToArray();
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>log 的根一般是 (roots, rollback_log) 二元组；也兼容直接是 roots 字典的情况。</summary>
        private static object ExtractRoots(object root)
        {
            if (root is object[] arr)
            {
                if (arr.Length > 0) return arr[0];
                return null;
            }
            if (root is List<object> list)
            {
                if (list.Count > 0) return list[0];
                return null;
            }
            if (root is Dictionary<object, object>) return root;
            return null;
        }

        private static void Harvest(object rootsObj, RpySaveData data)
        {
            Dictionary<object, object> roots = rootsObj as Dictionary<object, object>;
            if (roots == null) return;

            foreach (KeyValuePair<object, object> kv in roots)
            {
                string key = KeyString(kv.Key);
                if (string.IsNullOrEmpty(key)) continue;

                if (key.StartsWith("store.", StringComparison.Ordinal))
                {
                    string name = key.Substring(6);
                    if (name == "persistent")
                    {
                        HarvestPersistent(kv.Value, data);
                    }
                    else
                    {
                        data.Store[name] = kv.Value;
                    }
                }
                else if (key == "store" && kv.Value is Dictionary<object, object> sub)
                {
                    foreach (KeyValuePair<object, object> skv in sub)
                    {
                        string n = KeyString(skv.Key);
                        if (!string.IsNullOrEmpty(n)) data.Store[n] = skv.Value;
                    }
                }
                else if (key.StartsWith("persistent.", StringComparison.Ordinal))
                {
                    data.Persistent[key.Substring(11)] = kv.Value;
                }
            }
        }

        private static void HarvestPersistent(object value, RpySaveData data)
        {
            if (value is Dictionary<object, object> d)
            {
                foreach (KeyValuePair<object, object> kv in d)
                {
                    string n = KeyString(kv.Key);
                    if (!string.IsNullOrEmpty(n)) data.Persistent[n] = kv.Value;
                }
            }
            else if (value is RpyStub stub)
            {
                foreach (KeyValuePair<object, object> kv in stub.State)
                {
                    string n = KeyString(kv.Key);
                    if (!string.IsNullOrEmpty(n)) data.Persistent[n] = kv.Value;
                }
            }
        }

        private static string KeyString(object key)
        {
            if (key == null) return null;
            if (key is string s) return s;
            if (key is object[] arr)
            {
                string[] parts = new string[arr.Length];
                for (int i = 0; i < arr.Length; i++) parts[i] = Convert.ToString(arr[i]);
                return string.Join(".", parts);
            }
            return key.ToString();
        }
    }
}
