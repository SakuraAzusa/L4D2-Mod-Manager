using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace L4D2ModManager.Core
{
    public sealed class LaunchOptionState
    {
        public bool Found { get; set; }
        public bool SteamRunning { get; set; }
        public string ConfigPath { get; set; }
        public string LaunchOptions { get; set; } = "";
        public string Error { get; set; }

        public bool Insecure =>
            (" " + (LaunchOptions ?? "") + " ").IndexOf(" -insecure ", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// 读写 Steam 的 per-game 启动项（userdata/&lt;id&gt;/config/localconfig.vdf）。
    /// 只做定点插入/替换，不重排整个 VDF，避免破坏 Steam 的配置。
    /// </summary>
    public static class SteamLaunchOptions
    {
        public const string Option = "-insecure";

        public static string FindSteamPath()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                if (key?.GetValue("SteamPath") is string p && !string.IsNullOrWhiteSpace(p))
                {
                    p = p.Replace('/', '\\');
                    if (Directory.Exists(p)) return p;
                }
            }
            catch { }

            foreach (var p in new[]
                     {
                         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam")
                     })
            {
                if (Directory.Exists(p)) return p;
            }
            return null;
        }

        private static string FindConfig(string steamPath)
        {
            try
            {
                string userdata = Path.Combine(steamPath, "userdata");
                if (!Directory.Exists(userdata)) return null;

                return Directory.GetDirectories(userdata)
                    .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                    .Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
            }
            catch { return null; }
        }

        public static LaunchOptionState Read()
        {
            var st = new LaunchOptionState();
            string steam = FindSteamPath();
            if (steam == null) { st.Error = "找不到 Steam 安装目录"; return st; }

            st.SteamRunning = Process.GetProcessesByName("steam").Length > 0;
            string cfg = FindConfig(steam);
            if (cfg == null) { st.Error = "找不到 localconfig.vdf（Steam 还没登录过？）"; return st; }
            st.ConfigPath = cfg;

            try
            {
                var text = ReadText(cfg, out _);
                var root = Vdf.Parse(text);
                var app = root.Find("Software", "Valve", "Steam", "apps", "550");
                if (app == null)
                {
                    st.Error = "Steam 配置里还没有 550 的记录，先启动一次游戏再试";
                    return st;
                }
                st.Found = true;
                st.LaunchOptions = app.Find("LaunchOptions")?.Value ?? "";
            }
            catch (Exception ex)
            {
                st.Error = "读取失败：" + ex.Message;
            }
            return st;
        }

        /// <summary>开启/关闭 -insecure。成功返回 null，失败返回给用户看的原因。</summary>
        public static string SetInsecure(bool on)
        {
            var st = Read();
            if (!st.Found) return st.Error ?? "读取 Steam 配置失败";
            if (st.SteamRunning)
                return "Steam 正在运行，退出时会覆盖配置文件。\n请先完全退出 Steam（托盘里也要退出），再改启动项。";
            if (on == st.Insecure) return null;

            string err = ApplyTo(st.ConfigPath, on);
            if (err != null) return err;

            var check = Read();
            if (on != check.Insecure)
                return "写入后校验没通过，可能被 Steam 覆盖了。请退出 Steam 后重试。";
            return null;
        }

        /// <summary>只改文件，不检查 Steam 进程；测试与内部调用用。</summary>
        internal static string ApplyTo(string configPath, bool on)
        {
            try
            {
                string text = ReadText(configPath, out var encoding);
                string newline = text.Contains("\r\n") ? "\r\n" : "\n";
                var root = Vdf.Parse(text);
                var app = root.Find("Software", "Valve", "Steam", "apps", "550");
                if (app == null) return "Steam 配置里还没有 550 的记录";

                var node = app.Find("LaunchOptions");
                var tokens = (node?.Value ?? "")
                    .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .ToList();
                if (on && !tokens.Any(t => t.Equals(Option, StringComparison.OrdinalIgnoreCase)))
                    tokens.Add(Option);
                if (!on) tokens.RemoveAll(t => t.Equals(Option, StringComparison.OrdinalIgnoreCase));
                string value = string.Join(" ", tokens);

                int cutStart, cutEnd;
                string insert;

                if (node != null && node.ValueStart >= 0)
                {
                    int lineStart = text.LastIndexOf('\n', Math.Max(0, node.KeyStart - 1));
                    lineStart = lineStart < 0 ? 0 : lineStart + 1;

                    if (value.Length == 0)
                    {
                        int lineEnd = text.IndexOf('\n', node.ValueEnd);
                        if (lineEnd < 0) lineEnd = text.Length; else lineEnd++;
                        cutStart = lineStart;
                        cutEnd = lineEnd;
                        insert = "";
                    }
                    else
                    {
                        cutStart = node.ValueStart;
                        cutEnd = node.ValueEnd;
                        insert = Escape(value);
                    }
                }
                else
                {
                    if (value.Length == 0) return null; // 本来就没有，关掉无需写

                    string before = text.Substring(0, app.KeyStart);
                    int lineStart = before.LastIndexOf('\n');
                    lineStart = lineStart < 0 ? 0 : lineStart + 1;
                    string parentIndent = new string(text.Substring(lineStart, app.KeyStart - lineStart)
                        .Where(c => c == '\t' || c == ' ').ToArray());

                    cutStart = cutEnd = app.BlockOpen + 1;
                    insert = newline + parentIndent + "\t\"LaunchOptions\"\t\t\"" + Escape(value) + "\"";
                }

                string updated = text.Substring(0, cutStart) + insert + text.Substring(cutEnd);

                Directory.CreateDirectory(BackupDir);
                string backup = Path.Combine(BackupDir,
                    "localconfig_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".vdf");
                File.Copy(configPath, backup, true);

                File.WriteAllText(configPath, updated, encoding);
                return null;
            }
            catch (Exception ex)
            {
                return "写入失败：" + ex.Message;
            }
        }

        private static string BackupDir => AppPaths.BackupDir;

        private static string ReadText(string path, out Encoding encoding)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encoding = new UTF8Encoding(true);
                return encoding.GetString(bytes, 3, bytes.Length - 3);
            }
            encoding = new UTF8Encoding(false);
            return encoding.GetString(bytes);
        }

        private static string Escape(string v) =>
            v.Replace("\\", "\\\\").Replace("\"", "\\\"");

        /// <summary>够用的 VDF 解析：保留每个节点在原文里的位置，便于定点修改。</summary>
        private sealed class VdfNode
        {
            public string Key;
            public string Value;
            public int KeyStart = -1;
            public int ValueStart = -1;
            public int ValueEnd = -1;
            public int BlockOpen = -1;
            public int BlockClose = -1;
            public readonly List<VdfNode> Children = new List<VdfNode>();

            public VdfNode Find(params string[] path)
            {
                VdfNode cur = this;
                foreach (var key in path)
                {
                    cur = cur.Children.FirstOrDefault(c =>
                        string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
                    if (cur == null) return null;
                }
                return cur;
            }
        }

        private static class Vdf
        {
            public static VdfNode Parse(string s)
            {
                var root = new VdfNode { Key = "" };
                int i = 0;
                while (i < s.Length && s[i] != '{') i++;
                if (i < s.Length) i++;
                ParseChildren(s, ref i, root);
                return root;
            }

            private static void ParseChildren(string s, ref int i, VdfNode parent)
            {
                while (i < s.Length)
                {
                    SkipSpace(s, ref i);
                    if (i >= s.Length) return;
                    if (s[i] == '}') { i++; return; }
                    if (s[i] != '"') { i++; continue; }

                    int ks = i;
                    int ke = s.IndexOf('"', i + 1);
                    if (ke < 0) return;
                    string key = s.Substring(i + 1, ke - i - 1);
                    i = ke + 1;
                    SkipSpace(s, ref i);

                    if (i < s.Length && s[i] == '{')
                    {
                        var child = new VdfNode { Key = key, KeyStart = ks, BlockOpen = i };
                        i++;
                        ParseChildren(s, ref i, child);
                        child.BlockClose = i - 1;
                        parent.Children.Add(child);
                    }
                    else if (i < s.Length && s[i] == '"')
                    {
                        int vs = i + 1;
                        int ve = s.IndexOf('"', vs);
                        if (ve < 0) return;
                        parent.Children.Add(new VdfNode
                        {
                            Key = key, KeyStart = ks,
                            Value = s.Substring(vs, ve - vs),
                            ValueStart = vs, ValueEnd = ve
                        });
                        i = ve + 1;
                    }
                }
            }

            private static void SkipSpace(string s, ref int i)
            {
                while (i < s.Length)
                {
                    if (char.IsWhiteSpace(s[i])) { i++; continue; }
                    if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
                    {
                        while (i < s.Length && s[i] != '\n') i++;
                        continue;
                    }
                    break;
                }
            }
        }
    }
}
