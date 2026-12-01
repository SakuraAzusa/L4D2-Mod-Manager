using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace L4D2ModManager.Core
{
    /// <summary>一次 VPK 导入的结果，给界面报数用。</summary>
    public sealed class ModImportResult
    {
        public List<string> Added { get; } = new List<string>();      // 复制后的文件名
        public List<string> Duplicated { get; } = new List<string>(); // 同名同大小，已存在，跳过
        public List<string> Invalid { get; } = new List<string>();    // 不是 VPK
        public List<string> Failed { get; } = new List<string>();     // 复制失败（值是原因）

        public int Total => Added.Count + Duplicated.Count + Invalid.Count + Failed.Count;
    }

    /// <summary>
    /// 把用户拖进来的 VPK 放进 left4dead2\addons。
    /// 只复制、不覆盖：同名同大小视为已有，同名不同大小自动改名为「名字 (2).vpk」。
    /// </summary>
    public static class ModImportService
    {
        private const uint VpkSignature = 0x55AA1234;

        public static ModImportResult Import(IEnumerable<string> paths, string addonsDir)
        {
            var result = new ModImportResult();
            if (string.IsNullOrWhiteSpace(addonsDir))
                throw new InvalidOperationException("还没有拿到 addons 目录。");

            Directory.CreateDirectory(addonsDir);

            foreach (var file in CollectVpkFiles(paths))
            {
                if (!LooksLikeVpk(file))
                {
                    result.Invalid.Add(Path.GetFileName(file));
                    continue;
                }

                try
                {
                    string dest = CopyWithoutOverwrite(file, addonsDir);
                    if (dest == null) result.Duplicated.Add(Path.GetFileName(file));
                    else result.Added.Add(Path.GetFileName(dest));
                }
                catch (Exception ex)
                {
                    result.Failed.Add(Path.GetFileName(file) + "：" + ex.Message);
                }
            }

            return result;
        }

        /// <summary>文件与文件夹混着丢进来都能处理：文件夹只取它自己这一层的 vpk。</summary>
        public static List<string> CollectVpkFiles(IEnumerable<string> paths)
        {
            var list = new List<string>();
            if (paths == null) return list;

            foreach (var path in paths)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        if (IsVpkName(path)) list.Add(path);
                        continue;
                    }

                    if (!Directory.Exists(path)) continue;
                    list.AddRange(Directory.GetFiles(path, "*.vpk", SearchOption.TopDirectoryOnly));

                    // 也认「解压出来带 addons 子目录」的包
                    string nested = Path.Combine(path, "addons");
                    if (Directory.Exists(nested))
                        list.AddRange(Directory.GetFiles(nested, "*.vpk", SearchOption.TopDirectoryOnly));
                }
                catch { }
            }

            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool IsVpkName(string path) =>
            string.Equals(Path.GetExtension(path), ".vpk", StringComparison.OrdinalIgnoreCase);

        /// <summary>读文件头 4 字节判断是不是 VPK（签名 0x55AA1234）。</summary>
        public static bool LooksLikeVpk(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                Span<byte> head = stackalloc byte[4];
                return fs.Read(head) == 4 && BitConverter.ToUInt32(head) == VpkSignature;
            }
            catch { return false; }
        }

        /// <summary>返回落地的文件名；已经有同样大小的同名文件时返回 null。</summary>
        private static string CopyWithoutOverwrite(string source, string addonsDir)
        {
            string name = Path.GetFileName(source);
            string dest = Path.Combine(addonsDir, name);
            long size = new FileInfo(source).Length;

            if (File.Exists(dest))
            {
                if (new FileInfo(dest).Length == size) return null;

                string stem = Path.GetFileNameWithoutExtension(name);
                for (int i = 2; i < 1000; i++)
                {
                    dest = Path.Combine(addonsDir, $"{stem} ({i}).vpk");
                    if (!File.Exists(dest)) break;
                }
            }

            File.Copy(source, dest, false);

            // 复制会带上源文件的修改时间；加入时间用创建时间，这里确保它是“刚刚”
            try { File.SetCreationTime(dest, DateTime.Now); } catch { }

            return dest;
        }
    }
}
