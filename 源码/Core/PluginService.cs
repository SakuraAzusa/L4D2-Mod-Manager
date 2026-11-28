using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace L4D2ModManager.Core
{
    public sealed class PluginItem : INotifyPropertyChanged
    {
        private bool _enabled;

        public string Name { get; set; }
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public long SizeBytes { get; set; }
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
            }
        }

        public string SizeText => ModItem.FormatSize(SizeBytes);
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class PluginScan
    {
        public bool SourceModInstalled { get; set; }
        public bool MetaModInstalled { get; set; }
        public string PluginsDir { get; set; }
        public List<PluginItem> Plugins { get; } = new List<PluginItem>();
        public int Enabled => Plugins.Count(p => p.Enabled);
        public int Disabled => Plugins.Count - Enabled;
    }

    public sealed class PluginImportResult
    {
        public int Files { get; set; }
        public int Packs { get; set; }
        public int Backups { get; set; }
        public string BackupDir { get; set; }
    }

    public sealed class ArchivePasswordException : Exception
    {
        public ArchivePasswordException(string message) : base(message) { }
    }

    /// <summary>SourceMod 插件的读取、启停（plugins ↔ plugins/disabled）与插件包导入。</summary>
    public static class PluginService
    {
        public static string AddonsDir(string gamePath) => Path.Combine(gamePath, "left4dead2", "addons");
        public static string PluginsDir(string gamePath) => Path.Combine(AddonsDir(gamePath), "sourcemod", "plugins");
        public static string DisabledDir(string gamePath) => Path.Combine(PluginsDir(gamePath), "disabled");

        public static PluginScan Scan(string gamePath)
        {
            var scan = new PluginScan { PluginsDir = PluginsDir(gamePath) };
            if (string.IsNullOrWhiteSpace(gamePath)) return scan;

            string addons = AddonsDir(gamePath);
            scan.SourceModInstalled = Directory.Exists(Path.Combine(addons, "sourcemod"));
            scan.MetaModInstalled = Directory.Exists(Path.Combine(addons, "metamod")) ||
                                    File.Exists(Path.Combine(addons, "metamod.vdf"));

            foreach (var f in ReadDir(scan.PluginsDir))
                scan.Plugins.Add(Make(f, true));
            foreach (var f in ReadDir(DisabledDir(gamePath)))
                scan.Plugins.Add(Make(f, false));

            return scan;
        }

        private static IEnumerable<string> ReadDir(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return Array.Empty<string>();
                return Directory.GetFiles(dir, "*.smx", SearchOption.TopDirectoryOnly);
            }
            catch { return Array.Empty<string>(); }
        }

        private static PluginItem Make(string path, bool enabled)
        {
            long size = 0;
            try { size = new FileInfo(path).Length; } catch { }
            return new PluginItem
            {
                Name = Path.GetFileNameWithoutExtension(path),
                FileName = Path.GetFileName(path),
                FullPath = path,
                SizeBytes = size,
                Enabled = enabled
            };
        }

        /// <summary>切换插件：启用时从 disabled 移回 plugins，禁用时移进 disabled。</summary>
        public static void SetEnabled(string gamePath, PluginItem plugin, bool enabled)
        {
            string plugins = PluginsDir(gamePath);
            string disabled = DisabledDir(gamePath);
            Directory.CreateDirectory(plugins);
            Directory.CreateDirectory(disabled);

            string target = Path.Combine(enabled ? plugins : disabled, plugin.FileName);
            if (string.Equals(plugin.FullPath, target, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(target))
                target = Path.Combine(Path.GetDirectoryName(target) ?? plugins,
                    Path.GetFileNameWithoutExtension(plugin.FileName) + "_" +
                    DateTime.Now.ToString("HHmmss") + ".smx");

            File.Move(plugin.FullPath, target);
            plugin.FullPath = target;
            plugin.Enabled = enabled;
        }

        public static string Find7z()
        {
            var candidates = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
                Path.Combine(AppContext.BaseDirectory, "7z.exe"),
                Path.Combine(AppContext.BaseDirectory, "tools", "7z.exe")
            };

            try
            {
                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    candidates.Add(Path.Combine(dir.Trim(), "7z.exe"));
                }
            }
            catch { }

            return candidates.FirstOrDefault(File.Exists);
        }

        /// <summary>
        /// 导入插件包：解压后把里面所有 left4dead2 目录合并进游戏目录。
        /// 覆盖前会把原文件备份到 %APPDATA%\L4D2ModManager\backup\。
        /// </summary>
        public static PluginImportResult Import(string archive, string gamePath, string password,
            Action<string> log = null)
        {
            if (!File.Exists(archive)) throw new FileNotFoundException("找不到压缩包", archive);
            if (string.IsNullOrWhiteSpace(gamePath)) throw new InvalidOperationException("没有游戏目录");

            string temp = Path.Combine(Path.GetTempPath(), "l4d2mm_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string ext = Path.GetExtension(archive).ToLowerInvariant();
                if (ext == ".7z")
                {
                    string sevenZip = Find7z() ?? throw new InvalidOperationException(
                        "没有找到 7z.exe。请安装 7-Zip，或把压缩包解压后导入文件夹。");
                    Extract7z(sevenZip, archive, temp, password, log);
                }
                else if (ext == ".zip")
                {
                    log?.Invoke("正在解压 zip…");
                    try
                    {
                        ZipFile.ExtractToDirectory(archive, temp);
                    }
                    catch (InvalidDataException)
                    {
                        throw new ArchivePasswordException("这个 zip 有密码或格式不受支持，请解压后重新打包，或改用 7z。");
                    }
                }
                else
                {
                    throw new InvalidOperationException("只支持 .7z 和 .zip");
                }

                var roots = new List<string>();
                try
                {
                    roots.AddRange(Directory.GetDirectories(temp, "left4dead2", SearchOption.AllDirectories));
                }
                catch { }
                if (roots.Count == 0 && Directory.Exists(Path.Combine(temp, "addons")))
                    roots.Add(temp);

                if (roots.Count == 0)
                    throw new InvalidOperationException("压缩包里没有找到 left4dead2 目录，无法判断要装到哪里。");

                string gameL4d2 = Path.Combine(gamePath, "left4dead2");
                string backupDir = Path.Combine(
                    AppPaths.BackupDir, "plugin_import_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                var result = new PluginImportResult { Packs = roots.Count, BackupDir = backupDir };

                foreach (var root in roots)
                {
                    log?.Invoke("正在写入：" + root.Substring(temp.Length).TrimStart('\\'));
                    CopyTree(root, gameL4d2, backupDir, result);
                }

                if (result.Backups == 0) result.BackupDir = null;
                return result;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static void Extract7z(string exe, string archive, string dest, string password, Action<string> log)
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("x");
            psi.ArgumentList.Add(archive);
            psi.ArgumentList.Add("-o" + dest);
            psi.ArgumentList.Add("-y");
            psi.ArgumentList.Add("-p" + (password ?? ""));

            log?.Invoke("正在解压 7z…");
            using var p = Process.Start(psi);
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit();

            if (p.ExitCode != 0)
            {
                bool pwd = output.IndexOf("Wrong password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           output.IndexOf("Can not open encrypted archive", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           output.IndexOf("Data Error in encrypted file", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pwd) throw new ArchivePasswordException("压缩包密码不对，或需要密码。");
                throw new InvalidOperationException("7z 解压失败（退出码 " + p.ExitCode + "）：\n" +
                                                    Tail(output, 400));
            }
        }

        private static string Tail(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(s.Length - n);
        }

        private static void CopyTree(string src, string dst, string backupDir, PluginImportResult result)
        {
            foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(src, file);
                string target = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? dst);

                if (File.Exists(target))
                {
                    try
                    {
                        string bak = Path.Combine(backupDir, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(bak) ?? backupDir);
                        File.Copy(target, bak, true);
                        result.Backups++;
                    }
                    catch { }
                }

                File.Copy(file, target, true);
                result.Files++;
            }
        }
    }
}
