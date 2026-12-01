using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace L4D2ModManager.Core
{
    /// <summary>
    /// 读取 Steam 的 appworkshop_550.acf（纯本地文本，不需要登录、不需要联网），
    /// 用来区分「仍在订阅」和「退订后残留」的工坊文件。
    /// </summary>
    public static class WorkshopAcf
    {
        /// <summary>从游戏目录推导 &lt;库&gt;\steamapps\workshop\appworkshop_550.acf。</summary>
        public static string FindPath(string gamePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(gamePath)) return null;
                var common = new DirectoryInfo(gamePath);          // ...\steamapps\common\Left 4 Dead 2
                var steamapps = common.Parent?.Parent;             // ...\steamapps
                if (steamapps == null) return null;
                string p = Path.Combine(steamapps.FullName, "workshop", "appworkshop_550.acf");
                return File.Exists(p) ? p : null;
            }
            catch { return null; }
        }

        /// <summary>订阅 + 已安装清单（WorkshopItemsInstalled 段的顶层键）。读不到就返回空集合。</summary>
        public static HashSet<string> ReadSubscribed(string gamePath)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string path = FindPath(gamePath);
            if (path == null) return ids;
            try
            {
                foreach (var id in ParseBlock(File.ReadAllText(path, Encoding.UTF8), "WorkshopItemsInstalled"))
                    ids.Add(id);
            }
            catch { }
            return ids;
        }

        /// <summary>Steam 是否已经把这个工坊项下载到 content/550/&lt;id&gt;（L4D2 启动时会转成 addons/workshop/&lt;id&gt;.vpk）。</summary>
        public static bool HasContentCache(string gamePath, string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id)) return false;
                var common = new DirectoryInfo(gamePath);
                var steamapps = common.Parent?.Parent;
                if (steamapps == null) return false;
                string dir = Path.Combine(steamapps.FullName, "workshop", "content", "550", id);
                return Directory.Exists(dir) && Directory.GetFiles(dir).Length > 0;
            }
            catch { return false; }
        }

        /// <summary>取 VDF 里某个段的顶层数字键（够用即可，不引入完整 VDF 解析器）。</summary>
        internal static List<string> ParseBlock(string text, string blockName)
        {
            var ids = new List<string>();
            if (string.IsNullOrEmpty(text)) return ids;

            int named = text.IndexOf("\"" + blockName + "\"", StringComparison.OrdinalIgnoreCase);
            if (named < 0) return ids;
            int open = text.IndexOf('{', named);
            if (open < 0) return ids;

            int depth = 0, close = -1;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}')
                {
                    depth--;
                    if (depth == 0) { close = i; break; }
                }
            }
            if (close < 0) return ids;

            string block = text.Substring(open + 1, close - open - 1);

            // 只认深度 1 的键：条目本身，不碰条目里的 size / manifest 等字段。
            depth = 0;
            for (int i = 0; i < block.Length; i++)
            {
                char c = block[i];
                if (c == '{') { depth++; continue; }
                if (c == '}') { depth--; continue; }
                if (c != '"' || depth != 0) continue;

                int end = block.IndexOf('"', i + 1);
                if (end < 0) break;
                string key = block.Substring(i + 1, end - i - 1).Trim();
                if (key.Length >= 4)
                {
                    bool digits = true;
                    foreach (char ch in key)
                        if (ch < '0' || ch > '9') { digits = false; break; }
                    if (digits) ids.Add(key);
                }
                i = end;
            }
            return ids;
        }
    }
}
