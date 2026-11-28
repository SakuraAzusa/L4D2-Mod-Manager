using System;
using System.Collections.Generic;
using System.IO;

namespace L4D2ModManager.Core
{
    public sealed class ModRemoveResult
    {
        public string BackupDir { get; set; }
        public List<string> Moved { get; } = new List<string>();
    }

    /// <summary>
    /// 删除 mod：不直接销毁文件，而是移到管理器的 backup\mod_removed_时间\ 下，随时能搬回去。
    /// </summary>
    public static class ModFileService
    {
        private static readonly string[] PreviewExts = { ".jpg", ".jpeg", ".png", ".gif" };

        public static ModRemoveResult Remove(string gamePath, ModItem mod)
        {
            if (string.IsNullOrWhiteSpace(gamePath)) throw new InvalidOperationException("没有游戏目录");
            if (mod == null) throw new InvalidOperationException("没有选择 mod");

            string addons = Path.Combine(gamePath, "left4dead2", "addons");
            string backupDir = Path.Combine(AppPaths.BackupDir,
                "mod_removed_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            var result = new ModRemoveResult { BackupDir = backupDir };

            var files = new List<string>();
            if (File.Exists(mod.FullPath)) files.Add(mod.FullPath);

            // 工坊目录里的同名预览图（<id>.jpg）一起收走，避免列表里留下无主图片
            string dir = Path.GetDirectoryName(mod.FullPath);
            string stem = Path.GetFileNameWithoutExtension(mod.FullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                foreach (var ext in PreviewExts)
                {
                    string img = Path.Combine(dir, stem + ext);
                    if (File.Exists(img)) files.Add(img);
                }
            }

            foreach (var file in files)
            {
                string rel = file.StartsWith(addons, StringComparison.OrdinalIgnoreCase)
                    ? Path.GetRelativePath(addons, file)
                    : Path.GetFileName(file);
                string dest = Path.Combine(backupDir, rel);

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest) ?? backupDir);
                    File.Move(file, dest, true);
                    result.Moved.Add(rel);
                }
                catch
                {
                    // 文件被游戏占用，保留原样
                }
            }

            if (result.Moved.Count == 0) result.BackupDir = null;
            return result;
        }
    }
}
