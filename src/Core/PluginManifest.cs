using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace L4D2ModManager.Core
{
    /// <summary>一个插件包的安装记录：包名 + 装进 left4dead2 的相对路径。</summary>
    public sealed class PluginPackRecord
    {
        public string Name { get; set; }
        public string InstalledAt { get; set; }
        public List<string> Files { get; set; } = new List<string>();

        public DateTime InstalledTime =>
            DateTime.TryParse(InstalledAt, out var t) ? t : DateTime.MinValue;

        public string InstalledText =>
            InstalledTime == DateTime.MinValue ? "" : InstalledTime.ToString("yyyy-MM-dd HH:mm");
    }

    public sealed class PluginRemoveResult
    {
        public int Moved { get; set; }
        public int Shared { get; set; }      // 被其他包共用，保留
        public int Missing { get; set; }     // 已经被手动删掉
        public string BackupDir { get; set; }
    }

    /// <summary>
    /// 记录导入过的插件包，用来在来源页按「包名为主、插件为副」分组，也用来整包移除。
    /// 存放在 &lt;游戏目录&gt;\L4D2 Mod Manager\plugin-packs.json。
    /// </summary>
    public static class PluginManifest
    {
        public static string FilePath => Path.Combine(AppPaths.DataDir, "plugin-packs.json");

        public static List<PluginPackRecord> Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<PluginPackRecord>();
                return JsonSerializer.Deserialize<List<PluginPackRecord>>(File.ReadAllText(FilePath))
                       ?? new List<PluginPackRecord>();
            }
            catch
            {
                return new List<PluginPackRecord>();
            }
        }

        public static void Save(List<PluginPackRecord> records)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.WriteAllText(FilePath,
                    JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // 记录失败不影响插件本身，最多是分组退化成「未归类」
            }
        }

        /// <summary>导入完成后登记；同名包视为重装，覆盖旧记录。</summary>
        public static void Record(string packName, IEnumerable<string> filesRelativeToLeft4Dead2)
        {
            if (string.IsNullOrWhiteSpace(packName)) return;

            var records = Load();
            records.RemoveAll(r => string.Equals(r.Name, packName, StringComparison.OrdinalIgnoreCase));

            var rec = new PluginPackRecord
            {
                Name = packName,
                InstalledAt = DateTime.Now.ToString("o"),
                Files = filesRelativeToLeft4Dead2
                    .Where(f => !string.IsNullOrWhiteSpace(f))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
            if (rec.Files.Count == 0) return;

            records.Add(rec);
            Save(records);
        }

        /// <summary>smx 文件名 → 包名，用于给扫描到的插件找归属。</summary>
        public static Dictionary<string, string> BuildPluginIndex(List<PluginPackRecord> records)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rec in records)
            {
                foreach (var f in rec.Files)
                {
                    if (!f.EndsWith(".smx", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileName(f);
                    if (!map.ContainsKey(name)) map[name] = rec.Name;
                }
            }
            return map;
        }

        /// <summary>
        /// 整包移除：把该包导入的文件移到 backup\plugin_removed_时间\包名\，可手动恢复。
        /// 若某个文件同时被别的包记录引用，则保留不动，避免拆掉还在用的包。
        /// </summary>
        public static PluginRemoveResult Remove(PluginPackRecord record, string gamePath)
        {
            if (record == null) throw new InvalidOperationException("没有选择要移除的包");
            if (string.IsNullOrWhiteSpace(gamePath)) throw new InvalidOperationException("没有游戏目录");

            var records = Load();
            var target = records.FirstOrDefault(r =>
                string.Equals(r.Name, record.Name, StringComparison.OrdinalIgnoreCase)) ?? record;

            var shared = records
                .Where(r => !ReferenceEquals(r, target) &&
                            !string.Equals(r.Name, target.Name, StringComparison.OrdinalIgnoreCase))
                .SelectMany(r => r.Files)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            string l4d2 = Path.Combine(gamePath, "left4dead2");
            string backupDir = Path.Combine(AppPaths.BackupDir,
                "plugin_removed_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), SafeName(target.Name));

            var result = new PluginRemoveResult { BackupDir = backupDir };
            var touchedDirs = new List<string>();

            foreach (var rel in target.Files)
            {
                if (shared.Contains(rel)) { result.Shared++; continue; }

                string full = Resolve(l4d2, rel);
                if (full == null) { result.Missing++; continue; }

                try
                {
                    string dest = Path.Combine(backupDir, Path.GetRelativePath(l4d2, full));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest) ?? backupDir);
                    File.Move(full, dest, true);
                    result.Moved++;
                    touchedDirs.Add(Path.GetDirectoryName(full));
                }
                catch
                {
                    // 被游戏占用之类的，跳过
                }
            }

            RemoveEmptyDirs(touchedDirs, l4d2);

            records.RemoveAll(r => string.Equals(r.Name, target.Name, StringComparison.OrdinalIgnoreCase));
            Save(records);

            if (result.Moved == 0) result.BackupDir = null;
            return result;
        }

        /// <summary>单条移除一个插件（不管它属于哪个包），先移到 backup，再清掉记录里的同名 smx。</summary>
        public static string RemovePlugin(string gamePath, string fileName)
        {
            if (string.IsNullOrWhiteSpace(gamePath) || string.IsNullOrWhiteSpace(fileName)) return null;

            string plugins = Path.Combine(gamePath, "left4dead2", "addons", "sourcemod", "plugins");
            string full = Path.Combine(plugins, fileName);
            if (!File.Exists(full)) full = Path.Combine(plugins, "disabled", fileName);
            if (!File.Exists(full)) return null;

            string backup = Path.Combine(AppPaths.BackupDir,
                "plugin_removed_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), "single");
            Directory.CreateDirectory(backup);
            string dest = Path.Combine(backup, fileName);
            File.Move(full, dest, true);

            var records = Load();
            bool changed = false;
            foreach (var rec in records)
            {
                changed |= rec.Files.RemoveAll(f =>
                    f.EndsWith(".smx", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(f), fileName, StringComparison.OrdinalIgnoreCase)) > 0;
            }
            if (changed) Save(records);

            return dest;
        }

        /// <summary>批量移除没有安装记录的插件（旧版本导入或手动放入的）。</summary>
        public static PluginRemoveResult RemovePlugins(string gamePath, IEnumerable<string> fileNames)
        {
            var list = fileNames?
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<string>();
            var result = new PluginRemoveResult();
            if (list.Count == 0 || string.IsNullOrWhiteSpace(gamePath)) return result;

            string plugins = Path.Combine(gamePath, "left4dead2", "addons", "sourcemod", "plugins");
            string backup = Path.Combine(AppPaths.BackupDir,
                "plugin_removed_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), PluginItem.UnpackedName);

            foreach (var fileName in list)
            {
                string full = Path.Combine(plugins, fileName);
                if (!File.Exists(full)) full = Path.Combine(plugins, "disabled", fileName);
                if (!File.Exists(full)) { result.Missing++; continue; }

                try
                {
                    Directory.CreateDirectory(backup);
                    File.Move(full, Path.Combine(backup, fileName), true);
                    result.Moved++;
                }
                catch
                {
                    // 被游戏占用，跳过
                }
            }

            var records = Load();
            bool changed = false;
            foreach (var rec in records)
            {
                changed |= rec.Files.RemoveAll(f =>
                    f.EndsWith(".smx", StringComparison.OrdinalIgnoreCase) &&
                    list.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)) > 0;
            }
            if (changed) Save(records);

            result.BackupDir = result.Moved > 0 ? backup : null;
            return result;
        }

        /// <summary>文件可能在 plugins 或 plugins\disabled，按实际存在的位置定位。</summary>
        private static string Resolve(string left4dead2, string rel)
        {
            string direct = Path.Combine(left4dead2, rel);
            if (File.Exists(direct)) return direct;

            string dir = Path.GetDirectoryName(direct);
            string alt = Path.Combine(dir ?? left4dead2, "disabled", Path.GetFileName(direct));
            return File.Exists(alt) ? alt : null;
        }

        /// <summary>只清理这次删空的目录，向上到 left4dead2 为止，不碰别的文件夹。</summary>
        private static void RemoveEmptyDirs(IEnumerable<string> dirs, string stopAt)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var start in dirs.Where(d => !string.IsNullOrEmpty(d)).OrderByDescending(d => d.Length))
            {
                string dir = start;
                while (!string.IsNullOrEmpty(dir) &&
                       dir.Length > stopAt.Length &&
                       dir.StartsWith(stopAt, StringComparison.OrdinalIgnoreCase) &&
                       seen.Add(dir))
                {
                    try
                    {
                        if (Directory.EnumerateFileSystemEntries(dir).Any()) break;
                        Directory.Delete(dir);
                    }
                    catch { break; }
                    dir = Path.GetDirectoryName(dir);
                }
            }
        }

        internal static string SafeName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Replace('\\', '_').Replace('/', '_');
        }
    }
}
