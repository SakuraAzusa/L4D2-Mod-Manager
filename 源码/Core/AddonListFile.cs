using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace L4D2ModManager.Core
{
    public sealed class AddonEntry
    {
        public string Key;          // 原始写法：workshop\x.vpk 或 x.vpk
        public bool IsWorkshop;
        public string FileName;
        public bool Enabled;
        public bool Exists;
        public string FullPath;
    }

    /// <summary>读写 addons/addonlist.txt。</summary>
    public sealed class AddonListFile
    {
        public string FilePath { get; private set; }
        public string AddonsDir { get; private set; }
        public List<AddonEntry> Entries { get; } = new List<AddonEntry>();

        private static readonly Regex EntryRegex = new Regex("^\\s*\"([^\"]+\\.vpk)\"\\s+\"([01])\"", RegexOptions.IgnoreCase);

        public static AddonListFile Load(string addonsDir)
        {
            var f = new AddonListFile { AddonsDir = addonsDir, FilePath = Path.Combine(addonsDir, "addonlist.txt") };
            if (!File.Exists(f.FilePath)) return f;

            var bytes = File.ReadAllBytes(f.FilePath);
            string text = TextUtil.Decode(bytes);
            foreach (var raw in text.Split('\n'))
            {
                var m = EntryRegex.Match(raw);
                if (!m.Success) continue;
                string key = m.Groups[1].Value.Trim();
                string file = key.Replace('/', '\\');
                bool workshop = file.StartsWith("workshop\\", StringComparison.OrdinalIgnoreCase);
                string name = workshop ? file.Substring("workshop\\".Length) : file;
                string full = workshop ? Path.Combine(addonsDir, "workshop", name) : Path.Combine(addonsDir, name);
                f.Entries.Add(new AddonEntry
                {
                    Key = key,
                    IsWorkshop = workshop,
                    FileName = name,
                    Enabled = m.Groups[2].Value == "1",
                    Exists = File.Exists(full),
                    FullPath = full
                });
            }
            return f;
        }

        public AddonEntry Find(string key)
        {
            string norm = Normalize(key);
            return Entries.FirstOrDefault(e => string.Equals(Normalize(e.Key), norm, StringComparison.OrdinalIgnoreCase));
        }

        private static string Normalize(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string k = key.Replace('/', '\\').Trim();
            while (k.Contains("\\\\")) k = k.Replace("\\\\", "\\");
            return k;
        }

        public void SetState(ModItem mod, bool enabled)
        {
            var e = Find(mod.AddonListKey);
            if (e == null)
                e = Entries.FirstOrDefault(x => x.IsWorkshop == mod.IsWorkshop &&
                                                string.Equals(x.FileName, mod.FileName, StringComparison.OrdinalIgnoreCase));
            if (e == null)
            {
                e = new AddonEntry
                {
                    Key = mod.AddonListKey,
                    IsWorkshop = mod.IsWorkshop,
                    FileName = mod.FileName,
                    FullPath = mod.FullPath,
                    Exists = File.Exists(mod.FullPath),
                    Enabled = enabled
                };
                Entries.Add(e);
            }
            else
            {
                e.Enabled = enabled;
            }
        }

        /// <summary>
        /// 将同一 VPK 的 addons 根目录副本设为启用，并禁用对应的 workshop 条目。
        /// 不会删除 workshop 原件，避免 Steam 之后误删或重新订阅导致内容丢失。
        /// </summary>
        public void SetLocalMode(string workshopFileName, string rootFileName)
        {
            var ws = Entries.FirstOrDefault(x => x.IsWorkshop &&
                                                 string.Equals(x.FileName, workshopFileName, StringComparison.OrdinalIgnoreCase));
            if (ws != null) ws.Enabled = false;

            var root = Entries.FirstOrDefault(x => !x.IsWorkshop &&
                                                   string.Equals(x.FileName, rootFileName, StringComparison.OrdinalIgnoreCase));
            string rootFull = Path.Combine(AddonsDir, rootFileName);
            if (root == null)
            {
                root = new AddonEntry
                {
                    Key = rootFileName,
                    IsWorkshop = false,
                    FileName = rootFileName,
                    FullPath = rootFull,
                    Exists = File.Exists(rootFull),
                    Enabled = true
                };
                Entries.Add(root);
            }
            else
            {
                root.Enabled = true;
                root.Exists = File.Exists(rootFull);
            }
        }

        /// <summary>
        /// 恢复为 Workshop 读取：禁用 addons 根目录同名条目，启用 workshop 同名条目。
        /// 不会删除任何 VPK 文件。
        /// </summary>
        public void SetWorkshopMode(string fileName)
        {
            var root = Entries.FirstOrDefault(x => !x.IsWorkshop &&
                                                   string.Equals(x.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            if (root != null) root.Enabled = false;

            var ws = Entries.FirstOrDefault(x => x.IsWorkshop &&
                                                 string.Equals(x.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            if (ws != null)
            {
                ws.Enabled = true;
                ws.Exists = File.Exists(ws.FullPath);
            }
        }

        /// <summary>按「是否工坊 + 文件名」写入状态；文件还没落地时也能预置条目（防止游戏转换后自动启用）。</summary>
        public void SetRawState(bool workshop, string fileName, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return;
            string key = (workshop ? "workshop\\" : "") + fileName;
            string full = workshop
                ? Path.Combine(AddonsDir, "workshop", fileName)
                : Path.Combine(AddonsDir, fileName);

            var e = Find(key);
            if (e == null)
            {
                e = new AddonEntry
                {
                    Key = key,
                    IsWorkshop = workshop,
                    FileName = fileName,
                    FullPath = full,
                    Exists = File.Exists(full),
                    Enabled = enabled
                };
                Entries.Add(e);
            }
            else
            {
                e.Enabled = enabled;
                e.Exists = File.Exists(full);
            }
        }

        /// <summary>写入 addonlist.txt，返回备份路径（如需）。</summary>
        public string Save(bool backup)
        {
            string backupPath = null;
            if (backup && File.Exists(FilePath))
            {
                backupPath = Path.Combine(AddonsDir, "addonlist.backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.Copy(FilePath, backupPath, true);
            }

            var sb = new StringBuilder();
            sb.AppendLine("\"AddonList\"");
            sb.AppendLine("{");
            foreach (var e in Entries)
            {
                string key = e.IsWorkshop ? "workshop\\" + e.FileName : e.FileName;
                sb.AppendLine("\t\"" + key + "\"\t\t\"" + (e.Enabled ? "1" : "0") + "\"");
            }
            sb.AppendLine("}");
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            return backupPath;
        }

        public int RemoveMissing()
        {
            int n = Entries.RemoveAll(e => !File.Exists(e.FullPath));
            return n;
        }

        /// <summary>删除某个 mod 在 addonlist.txt 里的记录（无论启停状态）。</summary>
        public int Remove(ModItem mod)
        {
            if (mod == null) return 0;
            string key = Normalize(mod.AddonListKey);
            return Entries.RemoveAll(e =>
                (key.Length > 0 && string.Equals(Normalize(e.Key), key, StringComparison.OrdinalIgnoreCase)) ||
                (e.IsWorkshop == mod.IsWorkshop &&
                 string.Equals(e.FileName, mod.FileName, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>本地 vpk 改名后，把 addonlist.txt 里的键值一起换掉。返回是否找到了记录。</summary>
        public bool RenameEntry(string oldFileName, string newFileName)
        {
            if (string.IsNullOrWhiteSpace(oldFileName) || string.IsNullOrWhiteSpace(newFileName)) return false;

            var e = Entries.FirstOrDefault(x => !x.IsWorkshop &&
                                                string.Equals(x.FileName, oldFileName, StringComparison.OrdinalIgnoreCase));
            if (e == null) return false;

            e.FileName = newFileName;
            e.Key = newFileName;
            e.FullPath = Path.Combine(AddonsDir, newFileName);
            e.Exists = File.Exists(e.FullPath);
            return true;
        }
    }
}
