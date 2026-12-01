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

        /// <summary>来自哪个导入包；找不到记录时为「未归类」。</summary>
        public string PackName { get; set; } = UnpackedName;
        public int PackOrder { get; set; } = 999;
        public string PackInstalledText { get; set; } = "";

        public const string UnpackedName = "未归类";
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

    /// <summary>插件包里的一个可独立安装的单元（一个含 left4dead2 的目录，或 JSGME 的 JS-MODS 子包）。</summary>
    public sealed class PluginPack
    {
        public string Name { get; set; }
        public string SourceDir { get; set; }   // 内容直接对应游戏的 left4dead2
        public int Files { get; set; }
        public int Plugins { get; set; }        // .smx 数量
        public bool IsBase { get; set; }        // 含 sourcemod / metamod 平台
        public bool Selected { get; set; }

        public string Detail =>
            (IsBase ? "插件平台" : Plugins > 0 ? "插件包" : "资源包") +
            " · " + Files + " 个文件" +
            (Plugins > 0 && !IsBase ? "（" + Plugins + " 个 smx）" : "");
    }

    /// <summary>打开后的插件包集合：可能是压缩包解出来的临时目录，也可能是用户直接选的文件夹。</summary>
    public sealed class PluginPackSet : IDisposable
    {
        public string RootPath { get; set; }
        public bool Temporary { get; set; }
        /// <summary>压缩包名或文件夹名，包内容直接在根目录时拿来当显示名。</summary>
        public string DisplayName { get; set; }
        public List<PluginPack> Packs { get; } = new List<PluginPack>();

        public void Dispose()
        {
            if (!Temporary || string.IsNullOrEmpty(RootPath)) return;
            try { Directory.Delete(RootPath, true); } catch { }
        }
    }

    public sealed class ArchivePasswordException : Exception
    {
        public ArchivePasswordException(string message) : base(message) { }
    }

    public sealed class NoPluginPackException : Exception
    {
        public NoPluginPackException(string message) : base(message) { }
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
        /// 打开插件包：可以是 7z / zip，也可以是已经解压好的文件夹。
        /// 压缩包会解到临时目录，调用方用完要 Dispose。
        /// 加密包在没给密码或密码不对时抛 <see cref="ArchivePasswordException"/>，由界面弹窗重试。
        /// </summary>
        public static PluginPackSet Open(string path, string password, Action<string> log = null)
        {
            if (Directory.Exists(path))
            {
                var set = new PluginPackSet
                {
                    RootPath = path,
                    Temporary = false,
                    DisplayName = new DirectoryInfo(path).Name
                };
                FillPacks(set);
                return set;
            }

            if (!File.Exists(path)) throw new FileNotFoundException("找不到插件包", path);

            string temp = Path.Combine(Path.GetTempPath(), "l4d2mm_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string pwd = string.IsNullOrEmpty(password) ? null : password;

                if (ext != ".7z" && ext != ".zip")
                    throw new InvalidOperationException("只支持 .7z / .zip，或直接选择解压后的文件夹。");

                string sevenZip = Find7z();
                if (sevenZip != null)
                {
                    // 先确认是不是加密包，避免 7z 在控制台等密码输入把界面卡死
                    if (pwd == null && ArchiveNeedsPassword(sevenZip, path, log))
                        throw new ArchivePasswordException("压缩包已加密，需要密码。");
                    Extract7z(sevenZip, path, temp, pwd, log);
                }
                else if (ext == ".zip")
                {
                    if (pwd != null)
                        throw new InvalidOperationException(
                            "系统解压不支持带密码的 zip。请安装 7-Zip 后重试，或解压后用「导入文件夹」。");
                    log?.Invoke("正在解压 zip…");
                    try
                    {
                        ZipFile.ExtractToDirectory(path, temp);
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NotSupportedException || ex is IOException)
                    {
                        throw new InvalidOperationException(
                            "这个 zip 有密码或格式不受支持。请安装 7-Zip，或解压后用「导入文件夹」。", ex);
                    }
                }
                else
                {
                    throw new InvalidOperationException(
                        "没有找到 7z.exe。请安装 7-Zip，或把压缩包解压后改用「导入文件夹」。");
                }

                var set = new PluginPackSet
                {
                    RootPath = temp,
                    Temporary = true,
                    DisplayName = Path.GetFileNameWithoutExtension(path)
                };
                FillPacks(set);
                return set;
            }
            catch
            {
                try { Directory.Delete(temp, true); } catch { }
                throw;
            }
        }

        /// <summary>找出包内所有可安装的插件包；多包（JSGME 的 JS-MODS 那种）会逐个列出。</summary>
        private static void FillPacks(PluginPackSet set)
        {
            var dirs = new List<string>();
            CollectPackDirs(set.RootPath, 0, dirs);
            if (dirs.Count == 0)
                throw new NoPluginPackException(
                    "没有找到插件包（SourceMod / MetaMod 内容）。");

            foreach (var dir in dirs)
            {
                string rel = Path.GetRelativePath(set.RootPath, dir);
                string name = rel == "."
                    ? (string.IsNullOrEmpty(set.DisplayName) ? new DirectoryInfo(dir).Name : set.DisplayName)
                    : rel;
                if (name.EndsWith("\\left4dead2", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - "\\left4dead2".Length);
                if (string.IsNullOrEmpty(name)) name = new DirectoryInfo(dir).Name;

                // 只显示最后一级目录名：JS-MODS\选-xxx → 选-xxx
                int cut = name.LastIndexOf('\\');
                if (cut >= 0) name = name.Substring(cut + 1);

                string src = Directory.Exists(Path.Combine(dir, "left4dead2"))
                    ? Path.Combine(dir, "left4dead2")
                    : dir;

                var pack = new PluginPack
                {
                    Name = name,
                    SourceDir = src,
                    Files = CountFiles(src),
                    Plugins = CountFiles(Path.Combine(src, "addons", "sourcemod", "plugins"), "*.smx"),
                    // 平台 = 带 metamod / l4dtoolz；普通插件包只是往 sourcemod 里塞 smx
                    IsBase = Directory.Exists(Path.Combine(src, "addons", "metamod")) ||
                             Directory.Exists(Path.Combine(src, "addons", "l4dtoolz"))
                };
                set.Packs.Add(pack);
            }

            // 只有一个包时默认选中；多个包默认只选平台，其余让用户挑
            if (set.Packs.Count == 1) set.Packs[0].Selected = true;
            else foreach (var p in set.Packs) p.Selected = p.IsBase;
        }

        private static void CollectPackDirs(string dir, int depth, List<string> found)
        {
            if (depth > 4) return;

            if (IsPluginPackRoot(dir))
            {
                found.Add(dir);
                return;   // 已经是一个插件包，不再往里找
            }

            IEnumerable<string> subs;
            try { subs = Directory.GetDirectories(dir); }
            catch { return; }

            foreach (var sub in subs.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(sub);
                if (name.StartsWith("!") || name.StartsWith(".")) continue;   // JSGME 的 !BACKUP / !INSTLOGS
                if (name.Equals("backup", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("cache", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("disabled", StringComparison.OrdinalIgnoreCase)) continue;
                // 不是插件包的 left4dead2 / addons 不用再往下翻，避免把地图、材质目录当成包
                if (name.Equals("left4dead2", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("addons", StringComparison.OrdinalIgnoreCase)) continue;
                CollectPackDirs(sub, depth + 1, found);
            }
        }

        /// <summary>只有带 SourceMod / MetaMod / l4dtoolz 或 smx 的目录才算插件包，普通地图、皮肤包不算。</summary>
        private static bool IsPluginPackRoot(string dir)
        {
            string l4d2 = Directory.Exists(Path.Combine(dir, "left4dead2"))
                ? Path.Combine(dir, "left4dead2")
                : dir;
            string addons = Path.Combine(l4d2, "addons");
            if (!Directory.Exists(addons)) return false;

            if (Directory.Exists(Path.Combine(addons, "sourcemod")) ||
                Directory.Exists(Path.Combine(addons, "metamod")) ||
                Directory.Exists(Path.Combine(addons, "l4dtoolz")) ||
                File.Exists(Path.Combine(addons, "metamod.vdf")))
                return true;

            try
            {
                return Directory.EnumerateFiles(addons, "*.smx", SearchOption.AllDirectories).Any();
            }
            catch { return false; }
        }

        private static int CountFiles(string dir, string pattern = "*")
        {
            try
            {
                return Directory.Exists(dir)
                    ? Directory.GetFiles(dir, pattern, SearchOption.AllDirectories).Length
                    : 0;
            }
            catch { return 0; }
        }

        /// <summary>把选中的包写进游戏目录；覆盖前按包名分目录备份。</summary>
        public static PluginImportResult Import(PluginPackSet set, IEnumerable<PluginPack> packs,
            string gamePath, Action<string> log = null)
        {
            if (set == null) throw new InvalidOperationException("插件包没有打开");
            if (string.IsNullOrWhiteSpace(gamePath)) throw new InvalidOperationException("没有游戏目录");

            var list = packs?.Where(p => p != null).ToList() ?? new List<PluginPack>();
            if (list.Count == 0) throw new InvalidOperationException("没有勾选任何包");

            string gameL4d2 = Path.Combine(gamePath, "left4dead2");
            string backupDir = Path.Combine(
                AppPaths.BackupDir, "plugin_import_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            var result = new PluginImportResult { BackupDir = backupDir };

            foreach (var pack in list)
            {
                log?.Invoke("正在安装：" + pack.Name + "（" + pack.Files + " 个文件）");
                string tag = SafeFolderName(pack.Name);
                var written = CopyTree(pack.SourceDir, gameL4d2, Path.Combine(backupDir, tag), result);

                // 记下这个包装了哪些文件：来源页按包分组、以及整包移除都靠它
                PluginManifest.Record(pack.Name, written);
                result.Packs++;
            }

            if (result.Backups == 0) result.BackupDir = null;
            return result;
        }

        private static string SafeFolderName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Replace('\\', '_').Replace('/', '_');
        }

        private static ProcessStartInfo New7zStartInfo(string exe) => new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        /// <summary>
        /// 解压前先问 7z 要文件列表：加密包会要求密码，zip 的条目里会带 Encrypted = +。
        /// 标准输入必须关掉，否则 7z 会停在「Enter password」等输入，界面看起来像卡死。
        /// </summary>
        private static bool ArchiveNeedsPassword(string exe, string archive, Action<string> log)
        {
            var psi = New7zStartInfo(exe);
            psi.ArgumentList.Add("l");
            psi.ArgumentList.Add("-slt");
            psi.ArgumentList.Add(archive);

            log?.Invoke("正在检查压缩包…");
            using var p = Process.Start(psi);
            p.StandardInput.Close();
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();

            if (!p.WaitForExit(30000))
            {
                try { p.Kill(true); } catch { }
                throw new InvalidOperationException("读取压缩包超时，文件可能太大或已损坏。");
            }

            string output = stdout.Result + stderr.Result;
            if (p.ExitCode != 0)
            {
                string low = output.ToLowerInvariant();
                if (low.Contains("password") || low.Contains("encrypted"))
                    return true;
                throw new InvalidOperationException("读不了这个压缩包（退出码 " + p.ExitCode + "）：\n" +
                                                    Tail(output, 400));
            }

            foreach (string line in output.Split('\n'))
                if (line.Trim().Equals("Encrypted = +", StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        private static void Extract7z(string exe, string archive, string dest, string password, Action<string> log)
        {
            var psi = New7zStartInfo(exe);
            psi.ArgumentList.Add("x");
            psi.ArgumentList.Add(archive);
            psi.ArgumentList.Add("-o" + dest);
            psi.ArgumentList.Add("-y");
            if (!string.IsNullOrEmpty(password)) psi.ArgumentList.Add("-p" + password);

            log?.Invoke("正在解压…");
            using var p = Process.Start(psi);
            p.StandardInput.Close();
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            p.WaitForExit();

            string output = stdout.Result + stderr.Result;
            if (p.ExitCode == 0) return;

            string low = output.ToLowerInvariant();
            bool passwordIssue =
                low.Contains("wrong password") ||
                low.Contains("can not open encrypted") ||
                low.Contains("cannot open encrypted") ||
                low.Contains("data error in encrypted") ||
                low.Contains("enter password");

            if (passwordIssue)
            {
                throw new ArchivePasswordException(string.IsNullOrEmpty(password)
                    ? "压缩包已加密，需要密码。"
                    : "压缩包密码不对。");
            }

            throw new InvalidOperationException("7z 解压失败（退出码 " + p.ExitCode + "）：\n" +
                                                Tail(output, 400));
        }

        private static string Tail(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(s.Length - n);
        }

        /// <summary>复制一棵目录树，返回相对 dst 的文件路径（用于安装记录）。</summary>
        private static List<string> CopyTree(string src, string dst, string backupDir, PluginImportResult result)
        {
            var written = new List<string>();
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
                written.Add(rel);
            }
            return written;
        }
    }
}
