using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace L4D2ModManager.Views
{
    public enum ResetScope
    {
        None,
        SettingsOnly,
        Everything
    }

    /// <summary>设置页的重置选择：只重置设置，或连持久化数据一起清掉。</summary>
    public static class ResetDialog
    {
        public static ResetScope Prompt(Window owner)
        {
            var win = new Window
            {
                Title = "重置",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Application.Current.TryFindResource("BrushBg") as Brush
                             ?? Application.Current.TryFindResource("BrushPanel") as Brush,
                Foreground = Application.Current.TryFindResource("BrushText") as Brush,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                ShowInTaskbar = false
            };

            var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };

            root.Children.Add(new TextBlock
            {
                Text = "重置不会删除 mod 文件，也不会动恢复页里的备份。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Application.Current.TryFindResource("BrushSub") as Brush,
                Margin = new Thickness(0, 0, 0, 14)
            });

            var only = new Button
            {
                Content = "只重置设置",
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 120,
                Padding = new Thickness(14, 0, 14, 0)
            };
            root.Children.Add(only);
            root.Children.Add(new TextBlock
            {
                Text = "主题、背景、列宽、窗口大小、改名记录恢复默认；游戏目录、缓存和备份都保留。",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                LineHeight = 18,
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                Margin = new Thickness(0, 6, 0, 16)
            });

            var all = new Button
            {
                Content = "重置并清除数据",
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 140,
                Padding = new Thickness(14, 0, 14, 0),
                Foreground = Application.Current.TryFindResource("BrushAccent") as Brush
            };
            root.Children.Add(all);
            root.Children.Add(new TextBlock
            {
                Text = "在上面的基础上，再删掉 settings.json、预览缓存和工坊标题缓存；恢复页的 mod 备份保留。",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                LineHeight = 18,
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                Margin = new Thickness(0, 6, 0, 0)
            });

            var cancel = new Button
            {
                Content = "取消",
                Width = 72,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0),
                IsCancel = true
            };
            root.Children.Add(cancel);

            ResetScope result = ResetScope.None;
            only.Click += (s, e) => { result = ResetScope.SettingsOnly; win.DialogResult = true; };
            all.Click += (s, e) => { result = ResetScope.Everything; win.DialogResult = true; };

            win.Content = root;
            win.ShowDialog();
            return result;
        }
    }
}
