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
    public partial class WorkshopBrowser : UserControl
    {
        private List<WorkshopItem> _items = new List<WorkshopItem>();
        private WorkshopItem _detailItem;
        private int _page = 1;
        private bool _busy;
        private bool _pendingReload;
        private CancellationTokenSource _cts;

        // 本机 Steam 订阅清单里的 ID，只用来给列表打「已订阅」角标（纯本地读文件）
        private HashSet<string> _localSubIds = new HashSet<string>(StringComparer.Ordinal);

        private const int MaxPage = 99;

        public event EventHandler Downloaded;

        public WorkshopBrowser()
        {
            InitializeComponent();
            StatusText.Text = "点「浏览热门」或输入关键词搜索，才会连接 Steam 社区。";
            DetailTitle.Text = "还没选条目";
            DetailMeta.Text = "开始浏览后，这里显示简介、订阅数和大小。";
            Loaded += (s, e) => RefreshLocalState();
            Unloaded += (s, e) => { _cts?.Cancel(); DetachDetail(); };
        }

        public string AddonsDir { get; set; }
        public string SteamCmdPath { get; set; }

        /// <summary>读本机 Steam 的订阅清单，给列表打「已订阅」角标。纯本地操作，不联网。</summary>
        private void RefreshLocalState()
        {
            _localSubIds = SteamLocal.SubscribedIds();
            foreach (var item in _items)
                item.IsSubscribed = _localSubIds.Contains(item.Id);
        }

        private string SortKey()
        {
            if (SortBox.SelectedItem is ComboBoxItem it)
            {
                switch (it.Content?.ToString())
                {
                    case "最新": return "mostrecent";
                    case "好评": return "toprated";
                    case "订阅最多": return "mostsubscribed";
                }
            }
            return "trend";
        }

        private async Task LoadPageAsync()
        {
            if (!IsLoaded) return;
            if (_busy) { _pendingReload = true; return; }
            _busy = true;
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            EmptyPanel.Visibility = Visibility.Collapsed;
            SetBusy(true, "正在从 Steam 获取创意工坊列表…");
            RefreshLocalState();

            int page = _page;
            string keyword = SearchBox.Text;
            string sort = SortKey();
            var token = _cts.Token;

            // 网络不好时别干等 10 分钟：单次列表请求 25 秒就放弃
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));

            try
            {
                var items = await WorkshopService.BrowseAsync(keyword, sort, page, timeout.Token);
                foreach (var item in items) item.IsSubscribed = _localSubIds.Contains(item.Id);
                _items = items;
                ItemList.ItemsSource = _items;
                if (_page == page) PageBox.Text = page.ToString();
                StatusText.Text = items.Count > 0
                    ? $"本页 {items.Count} 个，选中查看详情。"
                    : "没有找到条目，换个关键词或翻页。";
                if (items.Count > 0) ItemList.SelectedIndex = 0;
                _ = LoadThumbsAsync(items, token);
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) return;   // 页面关掉或又发了新请求
                StatusText.Text = "请求超时：连不上 Steam 社区。";
                if (_items.Count == 0) EmptyPanel.Visibility = Visibility.Visible;
                MessageBox.Show(Window.GetWindow(this),
                    "等了 25 秒还没连上 Steam 创意工坊。\n\n" +
                    "先确认浏览器能打开 steamcommunity.com。用加速器时把本程序加进加速规则，" +
                    "或临时切成全局模式再试。",
                    "网络超时", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                StatusText.Text = "获取失败：" + ex.Message;
                if (_items.Count == 0) EmptyPanel.Visibility = Visibility.Visible;
                MessageBox.Show(Window.GetWindow(this),
                    "无法访问 Steam 创意工坊：\n" + ex.Message +
                    "\n\n需要能打开 steamcommunity.com。用加速器时，把本程序加进加速规则，" +
                    "或临时切成全局模式再试；没加速器就检查系统代理能不能访问。",
                    "网络错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _busy = false;
                SetBusy(false, null);
                if (_pendingReload)
                {
                    _pendingReload = false;
                    if (IsLoaded) _ = LoadPageAsync();
                }
            }
        }

        private async Task LoadThumbsAsync(List<WorkshopItem> items, CancellationToken ct)
        {
            using var gate = new SemaphoreSlim(6);
            var tasks = items.Select(async item =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    string p = await WorkshopService.GetPreviewAsync(item, ct).ConfigureAwait(false);
                    if (p != null)
                        await Dispatcher.InvokeAsync(() => item.ThumbPath = p);
                }
                catch { }
                finally { gate.Release(); }
            }).ToList();
            try { await Task.WhenAll(tasks); } catch { }
        }

        private void SetBusy(bool busy, string text)
        {
            BtnDownload.IsEnabled = !busy && ItemList.SelectedItem is WorkshopItem;
            if (text != null) StatusText.Text = text;
        }

        private void OnSearch(object sender, RoutedEventArgs e) => GoFirstPage();

        private void OnBrowse(object sender, RoutedEventArgs e) => GoFirstPage();

        private void OnSearchKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            GoFirstPage();
        }

        private void OnSortChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            GoFirstPage();
        }

        private void GoFirstPage()
        {
            _page = 1;
            PageBox.Text = "1";
            _ = LoadPageAsync();
        }

        private void OnReload(object sender, RoutedEventArgs e) => _ = LoadPageAsync();

        private void OnPrevPage(object sender, RoutedEventArgs e)
        {
            _page = ReadPageBox();
            if (_page <= 1) { PageBox.Text = "1"; return; }
            _page--;
            PageBox.Text = _page.ToString();
            _ = LoadPageAsync();
        }

        private void OnNextPage(object sender, RoutedEventArgs e)
        {
            _page = ReadPageBox();
            if (_page >= MaxPage) { PageBox.Text = MaxPage.ToString(); return; }
            _page++;
            PageBox.Text = _page.ToString();
            _ = LoadPageAsync();
        }

        // 只允许输入数字
        private void OnPagePreviewInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        // 首次点进页码框即全选，便于直接覆盖输入
        private void OnPagePreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (PageBox.IsKeyboardFocusWithin) return;
            PageBox.Focus();
            PageBox.SelectAll();
            e.Handled = true;
        }

        private void OnPageKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            CommitPage();
        }

        private void OnPageGotFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            PageBox.SelectAll();
        }

        private void OnPageLostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            // 点到翻页按钮时先只同步页码，交给按钮的加减逻辑去跳转，避免多拉一次列表
            if (e.NewFocus is DependencyObject next && PagerPanel.IsAncestorOf(next))
            {
                _page = ReadPageBox();
                PageBox.Text = _page.ToString();
                return;
            }
            CommitPage();
        }

        // 读输入框并夹到 1-99，非法时返回当前页
        private int ReadPageBox()
        {
            if (!int.TryParse(PageBox.Text?.Trim(), out int p)) return _page;
            return Math.Max(1, Math.Min(MaxPage, p));
        }

        private void CommitPage()
        {
            int p = ReadPageBox();
            PageBox.Text = p.ToString();
            if (p == _page) return;
            _page = p;
            _ = LoadPageAsync();
        }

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

            if (ItemList.SelectedItem is not WorkshopItem item)
            {
                DetailImage.Source = null;
                DetailTitle.Text = "选择左侧条目查看详情";
                DetailMeta.Text = "";
                DetailDesc.Text = "";
                BtnDownload.IsEnabled = false;
                return;
            }

            _detailItem = item;
            item.PropertyChanged += OnDetailItemChanged;

            DetailImage.Source = LoadBitmap(item.ThumbPath);
            DetailTitle.Text = item.Title;
            DetailMeta.Text = $"{item.SubsText}　·　{item.SizeText}　·　{item.TypeText}　·　ID {item.Id}" +
                              (string.IsNullOrEmpty(item.FileUrl) ? "　·　需 SteamCMD" : "　·　支持直链") +
                              (item.IsSubscribed ? "　·　已订阅" : "");
            DetailDesc.Text = string.IsNullOrWhiteSpace(item.DescriptionText)
                ? "（作者没有填写简介）"
                : item.DescriptionText;
            BtnDownload.IsEnabled = !_busy && !string.IsNullOrEmpty(AddonsDir);
            DownloadState.Text = "";
        }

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

        private async void OnPrepareSteamCmd(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            BtnDownload.IsEnabled = false;
            try
            {
                var progress = new Progress<string>(msg =>
                {
                    DownloadState.Text = msg;
                    StatusText.Text = msg;
                });
                string exe = await WorkshopService.PrepareSteamCmdAsync(progress);
                SteamCmdPath = exe;
                StatusText.Text = "SteamCMD 已就绪，无直链条目也能下载。";
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "SteamCMD 准备失败：\n" + ex.Message, "SteamCMD",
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
