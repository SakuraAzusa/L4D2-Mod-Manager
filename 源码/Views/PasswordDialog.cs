using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace L4D2ModManager.Views
{
    /// <summary>加密插件包的密码输入框。</summary>
    public static class PasswordDialog
    {
        public static string Prompt(Window owner, string title, string detail = null)
        {
            var win = new Window
            {
                Title = title,
                Width = 380,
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

            if (!string.IsNullOrWhiteSpace(detail))
            {
                var hint = new TextBlock
                {
                    Text = detail,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 19,
                    Foreground = Application.Current.TryFindResource("BrushSub") as Brush,
                    Margin = new Thickness(0, 0, 0, 12)
                };
                root.Children.Add(hint);
            }

            root.Children.Add(new TextBlock
            {
                Text = "压缩包密码",
                Foreground = Application.Current.TryFindResource("BrushFaint") as Brush,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 5)
            });

            var box = new PasswordBox { Height = 30 };
            root.Children.Add(box);

            var error = new TextBlock
            {
                Text = "请输入密码",
                Foreground = Application.Current.TryFindResource("BrushAccent") as Brush,
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(error);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            var ok = new Button { Content = "确定", Width = 72, IsDefault = true };
            var cancel = new Button { Content = "取消", Width = 72, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);

            win.Content = root;
            string result = null;

            ok.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(box.Password))
                {
                    error.Visibility = Visibility.Visible;
                    box.Focus();
                    return;
                }
                result = box.Password;
                win.DialogResult = true;
            };
            box.PasswordChanged += (s, e) => error.Visibility = Visibility.Collapsed;
            win.Loaded += (s, e) => box.Focus();

            win.ShowDialog();
            return result;
        }
    }
}
