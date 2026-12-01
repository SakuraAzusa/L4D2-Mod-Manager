using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace L4D2ModManager.Core
{
    /// <summary>一条版本记录，对应 CHANGELOG.md 里的一个 ## 段落。</summary>
    public sealed class ChangelogRelease
    {
        public string Version { get; set; } = "";
        public string Date { get; set; } = "";
        public List<ChangelogGroup> Groups { get; } = new List<ChangelogGroup>();
    }

    /// <summary>版本记录里的一个分组，例如「新增」「修复」。</summary>
    public sealed class ChangelogGroup
    {
        public string Name { get; set; } = "";
        public List<string> Items { get; } = new List<string>();
    }

    /// <summary>
    /// 读取随程序内嵌的 CHANGELOG.md，给「关于」页展示更新记录。
    /// 只认三类行：## 版本 · 日期、### 分组、- 条目，其余文字忽略。
    /// </summary>
    public static class Changelog
    {
        private const string ResourceName = "L4D2ModManager.CHANGELOG.md";
        private static List<ChangelogRelease> _cache;

        public static IReadOnlyList<ChangelogRelease> All => _cache ?? (_cache = Load());

        private static List<ChangelogRelease> Load()
        {
            var list = new List<ChangelogRelease>();
            string text;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream(ResourceName))
                {
                    if (stream == null) return list;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        text = reader.ReadToEnd();
                }
            }
            catch
            {
                return list;
            }

            ChangelogRelease current = null;
            ChangelogGroup group = null;

            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    string head = line.Substring(3).Trim();
                    string version = head;
                    string date = "";

                    int sep = head.IndexOf('·');
                    if (sep >= 0)
                    {
                        version = head.Substring(0, sep).Trim();
                        date = head.Substring(sep + 1).Trim();
                    }
                    else
                    {
                        int space = head.IndexOf(' ');
                        if (space > 0)
                        {
                            version = head.Substring(0, space).Trim();
                            date = head.Substring(space + 1).Trim();
                        }
                    }

                    current = new ChangelogRelease { Version = version, Date = date };
                    group = null;
                    list.Add(current);
                }
                else if (current != null && line.StartsWith("### ", StringComparison.Ordinal))
                {
                    group = new ChangelogGroup { Name = line.Substring(4).Trim() };
                    current.Groups.Add(group);
                }
                else if (current != null && line.StartsWith("- ", StringComparison.Ordinal))
                {
                    // 段落里没写 ### 分组也照样显示，归到「改动」里，免得整段被吞掉
                    if (group == null)
                    {
                        group = new ChangelogGroup { Name = "改动" };
                        current.Groups.Add(group);
                    }

                    string item = line.Substring(2).Trim();
                    if (item.Length > 0) group.Items.Add(item);
                }
            }

            return list;
        }
    }
}
