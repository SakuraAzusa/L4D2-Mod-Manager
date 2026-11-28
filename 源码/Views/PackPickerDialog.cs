using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using L4D2ModManager.Core;

namespace L4D2ModManager.Views
{
    /// <summary>多包插件包（JSGME 的 JS-MODS 那种）：勾选要装哪几个。</summary>
    public static class PackPickerDialog
    {
        /// <summary>确定：返回勾选的包；取消：null。</summary>
        public static List<PluginPack> Pick(Window owner, IList<PluginPack> packs)
        {
            var win = new Window
            {
                Title = "选择要安装的包",
                Width = 560,
                Height = 520,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Application.Current.TryFindResource("BrushPanel") as Brush,
                Foreground = Application.Current.TryFindResource("BrushText") as Brush,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                ShowInTaskbar = false
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(new TextBlock
            {
                Text = "发现 " + packs.Count + " 个可安装的包",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13
            });
            head.Children.Add(new TextBlock
            {
                Text = "这个整合包里装的是独立的包，勾哪个装哪个。默认只勾了插件平台，带「选-」的是可选功能。",
                FontSize = 11,
                Foreground = Application.Current.TryFindResource("BrushSub") as Brush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            DockPanel.SetDock(head, Dock.Top);
            Grid.SetRow(head, 0);
            root.Children.Add(head);

            var checks = new List<(CheckBox Box, PluginPack Pack)>();
            var list = new StackPanel();
            var faint = Application.Current.TryFindResource("BrushFaint") as Brush;

            foreach (var pack in packs)
            {
                var text = new StackPanel { Margin = new Thickness(2, 0, 0, 0) };
                text.Children.Add(new TextBlock { Text = pack.Name, FontWeight = FontWeights.SemiBold });
                text.Children.Add(new TextBlock
                {
                    Text = pack.Detail,
                    FontSize = 11,
                    Foreground = faint,
                    Margin = new Thickness(0, 2, 0, 0)
                });

                var cb = new CheckBox
                {
                    IsChecked = pack.Selected,
                    Content = text,
                    Margin = new Thickness(0, 7, 0, 7)
                };
                cb.Checked += (s, e) => pack.Selected = true;
                cb.Unchecked += (s, e) => pack.Selected = false;
                checks.Add((cb, pack));
                list.Children.Add(cb);
            }

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = list,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            var buttons = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var all = new Button { Content = "全选", Width = 64, MinWidth = 0, Padding = new Thickness(8, 0, 8, 0) };
            var none = new Button { Content = "全不选", Width = 72, MinWidth = 0, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 0, 8, 0) };
            all.Click += (s, e) => { foreach (var c in checks) c.Box.IsChecked = true; };
            none.Click += (s, e) => { foreach (var c in checks) c.Box.IsChecked = false; };

            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(all);
            left.Children.Add(none);
            DockPanel.SetDock(left, Dock.Left);
            buttons.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = new Button { Content = "安装", Width = 88, IsDefault = true, Style = Application.Current.TryFindResource("AccentButton") as Style };
            var cancel = new Button { Content = "取消", Width = 72, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            right.Children.Add(ok);
            right.Children.Add(cancel);
            buttons.Children.Add(right);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);

            win.Content = root;

            List<PluginPack> result = null;
            ok.Click += (s, e) =>
            {
                var picked = packs.Where(p => p.Selected).ToList();
                if (picked.Count == 0)
                {
                    MessageBox.Show(win, "至少勾一个包，或者点取消。", "选择要安装的包");
                    return;
                }
                result = picked;
                win.DialogResult = true;
            };

            win.ShowDialog();
            return result;
        }
    }
}
