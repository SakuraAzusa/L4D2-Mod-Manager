using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace L4D2ModManager.Core
{
    /// <summary>Steam 客户端里记录的一个账号（来自 config/loginusers.vdf）。</summary>
    public sealed class SteamAccount
    {
        public string SteamId64 { get; set; }
        public string AccountId { get; set; }        // userdata 目录名，SteamID64 去掉高位
        public string AccountName { get; set; }
        public string PersonaName { get; set; }
        public bool MostRecent { get; set; }
        public long Timestamp { get; set; }

        public string DisplayName =>
            string.IsNullOrWhiteSpace(PersonaName) ? AccountName : $"{PersonaName}（{AccountName}）";
    }

    /// <summary>一条创意工坊订阅。</summary>
    public sealed class SteamSubscription
    {
        public string Id { get; set; }
        public long TimeSubscribed { get; set; }
        public bool DisabledLocally { get; set; }

        public string TimeText => TimeSubscribed <= 0
            ? ""
            : DateTimeOffset.FromUnixTimeSeconds(TimeSubscribed).LocalDateTime.ToString("yyyy-MM-dd");
    }

    /// <summary>
    /// 直接从本机 Steam 的数据文件里读「已订阅」清单，不需要账号密码、也不需要联网：
    /// config/loginusers.vdf 找当前账号 → userdata/&lt;账号&gt;/ugc/550_subscriptions.vdf 拿订阅列表。
    /// </summary>
    public static class SteamLocal
    {
        public const int L4D2AppId = 550;

        private static string _root;
        private static bool _rootProbed;

        /// <summary>Steam 安装目录；没装或没找到返回 null。</summary>
        public static string SteamRoot
        {
            get
            {
                if (!_rootProbed)
                {
                    _root = FindSteamRoot();
                    _rootProbed = true;
                }
                return _root;
            }
        }

        public static void ResetCache()
        {
            _rootProbed = false;
            _root = null;
        }

        private static string FindSteamRoot()
        {
            var candidates = new List<string>();

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    Add(candidates, key?.GetValue("SteamPath") as string);
            }
            catch { }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                    Add(candidates, key?.GetValue("InstallPath") as string);
            }
            catch { }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam"))
                    Add(candidates, key?.GetValue("InstallPath") as string);
            }
            catch { }

            candidates.Add(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            candidates.Add(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));

            return candidates.FirstOrDefault(IsSteamRoot);

            void Add(List<string> list, string path)
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                // 注册表里可能存成 d:/program files (x86)/steam
                list.Add(path.Replace('/', '\\').TrimEnd('\\'));
            }
        }

        private static bool IsSteamRoot(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path)
                       && Directory.Exists(Path.Combine(path, "userdata"))
                       && File.Exists(Path.Combine(path, "steam.exe"));
            }
            catch { return false; }
        }

        /// <summary>loginusers.vdf 里记住的账号，最近使用的排在前面。</summary>
        public static List<SteamAccount> Accounts()
        {
            var list = new List<SteamAccount>();
            string root = SteamRoot;
            if (root == null) return list;

            var users = Vdf.ParseFile(Path.Combine(root, "config", "loginusers.vdf"))["users"];
            if (users?.Children == null) return list;

            foreach (var pair in users.Children)
            {
                var node = pair.Value;
                if (node?.Children == null) continue;

                string id64 = pair.Key;
                list.Add(new SteamAccount
                {
                    SteamId64 = id64,
                    AccountId = ToAccountId(id64),
                    AccountName = node.Get("AccountName"),
                    PersonaName = node.Get("PersonaName"),
                    MostRecent = node.GetBool("MostRecent"),
                    Timestamp = node.GetLong("timestamp")
                });
            }

            return list
                .Where(a => !string.IsNullOrEmpty(a.AccountId))
                .OrderByDescending(a => a.MostRecent)
                .ThenByDescending(a => a.Timestamp)
                .ToList();
        }

        /// <summary>Steam 客户端上一次登录的账号（也就是现在登录着的那个）。</summary>
        public static SteamAccount CurrentAccount() => Accounts().FirstOrDefault();

        /// <summary>SteamID64 → userdata 目录名（账号号）。</summary>
        public static string ToAccountId(string steamId64)
        {
            const ulong IndividualBase = 76561197960265728UL;
            if (!ulong.TryParse(steamId64, out ulong id) || id < IndividualBase) return null;
            return (id - IndividualBase).ToString();
        }

        public static string UserDataDir(SteamAccount account)
        {
            string root = SteamRoot;
            if (root == null || account == null) return null;
            return Path.Combine(root, "userdata", account.AccountId);
        }

        /// <summary>
        /// 读某个账号的 L4D2 订阅清单。优先新版 ugc\550_subscriptions.vdf，
        /// 退回旧版 ugc\550\subscribed_file_ids.txt；两条都没有就返回空表。
        /// </summary>
        public static List<SteamSubscription> Subscriptions(SteamAccount account, out string source, out long lastUpdated)
        {
            source = null;
            lastUpdated = 0;
            var list = new List<SteamSubscription>();
            string userData = UserDataDir(account);
            if (userData == null) return list;

            // 1) 新版：userdata\<账号>\ugc\550_subscriptions.vdf
            string vdf = Path.Combine(userData, "ugc", L4D2AppId + "_subscriptions.vdf");
            if (File.Exists(vdf))
            {
                var block = Vdf.ParseFile(vdf)["subscribedfiles"];
                if (block?.Children != null)
                {
                    lastUpdated = block.GetLong("time_last_updated");
                    foreach (var pair in block.Children)
                    {
                        var node = pair.Value;
                        if (node?.Children == null) continue;         // 跳过 appid / time_last_updated
                        string id = node.Get("publishedfileid");
                        if (string.IsNullOrWhiteSpace(id)) continue;
                        list.Add(new SteamSubscription
                        {
                            Id = id,
                            TimeSubscribed = node.GetLong("time_subscribed"),
                            DisabledLocally = node.GetBool("disabled_locally")
                        });
                    }
                    if (list.Count > 0)
                    {
                        source = vdf;
                        return list;
                    }
                }
            }

            // 2) 旧版：userdata\<账号>\ugc\550\subscribed_file_ids.txt
            string txt = Path.Combine(userData, "ugc", L4D2AppId.ToString(), "subscribed_file_ids.txt");
            if (File.Exists(txt))
            {
                try
                {
                    foreach (var line in File.ReadAllLines(txt))
                    {
                        string id = line.Trim();
                        if (id.Length >= 4 && id.All(char.IsDigit))
                            list.Add(new SteamSubscription { Id = id });
                    }
                }
                catch { }
                if (list.Count > 0) source = txt;
            }

            return list;
        }

        /// <summary>本地清单里「还在订阅」的 ID 集合，用来给工坊条目标状态。</summary>
        public static HashSet<string> SubscribedIds()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var account = CurrentAccount();
            if (account == null) return ids;
            foreach (var sub in Subscriptions(account, out _, out _))
                ids.Add(sub.Id);
            return ids;
        }
    }
}
