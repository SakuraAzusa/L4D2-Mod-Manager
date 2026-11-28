using System;
using System.IO;
using System.Windows.Controls;

namespace L4D2ModManager.Views
{
    public partial class WorkshopPage : UserControl
    {
        /// <summary>下载完成后转发，让主窗口重新扫描。</summary>
        public event EventHandler Downloaded;

        public WorkshopPage()
        {
            InitializeComponent();
            Browser.Downloaded += (s, e) => Downloaded?.Invoke(this, EventArgs.Empty);
        }

        public void SetContext(string gamePath, string steamCmdPath)
        {
            string addons = string.IsNullOrWhiteSpace(gamePath)
                ? null
                : Path.Combine(gamePath, "left4dead2", "addons");

            Browser.AddonsDir = addons;
            Browser.SteamCmdPath = steamCmdPath;

            TargetText.Text = addons == null
                ? "先在 Mods 页选游戏目录"
                : "下载到 left4dead2\\addons";
        }
    }
}
