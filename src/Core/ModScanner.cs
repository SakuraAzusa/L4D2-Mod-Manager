using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace L4D2ModManager.Core
{
    public sealed class ScanResult
    {
        public List<ModItem> Mods { get; } = new List<ModItem>();
        public int MissingEntries { get; set; }
        public List<string> Warnings { get; } = new List<string>();
        public string AddonsDir { get; set; }
        public string ScriptEntryFile { get; set; }
        public bool ScriptEntryExists { get; set; }
        public int EnabledScriptEntryMods { get; set; }
    }

    public static class ModScanner
    {
        private static readonly Dictionary<string, string> CharMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["gambler"] = "Nick · 尼克",
            ["producer"] = "Rochelle · 罗谢尔",
            ["mechanic"] = "Ellis · 埃利斯",
            ["coach"] = "Coach · 教练",
            ["manager"] = "Louis · 路易斯",
            ["biker"] = "Francis · 弗朗西斯",
            ["teenangst"] = "Zoey · 佐伊",
            ["namvet"] = "Bill · 比尔",
        };

        private static readonly Dictionary<string, string> SpecialMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["boomer"] = "Boomer · 胖子",
            ["smoker"] = "Smoker · 烟鬼",
            ["hunter"] = "Hunter · 猎手",
            ["charger"] = "Charger · 牛",
            ["spitter"] = "Spitter · 口水",
            ["jockey"] = "Jockey · 骑师",
            ["tank"] = "Tank · 坦克",
            ["witch"] = "Witch · 女巫",
        };

        public static readonly string[] CategoryOrder =
        {
            "脚本", "角色皮肤", "动画", "武器", "近战", "音效", "特效", "地图", "HUD/界面", "材质",
            "Bill · 比尔", "Louis · 路易斯", "Francis · 弗朗西斯", "Zoey · 佐伊",
            "Nick · 尼克", "Rochelle · 罗谢尔", "Ellis · 埃利斯", "Coach · 教练",
            "特感皮肤", "Boomer · 胖子", "Smoker · 烟鬼", "Hunter · 猎手", "Charger · 牛",
            "Spitter · 口水", "Jockey · 骑师", "Tank · 坦克", "Witch · 女巫", "普通感染者", "其他"
        };

        public static ScanResult Scan(string gamePath, string cacheDir)
        {
            var result = new ScanResult();
            string addonsDir = Path.Combine(gamePath, "left4dead2", "addons");
            result.AddonsDir = addonsDir;

            var addonList = AddonListFile.Load(addonsDir);

            var files = new List<(string full, bool workshop)>();
            if (Directory.Exists(addonsDir))
            {
                foreach (var f in Directory.GetFiles(addonsDir, "*.vpk", SearchOption.TopDirectoryOnly))
                    files.Add((f, false));
                string ws = Path.Combine(addonsDir, "workshop");
                if (Directory.Exists(ws))
                    foreach (var f in Directory.GetFiles(ws, "*.vpk", SearchOption.TopDirectoryOnly))
                        files.Add((f, true));
            }

            foreach (var (full, workshop) in files.OrderBy(x => x.full, StringComparer.OrdinalIgnoreCase))
            {
                var item = BuildMod(full, workshop, addonList, cacheDir);
                result.Mods.Add(item);
            }

            // 失效条目：只看「启用但文件不存在」的，禁用条目留着不影响游戏
            result.MissingEntries = addonList.Entries.Count(e => !e.Exists && e.Enabled);

            // 脚本入口检查
            string loose = Path.Combine(gamePath, "left4dead2", "scripts", "vscripts", "director_base_addon.nut");
            result.ScriptEntryFile = loose;
            result.ScriptEntryExists = File.Exists(loose);
            var scriptMods = result.Mods.Where(m => m.Enabled && m.HasScriptEntry).ToList();
            result.EnabledScriptEntryMods = scriptMods.Count;

            if (scriptMods.Count >= 2 && !result.ScriptEntryExists)
            {
                result.Warnings.Add($"有 {scriptMods.Count} 个已启用的脚本插件都带 director_base_addon.nut 入口，会互相覆盖：" +
                                    string.Join("、", scriptMods.Select(m => m.DisplayName)));
            }
            if (result.MissingEntries > 0)
                result.Warnings.Add($"addonlist.txt 里有 {result.MissingEntries} 条已启用记录对应的文件已不存在（退订残留）");

            return result;
        }

        private static ModItem BuildMod(string full, bool workshop, AddonListFile addonList, string cacheDir)
        {
            var info = new FileInfo(full);
            var item = new ModItem
            {
                FullPath = full,
                IsWorkshop = workshop,
                FileName = Path.GetFileName(full),
                Id = Path.GetFileNameWithoutExtension(full),
                AddonListKey = (workshop ? "workshop\\" : "") + Path.GetFileName(full),
                SizeBytes = info.Length,
                AddedTime = FileAddedTime(info),
            };

            string addonInfo = null;
            string title = null, author = null;
            byte[] imageBytes = null;
            var paths = new List<string>();

            try
            {
                using (var vpk = VpkReader.Open(full))
                {
                    item.FileCount = vpk.Entries.Count;
                    foreach (var e in vpk.Entries) paths.Add(e.Path);

                    addonInfo = vpk.ReadTextFile("addoninfo.txt");
                    var resolved = ResolveTitle(vpk, addonInfo);
                    title = resolved.title;
                    author = resolved.author;
                    imageBytes = TryReadImage(vpk);
                }
            }
            catch (Exception)
            {
                item.ParseFailed = true;
                item.Note = "损坏";
            }

            // 有些工坊包不带 addonimage，但 Steam 已经把预览图缓存到了
            // left4dead2/addons/workshop/<id>.jpg，这里用它补上。
            if (imageBytes == null && workshop)
                imageBytes = TryReadWorkshopPreview(full);

            if (imageBytes != null)
                item.ImagePath = SaveCacheImage(item.Id, imageBytes, cacheDir);

            item.Title = title;
            item.Author = author;

            var (cats, chars, hasScript, hasEntry, summary) = Classify(paths);
            item.Categories = cats;
            item.Characters = chars;
            item.HasScript = hasScript;
            item.HasScriptEntry = hasEntry;
            item.ContentSummary = summary;

            var entry = addonList.Find(item.AddonListKey);
            if (entry != null)
            {
                item.Enabled = entry.Enabled;
                item.InAddonList = true;
            }
            else
            {
                item.Enabled = true;
                item.InAddonList = false;
                if (!item.ParseFailed) item.Note = "新增";
            }

            if (!workshop)
            {
                // 如果同名 VPK 同时存在于 addons 根目录与 workshop 目录，认为它是本地直读副本。
                bool hasWorkshopCopy = false;
                try
                {
                    if (!string.IsNullOrEmpty(item.Id) && Regex.IsMatch(item.Id, "^\\d+$"))
                    {
                        string wsDir = Path.Combine(Path.GetDirectoryName(full) ?? "", "workshop");
                        hasWorkshopCopy = File.Exists(Path.Combine(wsDir, item.FileName));
                    }
                }
                catch { }

                item.IsLocalCopy = hasWorkshopCopy;
                item.Note = item.IsLocalCopy ? "本地直读" : "手动";
            }
            else if (string.IsNullOrEmpty(item.Note))
            {
                item.Note = "创意工坊";
            }

            return item;
        }

        /// <summary>文件落进 addons 的时间：优先创建时间；取不到（或明显异常）退回修改时间。</summary>
        private static DateTime FileAddedTime(FileInfo info)
        {
            try
            {
                var created = info.CreationTime;
                if (created > new DateTime(2000, 1, 1)) return created;
            }
            catch { }

            try { return info.LastWriteTime; }
            catch { return DateTime.MinValue; }
        }

        private static byte[] TryReadImage(VpkReader vpk)
        {
            foreach (var name in new[] { "addonimage.jpg", "addonimage.png", "addonimage.jpeg" })
            {
                if (vpk.TryGetEntry(name, out var e))
                {
                    var b = TryReadImageBytes(vpk, e);
                    if (b != null) return b;
                }
            }

            // 兼容一部分包把 addonimage 放在子目录的情况
            foreach (var e in vpk.Entries)
            {
                string file = Path.GetFileName(e.Path);
                if (string.IsNullOrEmpty(file)) continue;
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (!file.StartsWith("addonimage", StringComparison.OrdinalIgnoreCase)) continue;
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png") continue;

                var b = TryReadImageBytes(vpk, e);
                if (b != null) return b;
            }

            return null;
        }

        private static byte[] TryReadImageBytes(VpkReader vpk, VpkEntry e)
        {
            try
            {
                var b = vpk.ReadAllBytes(e);
                return (b != null && b.Length > 200) ? b : null;
            }
            catch { return null; }
        }

        private static byte[] TryReadWorkshopPreview(string vpkPath)
        {
            try
            {
                string dir = Path.GetDirectoryName(vpkPath);
                if (string.IsNullOrEmpty(dir)) return null;

                string id = Path.GetFileNameWithoutExtension(vpkPath);
                foreach (var ext in new[] { ".jpg", ".png", ".jpeg", ".gif" })
                {
                    string p = Path.Combine(dir, id + ext);
                    if (!File.Exists(p)) continue;

                    var b = File.ReadAllBytes(p);
                    if (b != null && b.Length > 200) return b;
                }
            }
            catch { }

            return null;
        }

        private static string SaveCacheImage(string id, byte[] bytes, string cacheDir)
        {
            try
            {
                Directory.CreateDirectory(cacheDir);
                string safe = string.Join("_", id.Split(Path.GetInvalidFileNameChars()));
                string ext = GuessImageExtension(bytes);
                string path = Path.Combine(cacheDir, safe + ext);
                // 简单的失效判断：文件不存在或长度不同则重写
                if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length)
                    File.WriteAllBytes(path, bytes);
                return path;
            }
            catch { return null; }
        }

        private static string GuessImageExtension(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 4) return ".jpg";
            if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return ".jpg";
            if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return ".png";
            if (bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46) return ".gif";
            if (bytes[0] == 0x42 && bytes[1] == 0x4D) return ".bmp";
            return ".jpg";
        }

        private static readonly string[] LangPreference = { "schinese", "tchinese", "english" };

        /// <summary>
        /// 标题解析：先看 addoninfo 的 addontitle（写了多条时优先带中文的那条）；
        /// 值是 #Token 时到 VPK 内的 resource/addon_&lt;语言&gt;.txt 里查，语言按简中→繁中→英文。
        /// </summary>
        private static (string title, string author) ResolveTitle(VpkReader vpk, string addonInfo)
        {
            string title = null, author = null;

            if (!string.IsNullOrEmpty(addonInfo))
            {
                var titles = Regex.Matches(addonInfo, "addontitle\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase)
                                  .Select(m => m.Groups[1].Value.Trim())
                                  .Where(v => v.Length > 0)
                                  .ToList();

                title = PreferChinese(titles);
                author = MatchValue(addonInfo, "addonauthor");
            }

            if (!string.IsNullOrEmpty(title) && title.StartsWith("#", StringComparison.Ordinal))
                title = LookupToken(vpk, title.Substring(1));

            // 有些作者只把标题写在本地化文件里，addoninfo 里干脆没有
            if (string.IsNullOrWhiteSpace(title))
                title = LookupToken(vpk, "AddonTitle");

            if (string.IsNullOrWhiteSpace(author))
                author = LookupToken(vpk, "AddonAuthor");

            return (title, author);
        }

        private static string PreferChinese(List<string> values)
        {
            foreach (var v in values)
                if (ModItem.HasChinese(v)) return v;

            return values.Count > 0 ? values[0] : null;
        }

        /// <summary>在 VPK 里的 resource/addon_&lt;语言&gt;.txt 中找 token，语言按简中→繁中→英文排序。</summary>
        private static string LookupToken(VpkReader vpk, string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var files = new List<(int rank, string path)>();
            foreach (var e in vpk.Entries)
            {
                string name = Path.GetFileName(e.Path).ToLowerInvariant();
                if (!name.StartsWith("addon_", StringComparison.Ordinal) ||
                    !name.EndsWith(".txt", StringComparison.Ordinal)) continue;

                string lang = name.Substring("addon_".Length, name.Length - "addon_".Length - 4);
                int rank = Array.IndexOf(LangPreference, lang);
                files.Add((rank < 0 ? 99 : rank, e.Path));
            }

            foreach (var item in files.OrderBy(x => x.rank))
            {
                string text;
                try { text = vpk.ReadTextFile(item.path); }
                catch { continue; }
                if (string.IsNullOrEmpty(text)) continue;

                var m = Regex.Match(text, "\"" + Regex.Escape(token) + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                if (!m.Success) continue;

                string v = m.Groups[1].Value.Trim();
                if (v.Length > 0 && !v.StartsWith("#", StringComparison.Ordinal)) return v;
            }

            return null;
        }

        private static string MatchValue(string text, string key)
        {
            var m = Regex.Match(text, key + "\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var v = m.Groups[1].Value.Trim();
            return string.IsNullOrWhiteSpace(v) ? null : v;
        }

        private static (List<string> cats, List<string> chars, bool script, bool entry, string summary) Classify(List<string> rawPaths)
        {
            var cats = new HashSet<string>();
            var chars = new HashSet<string>();
            bool script = false, entry = false;
            var topDirs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in rawPaths)
            {
                string pl = p.ToLowerInvariant();

                if (pl.StartsWith("scripts/")) { script = true; cats.Add("脚本"); }
                if (pl.EndsWith("scripts/vscripts/director_base_addon.nut")) entry = true;
                if (pl.StartsWith("maps/")) cats.Add("地图");
                if (pl.StartsWith("sound/")) cats.Add("音效");
                if (pl.StartsWith("particles/")) cats.Add("特效");
                if (pl.Contains("models/weapons") || pl.Contains("materials/models/weapons") || pl.Contains("/melee/")) cats.Add("武器");
                if (pl.Contains("/melee/")) cats.Add("近战");
                if (pl.Contains("survivors/survivor_") || pl.Contains("v_arms_") || pl.Contains("vgui/select_") || pl.Contains("s_panel_"))
                    cats.Add("角色皮肤");

                bool infectedPath = pl.Contains("/infected/");
                bool commonPath = pl.Contains("/infected/common");
                if (infectedPath) cats.Add("特感皮肤");
                if (commonPath) cats.Add("普通感染者");

                if (pl.Contains("xdreanims") || pl.Contains("_slot_") || pl.Contains("/anim_") || pl.Contains("xnim_"))
                    cats.Add("动画");
                if (pl.StartsWith("resource/ui") || pl.Contains("vgui/hud") || pl.Contains("l4d360ui") ||
                    pl.EndsWith(".vfont") || pl.Contains("closecaption"))
                    cats.Add("HUD/界面");
                if (pl.StartsWith("materials/")) cats.Add("材质");

                // 角色只按“皮肤类”特征归属（动画包不算角色皮肤，避免全员误报）
                bool charHit = false;
                foreach (var kv in CharMap)
                {
                    string k = kv.Key;
                    if (pl.Contains("survivors/survivor_" + k) || pl.Contains("v_arms_" + k) ||
                        pl.Contains("vgui/select_" + k) || pl.Contains("s_panel_" + k) ||
                        pl.Contains("s_panel_lobby_" + k) || pl.Contains("characters/" + k))
                    {
                        chars.Add(kv.Value);
                        cats.Add(kv.Value);
                        charHit = true;
                    }
                }
                if (charHit) cats.Add("角色皮肤");

                foreach (var kv in SpecialMap)
                {
                    if (pl.Contains("/infected/" + kv.Key))
                        cats.Add(kv.Value);
                }

                var seg = p.Split('/');
                if (seg.Length > 1)
                {
                    string key = seg[0] + "/" + seg[1];
                    topDirs[key] = topDirs.TryGetValue(key, out var c) ? c + 1 : 1;
                }
            }

            if (cats.Count == 0) cats.Add("其他");
            // 纯材质但没有模型时不单列"材质"，避免噪音
            if (cats.Count > 1) cats.Remove("材质");

            var ordered = cats.OrderBy(c => Array.IndexOf(CategoryOrder, c) is var i && i >= 0 ? i : 99).ToList();
            var charList = chars.OrderBy(c => c).ToList();

            string summary = string.Join("，", topDirs.OrderByDescending(kv => kv.Value).Take(6).Select(kv => kv.Key + " (" + kv.Value + ")"));
            return (ordered, charList, script, entry, summary);
        }
    }
}
