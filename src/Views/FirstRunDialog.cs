using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace L4D2ModManager.Views
{
    /// <summary>首次启动提示：介绍功能，并说明配置与缓存的落盘位置。</summary>
    public static class FirstRunDialog
    {
        public static void Show(Window owner, string version, string dataDir)
        {
            var win = new Window
            {
                Title = "欢迎使用 L4D2 Mod Manager",
                Width = 560,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Application.Current.TryFindResource("BrushPanel") as Brush,
                Foreground = Application.Current.TryFindResource("BrushText") as Brush,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                ShowInTaskbar = false
            };

            var root = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = "L4D2 Mod Manager",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = version,
                FontSize = 11,
                Margin = new Thickness(8, 4, 0, 0),
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            root.Children.Add(titleRow);

            root.Children.Add(new TextBlock
            {
                Text = "第一次使用的话，先看这几件事：",
                Margin = new Thickness(0, 10, 0, 8),
                Foreground = Application.Current.TryFindResource("BrushSub") as Brush
            });

            string[] features =
            {
                "Mods 页扫描 addons 与工坊 VPK，勾选即启停，写进 addonlist.txt",
                "顶部「仅本地读取」让游戏只挂载本地 addons，启动时不用等工坊下载",
                "来源页管理本地 mod、SourceMod 外部插件，并可添加 -insecure 启动项",
                "创意工坊页可以直接浏览、预览、下载地图与 mod 到 addons",
                "配置页内置 cfg 编辑器，改画质、键位不用再翻文件夹"
            };
            foreach (var f in features)
            {
                root.Children.Add(new TextBlock
                {
                    Text = "·  " + f,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 5),
                    LineHeight = 19,
                    Foreground = Application.Current.TryFindResource("BrushText") as Brush
                });
            }

            var pathBox = new Border
            {
                Background = Application.Current.TryFindResource("BrushPanel2") as Brush,
                BorderBrush = Application.Current.TryFindResource("BrushBorder") as Brush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 14, 0, 0)
            };
            var pathPanel = new StackPanel();
            pathPanel.Children.Add(new TextBlock
            {
                Text = "配置与缓存位置",
                FontSize = 11,
                Foreground = Application.Current.TryFindResource("BrushSub") as Brush
            });
            pathPanel.Children.Add(new TextBlock
            {
                Text = dataDir,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11
            });
            pathPanel.Children.Add(new TextBlock
            {
                Text = "设置、预览图缓存、备份和 SteamCMD 都在这里，跟着游戏目录走；换机时连同游戏目录一起拷走即可。",
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush
            });
            pathBox.Child = pathPanel;
            root.Children.Add(pathBox);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            var open = new Button { Content = "打开数据目录", MinWidth = 0, Padding = new Thickness(12, 0, 12, 0) };
            open.Click += (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(dataDir);
                    Process.Start(new ProcessStartInfo(dataDir) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(win, "打不开目录：\n" + ex.Message, "数据目录");
                }
            };

            var ok = new Button
            {
                Content = "开始使用",
                Width = 96,
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = true,
                IsCancel = true
            };
            ok.Click += (s, e) => win.Close();

            buttons.Children.Add(open);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);

            win.Content = root;
            win.ShowDialog();
        }
    }
}
