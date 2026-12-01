using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace L4D2ModManager.Core
{
    public sealed class RenameResult
    {
        public string OldFileName { get; set; }
        public string NewFileName { get; set; }
        public string NewFullPath { get; set; }
        public List<string> Sidecars { get; } = new List<string>();
        public string BackupPath { get; set; }
        public bool AddonListUpdated { get; set; }
    }

    /// <summary>
    /// 重命名本地 addons 里的 VPK（工坊目录不允许改）。
    /// 改名会落到真实文件：vpk、同名预览图一起改，addonlist.txt 里的键值同步更新。
    /// </summary>
    public static class ModRenameService
    {
        private static readonly string[] SidecarExts = { ".jpg", ".jpeg", ".png", ".gif" };

        public const int MaxBaseLength = 120;

        /// <summary>校验用户输入的基名（不含 .vpk）。返回 null 表示可用，否则是给人看的错误。</summary>
        public static string Validate(string baseName)
        {
            string name = (baseName ?? "").Trim();

            if (name.Length == 0) return "名字不能为空。";
            if (name == "." || name == "..") return "这个名字不合法。";
            if (name.Length > MaxBaseLength) return $"名字太长了，最多 {MaxBaseLength} 个字符。";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "名字里不能包含 \\ / : * ? \" < > | 这些字符。";
            if (name.EndsWith(".", StringComparison.Ordinal)) return "名字不能以点结尾。";
            if (name.EndsWith(" ", StringComparison.Ordinal)) return "名字不能以空格结尾。";
            if (name.StartsWith(".", StringComparison.Ordinal)) return "名字不能以点开头。";

            // 允许用户顺手把 .vpk 也打进来
            if (name.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4).TrimEnd();

            if (name.Length == 0) return "名字不能只有 .vpk。";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "名字里不能包含 \\ / : * ? \" < > | 这些字符。";

            foreach (var reserved in new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "LPT1", "LPT2", "LPT3" })
                if (string.Equals(name, reserved, StringComparison.OrdinalIgnoreCase))
                    return "这个名字是 Windows 保留名，换一个。";

            return null;
        }

        public static string NormalizeBase(string baseName)
        {
            string name = (baseName ?? "").Trim();
            if (name.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4).TrimEnd();
            return name;
        }

        public static RenameResult Rename(AddonListFile addonList, ModItem mod, string newBaseName)
        {
            if (mod == null) throw new InvalidOperationException("没有选择 mod。");
            if (mod.IsWorkshop)
                throw new InvalidOperationException("工坊目录里的文件不能改名——那是 Steam 管的，改了下次校验就会还原。");
            if (!File.Exists(mod.FullPath))
                throw new InvalidOperationException("文件已经不在原位置了，先刷新列表。");

            string error = Validate(newBaseName);
            if (error != null) throw new InvalidOperationException(error);

            string baseName = NormalizeBase(newBaseName);
            string dir = Path.GetDirectoryName(mod.FullPath) ?? "";
            string oldStem = Path.GetFileNameWithoutExtension(mod.FullPath);
            string newFileName = baseName + ".vpk";
            string target = Path.Combine(dir, newFileName);

            if (string.Equals(oldStem, baseName, StringComparison.Ordinal))
                return null;   // 没改

            if (string.Equals(Path.GetFileName(mod.FullPath), newFileName, StringComparison.OrdinalIgnoreCase))
                return null;   // 只改了大小写，Windows 上视作同一个文件，不动

            if (File.Exists(target))
                throw new InvalidOperationException($"addons 里已经有「{newFileName}」了，换个名字。");

            var result = new RenameResult
            {
                OldFileName = mod.FileName,
                NewFileName = newFileName,
                NewFullPath = target
            };

            File.Move(mod.FullPath, target);

            // 同名预览图跟着改，否则列表里会留下无主图片
            foreach (var ext in SidecarExts)
            {
                string oldImg = Path.Combine(dir, oldStem + ext);
                if (!File.Exists(oldImg)) continue;

                string newImg = Path.Combine(dir, baseName + ext);
                if (File.Exists(newImg)) continue;

                try
                {
                    File.Move(oldImg, newImg);
                    result.Sidecars.Add(Path.GetFileName(newImg));
                }
                catch
                {
                    // 图片动不了不影响 vpk 改名
                }
            }

            if (addonList != null)
            {
                if (addonList.RenameEntry(mod.FileName, newFileName))
                {
                    result.BackupPath = addonList.Save(true);
                    result.AddonListUpdated = true;
                }
            }

            return result;
        }
    }
}
