using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using L4D2ModManager.Core;

namespace L4D2ModManager.Views
{
    /// <summary>本地 addons 里的 VPK 改名。工坊目录的文件不会走到这里。</summary>
    public static class RenameDialog
    {
        public static string Prompt(Window owner, ModItem mod)
        {
            var win = new Window
            {
                Title = "重命名 mod",
                Width = 460,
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

            var root = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };

            root.Children.Add(new TextBlock
            {
                Text = "当前文件：" + mod.FileName,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Application.Current.TryFindResource("BrushSub") as Brush,
                Margin = new Thickness(0, 0, 0, 12)
            });

            root.Children.Add(new TextBlock
            {
                Text = "新名字（不用输 .vpk）",
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var box = new TextBox { Height = 30, Text = mod.FileBaseName ?? "" };
            root.Children.Add(box);

            var error = new TextBlock
            {
                Foreground = Application.Current.TryFindResource("BrushAccent") as Brush,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(error);

            string hint = "会改 addons 里的真实文件：vpk 与同名预览图一起改名，addonlist.txt 的键值同步更新（改前自动备份）。";
            if (mod.IsLocalCopy)
                hint += "\n注意：这是工坊项的本地副本，改名后就不再和工坊条目一一对应了。";

            root.Children.Add(new TextBlock
            {
                Text = hint,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18,
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 0)
            });

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            var ok = new Button { Content = "改名", Width = 72, IsDefault = true };
            var cancel = new Button { Content = "取消", Width = 72, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);

            win.Content = root;
            string result = null;

            ok.Click += (s, e) =>
            {
                string err = ModRenameService.Validate(box.Text);
                if (err != null)
                {
                    error.Text = err;
                    error.Visibility = Visibility.Visible;
                    box.Focus();
                    return;
                }

                result = ModRenameService.NormalizeBase(box.Text);
                win.DialogResult = true;
            };
            box.TextChanged += (s, e) => error.Visibility = Visibility.Collapsed;
            win.Loaded += (s, e) =>
            {
                box.Focus();
                box.SelectAll();
            };

            win.ShowDialog();
            return result;
        }
    }
}
