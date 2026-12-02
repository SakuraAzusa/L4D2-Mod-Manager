using System;
using System.IO;

namespace L4D2ModManager.Core
{
    /// <summary>
    /// 应用数据位置。默认跟着游戏目录走：&lt;游戏根目录&gt;\L4D2 Mod Manager\
    /// 找不到游戏时退回 %APPDATA%\L4D2ModManager，保证程序还能启动。
    /// </summary>
    public static class AppPaths
    {
        public const string FolderName = "L4D2 Mod Manager";

        private static string _customDir;

        static AppPaths()
        {
            // 自定义数据目录的指针固定放在 %APPDATA%，换目录后下次启动仍能找到设置
            try
            {
                if (File.Exists(DataDirPointerFile))
                {
                    string dir = File.ReadAllText(DataDirPointerFile).Trim();
                    if (Directory.Exists(dir)) _customDir = dir;
                }
            }
            catch { }
        }

        /// <summary>当前游戏根目录（含 left4dead2 的那一层）。为 null 表示还没定位到游戏。</summary>
        public static string GameRoot { get; private set; }

        public static bool InGameFolder => !string.IsNullOrWhiteSpace(GameRoot);

        public static bool UsingCustomDir => !string.IsNullOrWhiteSpace(_customDir);

        public static string DataDir => UsingCustomDir
            ? _customDir
            : (InGameFolder ? Path.Combine(GameRoot, FolderName) : LegacyDir);

        public static string SettingsFile => Path.Combine(DataDir, "settings.json");
        public static string CacheDir => Path.Combine(DataDir, "cache");
        public static string BackupDir => Path.Combine(DataDir, "backup");
        public static string SteamCmdDir => Path.Combine(DataDir, "steamcmd");

        /// <summary>旧版本位置，仅用于首次迁移；自定义数据目录的指针也存在这里。</summary>
        public static string LegacyDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "L4D2ModManager");

        public static string DataDirPointerFile => Path.Combine(LegacyDir, "datadir.txt");

        public static void SetGameRoot(string gameRoot)
        {
            GameRoot = string.IsNullOrWhiteSpace(gameRoot) ? null : gameRoot;
            if (GameRoot == null) return;

            // 游戏装在 Program Files 之类的位置时目录不可写，退回用户配置目录
            try
            {
                Directory.CreateDirectory(Path.Combine(GameRoot, FolderName));
                string probe = Path.Combine(Path.Combine(GameRoot, FolderName), ".write-probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch
            {
                GameRoot = null;
            }
        }

        /// <summary>界面展示用：数据目录 + 说明。</summary>
        public static string Describe()
        {
            if (UsingCustomDir) return DataDir + "（自定义）";
            return InGameFolder ? DataDir : DataDir + "（未找到游戏，暂存于用户配置目录）";
        }

        /// <summary>检查目录可写；返回错误，成功为 null。</summary>
        public static string CheckWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write-probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>
        /// 把数据目录记到 %APPDATA% 的指针里；下次启动生效。
        /// 传 null / 空则恢复默认位置（游戏目录下，找不到游戏时用 %APPDATA%）。
        /// </summary>
        public static string WriteDataDirPointer(string dir)
        {
            try
            {
                Directory.CreateDirectory(LegacyDir);
                if (string.IsNullOrWhiteSpace(dir))
                {
                    if (File.Exists(DataDirPointerFile)) File.Delete(DataDirPointerFile);
                }
                else
                {
                    File.WriteAllText(DataDirPointerFile, dir);
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>把当前数据目录的内容复制到新目录（不含指针文件本身）。</summary>
        public static string CopyDataTo(string target)
        {
            try
            {
                Directory.CreateDirectory(target);
                CopyDir(DataDir, target, true);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>把旧版 %APPDATA% 里的配置与预览缓存搬到游戏目录，只在新位置缺文件时执行。</summary>
        public static void EnsureMigrated()
        {
            if (!InGameFolder) return;
            if (UsingCustomDir) return;
            if (string.Equals(DataDir, LegacyDir, StringComparison.OrdinalIgnoreCase)) return;

            try
            {
                Directory.CreateDirectory(DataDir);

                string oldSettings = Path.Combine(LegacyDir, "settings.json");
                if (File.Exists(oldSettings) && !File.Exists(SettingsFile))
                    File.Copy(oldSettings, SettingsFile, false);

                string oldCache = Path.Combine(LegacyDir, "cache");
                if (Directory.Exists(oldCache) && !Directory.Exists(CacheDir))
                    CopyDir(oldCache, CacheDir);
            }
            catch
            {
                // 迁移失败不影响启动，后续会重新生成
            }
        }

        private static void CopyDir(string from, string to, bool overwrite = false)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite);
            foreach (var dir in Directory.GetDirectories(from))
                CopyDir(dir, Path.Combine(to, Path.GetFileName(dir)), overwrite);
        }
    }
}
