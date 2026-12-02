using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using L4D2ModManager.Core;

namespace L4D2ModManager.Views
{
    public partial class RecoveryPage : UserControl
    {
        private string _gamePath;
        private List<DeletedMod> _items = new List<DeletedMod>();

        /// <summary>恢复成功：通知主窗口刷新 mod 列表并在状态栏说一声。</summary>
        public event Action<string> Restored;

        public RecoveryPage()
        {
            InitializeComponent();
            Refresh();
        }

        public void SetContext(string gamePath)
        {
            _gamePath = gamePath;
            Refresh();
        }

        public void Refresh()
        {
            _items = RecoveryService.Scan();

            var view = new ListCollectionView(_items);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DeletedMod.Group)));
            view.SortDescriptions.Add(new SortDescription(nameof(DeletedMod.DeletedTime), ListSortDirection.Descending));
            List.ItemsSource = view;

            bool empty = _items.Count == 0;
            List.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;

            SummaryText.Text = empty
                ? "删除 mod 时会先把文件放到这里，误删可以搬回 addons。"
                : $"共 {_items.Count} 个可恢复 · 占用 {ModItem.FormatSize(_items.Sum(x => x.SizeBytes))} · 恢复后回到 addons";
        }

        private string AddonsDir => Path.Combine(_gamePath ?? "", "left4dead2", "addons");

        private void OnRestore(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not DeletedMod item) return;

            string error = RecoveryService.Restore(item, AddonsDir);
            if (error != null)
            {
                MessageBox.Show(Window.GetWindow(this), "恢复失败：\n" + error, "恢复",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
            Restored?.Invoke("已恢复到 addons：" + item.Name);
        }

        private void OnDeleteForever(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not DeletedMod item) return;

            var r = MessageBox.Show(Window.GetWindow(this),
                $"永久删除「{item.Name}」的恢复备份？\n\n" +
                "只删管理器 backup 里的这一份，不影响游戏里正在使用的文件；删除后无法恢复。",
                "永久删除", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            r = MessageBox.Show(Window.GetWindow(this),
                $"最后确认：真的要永久删除「{item.Name}」吗？\n此操作不可撤销。",
                "最后确认", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            string error = RecoveryService.Delete(item);
            if (error != null)
            {
                MessageBox.Show(Window.GetWindow(this), "删除失败：\n" + error, "永久删除",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Refresh();
        }

        private void OnClearAll(object sender, RoutedEventArgs e)
        {
            if (_items.Count == 0) return;

            var r = MessageBox.Show(Window.GetWindow(this),
                $"清空恢复区？共 {_items.Count} 个 mod 的备份会被永久删除。\n\n" +
                "不影响游戏里正在使用的文件，但删掉后无法再从管理器恢复。",
                "清空恢复区", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            r = MessageBox.Show(Window.GetWindow(this),
                $"最后确认：删除全部 {_items.Count} 个恢复备份？\n此操作不可撤销。",
                "最后确认", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;

            int removed = RecoveryService.DeleteAll();
            Refresh();
            MessageBox.Show(Window.GetWindow(this), $"已删除 {removed} 个恢复备份。", "清空恢复区",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
