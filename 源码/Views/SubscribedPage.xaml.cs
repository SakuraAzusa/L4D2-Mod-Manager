using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using L4D2ModManager.Core;

namespace L4D2ModManager.Views
{
    /// <summary>
    /// 「我的订阅」页：只读本机 Steam 的订阅清单，不登录、不联网写入，也不改 Steam 的任何文件。
    /// 清单先读本地，标题 / 封面 / 大小再按 ID 去社区补——补不到也照样能看 ID 和订阅日期。
    /// </summary>
    public partial class SubscribedPage : UserControl
    {
        private List<WorkshopItem> _all = new List<WorkshopItem>();
        private WorkshopItem _detailItem;
        private bool _busy;
        private bool _loadedOnce;
        private CancellationTokenSource _cts;
        private SteamAccount _account;
        private CancellationTokenSource _batchCts;

        public event EventHandler Downloaded;

        /// <summary>批量下载并要求开启「仅本地读取」时通知外面（主窗口负责真正切模式）。</summary>
        public event EventHandler AddonsOnlyRequested;

        public SubscribedPage()
        {
            InitializeComponent();
            StatusText.Text = "订阅清单直接从本机 Steam 读，不需要登录，也不联网。";
            Unloaded += (s, e) => _cts?.Cancel();
        }

        public string AddonsDir { get; set; }
        public string SteamCmdPath { get; set; }

        /// <summary>切到这一页时调用：第一次进来才读盘 / 补详情，之后保持现状等用户点刷新。</summary>
        public void Activate()
        {
            if (_loadedOnce) return;
            _ = LoadAsync();
        }

        private void OnReload(object sender, RoutedEventArgs e) => _ = LoadAsync();

        // ================= 批量下载 =================

        private async void OnDownloadAll(object sender, RoutedEventArgs e) =>
            await DownloadAllAsync(enableAddonsOnly: false);

        private async void OnDownloadAllAddonsOnly(object sender, RoutedEventArgs e) =>
            await DownloadAllAsync(enableAddonsOnly: true);

        private void OnStopBatch(object sender, RoutedEventArgs e) => _batchCts?.Cancel();

        /// <summary>把还没落地的订阅逐个下载到 addons；可选下载完直接切「仅本地读取」。</summary>
        private async Task DownloadAllAsync(bool enableAddonsOnly)
        {
            if (_busy || _all.Count == 0) return;
            if (string.IsNullOrEmpty(AddonsDir))
            {
                MessageBox.Show(Window.GetWindow(this), "没有拿到 addons 目录，请先在 Mods 页选游戏目录。", "全部下载");
                return;
            }

            var todo = _all.Where(x => !AlreadyInAddons(x.Id)).ToList();
            int existing = _all.Count - todo.Count;
            if (todo.Count == 0 && existing == 0) return;

            string title = enableAddonsOnly ? "全部下载 + 仅本地读取" : "全部下载";
            string message = $"要下载 {todo.Count} 个条目到 addons" +
                             (existing > 0 ? $"（另外 {existing} 个已经在 addons 里，会跳过）" : "") + "。\n\n" +
                             "没有官方直链的条目要走 SteamCMD，会慢一些，也可能失败——失败的不影响其他条目。";
            if (enableAddonsOnly)
                message += "\n\n下载完会把所有工坊项在 addonlist 里设为禁用（仅本地读取），文件不会删。";
            message += "\n\n继续吗？";

            if (MessageBox.Show(Window.GetWindow(this), message, title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _busy = true;
            _batchCts = new CancellationTokenSource();
            var token = _batchCts.Token;
            SetBatchRunning(true);

            int ok = 0, failed = 0;
            string lastError = null;
            bool cancelled = false;

            try
            {
                for (int i = 0; i < todo.Count; i++)
                {
                    if (token.IsCancellationRequested) { cancelled = true; break; }

                    var item = todo[i];
                    StatusText.Text = $"正在下载 {i + 1}/{todo.Count}：{item.Title}";
                    if (ReferenceEquals(ItemList.SelectedItem, item)) DownloadState.Text = "下载中…";

                    try
                    {
                        var progress = new Progress<string>(msg => DownloadState.Text = msg);
                        await WorkshopService.DownloadAsync(item, AddonsDir, SteamCmdPath, progress, token);
                        ok++;
                        if (ReferenceEquals(ItemList.SelectedItem, item)) DownloadState.Text = "已下载";
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        lastError = ex.Message;
                    }
                }
            }
            finally
            {
                _busy = false;
                _batchCts?.Dispose();
                _batchCts = null;
                SetBatchRunning(false);
            }

            var parts = new List<string> { $"新增 {ok}" };
            if (existing > 0) parts.Add($"已存在 {existing}");
            if (failed > 0) parts.Add($"失败 {failed}");
            if (cancelled) parts.Add("已手动停止");

            StatusText.Text = "批量下载结束：" + string.Join("，", parts);
            if (!string.IsNullOrEmpty(lastError))
                StatusText.Text += "（最后一次失败：" + lastError + "）";

            // 要切「仅本地读取」时由主窗口统一重扫一次，这里就不要再触发一轮
            bool willEnable = enableAddonsOnly && !cancelled && ok + existing > 0;
            if (ok > 0 && !willEnable) Downloaded?.Invoke(this, EventArgs.Empty);

            if (!enableAddonsOnly) return;

            if (willEnable)
            {
                StatusText.Text += "　|　正在开启仅本地读取…";
                AddonsOnlyRequested?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                StatusText.Text += "　|　没有可用的本地文件，先不开启仅本地读取。";
            }
        }

        private void SetBatchRunning(bool running)
        {
            BtnDownloadAll.IsEnabled = !running;
            BtnDownloadAllLocal.IsEnabled = !running;
            BtnStopBatch.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            BtnDownload.IsEnabled = !running && ItemList.SelectedItem is WorkshopItem;
            if (running) DownloadState.Text = "";
        }

        /// <summary>addons 里已经有这个条目了吗（下载按 &lt;id&gt;.vpk 或 &lt;id&gt;_xxx.vpk 命名）。</summary>
        private bool AlreadyInAddons(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(AddonsDir) || !Directory.Exists(AddonsDir)) return false;
                if (File.Exists(Path.Combine(AddonsDir, id + ".vpk"))) return true;
                return Directory.GetFiles(AddonsDir, id + "_*.vpk").Length > 0;
            }
            catch { return false; }
        }

        private async Task LoadAsync()
        {
            if (!IsLoaded || _busy) return;

            _busy = true;
            _loadedOnce = true;
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            SetBusy(true, "正在读本机 Steam 的订阅清单…");
            EmptyPanel.Visibility = Visibility.Collapsed;
            DownloadState.Text = "";

            _account = SteamLocal.CurrentAccount();
            if (_account == null)
            {
                ShowEmpty("没找到 Steam 账号",
                    SteamLocal.SteamRoot == null
                        ? "这台机器上没找到 Steam 安装目录。\n订阅清单存在 Steam 客户端里，没有 Steam 就读不到；工坊的浏览和下载不受影响。"
                        : "找到了 Steam（" + SteamLocal.SteamRoot + "），但它还没登录过账号。\n先在 Steam 里登录一次，再回来点「重新读取」。");
                AccountText.Text = "";
                SetBusy(false, "没有可读的 Steam 账号。");
                _busy = false;
                return;
            }

            AccountText.Text = "账号：" + _account.DisplayName;
            AccountText.ToolTip = Path.Combine(SteamLocal.SteamRoot ?? "", "userdata", _account.AccountId);

            var subs = SteamLocal.Subscriptions(_account, out string source, out long lastUpdated);
            if (subs.Count == 0)
            {
                ShowEmpty("这个账号还没有 L4D2 订阅",
                    "在 Steam 里订阅过的创意工坊条目会写进本地清单。\n订阅之后回到这里点「重新读取」就能看到。");
                SetBusy(false, "订阅清单是空的。");
                _busy = false;
                return;
            }

            // 先用本地清单铺一屏，网络慢也能看到订阅和日期
            _all = subs
                .OrderByDescending(s => s.TimeSubscribed)
                .Select(s => new WorkshopItem
                {
                    Id = s.Id,
                    Title = "工坊条目 " + s.Id,
                    IsSubscribed = true,
                    TimeSubscribed = s.TimeSubscribed,
                    DisabledLocally = s.DisabledLocally
                })
                .ToList();
            ApplyFilter();
            SetBusy(true, $"本地清单 {subs.Count} 条，正在向 Steam 补详情…");

            try
            {
                var details = await WorkshopService.GetDetailsAsync(_all.Select(x => x.Id), token);
                var byId = details.ToDictionary(d => d.Id, StringComparer.Ordinal);

                foreach (var item in _all)
                {
                    if (!byId.TryGetValue(item.Id, out var detail)) continue;
                    item.Title = detail.Title;
                    item.Description = detail.Description;
                    item.PreviewUrl = detail.PreviewUrl;
                    item.FileUrl = detail.FileUrl;
                    item.FileName = detail.FileName;
                    item.Creator = detail.Creator;
                    item.SizeBytes = detail.SizeBytes;
                    item.Subscriptions = detail.Subscriptions;
                    item.FileType = detail.FileType;
                }

                ApplyFilter();
                _ = LoadThumbsAsync(_all, token);

                int missing = _all.Count(x => x.Title.StartsWith("工坊条目 ", StringComparison.Ordinal));
                string updated = lastUpdated > 0
                    ? "清单更新于 " + DateTimeOffset.FromUnixTimeSeconds(lastUpdated).LocalDateTime.ToString("MM-dd HH:mm")
                    : "";
                SourceText.Text = updated;
                SourceText.ToolTip = source;

                StatusText.Text = $"共 {_all.Count} 条订阅" +
                                  (missing > 0 ? $"，其中 {missing} 条补不到详情（可能已下架）" : "") +
                                  "。点条目看详情，也可以直接下载到 addons。";
            }
            catch (OperationCanceledException)
            {
                // 我们自己点了刷新 / 切走页面：静默；若是补详情超时，提示一下，列表照样能用
                if (!token.IsCancellationRequested)
                    StatusText.Text = $"本地清单 {_all.Count} 条；补详情超时了，点「重新读取」再试一次。";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"本地清单 {_all.Count} 条；补详情失败：{DescribeError(ex)}";
            }
            finally
            {
                _busy = false;
                SetBusy(false, null);
            }
        }

        /// <summary>把网络异常翻译成一句人话，别把 Socket 异常原文糊到状态栏。</summary>
        private static string DescribeError(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (e is System.Net.Sockets.SocketException || e is System.Net.Http.HttpRequestException
                    || e is System.Net.WebException)
                    return "连不上 Steam 接口（api.steampowered.com），检查网络或加速器。";
                if (e is TaskCanceledException || e is TimeoutException)
                    return "请求超时，网络太慢了。";
            }
            return ex.Message;
        }

        private void ShowEmpty(string title, string hint)
        {
            _all = new List<WorkshopItem>();
            ApplyFilter();
            EmptyTitle.Text = title;
            EmptyHint.Text = hint;
            EmptyPanel.Visibility = Visibility.Visible;
            SourceText.Text = "";
        }

        private void SetBusy(bool busy, string text)
        {
            BtnDownload.IsEnabled = !busy && ItemList.SelectedItem is WorkshopItem;
            if (text != null) StatusText.Text = text;
        }

        private void ApplyFilter()
        {
            string keyword = FilterBox?.Text?.Trim();
            var view = string.IsNullOrEmpty(keyword)
                ? _all
                : _all.Where(x => (x.Title ?? "").IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                                  || x.Id.Contains(keyword)).ToList();

            ItemList.ItemsSource = null;
            ItemList.ItemsSource = view;

            if (view.Count > 0) ItemList.SelectedIndex = 0;
            else
            {
                ItemList.SelectedItem = null;
                ShowSelectedDetail();
            }

            if (_all.Count > 0 && !string.IsNullOrEmpty(keyword))
                StatusText.Text = $"共 {_all.Count} 条，筛出 {view.Count} 条";
        }

        private void OnFilterChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

        private async Task LoadThumbsAsync(List<WorkshopItem> items, CancellationToken ct)
        {
            using var gate = new SemaphoreSlim(6);
            var tasks = items.Select(async item =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    string path = await WorkshopService.GetPreviewAsync(item, ct).ConfigureAwait(false);
                    if (path != null)
                        await Dispatcher.InvokeAsync(() => item.ThumbPath = path);
                }
                catch { }
                finally { gate.Release(); }
            }).ToList();
            try { await Task.WhenAll(tasks); } catch { }
        }

        // ================= 列表 / 详情 =================

        private static BitmapImage LoadBitmap(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private void DetachDetail()
        {
            if (_detailItem != null) _detailItem.PropertyChanged -= OnDetailItemChanged;
            _detailItem = null;
        }

        private void OnDetailItemChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(WorkshopItem.ThumbPath)) return;
            if (sender is not WorkshopItem item || !ReferenceEquals(item, _detailItem)) return;
            var bmp = LoadBitmap(item.ThumbPath);
            if (bmp != null) Dispatcher.InvokeAsync(() => DetailImage.Source = bmp);
        }

        private void OnItemSelected(object sender, SelectionChangedEventArgs e)
        {
            DetachDetail();

            if (ItemList.SelectedItem is WorkshopItem item)
            {
                _detailItem = item;
                item.PropertyChanged += OnDetailItemChanged;
                DownloadState.Text = "";
            }

            ShowSelectedDetail();
        }

        private void ShowSelectedDetail()
        {
            if (ItemList.SelectedItem is not WorkshopItem item)
            {
                DetailImage.Source = null;
                DetailTitle.Text = "选择左侧条目查看详情";
                DetailMeta.Text = _all.Count == 0 ? "" : "没有匹配的条目。";
                DetailDesc.Text = "";
                BtnDownload.IsEnabled = false;
                return;
            }

            DetailImage.Source = LoadBitmap(item.ThumbPath);
            DetailTitle.Text = item.Title;
            DetailMeta.Text = string.Join("　·　", new[]
            {
                string.IsNullOrEmpty(item.SubsText) ? null : item.SubsText,
                item.SizeBytes > 0 ? item.SizeText : "大小未知",
                item.TypeText,
                "ID " + item.Id,
                string.IsNullOrEmpty(item.SubscribedOnText) ? null : "订阅于 " + item.SubscribedOnText,
                string.IsNullOrEmpty(item.FileUrl) ? "需 SteamCMD" : "支持直链",
                item.DisabledLocally ? "客户端里已停用" : null
            }.Where(x => x != null));

            DetailDesc.Text = string.IsNullOrWhiteSpace(item.DescriptionText)
                ? "（没有简介，或还没从社区取到。可以点「浏览器打开」看工坊页。）"
                : item.DescriptionText;

            BtnDownload.IsEnabled = !_busy && !string.IsNullOrEmpty(AddonsDir);
        }

        // ================= 下载 / 打开 =================

        private void OnOpenBrowser(object sender, RoutedEventArgs e)
        {
            if (ItemList.SelectedItem is not WorkshopItem item) return;
            try
            {
                Process.Start(new ProcessStartInfo(
                    "https://steamcommunity.com/sharedfiles/filedetails/?id=" + item.Id)
                { UseShellExecute = true });
            }
            catch { }
        }

        private async void OnDownload(object sender, RoutedEventArgs e)
        {
            if (_busy || ItemList.SelectedItem is not WorkshopItem item) return;
            if (string.IsNullOrEmpty(AddonsDir))
            {
                MessageBox.Show(Window.GetWindow(this), "没有拿到 addons 目录，请先在 Mods 页刷新。", "下载");
                return;
            }

            _busy = true;
            BtnDownload.IsEnabled = false;
            DownloadState.Text = "准备下载…";

            try
            {
                var progress = new Progress<string>(msg =>
                {
                    DownloadState.Text = msg;
                    StatusText.Text = msg;
                });
                string saved = await WorkshopService.DownloadAsync(item, AddonsDir, SteamCmdPath, progress);

                if (!string.IsNullOrEmpty(item.ThumbPath) && File.Exists(item.ThumbPath))
                {
                    try
                    {
                        Directory.CreateDirectory(WorkshopService.CacheDir);
                        File.Copy(item.ThumbPath, Path.Combine(WorkshopService.CacheDir, item.Id + ".jpg"), true);
                    }
                    catch { }
                }

                DownloadState.Text = "已下载：" + Path.GetFileName(saved);
                Downloaded?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                DownloadState.Text = "下载失败";
                MessageBox.Show(Window.GetWindow(this), "下载失败：\n" + ex.Message, "下载",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _busy = false;
                BtnDownload.IsEnabled = ItemList.SelectedItem is WorkshopItem;
            }
        }
    }
}
