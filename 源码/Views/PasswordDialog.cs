using System.Windows;
using System.Windows.Controls;

namespace L4D2ModManager.Views
{
    /// <summary>简单的密码输入框，供加密插件包使用。</summary>
    public static class PasswordDialog
    {
        public static string Prompt(Window owner, string title)
        {
            var win = new Window
            {
                Title = title,
                Width = 360,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                Background = Application.Current.TryFindResource("BrushPanel") as System.Windows.Media.Brush,
                Foreground = Application.Current.TryFindResource("BrushText") as System.Windows.Media.Brush,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                ShowInTaskbar = false
            };

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock
            {
                Text = "输入压缩包密码：",
                Margin = new Thickness(0, 0, 0, 8)
            });

            var box = new PasswordBox { Height = 30 };
            root.Children.Add(box);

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
            ok.Click += (s, e) => { result = box.Password; win.DialogResult = true; };
            win.Loaded += (s, e) => box.Focus();
            win.ShowDialog();
            return result;
        }
    }
}
