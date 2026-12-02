using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace L4D2ModManager.Core
{
    /// <summary>恢复页里的一条：删除时收进 backup\mod_removed_时间\ 的 vpk 与同名预览图。</summary>
    public sealed class DeletedMod
    {
        public string Name { get; set; } = "";
        public string FileName { get; set; } = "";
        public bool IsWorkshop { get; set; }
        public DateTime DeletedTime { get; set; }
        public long SizeBytes { get; set; }
        public string BatchDir { get; set; }
        public List<string> Files { get; } = new List<string>();   // 相对 addons 的路径

        public string Group => IsWorkshop ? "创意工坊" : "本地 addons";
        public string SizeText => ModItem.FormatSize(SizeBytes);
        public string DeletedText => DeletedTime <= DateTime.MinValue.AddDays(1)
            ? "时间未知"
            : DeletedTime.ToString("yyyy-MM-dd HH:mm");
    }

    /// <summary>
    /// 误删恢复：只碰 backup\mod_removed_*，不会去动插件备份或其他文件。
    /// </summary>
    public static class RecoveryService
    {
        private static readonly string[] PreviewExts = { ".jpg", ".jpeg", ".png", ".gif" };

        public static List<DeletedMod> Scan()
        {
            var list = new List<DeletedMod>();
            string root = AppPaths.BackupDir;
            if (!Directory.Exists(root)) return list;

            foreach (string batch in Directory.GetDirectories(root, "mod_removed_*"))
            {
                DateTime time = ParseTime(Path.GetFileName(batch));
                IEnumerable<string> vpks;
                try { vpks = Directory.GetFiles(batch, "*.vpk", SearchOption.AllDirectories); }
                catch { continue; }

                foreach (string vpk in vpks)
                {
                    string rel;
                    try { rel = Path.GetRelativePath(batch, vpk); }
                    catch { continue; }

                    string relDir = Path.GetDirectoryName(rel) ?? "";
                    string stem = Path.GetFileNameWithoutExtension(vpk);
                    var item = new DeletedMod
                    {
                        Name = stem,
                        FileName = Path.GetFileName(vpk),
                        IsWorkshop = relDir.StartsWith("workshop", StringComparison.OrdinalIgnoreCase),
                        DeletedTime = time,
                        BatchDir = batch
                    };
                    item.Files.Add(rel);

                    foreach (string ext in PreviewExts)
                    {
                        string imgRel = Path.Combine(relDir, stem + ext);
                        if (File.Exists(Path.Combine(batch, imgRel))) item.Files.Add(imgRel);
                    }

                    foreach (string f in item.Files)
                    {
                        try { item.SizeBytes += new FileInfo(Path.Combine(batch, f)).Length; }
                        catch { }
                    }

                    list.Add(item);
                }
            }

            return list.OrderByDescending(x => x.DeletedTime)
                       .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                       .ToList();
        }

        /// <summary>恢复一组文件到 addons；同名 vpk 已存在时改名成「名字 (恢复 2)」。返回错误，成功为 null。</summary>
        public static string Restore(DeletedMod item, string addonsDir)
        {
            if (item == null) return "没有选中项目";
            if (!Directory.Exists(item.BatchDir)) return "备份目录已经不在了";
            if (!Directory.Exists(addonsDir)) return "addons 目录不存在";

            string vpkRel = item.Files.FirstOrDefault(f => f.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase));
            if (vpkRel == null) return "备份里没有 vpk 文件";

            string relDir = Path.GetDirectoryName(vpkRel) ?? "";
            string stem = Path.GetFileNameWithoutExtension(vpkRel);
            string targetDir = Path.Combine(addonsDir, relDir);
            Directory.CreateDirectory(targetDir);

            string finalStem = stem;
            int n = 2;
            while (File.Exists(Path.Combine(targetDir, finalStem + ".vpk")))
                finalStem = stem + " (恢复 " + n++ + ")";

            try
            {
                foreach (string rel in item.Files)
                {
                    string src = Path.Combine(item.BatchDir, rel);
                    if (!File.Exists(src)) continue;

                    string ext = Path.GetExtension(rel);
                    string name = finalStem + ext;
                    File.Move(src, Path.Combine(targetDir, name));
                }

                RemoveIfEmpty(item.BatchDir);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>永久删除这一条（vpk 与预览图），无法恢复。</summary>
        public static string Delete(DeletedMod item)
        {
            if (item == null) return "没有选中项目";
            try
            {
                foreach (string rel in item.Files)
                {
                    string path = Path.Combine(item.BatchDir, rel);
                    if (File.Exists(path)) File.Delete(path);
                }
                RemoveIfEmpty(item.BatchDir);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>清空恢复页：删掉所有 mod_removed_* 备份目录，返回删除的条数。</summary>
        public static int DeleteAll()
        {
            string root = AppPaths.BackupDir;
            if (!Directory.Exists(root)) return 0;

            int count = 0;
            foreach (string dir in Directory.GetDirectories(root, "mod_removed_*"))
            {
                try
                {
                    Directory.Delete(dir, true);
                    count++;
                }
                catch { }
            }
            return count;
        }

        private static DateTime ParseTime(string folder)
        {
            const string prefix = "mod_removed_";
            string name = folder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? folder.Substring(prefix.Length)
                : folder;
            return DateTime.TryParseExact(name, "yyyyMMdd_HHmmss", null,
                System.Globalization.DateTimeStyles.None, out var t)
                ? t
                : DateTime.MinValue;
        }

        private static void RemoveIfEmpty(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string sub in Directory.GetDirectories(dir)) RemoveIfEmpty(sub);
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, false);
            }
            catch { }
        }
    }
}
