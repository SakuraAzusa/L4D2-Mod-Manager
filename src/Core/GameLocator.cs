using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace L4D2ModManager.Core
{
    public static class GameLocator
    {
        /// <summary>自动寻找 L4D2 安装目录（返回 …\Left 4 Dead 2）。</summary>
        public static string Locate()
        {
            var candidates = new List<string>();

            // 1) 注册表里的 Steam 安装目录 + 库配置
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var steamPath = key?.GetValue("SteamPath") as string;
                    if (!string.IsNullOrEmpty(steamPath))
                    {
                        candidates.Add(Path.Combine(steamPath, "steamapps", "common", "Left 4 Dead 2"));
                        string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                        candidates.AddRange(ReadLibraryFolders(vdf));
                    }
                }
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                {
                    var steamPath = key?.GetValue("InstallPath") as string;
                    if (!string.IsNullOrEmpty(steamPath))
                    {
                        candidates.Add(Path.Combine(steamPath, "steamapps", "common", "Left 4 Dead 2"));
                        candidates.AddRange(ReadLibraryFolders(Path.Combine(steamPath, "steamapps", "libraryfolders.vdf")));
                    }
                }
            }
            catch { }

            // 2) 常见盘符
            foreach (var drive in new[] { "C", "D", "E", "F", "G", "H", "I", "J", "K", "L" })
            {
                candidates.Add($@"{drive}:\SteamLibrary\steamapps\common\Left 4 Dead 2");
                candidates.Add($@"{drive}:\Program Files (x86)\Steam\steamapps\common\Left 4 Dead 2");
                candidates.Add($@"{drive}:\Steam\steamapps\common\Left 4 Dead 2");
            }

            foreach (var c in candidates)
            {
                try
                {
                    if (Directory.Exists(Path.Combine(c, "left4dead2", "addons"))) return c;
                }
                catch { }
            }
            return null;
        }

        private static IEnumerable<string> ReadLibraryFolders(string vdfPath)
        {
            var list = new List<string>();
            if (!File.Exists(vdfPath)) return list;
            try
            {
                var text = File.ReadAllText(vdfPath);
                // 形如 "path"		"D:\\SteamLibrary"
                foreach (System.Text.RegularExpressions.Match m in
                         System.Text.RegularExpressions.Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                {
                    string p = m.Groups[1].Value.Replace("\\\\", "\\");
                    list.Add(Path.Combine(p, "steamapps", "common", "Left 4 Dead 2"));
                }
            }
            catch { }
            return list;
        }

        public static bool IsValidGamePath(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Directory.Exists(Path.Combine(path, "left4dead2", "addons"));
        }
    }
}
