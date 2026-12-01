using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace L4D2ModManager.Views
{
    public partial class WorkshopPage : UserControl
    {
        /// <summary>下载完成后转发，让主窗口重新扫描。</summary>
        public event EventHandler Downloaded;

        /// <summary>「我的订阅」批量下载完，请求主窗口开启「仅本地读取」。</summary>
        public event EventHandler AddonsOnlyRequested;

        public WorkshopPage()
        {
            InitializeComponent();
            Browser.Downloaded += (s, e) => Downloaded?.Invoke(this, EventArgs.Empty);
            Subscribed.Downloaded += (s, e) => Downloaded?.Invoke(this, EventArgs.Empty);
            Subscribed.AddonsOnlyRequested += (s, e) => AddonsOnlyRequested?.Invoke(this, EventArgs.Empty);
        }

        public void SetContext(string gamePath, string steamCmdPath)
        {
            string addons = string.IsNullOrWhiteSpace(gamePath)
                ? null
                : Path.Combine(gamePath, "left4dead2", "addons");

            Browser.AddonsDir = addons;
            Browser.SteamCmdPath = steamCmdPath;
            Subscribed.AddonsDir = addons;
            Subscribed.SteamCmdPath = steamCmdPath;

            TargetText.Text = addons == null
                ? "先在 Mods 页选游戏目录"
                : "下载到 left4dead2\\addons";
        }

        private void OnShowBrowse(object sender, RoutedEventArgs e) => Switch(subscribed: false);

        private void OnShowSubscribed(object sender, RoutedEventArgs e) => Switch(subscribed: true);

        private void Switch(bool subscribed)
        {
            Subscribed.Visibility = subscribed ? Visibility.Visible : Visibility.Collapsed;
            Browser.Visibility = subscribed ? Visibility.Collapsed : Visibility.Visible;

            BtnBrowse.Style = subscribed ? null : (Style)FindResource("AccentButton");
            BtnSubscribed.Style = subscribed ? (Style)FindResource("AccentButton") : null;

            HeaderHint.Text = subscribed
                ? "只读本机 Steam 的订阅清单 · 不登录 · 不改 Steam 数据"
                : "搜索 · 预览 · 下载到本地";

            // 第一次切过来才读盘 / 联网补详情
            if (subscribed) Subscribed.Activate();
        }
    }
}
