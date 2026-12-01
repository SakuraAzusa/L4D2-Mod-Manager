using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace L4D2ModManager.Core
{
    public sealed class WorkshopItem : System.ComponentModel.INotifyPropertyChanged
    {
        private string _thumbPath;
        private bool _isSubscribed;
        public string Id { get; set; }
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string PreviewUrl { get; set; }
        public string FileUrl { get; set; }
        public string FileName { get; set; }
        public long SizeBytes { get; set; }
        public int Subscriptions { get; set; }
        public string Creator { get; set; }
        public int FileType { get; set; }

        /// <summary>是否在本机 Steam 的订阅清单里（读本地文件得来，不代表 Steam 服务器状态）。</summary>
        public bool IsSubscribed
        {
            get => _isSubscribed;
            set
            {
                if (_isSubscribed == value) return;
                _isSubscribed = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSubscribed)));
            }
        }

        /// <summary>订阅时间（本地清单里的 time_subscribed），0 表示未知。</summary>
        public long TimeSubscribed { get; set; }

        /// <summary>Steam 清单里标了 disabled_locally（客户端里关掉了这个条目）。</summary>
        public bool DisabledLocally { get; set; }

        public string ThumbPath
        {
            get => _thumbPath;
            set
            {
                _thumbPath = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ThumbPath)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public string SizeText => ModItem.FormatSize(SizeBytes);
        public string SubsText => Subscriptions > 0 ? $"{Subscriptions:N0} 订阅" : "";
        public string DescriptionText => BbCode.ToPlain(Description);
        public string TypeText => FileType == 2 ? "合集" : "物品";
        public string PreviewUrlOrEmpty => PreviewUrl ?? "";
        public string SubscribedOnText => TimeSubscribed <= 0
            ? ""
            : DateTimeOffset.FromUnixTimeSeconds(TimeSubscribed).LocalDateTime.ToString("yyyy-MM-dd");
    }

    /// <summary>Steam 创意工坊：列表抓取、详情、下载（优先官方直链，其次 SteamCMD）。</summary>
    public static class WorkshopService
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) L4D2ModManager");
            return c;
        }

        public static string CacheDir => AppPaths.CacheDir;

        // ================= 浏览 =================

        public static async Task<List<WorkshopItem>> BrowseAsync(string query, string sortKey, int page,
            CancellationToken ct = default)
        {
            string url = "https://steamcommunity.com/workshop/browse/?appid=550" +
                         "&browsesort=" + Uri.EscapeDataString(sortKey) +
                         "&actualsort=" + Uri.EscapeDataString(sortKey) +
                         "&section=readytouseitems&days=90&p=" + page;
            if (!string.IsNullOrWhiteSpace(query))
                url += "&searchtext=" + Uri.EscapeDataString(query.Trim());

            string html = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(html, @"(?:sharedfiles/filedetails/\?id=|data-publishedfileid="")(\d+)"))
            {
                string id = m.Groups[1].Value;
                if (seen.Add(id)) ids.Add(id);
                if (ids.Count >= 30) break;
            }

            if (ids.Count == 0) return new List<WorkshopItem>();
            return await GetDetailsAsync(ids, ct).ConfigureAwait(false);
        }

        public static async Task<List<WorkshopItem>> GetDetailsAsync(IEnumerable<string> ids,
            CancellationToken ct = default)
        {
            // 订阅清单可能上百条，别在这里截断；每批 25 个请求，接口本身扛得住
            var list = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(400).ToList();
            var result = new Dictionary<string, WorkshopItem>(StringComparer.Ordinal);
            string lastError = null;

            // HttpClient 的超时是 10 分钟，这里单独给 30 秒：断网时别让「补详情」一直转圈
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            CancellationToken token = deadline.Token;

            foreach (var chunk in Chunk(list, 25))
            {
                string json = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    json = await RequestDetailsJsonAsync(chunk, token).ConfigureAwait(false);
                    if (IsJson(json)) break;
                    await Task.Delay(400, token).ConfigureAwait(false);   // 被限流时会返回空/HTML，等一下再试一次
                }
                if (!IsJson(json))
                {
                    lastError = "Steam 返回了空响应或非 JSON（常见于被限流），稍后再试。";
                    continue;
                }

                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("response", out var r) ||
                    !r.TryGetProperty("publishedfiledetails", out var arr)) continue;

                foreach (var d in arr.EnumerateArray())
                {
                    var item = new WorkshopItem
                    {
                        Id = Str(d, "publishedfileid"),
                        Title = Str(d, "title"),
                        Description = Str(d, "description"),
                        PreviewUrl = Str(d, "preview_url"),
                        FileUrl = Str(d, "file_url"),
                        FileName = Str(d, "filename"),
                        Creator = Str(d, "creator"),
                        SizeBytes = Num(d, "file_size"),
                        Subscriptions = (int)Num(d, "subscriptions"),
                        FileType = (int)Num(d, "file_type")
                    };
                    if (string.IsNullOrEmpty(item.Title)) continue;
                    result[item.Id] = item;
                }
            }

            // 一条都没拿到才算失败；个别批次出错就跳过，别让整页空掉
            if (result.Count == 0 && lastError != null && list.Count > 0)
                throw new InvalidOperationException(lastError);

            var ordered = new List<WorkshopItem>();
            foreach (var id in list)
                if (result.TryGetValue(id, out var it)) ordered.Add(it);
            return ordered;
        }

        private static async Task<string> RequestDetailsJsonAsync(List<string> chunk, CancellationToken ct)
        {
            var pairs = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("itemcount", chunk.Count.ToString())
            };
            for (int i = 0; i < chunk.Count; i++)
                pairs.Add(new KeyValuePair<string, string>("publishedfileids[" + i + "]", chunk[i]));

            using var content = new FormUrlEncodedContent(pairs);
            using var resp = await Http.PostAsync(
                "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/", content, ct)
                .ConfigureAwait(false);
            return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }

        private static bool IsJson(string text) =>
            !string.IsNullOrWhiteSpace(text) && text.TrimStart().StartsWith("{", StringComparison.Ordinal);

        private static IEnumerable<List<string>> Chunk(List<string> src, int size)
        {
            for (int i = 0; i < src.Count; i += size)
                yield return src.GetRange(i, Math.Min(size, src.Count - i));
        }

        private static string Str(JsonElement d, string name)
        {
            if (!d.TryGetProperty(name, out var p)) return null;
            return p.ValueKind switch
            {
                JsonValueKind.String => p.GetString(),
                JsonValueKind.Number => p.ToString(),
                _ => null
            };
        }

        private static long Num(JsonElement d, string name)
        {
            if (!d.TryGetProperty(name, out var p)) return 0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var v)) return v;
            if (p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), out var s)) return s;
            return 0;
        }

        // ================= 缩略图缓存 =================

        public static async Task<string> GetPreviewAsync(WorkshopItem item, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(item?.PreviewUrl)) return null;
            try
            {
                Directory.CreateDirectory(CacheDir);
                string file = Path.Combine(CacheDir, "ws_" + item.Id + ".img");
                if (File.Exists(file) && new FileInfo(file).Length > 512) return file;

                byte[] bytes = await Http.GetByteArrayAsync(item.PreviewUrl, ct).ConfigureAwait(false);
                if (bytes.Length < 512) return null;
                string tmp = file + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                File.Move(tmp, file, true);
                return file;
            }
            catch { return null; }
        }

        // ================= 下载 =================

        /// <summary>下载工坊条目到目标目录，返回保存的 VPK 路径。</summary>
        public static async Task<string> DownloadAsync(WorkshopItem item, string targetDir,
            string steamCmdPath, IProgress<string> progress, CancellationToken ct = default)
        {
            Directory.CreateDirectory(targetDir);
            string safeName = item.Id + ".vpk";

            if (!string.IsNullOrEmpty(item.FileUrl))
            {
                progress?.Report("直链下载中：" + item.Title);
                string tmp = Path.Combine(targetDir, safeName + ".part");
                try
                {
                    using (var resp = await Http.GetAsync(item.FileUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                               .ConfigureAwait(false))
                    {
                        resp.EnsureSuccessStatusCode();
                        await using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
                        await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
                    }

                    ValidateVpk(tmp);
                    string final = Path.Combine(targetDir, safeName);
                    File.Move(tmp, final, true);
                    return final;
                }
                catch
                {
                    // 取消或校验失败时别留下半截 .part
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    throw;
                }
            }

            // 无直链：SteamCMD
            string steamCmd = EnsureSteamCmdPath(steamCmdPath);
            if (steamCmd == null)
                throw new InvalidOperationException(
                    "这个条目没有官方直链，需要 SteamCMD 才能下载。请先在工坊窗口点「准备 SteamCMD」。");

            progress?.Report("SteamCMD 下载中（首次会较慢）：" + item.Title);
            string contentDir = Path.Combine(Path.GetDirectoryName(steamCmd), "steamapps", "workshop", "content", "550", item.Id);
            if (Directory.Exists(contentDir)) Directory.Delete(contentDir, true);

            var psi = new ProcessStartInfo(steamCmdPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(steamCmd)
            };
            foreach (var a in new[] { "+login", "anonymous", "+workshop_download_item", "550", item.Id, "+quit" })
                psi.ArgumentList.Add(a);

            string output = await RunAndCaptureAsync(psi, ct).ConfigureAwait(false);
            if (!Directory.Exists(contentDir))
            {
                if (output.IndexOf("File Not Found", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException(
                        "SteamCMD 拿不到这个条目的内容（常见于无下载内容、仅好友可见或已下架）。\n" +
                        "可以点「在浏览器打开」到工坊页手动订阅。");
                throw new InvalidOperationException("SteamCMD 未返回内容。输出：\n" + Tail(output));
            }

            var files = Directory.GetFiles(contentDir, "*", SearchOption.AllDirectories)
                .Where(IsVpk).OrderBy(x => x).ToList();
            if (files.Count == 0)
                throw new InvalidOperationException("下载内容里没有 VPK 文件。");

            string first = null;
            foreach (var v in files)
            {
                string dest = Path.Combine(targetDir, files.Count == 1
                    ? safeName
                    : Sanitize(item.Id + "_" + Path.GetFileNameWithoutExtension(v)) + ".vpk");
                File.Copy(v, dest, true);
                first ??= dest;
            }
            return first;
        }

        private static bool IsVpk(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                Span<byte> head = stackalloc byte[4];
                return fs.Read(head) == 4 && BitConverter.ToUInt32(head) == 0x55AA1234;
            }
            catch { return false; }
        }

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        private static void ValidateVpk(string path)
        {
            using var fs = File.OpenRead(path);
            Span<byte> head = stackalloc byte[4];
            if (fs.Read(head) < 4) throw new InvalidOperationException("下载文件为空。");
            uint sig = BitConverter.ToUInt32(head);
            if (sig != 0x55AA1234)
                throw new InvalidOperationException("下载内容不是 VPK（可能是压缩包或合集），已中止。");
        }

        private static async Task<string> RunAndCaptureAsync(ProcessStartInfo psi, CancellationToken ct)
        {
            using var p = new Process { StartInfo = psi };
            var sb = new StringBuilder();
            p.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
            return sb.ToString();
        }

        private static string Tail(string s)
        {
            if (string.IsNullOrEmpty(s)) return "(无输出)";
            var lines = s.Split('\n');
            return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 12)));
        }

        // ================= SteamCMD 准备 =================

        public static string EnsureSteamCmdPath(string configured)
        {
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;

            string auto = Path.Combine(AppPaths.SteamCmdDir, "steamcmd.exe");
            if (File.Exists(auto)) return auto;

            // 老版本装在 %APPDATA% 的，继续用，避免重复下载
            string legacy = Path.Combine(AppPaths.LegacyDir, "steamcmd", "steamcmd.exe");
            return File.Exists(legacy) ? legacy : null;
        }

        public static async Task<string> PrepareSteamCmdAsync(IProgress<string> progress,
            CancellationToken ct = default)
        {
            string dir = AppPaths.SteamCmdDir;
            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, "steamcmd.exe");

            if (!File.Exists(exe))
            {
                progress?.Report("下载 SteamCMD…");
                string zip = Path.Combine(dir, "steamcmd.zip");
                using (var resp = await Http.GetAsync(
                           "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip",
                           HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    await using var fs = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None);
                    await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
                }
                System.IO.Compression.ZipFile.ExtractToDirectory(zip, dir, true);
                try { File.Delete(zip); } catch { }
            }

            if (File.Exists(exe))
            {
                progress?.Report("首次初始化 SteamCMD（会下载运行库，请耐心等待）…");
                var psi = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = dir
                };
                psi.ArgumentList.Add("+quit");
                try { await RunAndCaptureAsync(psi, ct).ConfigureAwait(false); } catch { }
                return exe;
            }

            throw new InvalidOperationException("SteamCMD 解压失败。");
        }
    }

    /// <summary>把工坊简介里的 BBCode 转成可读纯文本。</summary>
    public static class BbCode
    {
        public static string ToPlain(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = s.Replace("\r\n", "\n").Replace("\r", "\n");
            s = Regex.Replace(s, @"\[img\][^\[]*\[/img\]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[img[^\]]*\][^\[]*\[/img\]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[url=([^\]]+)\](.*?)\[/url\]", "$2", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, @"\[url\](.*?)\[/url\]", "$1", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, @"\[h[1-6]\](.*?)\[/h[1-6]\]", "\n$1\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, @"\[\*\]", "· ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[/?(b|i|u|strike|spoiler|noparse|quote|code|list|table|tr|td|th|hr)\]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[[^\]]{0,40}\]", "");
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim();
        }
    }
}
