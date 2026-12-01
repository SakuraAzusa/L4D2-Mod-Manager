using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using L4D2ModManager.Core;
using Microsoft.Win32;

namespace L4D2ModManager.Views
{
    public partial class SourcePage : UserControl
    {
        private readonly ObservableCollection<PluginItem> _plugins = new ObservableCollection<PluginItem>();
        private readonly ObservableCollection<SourceNav> _nav = new ObservableCollection<SourceNav>();
        private List<ModItem> _allMods = new List<ModItem>();
        private ListCollectionView _localView;
        private ListCollectionView _workshopView;
        private string _navKey = "plugins";
        private string _sortMode = "名称";
        private ListSortDirection _sortDir = ListSortDirection.Ascending;
        private string _gamePath;
        private bool _syncing;

        public event Action<string> SourceSelected;
        public event Action RescanRequested;

        public SourcePage()
        {
            InitializeComponent();

            // 按导入包分组：组头是包名，组内是明细插件
            var pluginView = CollectionViewSource.GetDefaultView(_plugins);
            pluginView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PluginItem.PackName)));
            PluginList.ItemsSource = pluginView;

            NavList.ItemsSource = _nav;

            _nav.Add(new SourceNav { Key = "plugins", Title = "外部插件" });
            _nav.Add(new SourceNav { Key = "local", Title = "本地 addons" });
            _nav.Add(new SourceNav { Key = "workshop", Title = "本地工坊" });

            NavList.SelectedIndex = 0;
            ModList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnModListScroll));
            UpdateSortMarks();
            Loaded += (s, e) => RefreshLaunchState();


        }

        public void SetContext(string gamePath, string steamCmdPath)
        {
            _gamePath = gamePath;
            RefreshPlugins();
            RefreshLaunchState();
        }

        /// <summary>把主窗口扫描到的 mod 列表接过来，本地与工坊各建一份视图。</summary>
        public void SetMods(IEnumerable<ModItem> mods)
        {
            _allMods = mods?.ToList() ?? new List<ModItem>();
            _localView = new ListCollectionView(_allMods.Where(m => !m.IsWorkshop).ToList());
            _workshopView = new ListCollectionView(_allMods.Where(m => m.IsWorkshop).ToList());
            ApplySort();

            CountOf("local").Count = _localView.Count;
            CountOf("workshop").Count = _workshopView.Count;

            if (_navKey != "plugins") BindModList();
        }

        private SourceNav CountOf(string key) => _nav.First(n => n.Key == key);

        // ================= 左侧导航 =================

        private void OnNavChanged(object sender, SelectionChangedEventArgs e)
        {
            if (NavList.SelectedItem is not SourceNav item) return;
            _navKey = item.Key;

            bool plugins = item.Key == "plugins";
            PluginPanel.Visibility = plugins ? Visibility.Visible : Visibility.Collapsed;
            ModPanel.Visibility = plugins ? Visibility.Collapsed : Visibility.Visible;

            if (!plugins)
            {
                ModPanelTitle.Text = item.Key == "local" ? "本地 addons" : "本地工坊";
                BindModList();
            }
        }

        private void BindModList()
        {
            var view = _navKey == "local" ? _localView : _workshopView;
            ModList.ItemsSource = view;

            int count = view?.Count ?? 0;
            string dir = ModDir();
            ModPanelSub.Text = string.IsNullOrEmpty(dir) ? $"{count} 个" : $"{count} 个 · {dir}";
            ModEmpty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private string ModDir()
        {
            if (string.IsNullOrWhiteSpace(_gamePath)) return null;
            string addons = Path.Combine(_gamePath, "left4dead2", "addons");
            return _navKey == "workshop" ? Path.Combine(addons, "workshop") : addons;
        }

        // ================= 列宽（与 Mods 页共用同一份设置） =================

        private void OnColumnSplitter(object sender, DragDeltaEventArgs e)
        {
            if (sender is not Thumb t) return;
            ModColumns.Current.Resize(t.Tag?.ToString(), e.HorizontalChange, 0);
        }


        private void OnModListScroll(object sender, ScrollChangedEventArgs e)
        {
            if (HeaderShift == null) return;
            double x = -e.HorizontalOffset;
            if (Math.Abs(HeaderShift.X - x) < 0.5) return;
            HeaderShift.X = x;
        }

        private void OnColumnSplitterDone(object sender, DragCompletedEventArgs e)
            => ModColumns.Current.RaiseChanged();

        private void OnOpenModDir(object sender, RoutedEventArgs e)
        {
            string dir = ModDir();
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "打不开目录：\n" + ex.Message, "本地 mod");
            }
        }

        private void OnOpenInMods(object sender, RoutedEventArgs e)
        {
            SourceSelected?.Invoke(_navKey == "workshop" ? "src:workshop" : "src:local");
        }

        // ================= 排序 =================

        private void OnModSort(object sender, RoutedEventArgs e)
        {
            string mode = (sender as FrameworkElement)?.Tag as string;
            if (string.IsNullOrEmpty(mode)) return;

            if (_sortMode == mode)
                _sortDir = _sortDir == ListSortDirection.Ascending
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            else
            {
                _sortMode = mode;
                _sortDir = ListSortDirection.Ascending;
            }

            ApplySort();
            UpdateSortMarks();
        }

        private void ApplySort()
        {
            var comparer = new SourceModComparer(_sortMode, _sortDir);
            if (_localView != null) _localView.CustomSort = comparer;
            if (_workshopView != null) _workshopView.CustomSort = comparer;
        }

        private void UpdateSortMarks()
        {
            string Arrow(ListSortDirection d) => d == ListSortDirection.Ascending ? " ▲" : " ▼";
            BtnSrcSortName.Content = _sortMode == "名称" ? "名称" + Arrow(_sortDir) : "名称";
            BtnSrcSortId.Content = _sortMode == "工坊 ID" ? "工坊 ID" + Arrow(_sortDir) : "工坊 ID";
            BtnSrcSortCategory.Content = _sortMode == "分类" ? "分类" + Arrow(_sortDir) : "分类";
            BtnSrcSortSize.Content = _sortMode == "大小" ? "大小" + Arrow(_sortDir) : "大小";
        }

        // ================= 外部插件 =================

        public void RefreshPlugins()
        {
            var scan = PluginService.Scan(_gamePath);
            var records = PluginManifest.Load();
            var byFileName = PluginManifest.BuildPluginIndex(records);

            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < records.Count; i++)
            {
                order[records[i].Name] = i;
                installed[records[i].Name] = records[i].InstalledText;
            }

            var ordered = scan.Plugins
                .Select(p =>
                {
                    string pack = byFileName.TryGetValue(p.FileName, out var n) ? n : PluginItem.UnpackedName;
                    p.PackName = pack;
                    p.PackOrder = order.TryGetValue(pack, out var idx) ? idx : 999;
                    p.PackInstalledText = installed.TryGetValue(pack, out var t) ? t : "";
                    return p;
                })
                .OrderBy(p => p.PackOrder)
                .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _plugins.Clear();
            foreach (var p in ordered) _plugins.Add(p);

            CountOf("plugins").Count = _plugins.Count;
            PluginEmpty.Visibility = _plugins.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (string.IsNullOrWhiteSpace(_gamePath))
                PlatformText.Text = "先选择游戏目录";
            else if (!scan.SourceModInstalled)
                PlatformText.Text = "未检测到 SourceMod。导入插件包会自动装上平台。";
            else
            {
                string extra = "";
                if (_plugins.Count > 0)
                {
                    int packs = RecordedPackCount();
                    extra = packs > 0
                        ? $" · {_plugins.Count} 个插件 / {packs} 个包"
                        : $" · {_plugins.Count} 个插件（没有安装记录）";
                }
                PlatformText.Text = "SourceMod 已安装" + (scan.MetaModInstalled ? " · MetaMod 已安装" : "") + extra;
            }
        }

        private int RecordedPackCount() =>
            _plugins.Where(p => p.PackOrder != 999)
                    .Select(p => p.PackName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        /// <summary>整包移除：把该包装进来的文件移到 backup，恢复时搬回来即可。</summary>
        private void OnRemovePack(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_gamePath)) return;
            if ((sender as FrameworkElement)?.DataContext is not CollectionViewGroup group) return;
            string packName = group.Name as string;
            if (string.IsNullOrEmpty(packName)) return;

            var record = PluginManifest.Load()
                .FirstOrDefault(r => string.Equals(r.Name, packName, StringComparison.OrdinalIgnoreCase));
            var members = _plugins
                .Where(p => string.Equals(p.PackName, packName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (record == null && members.Count == 0) return;

            string desc = record != null
                ? $"这个包装进来的 {record.Files.Count} 个文件会移到 backup\\plugin_removed_…，可手动恢复。"
                : $"这 {members.Count} 个插件没有安装记录（旧版本导入或手动放的），会一起移到 backup\\plugin_removed_…，可手动恢复。";

            var confirm = MessageBox.Show(Window.GetWindow(this),
                $"移除「{packName}」？\n\n{desc}\n\n" +
                "只动这些文件；其他包或你手动放的插件不受影响。",
                record != null ? "移除插件包" : "移除未归类插件",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var result = record != null
                    ? PluginManifest.Remove(record, _gamePath)
                    : PluginManifest.RemovePlugins(_gamePath, members.Select(p => p.FileName));

                RefreshPlugins();
                RefreshLaunchState();

                string detail = $"已移除 {result.Moved} 个文件。";
                if (result.Shared > 0) detail += $"\n{result.Shared} 个文件被其他包共用，已保留。";
                if (result.Missing > 0) detail += $"\n{result.Missing} 个文件本来就不在了。";
                if (!string.IsNullOrEmpty(result.BackupDir)) detail += $"\n\n备份位置：\n{result.BackupDir}";

                ImportState.Visibility = Visibility.Visible;
                ImportState.Text = $"已移除「{packName}」，移动 {result.Moved} 个文件" +
                                   (result.Shared > 0 ? $"，保留 {result.Shared} 个共用文件" : "");

                MessageBox.Show(Window.GetWindow(this), detail, "移除完成",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "移除失败：\n" + ex.Message, "移除插件包",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnRefreshPlugins(object sender, RoutedEventArgs e) => RefreshPlugins();

        private void OnPluginToggle(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            if ((sender as FrameworkElement)?.DataContext is not PluginItem plugin) return;
            if (string.IsNullOrWhiteSpace(_gamePath)) { Revert(plugin); return; }

            try
            {
                PluginService.SetEnabled(_gamePath, plugin, plugin.Enabled);
                RefreshPlugins();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "切换插件失败：\n" + ex.Message, "外部插件",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Revert(plugin);
            }
        }

        private void Revert(PluginItem plugin)
        {
            _syncing = true;
            plugin.Enabled = !plugin.Enabled;
            _syncing = false;
        }

        /// <summary>单条移除一个插件文件，不管它属于哪个包。</summary>
        private void OnRemovePlugin(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_gamePath)) return;
            if ((sender as FrameworkElement)?.DataContext is not PluginItem plugin) return;

            var confirm = MessageBox.Show(Window.GetWindow(this),
                $"移除插件「{plugin.Name}」？\n\n" +
                "文件会移到管理器 backup\\plugin_removed_…，想恢复时搬回 plugins 即可。",
                "移除插件", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                string dest = PluginManifest.RemovePlugin(_gamePath, plugin.FileName);
                RefreshPlugins();
                ImportState.Visibility = Visibility.Visible;
                ImportState.Text = dest == null
                    ? "文件已经不在 plugins 里了"
                    : "已移除：" + plugin.Name;
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "移除失败：\n" + ex.Message, "移除插件",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnOpenPluginsDir(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_gamePath)) return;
            string dir = PluginService.PluginsDir(_gamePath);
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "打不开目录：\n" + ex.Message, "外部插件");
            }
        }

        private void OnImportArchive(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择插件包（7z / zip）",
                Filter = "插件包 (*.7z;*.zip)|*.7z;*.zip|所有文件|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            _ = ImportFlowAsync(dlg.FileName);
        }

        private void OnImportFolder(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog
            {
                Title = "选择已解压的插件包文件夹（例如 整合插件 或里面的 JS-MODS）"
            };
            if (dlg.ShowDialog() != true) return;
            _ = ImportFlowAsync(dlg.FolderName);
        }

        private async Task ImportFlowAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(_gamePath))
            {
                MessageBox.Show(Window.GetWindow(this), "先在 Mods 页选择游戏目录。", "导入插件包");
                return;
            }

            ImportState.Visibility = Visibility.Visible;
            ImportState.Text = "正在读取插件包…";

            IProgress<string> progress = new Progress<string>(msg => ImportState.Text = msg);
            PluginPackSet set = null;
            string password = "";

            for (int attempt = 0; attempt < 3 && set == null; attempt++)
            {
                try
                {
                    set = await Task.Run(() => PluginService.Open(path, password, progress.Report));
                }
                catch (ArchivePasswordException)
                {
                    string name = Path.GetFileName(path);
                    string input = PasswordDialog.Prompt(
                        Window.GetWindow(this),
                        attempt == 0 ? "输入解压密码" : "密码不对，再试一次",
                        attempt == 0
                            ? $"「{name}」已加密，输入密码后才能读取里面的插件包。\n密码只用于本次解压，不会保存。"
                            : $"「{name}」用这个密码打不开，再试一次。");
                    if (input == null)
                    {
                        ImportState.Text = "已取消导入";
                        return;
                    }
                    password = input;
                }
                catch (NoPluginPackException)
                {
                    ImportState.Text = "没有找到插件包";
                    MessageBox.Show(Window.GetWindow(this),
                        "这个包（文件夹）里没有找到 SourceMod / MetaMod 插件内容。\n\n" +
                        "可能只是地图、材质或普通 mod。插件包通常包含 addons\\sourcemod、addons\\metamod 或 .smx 文件。",
                        "没有找到插件包", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                catch (Exception ex)
                {
                    ImportState.Text = "导入失败";
                    MessageBox.Show(Window.GetWindow(this), "打不开插件包：\n" + ex.Message, "导入插件包",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            if (set == null)
            {
                ImportState.Text = "密码错误次数过多，已停止";
                return;
            }

            try
            {
                var packs = set.Packs;
                List<PluginPack> picked;

                if (packs.Count == 1)
                {
                    var p = packs[0];
                    var confirm = MessageBox.Show(Window.GetWindow(this),
                        $"发现 1 个包「{p.Name}」（{p.Files} 个文件）。\n\n" +
                        "把它的内容合并到游戏目录？只覆盖同名文件，覆盖前会备份。",
                        "导入插件包", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (confirm != MessageBoxResult.Yes)
                    {
                        ImportState.Text = "已取消导入";
                        return;
                    }
                    picked = packs;
                }
                else
                {
                    picked = PackPickerDialog.Pick(Window.GetWindow(this), packs);
                    if (picked == null)
                    {
                        ImportState.Text = "已取消导入";
                        return;
                    }
                }

                var result = await Task.Run(() => PluginService.Import(set, picked, _gamePath, progress.Report));

                ImportState.Text = $"导入完成：{result.Packs} 个包 / {result.Files} 个文件" +
                                   (result.Backups > 0 ? $"，备份 {result.Backups} 个" : "");
                RefreshPlugins();
                RefreshLaunchState();
                RescanRequested?.Invoke();

                var names = string.Join("\n", picked.Select(p => "· " + p.Name));
                MessageBox.Show(Window.GetWindow(this),
                    $"插件包已导入。\n\n装了 {result.Packs} 个包，写入 {result.Files} 个文件：\n{names}" +
                    (result.Backups > 0 ? $"\n\n覆盖前备份了 {result.Backups} 个文件：\n{result.BackupDir}" : ""),
                    "导入完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ImportState.Text = "导入失败";
                MessageBox.Show(Window.GetWindow(this), "导入失败：\n" + ex.Message, "导入插件包",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                set.Dispose();
            }
        }

        // ================= 启动项 =================

        private void OnInsecureToggle(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            bool on = ChkInsecure.IsChecked == true;

            string err = SteamLaunchOptions.SetInsecure(on);
            if (err != null)
            {
                MessageBox.Show(Window.GetWindow(this), err, "启动项", MessageBoxButton.OK, MessageBoxImage.Warning);
                RefreshLaunchState();
                return;
            }
            RefreshLaunchState();
        }

        private void RefreshLaunchState()
        {
            var st = SteamLaunchOptions.Read();
            _syncing = true;
            ChkInsecure.IsChecked = st.Insecure;
            ChkInsecure.IsEnabled = st.Found;
            _syncing = false;

            if (!st.Found)
            {
                LaunchState.Text = st.Error ?? "读不到 Steam 启动项";
                return;
            }

            LaunchState.Text = (st.Insecure ? "已写入 -insecure" : "当前未开启") +
                               (st.SteamRunning ? " · Steam 正在运行，改完需重启 Steam" : "");
        }
    }

    /// <summary>左侧来源导航项。</summary>
    public sealed class SourceNav : INotifyPropertyChanged
    {
        private int _count;

        public string Key { get; set; }
        public string Title { get; set; }

        public int Count
        {
            get => _count;
            set
            {
                if (_count == value) return;
                _count = value;
                OnPropertyChanged(nameof(Count));
                OnPropertyChanged(nameof(CountText));
            }
        }

        public string CountText => _count.ToString();

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>来源页列表排序，规则与 Mods 页一致。</summary>
    internal sealed class SourceModComparer : IComparer
    {
        private static readonly string[] Order = ModScanner.CategoryOrder;
        private readonly string _mode;
        private readonly int _dir;

        public SourceModComparer(string mode, ListSortDirection dir)
        {
            _mode = mode;
            _dir = dir == ListSortDirection.Ascending ? 1 : -1;
        }

        public int Compare(object x, object y)
        {
            if (x is not ModItem a || y is not ModItem b) return 0;

            int r;
            switch (_mode)
            {
                case "大小":
                    r = a.SizeBytes.CompareTo(b.SizeBytes);
                    break;
                case "工坊 ID":
                    r = string.CompareOrdinal(a.IsWorkshop ? a.Id : "", b.IsWorkshop ? b.Id : "");
                    break;
                case "分类":
                    int ca = a.Categories.Count > 0 ? Array.IndexOf(Order, a.Categories[0]) : 99;
                    int cb = b.Categories.Count > 0 ? Array.IndexOf(Order, b.Categories[0]) : 99;
                    r = ca != cb ? ca.CompareTo(cb)
                        : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                    break;
                default:
                    r = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                    break;
            }
            return r * _dir;
        }
    }
}
