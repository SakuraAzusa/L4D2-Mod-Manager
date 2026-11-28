using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace L4D2ModManager.Core
{
    public sealed class CfgFileItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }
        public string Display => Name;
        public string Meta => $"{ModItem.FormatSize(Size)} · {Modified:MM-dd HH:mm}";
    }

    public sealed class CfgService
    {
        public string CfgDir { get; }
        public string ScriptEntry { get; }

        public CfgService(string gamePath)
        {
            CfgDir = System.IO.Path.Combine(gamePath, "left4dead2", "cfg");
            ScriptEntry = System.IO.Path.Combine(gamePath, "left4dead2", "scripts", "vscripts", "director_base_addon.nut");
        }

        public List<CfgFileItem> ListFiles()
        {
            var list = new List<CfgFileItem>();
            try
            {
                if (Directory.Exists(CfgDir))
                {
                    var preferred = new[] { "autoexec.cfg", "config.cfg", "modsettings.cfg", "addonconfig.cfg" };
                    foreach (var f in Directory.GetFiles(CfgDir)
                                 .OrderBy(x =>
                                 {
                                     int idx = Array.FindIndex(preferred, p => string.Equals(Path.GetFileName(x), p, StringComparison.OrdinalIgnoreCase));
                                     return idx < 0 ? 99 : idx;
                                 })
                                 .ThenBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        var fi = new FileInfo(f);
                        if (!new[] { ".cfg", ".txt", ".vdf" }.Contains(fi.Extension.ToLowerInvariant())) continue;
                        list.Add(new CfgFileItem
                        {
                            Path = fi.FullName,
                            Name = fi.Name,
                            Group = preferred.Any(p => string.Equals(p, fi.Name, StringComparison.OrdinalIgnoreCase)) ? "常用" : "其他",
                            Size = fi.Length,
                            Modified = fi.LastWriteTime
                        });
                    }
                }
                if (File.Exists(ScriptEntry))
                {
                    var fi = new FileInfo(ScriptEntry);
                    list.Add(new CfgFileItem
                    {
                        Path = fi.FullName,
                        Name = "director_base_addon.nut（脚本入口）",
                        Group = "脚本",
                        Size = fi.Length,
                        Modified = fi.LastWriteTime
                    });
                }
            }
            catch { }
            return list;
        }

        public Encoding LoadEncoding(string path, out bool hadBom)
        {
            var bytes = File.ReadAllBytes(path);
            return TextUtil.DetectEncoding(bytes, out hadBom);
        }

        public string Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            return TextUtil.Decode(bytes);
        }

        public string Backup(string path)
        {
            string dir = System.IO.Path.GetDirectoryName(path);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string ext = System.IO.Path.GetExtension(path);
            string backup = System.IO.Path.Combine(dir, name + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ext);
            File.Copy(path, backup, true);
            return backup;
        }

        public void Write(string path, string text, Encoding encoding, bool hadBom)
        {
            Encoding enc = encoding;
            if (hadBom && encoding is UTF8Encoding)
                enc = new UTF8Encoding(true);
            else if (encoding is UTF8Encoding)
                enc = new UTF8Encoding(false);
            File.WriteAllText(path, text, enc);
        }
    }
}
