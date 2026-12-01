using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace L4D2ModManager.Core
{
    /// <summary>VPK 目录树中的一个条目。</summary>
    public sealed class VpkEntry
    {
        public string Path;          // e.g. materials/vgui/hud/x.vtf
        public string Extension;     // 不含点
        public ushort PreloadBytes;
        public ushort ArchiveIndex;
        public uint Offset;
        public uint Length;          // 归档段长度（不含 preload）
        public byte[] Preload;
    }

    /// <summary>
    /// 轻量 VPK 读取器。支持 v1/v2，兼容 Valve 标准嵌套树和部分工具产出的扁平树。
    /// 支持数据区在同一个 vpk 内（archiveIndex=0x7fff）以及分卷 _000/_001。
    /// </summary>
    public sealed class VpkReader : IDisposable
    {
        public string FilePath { get; }
        public int Version { get; private set; }
        public long HeaderSize { get; private set; }
        public long TreeSize { get; private set; }
        public List<VpkEntry> Entries { get; } = new List<VpkEntry>();

        private FileStream _stream;
        private readonly object _lock = new object();

        private VpkReader(string path) { FilePath = path; }

        public static VpkReader Open(string path)
        {
            var r = new VpkReader(path);
            r._stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                var br = new BinaryReader(r._stream, Encoding.ASCII, true);
                uint sig = br.ReadUInt32();
                if (sig != 0x55AA1234) throw new InvalidDataException("不是 VPK 文件");

                int version = (int)br.ReadUInt32();
                uint treeSize = br.ReadUInt32();
                if (version >= 2)
                {
                    br.ReadUInt32(); // fileDataSectionSize
                    br.ReadUInt32(); // archiveMD5SectionSize
                    br.ReadUInt32(); // archiveMD5SectionOffset
                    br.ReadUInt32(); // otherMD5SectionSize
                    br.ReadUInt32(); // otherMD5SectionOffset
                }
                long headerSize = version >= 2 ? 28 : 12;

                r._stream.Position = headerSize;
                var tree = new byte[treeSize];
                int read = 0;
                while (read < tree.Length)
                {
                    int n = r._stream.Read(tree, read, tree.Length - read);
                    if (n <= 0) break;
                    read += n;
                }

                var nested = TryParseNested(tree);
                var flat = TryParseFlat(tree);

                r.Version = version;
                r.HeaderSize = headerSize;
                r.TreeSize = treeSize;

                // 选择可信度更高的解析结果
                var chosen = Pick(nested, flat);
                if (chosen == null) throw new InvalidDataException("VPK 目录树解析失败");
                r.Entries.AddRange(chosen);
                return r;
            }
            catch
            {
                r.Dispose();
                throw;
            }
        }

        private static List<VpkEntry> Pick(List<VpkEntry> nested, List<VpkEntry> flat)
        {
            int Score(List<VpkEntry> list)
            {
                if (list == null || list.Count == 0) return -1;
                int s = 0;
                foreach (var e in list)
                {
                    if (!string.IsNullOrEmpty(e.Path) && !string.IsNullOrEmpty(e.Extension)) s++;
                    if (e.Path.Contains('\\')) s--;
                }
                return s;
            }
            var a = Score(nested);
            var b = Score(flat);
            if (a < 0 && b < 0) return null;
            return a >= b ? nested : flat;
        }

        // Valve 标准嵌套树: ext\0 ( path\0 ( name\0 ENTRY ) \0 ) \0
        private static List<VpkEntry> TryParseNested(byte[] tree)
        {
            try
            {
                var list = new List<VpkEntry>();
                int pos = 0;

                string ReadString()
                {
                    int end = Array.IndexOf(tree, (byte)0, pos);
                    if (end < 0) throw new InvalidDataException("字符串未终止");
                    string s = Encoding.UTF8.GetString(tree, pos, end - pos);
                    pos = end + 1;
                    return s;
                }

                while (pos < tree.Length)
                {
                    if (tree[pos] == 0) { pos++; break; }
                    string ext = ReadString();
                    if (string.IsNullOrEmpty(ext)) break;

                    while (pos < tree.Length && tree[pos] != 0)
                    {
                        string path = ReadString();
                        while (pos < tree.Length && tree[pos] != 0)
                        {
                            string name = ReadString();
                            var e = ReadEntry(tree, ref pos);
                            if (e == null) throw new InvalidDataException("条目越界");
                            e.Path = Compose(path, name, ext);
                            e.Extension = ext;
                            list.Add(e);
                        }
                        if (pos < tree.Length && tree[pos] == 0) pos++;
                    }
                    if (pos < tree.Length && tree[pos] == 0) pos++;
                }

                // 校验：剩余字节必须全为 0
                for (int i = pos; i < tree.Length; i++) if (tree[i] != 0) return null;
                return list.Count > 0 ? list : null;
            }
            catch { return null; }
        }

        // 扁平树: 连续记录，省略与上一条相同的 ext / path
        private static List<VpkEntry> TryParseFlat(byte[] tree)
        {
            try
            {
                var list = new List<VpkEntry>();
                int pos = 0;

                string ReadString()
                {
                    int end = Array.IndexOf(tree, (byte)0, pos);
                    if (end < 0) throw new InvalidDataException("字符串未终止");
                    string s = Encoding.UTF8.GetString(tree, pos, end - pos);
                    pos = end + 1;
                    return s;
                }

                string PeekString()
                {
                    int save = pos;
                    string s = ReadString();
                    pos = save;
                    return s;
                }

                string ext = "", path = "";
                while (pos < tree.Length)
                {
                    if (tree[pos] == 0) { pos++; break; }
                    string t1 = ReadString();
                    if (string.IsNullOrEmpty(t1)) break;

                    string name;
                    if (t1.Contains('/'))
                    {
                        path = t1;
                        name = ReadString();
                    }
                    else
                    {
                        string t2 = PeekString();
                        if (!string.IsNullOrEmpty(t2) && t2.Contains('/'))
                        {
                            ext = t1;
                            path = ReadString();
                            name = ReadString();
                        }
                        else
                        {
                            name = t1;
                        }
                    }

                    var e = ReadEntry(tree, ref pos);
                    if (e == null) throw new InvalidDataException("条目越界");
                    e.Path = Compose(path, name, ext);
                    e.Extension = ext;
                    list.Add(e);
                }

                for (int i = pos; i < tree.Length; i++) if (tree[i] != 0) return null;
                return list.Count > 0 ? list : null;
            }
            catch { return null; }
        }

        /// <summary>VPK 里根目录的 path 写作单个空格。</summary>
        private static string Compose(string path, string name, string ext)
        {
            string p = (path == " " || path == null) ? "" : path;
            string file = string.IsNullOrEmpty(ext) ? name : name + "." + ext;
            return p.Length == 0 ? file : p + "/" + file;
        }

        private static VpkEntry ReadEntry(byte[] tree, ref int pos)
        {
            if (pos + 18 > tree.Length) return null;
            var e = new VpkEntry
            {
                PreloadBytes = BitConverter.ToUInt16(tree, pos + 4),
                ArchiveIndex = BitConverter.ToUInt16(tree, pos + 6),
                Offset = BitConverter.ToUInt32(tree, pos + 8),
                Length = BitConverter.ToUInt32(tree, pos + 12),
            };
            pos += 18;
            if (pos + e.PreloadBytes > tree.Length) return null;
            if (e.PreloadBytes > 0)
            {
                e.Preload = new byte[e.PreloadBytes];
                Array.Copy(tree, pos, e.Preload, 0, e.PreloadBytes);
                pos += e.PreloadBytes;
            }
            return e;
        }

        public bool TryGetEntry(string path, out VpkEntry entry)
        {
            entry = Entries.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            return entry != null;
        }

        public byte[] ReadAllBytes(VpkEntry e)
        {
            if (e == null) return null;
            int pre = Math.Min((int)e.PreloadBytes, e.Preload?.Length ?? 0);
            var buf = new byte[pre + (int)e.Length];
            if (pre > 0) Array.Copy(e.Preload, 0, buf, 0, pre);

            if (e.Length > 0)
            {
                lock (_lock)
                {
                    if (e.ArchiveIndex == 0x7fff)
                    {
                        _stream.Position = HeaderSize + TreeSize + e.Offset;
                        ReadFully(_stream, buf, pre, (int)e.Length);
                    }
                    else
                    {
                        string dir = System.IO.Path.GetDirectoryName(FilePath) ?? "";
                        string baseName = System.IO.Path.GetFileNameWithoutExtension(FilePath);
                        string arch = System.IO.Path.Combine(dir, baseName + "_" + e.ArchiveIndex.ToString("000") + ".vpk");
                        if (!File.Exists(arch)) throw new FileNotFoundException("缺少分卷", arch);
                        using (var fs = new FileStream(arch, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            long dataStart = DataSectionStart(fs);
                            fs.Position = dataStart + e.Offset;
                            ReadFully(fs, buf, pre, (int)e.Length);
                        }
                    }
                }
            }
            return buf;
        }

        private static long DataSectionStart(FileStream fs)
        {
            long save = fs.Position;
            try
            {
                var br = new BinaryReader(fs, Encoding.ASCII, true);
                fs.Position = 0;
                if (br.ReadUInt32() != 0x55AA1234) return 0;
                int v = (int)br.ReadUInt32();
                uint tree = br.ReadUInt32();
                return (v >= 2 ? 28 : 12) + tree;
            }
            finally { fs.Position = save; }
        }

        private static void ReadFully(Stream s, byte[] buf, int offset, int count)
        {
            int done = 0;
            while (done < count)
            {
                int n = s.Read(buf, offset + done, count - done);
                if (n <= 0) throw new EndOfStreamException("读取 VPK 数据失败");
                done += n;
            }
        }

        /// <summary>尝试读取文本文件（自动处理 addoninfo 等常见编码）。</summary>
        public string ReadTextFile(string path)
        {
            if (!TryGetEntry(path, out var e)) return null;
            var bytes = ReadAllBytes(e);
            if (bytes == null || bytes.Length == 0) return "";
            return TextUtil.Decode(bytes);
        }

        public void Dispose()
        {
            _stream?.Dispose();
            _stream = null;
        }
    }

    public static class TextUtil
    {
        /// <summary>UTF-8 → GBK → Latin1 依次尝试。</summary>
        public static string Decode(byte[] data)
        {
            if (data == null) return null;
            // BOM
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
                return Encoding.UTF8.GetString(data, 3, data.Length - 3);
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
                return Encoding.Unicode.GetString(data, 2, data.Length - 2);
            if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);

            // 大量 0 字节 → UTF-16LE（无 BOM）
            int zeros = 0, sample = Math.Min(data.Length, 400);
            for (int i = 1; i < sample; i += 2) if (data[i] == 0) zeros++;
            if (sample > 20 && zeros > sample / 4) return Encoding.Unicode.GetString(data);

            try { return new UTF8Encoding(false, true).GetString(data); }
            catch
            {
                try { return Encoding.GetEncoding(936).GetString(data); }
                catch { return Encoding.Latin1.GetString(data); }
            }
        }

        public static Encoding DetectEncoding(byte[] data, out bool hadBom)
        {
            hadBom = false;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) { hadBom = true; return new UTF8Encoding(false); }
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) { hadBom = true; return Encoding.Unicode; }
            try { new UTF8Encoding(false, true).GetString(data); return new UTF8Encoding(false); }
            catch
            {
                try
                {
                    var gbk = Encoding.GetEncoding(936);
                    gbk.GetString(data);
                    return gbk;
                }
                catch { return Encoding.Latin1; }
            }
        }
    }
}
