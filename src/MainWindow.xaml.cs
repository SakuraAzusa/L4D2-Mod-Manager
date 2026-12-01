using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using L4D2ModManager.Core;
using L4D2ModManager.Views;
using Microsoft.Win32;

namespace L4D2ModManager
{
    public partial class MainWindow : Window
    {
        private AppSettings _settings;
        private string _gamePath;
        private AddonListFile _addonList;
        private List<ModItem> _mods = new List<ModItem>();
        private ListCollectionView _view;
        private CfgService _cfg;
        private List<CfgFileItem> _cfgFiles = new List<CfgFileItem>();
        private Encoding _cfgEncoding = new UTF8Encoding(false);
        private bool _cfgHadBom;
        private bool _cfgDirty;
        private bool _bulkChange;
        private bool _backupDone;
        private bool _loading;
        private bool _loadingUi;
        private bool _syncAllCheck;
        private bool _syncAddonsOnly;
        private string _sourceFilter;
        private string _sortMode = "分类";
        private System.ComponentModel.ListSortDirection _sortDir = System.ComponentModel.ListSortDirection.Ascending;
        private ScanResult _lastScan;
        private string _bgLoadedPath;
        private string _version = "1.0.0";
        private const int RecentDays = 7;

        public MainWindow()
        {
            InitializeComponent();
            ShowVersion();
            RenderChangelog();
            Loaded += OnLoaded;
            Closing += OnClosing;
            CfgEditor.TextChanged += (s, e) => { if (!_loading) _cfgDirty = true; };
            SourcePage.SourceSelected += OnSourceSelected;
            SourcePage.RescanRequested += async () => await ReloadAsync();
            WorkshopPage.Downloaded += async (s, e) => await ReloadAsync();
            WorkshopPage.AddonsOnlyRequested += OnWorkshopAddonsOnlyRequested;

            // 两页共用的列宽：拖完落盘；窗口变窄时按比例收一下，别把右侧列裁掉
            ModColumns.Current.Changed += (s, e) =>
            {
                if (_settings == null) return;
                _settings.ColumnWidths = ModColumns.Current.ToMap();
                _settings.ColumnNameAutoFill = ModColumns.Current.NameAutoFill;
                _settings.Save();
            };
            SizeChanged += (s, e) => _ = Dispatcher.InvokeAsync(
                () => ModColumns.Current.Fit(ColumnAreaWidth),
                System.Windows.Threading.DispatcherPriority.Loaded);

            // 表头跟着列表横向滚动，像 Excel 一样
            ModList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnModListScroll));
        }

        private void ShowVersion()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            _version = v == null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
            string text = "v" + _version;
            TopVersion.Text = text;
            AboutVersion.Text = "版本 " + text;
            Title = "L4D2 Mod Manager " + text;
        }

        /// <summary>「关于」页的更新记录：读内嵌的 CHANGELOG.md，按版本生成卡片。</summary>
        private void RenderChangelog()
        {
            ChangelogHost.Children.Clear();
            var releases = Changelog.All;

            if (releases.Count == 0)
            {
                var empty = new TextBlock { Text = "没有找到更新记录。", FontSize = 11 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "BrushFaint");
                ChangelogHost.Children.Add(empty);
                return;
            }

            foreach (var release in releases)
                ChangelogHost.Children.Add(BuildReleaseCard(release));
        }

        private Border BuildReleaseCard(ChangelogRelease release)
        {
            var body = new StackPanel();

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "v" + release.Version,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "BrushText");
            header.Children.Add(title);

            var date = new TextBlock
            {
                Text = release.Date,
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            date.SetResourceReference(TextBlock.ForegroundProperty, "BrushFaint");
            Grid.SetColumn(date, 1);
            header.Children.Add(date);

            if (string.Equals(release.Version, _version, StringComparison.OrdinalIgnoreCase))
            {
                var badgeText = new TextBlock { Text = "当前版本", FontSize = 10 };
                badgeText.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");

                var badge = new Border
                {
                    Child = badgeText,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(7, 1, 7, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badge.SetResourceReference(Border.BackgroundProperty, "BrushAccentSoft");
                Grid.SetColumn(badge, 3);
                header.Children.Add(badge);
            }

            body.Children.Add(header);

            foreach (var group in release.Groups)
            {
                var name = new TextBlock
                {
                    Text = group.Name,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 10, 0, 4)
                };
                name.SetResourceReference(TextBlock.ForegroundProperty, "BrushSub");
                body.Children.Add(name);

                foreach (string item in group.Items)
                {
                    var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var dot = new TextBlock { Text = "•", FontSize = 12, Margin = new Thickness(0, 0, 6, 0) };
                    dot.SetResourceReference(TextBlock.ForegroundProperty, "BrushFaint");
                    row.Children.Add(dot);

                    var text = new TextBlock
                    {
                        Text = item.Replace("`", ""),
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 19
                    };
                    text.SetResourceReference(TextBlock.ForegroundProperty, "BrushSub");
                    Grid.SetColumn(text, 1);
                    row.Children.Add(text);

                    body.Children.Add(row);
                }
            }

            var card = new Border
            {
                Child = body,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 12, 14, 13),
                Margin = new Thickness(0, 0, 0, 10)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BrushPanel2");
            card.SetResourceReference(Border.BorderBrushProperty, "BrushBorder");
            return card;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            // 配置跟着游戏目录走：先定位游戏，再读那个目录里的设置
            string located = GameLocator.Locate();
            AppPaths.SetGameRoot(located);
            var boot = AppSettings.Load();

            string path = boot.GamePath;
            if (!GameLocator.IsValidGamePath(path))
                path = located;

            if (!GameLocator.IsValidGamePath(path))
            {
                MessageBox.Show(this,
                    "没有自动找到《Left 4 Dead 2》的安装目录，请手动选择游戏根目录（包含 left4dead2 文件夹的那一层）。",
                    "选择游戏目录", MessageBoxButton.OK, MessageBoxImage.Information);
                path = PickFolder("选择 Left 4 Dead 2 安装目录");
            }

            if (!GameLocator.IsValidGamePath(path))
            {
                _settings = boot;
                ApplyUiSettings();
                StatusText.Text = "未找到游戏目录，请点击左上角「游戏目录…」重新选择。";
                return;
            }

            // 最终目录可能和自动定位的不同：优先用目标目录里已有的设置
            if (!string.Equals(AppPaths.GameRoot ?? "", path, StringComparison.OrdinalIgnoreCase))
            {
                AppPaths.SetGameRoot(path);
                _settings = File.Exists(AppPaths.SettingsFile) ? AppSettings.Load() : boot;
            }
            else
            {
                _settings = boot;
            }

            _gamePath = path;
            _settings.GamePath = path;
            _settings.Save();

            ApplyUiSettings();
            _cfg = new CfgService(path);

            LoadCfgList();
            await ReloadAsync();
            ShowFirstRunNotice();

            // 布局完成后再按实际宽度铺一次（名称列默认占满剩余空间）
            _ = Dispatcher.InvokeAsync(() => ModColumns.Current.Fit(ColumnAreaWidth),
                System.Windows.Threading.DispatcherPriority.Loaded);
            _ = Dispatcher.InvokeAsync(() => ModColumns.Current.Fit(ColumnAreaWidth),
                System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        /// <summary>窗口尺寸与外观（主题、背景、透明度）在设置就绪后统一应用一次。</summary>
        private void ApplyUiSettings()
        {
            Width = Math.Max(MinWidth, _settings.WindowWidth);
            Height = Math.Max(MinHeight, _settings.WindowHeight);

            ApplyTheme(_settings.DarkTheme);
            _loadingUi = true;
            ChkDark.IsChecked = _settings.DarkTheme;
            ChkBgEnable.IsChecked = _settings.BackgroundEnabled;
            SliderBlur.Value = _settings.BackgroundBlur;
            SliderOpacity.Value = _settings.BackgroundOpacity;
            _loadingUi = false;
            ModColumns.Current.Apply(_settings.ColumnWidths);
            ModColumns.Current.NameAutoFill = _settings.ColumnNameAutoFill;
            ApplyBackgroundSettings();
        }

        private void ShowFirstRunNotice()
        {
            if (_settings == null || _settings.FirstRunShown) return;

            var v = Assembly.GetExecutingAssembly().GetName().Version;
            string version = "v" + (v == null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}");
            FirstRunDialog.Show(this, version, AppPaths.DataDir);

            // 关掉提示后再记标记，中途异常下次还能看到
            _settings.FirstRunShown = true;
            _settings.Save();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_cfgDirty)
            {
                var r = MessageBox.Show(this, "配置文件有未保存的修改，仍然退出吗？", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) { e.Cancel = true; return; }
            }
            if (_settings != null)
            {
                _settings.WindowWidth = Width;
                _settings.WindowHeight = Height;
                _settings.Save();
            }
        }

        // ================= 扫描 / 列表 =================

        private async System.Threading.Tasks.Task ReloadAsync()
        {
            if (_gamePath == null) return;
            SetBusy("正在扫描工坊与 addons 目录…");
            string cacheDir = AppPaths.CacheDir;

            var gamePath = _gamePath;
            var scan = await System.Threading.Tasks.Task.Run(() => ModScanner.Scan(gamePath, cacheDir));

            _lastScan = scan;
            _addonList = AddonListFile.Load(scan.AddonsDir);
            _mods = scan.Mods;
            _backupDone = false;

            foreach (var m in _mods) m.PropertyChanged += OnModPropertyChanged;

            ApplyRenamedFlags();
            ApplyWorkshopTitles();

            _view = new ListCollectionView(_mods);
            _view.Filter = FilterMod;
            ApplySort();
            ModList.ItemsSource = _view;

            RebuildCategories();
            UpdateWarnings();
            UpdateStatus();
            ApplyAddonsOnlyIfNeeded();
            string steamCmd = WorkshopService.EnsureSteamCmdPath(_settings?.SteamCmdPath);
            SourcePage.SetContext(_gamePath, steamCmd);
            SourcePage.SetMods(_mods);
            WorkshopPage.SetContext(_gamePath, steamCmd);
            SetBusy(null);
        }

        private void SetBusy(string text)
        {
            BtnRefresh.IsEnabled = text == null;
            if (text != null) StatusText.Text = text;
        }

        private void RebuildCategories()
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in _mods)
                foreach (var c in m.Categories)
                    counts[c] = counts.TryGetValue(c, out var v) ? v + 1 : 1;

            var items = new ObservableCollection<CategoryFilter>();
            int groupOrder = 0;
            int sortOrder = 0;

            items.Add(new CategoryFilter
            {
                Name = "全部", Key = "", Count = _mods.Count,
                Group = "常用", GroupOrder = groupOrder, SortOrder = sortOrder++
            });

            int recent = _mods.Count(IsRecentlyAdded);
            items.Add(new CategoryFilter
            {
                Name = "最近加入", Key = "recent", Count = recent,
                Group = "常用", GroupOrder = groupOrder, SortOrder = sortOrder++
            });

            void AddGroup(string group, params string[] keys)
            {
                int order = groupOrder++;
                foreach (var c in keys)
                {
                    items.Add(new CategoryFilter
                    {
                        Name = c, Key = c,
                        Count = counts.TryGetValue(c, out var n) ? n : 0,
                        Group = group, GroupOrder = order, SortOrder = sortOrder++
                    });
                }
            }

            AddGroup("常用", "脚本", "角色皮肤", "动画", "武器", "近战", "音效", "特效", "地图", "HUD/界面", "材质", "其他");

            AddGroup("1代人物", "Bill · 比尔", "Louis · 路易斯", "Francis · 弗朗西斯", "Zoey · 佐伊");
            AddGroup("2代人物", "Nick · 尼克", "Rochelle · 罗谢尔", "Ellis · 埃利斯", "Coach · 教练");
            AddGroup("特感", "Boomer · 胖子", "Smoker · 烟鬼", "Hunter · 猎手", "Charger · 牛",
                     "Spitter · 口水", "Jockey · 骑师", "Tank · 坦克", "Witch · 女巫");
            AddGroup("感染者", "特感皮肤", "普通感染者");

            var selected = (CategoryList.SelectedItem as CategoryFilter)?.Key ?? "";
            var view = (ListCollectionView)CollectionViewSource.GetDefaultView(items);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryFilter.Group)));
            view.SortDescriptions.Add(new SortDescription(nameof(CategoryFilter.GroupOrder), ListSortDirection.Ascending));
            view.SortDescriptions.Add(new SortDescription(nameof(CategoryFilter.SortOrder), ListSortDirection.Ascending));

            CategoryList.ItemsSource = view;
            CategoryList.SelectedItem = items.FirstOrDefault(x => x.Key == selected) ?? items[0];
        }

        private void UpdateWarnings()
        {
            if (_lastScan == null) { WarnBar.Visibility = Visibility.Collapsed; return; }
            var warnings = new List<string>(_lastScan.Warnings);
            if (_lastScan.ScriptEntryExists)
                warnings.Add($"已由散装入口 scripts/vscripts/director_base_addon.nut 统一加载脚本（覆盖 {_lastScan.EnabledScriptEntryMods} 个插件的入口）");
            if (warnings.Count == 0) { WarnBar.Visibility = Visibility.Collapsed; return; }

            WarnBar.Visibility = Visibility.Visible;
            WarnText.Text = string.Join("　|　", warnings);
        }

        private void UpdateStatus()
        {
            int enabled = _mods.Count(m => m.Enabled);
            int disabled = _mods.Count - enabled;
            int missing = _lastScan?.MissingEntries ?? 0;
            StatusText.Text = $"共 {_mods.Count} 个 mod · 启用 {enabled} · 禁用 {disabled}" +
                              (_settings?.AddonsOnlyMode == true
                                  ? $" · 仅本地读取（工坊 {_mods.Count(m => m.IsWorkshop)} 个已静默）"
                                  : "") +
                              (missing > 0 ? $" · addonlist 失效记录 {missing}" : "") +
                              $"　|　{(_lastScan?.AddonsDir ?? "")}";
            SyncAllCheck();
        }

        private void SyncAllCheck()
        {
            if (ChkAll == null) return;
            _syncAllCheck = true;
            var items = _view?.Cast<ModItem>().ToList();
            if (items == null || items.Count == 0)
                ChkAll.IsChecked = false;
            else if (items.All(m => m.Enabled))
                ChkAll.IsChecked = true;
            else if (items.Any(m => m.Enabled))
                ChkAll.IsChecked = null;
            else
                ChkAll.IsChecked = false;
            _syncAllCheck = false;
        }

        // ================= 过滤 / 排序 =================

        private void ApplySort()
        {
            if (_view == null) return;
            _view.CustomSort = new ModComparer(_sortMode, _sortDir);
            UpdateSortHeaderMarks();
        }

        private void OnSourceSelected(string key)
        {
            _sourceFilter = key;
            SourceFilterText.Text = key == "src:workshop" ? "只看本地工坊" : "只看本地 addons";
            SourceFilterBar.Visibility = Visibility.Visible;
            MainTabs.SelectedIndex = 0;
            _view?.Refresh();
            UpdateStatus();
        }

        // ================= 拖 VPK 进窗口 =================

        private string DropTargetAddonsDir => _lastScan?.AddonsDir
            ?? (string.IsNullOrEmpty(_gamePath) ? null : Path.Combine(_gamePath, "left4dead2", "addons"));

        private void OnWindowDragOver(object sender, DragEventArgs e)
        {
            // 不是文件拖放（例如往搜索框里拖文本）就交给控件自己处理
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            e.Handled = true;
            if (string.IsNullOrEmpty(DropTargetAddonsDir))
            {
                e.Effects = DragDropEffects.None;
                return;
            }

            var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (ModImportService.CollectVpkFiles(paths).Count == 0)
            {
                e.Effects = DragDropEffects.None;
                return;
            }

            e.Effects = DragDropEffects.Copy;
            StatusText.Text = "松开鼠标，把 VPK 放进 addons（同名不覆盖，重名的自动加序号）";
        }

        private void OnWindowDragLeave(object sender, DragEventArgs e) => UpdateStatus();

        private async void OnWindowDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled = true;

            string addons = DropTargetAddonsDir;
            if (string.IsNullOrEmpty(addons))
            {
                MessageBox.Show(this, "还没找到游戏目录，先在 Mods 页选一下 Left 4 Dead 2 的安装目录。",
                    "加入 mod", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            ModImportResult result;
            try
            {
                result = ModImportService.Import(paths, addons);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "加入失败：\n" + ex.Message, "加入 mod",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (result.Total == 0)
            {
                StatusText.Text = "拖进来的东西里没有 .vpk 文件。";
                return;
            }

            await ReloadAsync();

            var parts = new List<string>();
            if (result.Added.Count > 0) parts.Add($"加入 {result.Added.Count} 个");
            if (result.Duplicated.Count > 0) parts.Add($"已存在 {result.Duplicated.Count} 个");
            if (result.Invalid.Count > 0) parts.Add($"不是 VPK {result.Invalid.Count} 个");
            if (result.Failed.Count > 0) parts.Add($"失败 {result.Failed.Count} 个");

            string names = result.Added.Count > 0
                ? "　|　" + string.Join("、", result.Added.Take(3)) + (result.Added.Count > 3 ? " 等" : "")
                : "";
            StatusText.Text = "拖入完成：" + string.Join("，", parts) + names;

            if (result.Failed.Count > 0)
                MessageBox.Show(this, "这些文件没能复制进来：\n\n" + string.Join("\n", result.Failed),
                    "加入 mod", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void OnClearSourceFilter(object sender, RoutedEventArgs e)
        {
            _sourceFilter = null;
            SourceFilterBar.Visibility = Visibility.Collapsed;
            _view?.Refresh();
            UpdateStatus();
        }

        private void UpdateSortHeaderMarks()
        {
            string Arrow(ListSortDirection d) => d == System.ComponentModel.ListSortDirection.Ascending ? " ▲" : " ▼";
            BtnSortName.Content = _sortMode == "名称" ? "名称" + Arrow(_sortDir) : "名称";
            BtnSortId.Content = _sortMode == "工坊 ID" ? "工坊 ID" + Arrow(_sortDir) : "工坊 ID";
            BtnSortCategory.Content = _sortMode == "分类" ? "分类" + Arrow(_sortDir) : "分类";
            BtnSortSize.Content = _sortMode == "大小" ? "大小" + Arrow(_sortDir) : "大小";
            BtnSortAdded.Content = _sortMode == "加入时间" ? "加入" + Arrow(_sortDir) : "加入";
        }

        private void OnHeaderSort(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button b) || _view == null) return;
            string mode = b.Tag?.ToString();
            if (string.IsNullOrEmpty(mode)) return;

            if (mode == _sortMode)
            {
                _sortDir = _sortDir == System.ComponentModel.ListSortDirection.Ascending
                    ? System.ComponentModel.ListSortDirection.Descending
                    : System.ComponentModel.ListSortDirection.Ascending;
            }
            else
            {
                _sortMode = mode;
                _sortDir = mode == "大小" || mode == "加入时间"
                    ? System.ComponentModel.ListSortDirection.Descending
                    : System.ComponentModel.ListSortDirection.Ascending;
            }

            // 同步顶部下拉框（避免触发它自己的排序逻辑）
            SortBox.SelectionChanged -= OnSortChanged;
            foreach (ComboBoxItem it in SortBox.Items)
                if (string.Equals(it.Content?.ToString(), _sortMode, StringComparison.Ordinal))
                { SortBox.SelectedItem = it; break; }
            SortBox.SelectionChanged += OnSortChanged;

            ApplySort();
        }

        /// <summary>最近 <see cref="RecentDays"/> 天进入 addons 的 mod。</summary>
        private static bool IsRecentlyAdded(ModItem mod) =>
            mod.AddedTime > new DateTime(2000, 1, 1) &&
            (DateTime.Now - mod.AddedTime).TotalDays <= RecentDays;

        private bool FilterMod(object obj)
        {
            if (!(obj is ModItem m)) return false;

            if (_sourceFilter == "src:local" && m.IsWorkshop) return false;
            if (_sourceFilter == "src:workshop" && !m.IsWorkshop) return false;
            if ((CategoryList?.SelectedItem as CategoryFilter)?.Key == "recent" && !IsRecentlyAdded(m)) return false;

            var cat = CategoryList?.SelectedItem as CategoryFilter;
            if (cat != null && !string.IsNullOrEmpty(cat.Key))
            {
                if (cat.Key == "src:local")
                {
                    if (m.IsWorkshop) return false;
                }
                else if (cat.Key == "src:workshop")
                {
                    if (!m.IsWorkshop) return false;
                }
                else if (!m.Categories.Contains(cat.Key, StringComparer.OrdinalIgnoreCase)) return false;
            }

            string q = SearchBox?.Text?.Trim();
            if (!string.IsNullOrEmpty(q))
            {
                bool hit = (m.DisplayName?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                        || (m.Id?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                        || (m.Author?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                        || m.Categories.Any(c => c.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        || m.Characters.Any(c => c.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hit) return false;
            }
            return true;
        }

        private sealed class ModComparer : IComparer
        {
            private static readonly string[] Order = ModScanner.CategoryOrder;
            private readonly string _mode;
            private readonly int _dir;
            public ModComparer(string mode, System.ComponentModel.ListSortDirection dir)
            {
                _mode = mode;
                _dir = dir == System.ComponentModel.ListSortDirection.Ascending ? 1 : -1;
            }

            public int Compare(object x, object y)
            {
                var a = x as ModItem;
                var b = y as ModItem;
                if (a == null || b == null) return 0;
                int r;
                switch (_mode)
                {
                    case "名称":
                        r = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                        break;
                    case "大小":
                        r = a.SizeBytes.CompareTo(b.SizeBytes);
                        break;
                    case "工坊 ID":
                        r = string.CompareOrdinal(a.IsWorkshop ? a.Id : "", b.IsWorkshop ? b.Id : "");
                        break;
                    case "加入时间":
                        r = a.AddedTime.CompareTo(b.AddedTime);
                        break;
                    case "启用状态":
                        r = a.Enabled == b.Enabled
                            ? string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase)
                            : (a.Enabled ? -1 : 1);
                        break;
                    default:
                        int ca = a.Categories.Count > 0 ? Array.IndexOf(Order, a.Categories[0]) : 99;
                        int cb = b.Categories.Count > 0 ? Array.IndexOf(Order, b.Categories[0]) : 99;
                        r = ca != cb ? ca.CompareTo(cb)
                            : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                        break;
                }
                return r * _dir;
            }
        }

        // ================= 交互 =================

        private void OnModPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_addonList == null) return;
            if (e.PropertyName != nameof(ModItem.Enabled)) return;
            if (sender is not ModItem m) return;

            // 仅本地读取模式下不允许再启用工坊项，否则这个模式就失效了
            if (!_bulkChange && _settings?.AddonsOnlyMode == true && m.IsWorkshop && m.Enabled)
            {
                m.Enabled = false;
                StatusText.Text = "仅本地读取已开启：工坊 mod 不能启用，请先关掉顶部的「仅本地读取」开关。";
                return;
            }

            _addonList.SetState(m, m.Enabled);
            if (!_bulkChange)
            {
                string backup = _addonList.Save(!_backupDone);
                if (backup != null) _backupDone = true;
            }
            UpdateStatus();
            if (!_bulkChange) UpdateWarnings();
        }

        private void OnCategoryChanged(object sender, SelectionChangedEventArgs e)
        {
            _view?.Refresh();
            UpdateStatus();
        }

        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            _view?.Refresh();
        }

        private void OnSortChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_view == null) return;
            if (SortBox?.SelectedItem is ComboBoxItem it && it.Content is string s && s.Length > 0)
            {
                _sortMode = s;
                _sortDir = s == "大小" || s == "加入时间"
                    ? System.ComponentModel.ListSortDirection.Descending
                    : System.ComponentModel.ListSortDirection.Ascending;
            }
            ApplySort();
        }

        private void OnToggleAll(object sender, RoutedEventArgs e)
        {
            if (_syncAllCheck || _view == null) return;
            if (ChkAll.IsChecked == true) BulkSet(true);
            else if (ChkAll.IsChecked == false) BulkSet(false);
        }

        private void OnModSelected(object sender, SelectionChangedEventArgs e)
        {
            var m = ModList.SelectedItem as ModItem;
            if (m == null)
            {
                PreviewImage.Source = null;
                DetailTitle.Text = "未选择";
                DetailMeta.Text = "";
                DetailChars.Text = "";
                DetailContent.Text = "";
                BtnRenameMod.IsEnabled = false;
                return;
            }

            string idLine = m.IsWorkshop ? $"工坊 ID: {m.Id}" : $"文件名: {m.FileName}";
            DetailTitle.Text = m.DisplayName;
            DetailMeta.Text = $"{idLine}　　大小: {m.SizeText}　　文件: {m.FileCount} 个\n" +
                              $"来源: {m.SourceText}　　状态: {m.StateText}" +
                              (m.InAddonList ? "" : "（未登记，改动任意开关后写入 addonlist）") +
                              (string.IsNullOrEmpty(m.Author) ? "" : $"\n作者: {m.Author}") +
                              $"\n标题来源: {m.NameSourceText}";

            BtnRenameMod.IsEnabled = m.CanRename;
            BtnRenameMod.ToolTip = m.CanRename
                ? "重命名 addons 里的真实文件（同步 addonlist）"
                : "工坊目录的文件由 Steam 管理，不能改名";
            DetailChars.Text = "角色: " + (m.Characters.Count > 0 ? string.Join("、", m.Characters) : "—") +
                               "\n分类: " + m.CategoryText +
                               "\n入口: " + (m.HasScriptEntry ? "含 director_base_addon.nut" : (m.HasScript ? "含 vscript（无入口）" : "无脚本"));
            DetailContent.Text = string.IsNullOrEmpty(m.ContentSummary) ? "" : "内容: " + m.ContentSummary;

            PreviewImage.Source = LoadImage(m.ImagePath);
        }

        private static BitmapImage LoadImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private async void OnRefresh(object sender, RoutedEventArgs e)
        {
            if (_gamePath == null) { OnPickGame(sender, e); return; }
            await ReloadAsync();
        }

        private void OnPickGame(object sender, RoutedEventArgs e)
        {
            string p = PickFolder("选择 Left 4 Dead 2 安装目录（包含 left4dead2 文件夹）");
            if (p == null) return;
            if (!GameLocator.IsValidGamePath(p))
            {
                MessageBox.Show(this, "这个目录里没有找到 left4dead2\\addons，确认选的是游戏根目录吗？", "目录无效");
                return;
            }
            bool moved = !string.Equals(AppPaths.GameRoot ?? "", p, StringComparison.OrdinalIgnoreCase);
            AppPaths.SetGameRoot(p);

            // 新目录里已经有配置就用它，否则把当前设置写过去
            if (moved && File.Exists(AppPaths.SettingsFile))
            {
                var saved = AppSettings.Load();
                saved.GamePath = p;
                _settings = saved;
                ApplyUiSettings();
            }

            _gamePath = p;
            _settings.GamePath = p;
            _settings.Save();
            _cfg = new CfgService(p);
            LoadCfgList();
            _ = ReloadAsync();
        }

        private string PickFolder(string title)
        {
            var dlg = new OpenFolderDialog { Title = title };
            if (!string.IsNullOrEmpty(_gamePath)) dlg.InitialDirectory = _gamePath;
            return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
        }

        private void OnBackupAddonList(object sender, RoutedEventArgs e)
        {
            if (_addonList == null) return;
            try
            {
                string p = _addonList.Save(true);
                MessageBox.Show(this, p == null ? "addonlist.txt 不存在，无需备份。" : "已备份到：\n" + p, "备份完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "备份失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnRemoveMissing(object sender, RoutedEventArgs e)
        {
            if (_addonList == null) return;
            int count = _addonList.Entries.Count(x => !x.Exists);
            if (count == 0) { MessageBox.Show(this, "没有失效条目。"); return; }
            var r = MessageBox.Show(this, $"将从 addonlist.txt 移除 {count} 条文件已不存在的记录（会先备份）。继续？",
                "清理失效条目", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            _addonList.RemoveMissing();
            _addonList.Save(true);
            _ = ReloadAsync();
        }

        private void OnEnableAll(object sender, RoutedEventArgs e) => BulkSet(true);
        private void OnDisableAll(object sender, RoutedEventArgs e) => BulkSet(false);

        private void BulkSet(bool enabled)
        {
            if (_view == null) return;
            var targets = _view.Cast<ModItem>().Where(m => m.Enabled != enabled).ToList();
            if (targets.Count == 0) return;

            _bulkChange = true;
            foreach (var m in targets) m.Enabled = enabled;
            _bulkChange = false;

            _addonList.Save(!_backupDone);
            _backupDone = true;
            _view.Refresh();
            UpdateStatus();
            UpdateWarnings();
        }

        // ================= 列宽 =================

        private void OnColumnSplitter(object sender, DragDeltaEventArgs e)
        {
            if (sender is not Thumb t) return;
            ModColumns.Current.Resize(t.Tag?.ToString(), e.HorizontalChange, ColumnAreaWidth);
        }

        /// <summary>表头可用的像素宽度（列表视口减去行内边距）。</summary>
        private double ColumnAreaWidth
        {
            get
            {
                var sv = FindScrollViewer(ModList);
                double viewport = sv?.ViewportWidth ?? 0;
                if (viewport <= 0) viewport = (ModList?.ActualWidth ?? 0) - 17;
                return Math.Max(0, viewport - 58);   // 勾选列 42 + 两侧内边距 16
            }
        }

        private static ScrollViewer FindScrollViewer(DependencyObject root)
        {
            if (root == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer sv) return sv;
                var nested = FindScrollViewer(child);
                if (nested != null) return nested;
            }
            return null;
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

        // ================= 改名 =================

        private void OnRenameMod(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is not ModItem m)
            {
                MessageBox.Show(this, "先在列表里选中一个 mod。", "重命名 mod");
                return;
            }

            if (m.IsWorkshop)
            {
                MessageBox.Show(this,
                    "工坊目录里的文件不能改名。\n\n那是 Steam 管的，改名后下次启动校验会还原，" +
                    "而且订阅关系会对不上。要整理名字，可以先把条目「复制到 addons」再改。",
                    "重命名 mod", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string name = RenameDialog.Prompt(this, m);
            if (string.IsNullOrEmpty(name)) return;

            m.RenameText = name;
            CommitRename(m);
        }

        // ================= 双击名字内联改名 =================

        private void OnNameDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            if (sender is not FrameworkElement fe || fe.DataContext is not ModItem m) return;

            if (m.IsWorkshop)
            {
                StatusText.Text = "工坊目录里的文件不能改名；想整理名字，先「复制到 addons」再改。";
                e.Handled = true;
                return;
            }

            m.RenameText = m.FileBaseName;
            m.IsRenaming = true;
            StatusText.Text = "输入新名字，回车确认，Esc 取消（点别处也会取消）。";
            e.Handled = true;
        }

        private void OnRenameBoxShown(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TextBox box && box.IsVisible)
                box.Dispatcher.InvokeAsync(() =>
                {
                    box.Focus();
                    box.SelectAll();
                }, System.Windows.Threading.DispatcherPriority.Input);
        }

        private void OnRenameKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box || box.DataContext is not ModItem m) return;

            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                CommitRename(m);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                m.IsRenaming = false;
                StatusText.Text = "已取消改名。";
            }
        }

        private void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is not TextBox box || box.DataContext is not ModItem m) return;
            if (!m.IsRenaming) return;

            // 点到别处算放弃，避免手滑就把文件改了
            m.IsRenaming = false;
        }

        /// <summary>内联输入框与「重命名」按钮共用：校验、改真实文件、同步模型。</summary>
        private void CommitRename(ModItem m)
        {
            m.IsRenaming = false;
            if (m == null) return;

            string typed = m.RenameText;

            string error = ModRenameService.Validate(typed);
            if (error != null)
            {
                StatusText.Text = "重命名失败：" + error;
                return;
            }

            if (string.Equals(ModRenameService.NormalizeBase(typed), m.FileBaseName, StringComparison.Ordinal))
            {
                StatusText.Text = "名字没变，什么都没做。";
                return;
            }

            try
            {
                var result = ModRenameService.Rename(_addonList, m, typed);
                if (result == null)
                {
                    StatusText.Text = "名字没变，什么都没做。";
                    return;
                }

                RememberRenamed(m.FileName, result.NewFileName);
                m.ApplyRename(result.NewFileName, result.NewFullPath);

                _view?.Refresh();
                ModList.SelectedItem = m;
                ModList.ScrollIntoView(m);
                OnModSelected(null, null);

                StatusText.Text = $"已重命名为 {result.NewFileName}" +
                                  (result.AddonListUpdated ? "（addonlist 已同步）" : "");
            }
            catch (Exception ex)
            {
                StatusText.Text = "重命名失败：" + ex.Message;
                MessageBox.Show(this, "重命名失败：\n" + ex.Message, "重命名",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>记住哪些文件是改过名的：列表按文件名显示，并顺手清掉已经不在的记录。</summary>
        private void ApplyRenamedFlags()
        {
            var renamed = _settings?.RenamedFiles;
            if (renamed == null) return;

            var existing = new HashSet<string>(
                _mods.Where(x => !x.IsWorkshop).Select(x => x.FileName), StringComparer.OrdinalIgnoreCase);

            int before = renamed.Count;
            renamed.RemoveAll(f => !existing.Contains(f));

            foreach (var mod in _mods)
            {
                if (mod.IsWorkshop) continue;
                if (renamed.Any(f => string.Equals(f, mod.FileName, StringComparison.OrdinalIgnoreCase)))
                    mod.UseFileNameAsName = true;
            }

            if (renamed.Count != before) _settings.Save();
        }

        private void RememberRenamed(string oldName, string newName)
        {
            if (_settings == null) return;
            if (_settings.RenamedFiles == null) _settings.RenamedFiles = new List<string>();

            _settings.RenamedFiles.RemoveAll(f => string.Equals(f, oldName, StringComparison.OrdinalIgnoreCase));
            if (!_settings.RenamedFiles.Any(f => string.Equals(f, newName, StringComparison.OrdinalIgnoreCase)))
                _settings.RenamedFiles.Add(newName);

            _settings.Save();
        }

        // ================= 工坊标题 =================

        /// <summary>只读本地缓存，不联网。</summary>
        private void ApplyWorkshopTitles()
        {
            foreach (var m in _mods)
            {
                if (!m.IsWorkshop) continue;
                string cached = WorkshopTitleCache.TryGet(m.Id);
                if (!string.IsNullOrWhiteSpace(cached)) m.WorkshopTitle = cached;
            }
        }

        /// <summary>唯一会联网的地方：用户点「工坊标题」才去读，读完落盘。</summary>
        private async void OnFetchWorkshopTitles(object sender, RoutedEventArgs e)
        {
            if (_mods.Count == 0)
            {
                MessageBox.Show(this, "先刷新列表，拿到工坊 mod 再说。", "工坊标题");
                return;
            }

            // 只补「mod 自己没说名字」或「mod 内标题没有中文」的条目：
            // 已经有中文名的没必要再去工坊查一遍
            var targets = _mods.Where(m => m.IsWorkshop
                                           && (string.IsNullOrWhiteSpace(m.Title) || !ModItem.HasChinese(m.Title))
                                           && string.IsNullOrWhiteSpace(WorkshopTitleCache.TryGet(m.Id)))
                               .Select(m => m.Id)
                               .Distinct()
                               .ToList();

            if (targets.Count == 0)
            {
                MessageBox.Show(this,
                    "工坊 mod 的标题都已经读过了。\n\n标题缓存在本地（workshop-titles.json），下次启动直接显示，不用重复联网。",
                    "工坊标题");
                return;
            }

            if (MessageBox.Show(this,
                    $"要联网读取 {targets.Count} 个工坊条目的标题。\n\n" +
                    "只查公开信息，不登录、不改订阅；读完缓存到本地，之后不再请求。\n\n继续吗？",
                    "读取工坊标题", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            BtnWorkshopTitles.IsEnabled = false;
            StatusText.Text = $"正在读取 {targets.Count} 个工坊条目的标题…";

            try
            {
                var details = await WorkshopService.GetDetailsAsync(targets);
                int ok = 0;
                foreach (var d in details)
                {
                    if (string.IsNullOrWhiteSpace(d.Title)) continue;
                    WorkshopTitleCache.Put(d.Id, d.Title);
                    ok++;
                }
                WorkshopTitleCache.Save();

                foreach (var m in _mods)
                {
                    if (!m.IsWorkshop) continue;
                    string t = WorkshopTitleCache.TryGet(m.Id);
                    if (!string.IsNullOrWhiteSpace(t)) m.WorkshopTitle = t;
                }

                _view?.Refresh();
                if (ModList.SelectedItem is ModItem) OnModSelected(null, null);

                StatusText.Text = $"工坊标题已更新 {ok} 条" +
                                  (ok < targets.Count ? $"（{targets.Count - ok} 条没查到，可能已下架）" : "");
            }
            catch (Exception ex)
            {
                StatusText.Text = "读取工坊标题失败：" + DescribeNetError(ex);
            }
            finally
            {
                BtnWorkshopTitles.IsEnabled = true;
            }
        }

        private static string DescribeNetError(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (e is System.Net.Sockets.SocketException || e is System.Net.Http.HttpRequestException
                    || e is System.Net.WebException)
                    return "连不上 Steam 接口（api.steampowered.com），检查网络或加速器。";
                if (e is System.Threading.Tasks.TaskCanceledException || e is TimeoutException)
                    return "请求超时，网络太慢了。";
            }
            return ex.Message;
        }

        private void OnOpenModFolder(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is ModItem m && File.Exists(m.FullPath))
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + m.FullPath + "\"") { UseShellExecute = true });
        }

        private void OnCopyId(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is ModItem m)
            {
                Clipboard.SetText(m.Id);
                StatusText.Text = "已复制 ID：" + m.Id;
            }
        }

        private void OnEnableSelected(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is ModItem m) m.Enabled = true;
        }

        private void OnDisableSelected(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is ModItem m) m.Enabled = false;
        }

        private void OnDeleteMod(object sender, RoutedEventArgs e)
        {
            if (ModList.SelectedItem is not ModItem m)
            {
                MessageBox.Show(this, "先在列表里选中一个 mod。", "删除 mod");
                return;
            }
            if (_addonList == null) return;

            var confirm = MessageBox.Show(this,
                $"删除「{m.DisplayName}」？\n\n" +
                $"文件：{m.FullPath}\n来源：{m.SourceText}\n\n" +
                "vpk 和同名预览图会移到管理器 backup\\mod_removed_…（可恢复），" +
                "addonlist.txt 里的记录也会删掉（删前自动备份）。" +
                (m.IsWorkshop
                    ? "\n\n这是工坊目录里的文件；只要 Steam 还订阅着，启动游戏时可能重新下载回来。"
                    : ""),
                "删除 mod", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var result = ModFileService.Remove(_gamePath, m);
                int listed = _addonList.Remove(m);
                if (listed > 0) _addonList.Save(true);

                StatusText.Text = result.Moved.Count > 0
                    ? $"已删除 {m.DisplayName}（{result.Moved.Count} 个文件移到 backup）"
                    : $"没能删除 {m.DisplayName}，文件可能被游戏占用";

                _ = ReloadAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "删除失败：\n" + ex.Message, "删除 mod",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ================= 外观（主题 / 背景） =================

        private void OnAppearance(object sender, RoutedEventArgs e)
        {
            AppearancePopup.IsOpen = true;
        }

        private void ApplyTheme(bool dark)
        {
            var md = Application.Current.Resources.MergedDictionaries;
            for (int i = md.Count - 1; i >= 0; i--)
                if (md[i].Source != null && md[i].Source.OriginalString.Contains("Themes/"))
                    md.RemoveAt(i);
            var dict = new ResourceDictionary
            {
                Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative)
            };
            md.Insert(0, dict);
        }

        private void OnThemeChanged(object sender, RoutedEventArgs e)
        {
            if (_loadingUi || _settings == null) return;
            _settings.DarkTheme = ChkDark.IsChecked == true;
            _settings.Save();
            ApplyTheme(_settings.DarkTheme);
            ApplyBackgroundSettings(save: false);
        }

        private void OnBgEnableChanged(object sender, RoutedEventArgs e)
        {
            if (_loadingUi || _settings == null) return;
            _settings.BackgroundEnabled = ChkBgEnable.IsChecked == true;
            _settings.Save();
            ApplyBackgroundSettings();
        }

        private void OnPickBackground(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择背景图片",
                Filter = "图片 (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|所有文件|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;

            _settings.BackgroundPath = dlg.FileName;
            _settings.BackgroundEnabled = true;
            _settings.Save();
            _loadingUi = true;
            ChkBgEnable.IsChecked = true;
            _loadingUi = false;
            ApplyBackgroundSettings();
            StatusText.Text = "背景已更新：" + dlg.FileName;
        }

        private void OnClearBackground(object sender, RoutedEventArgs e)
        {
            _settings.BackgroundPath = null;
            _settings.BackgroundEnabled = false;
            _settings.Save();
            _loadingUi = true;
            ChkBgEnable.IsChecked = false;
            _loadingUi = false;
            ApplyBackgroundSettings();
        }

        private void OnBgSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loadingUi || _settings == null) return;
            _settings.BackgroundBlur = SliderBlur.Value;
            _settings.BackgroundOpacity = SliderOpacity.Value;
            ApplyBackgroundSettings(save: false);
        }

        private void ApplyBackgroundSettings(bool save = true)
        {
            if (save) _settings?.Save();

            string path = _settings?.BackgroundPath;
            bool enable = _settings != null && _settings.BackgroundEnabled && !string.IsNullOrEmpty(path) && File.Exists(path);

            BackgroundHost.Visibility = enable ? Visibility.Visible : Visibility.Collapsed;
            BgPathText.Text = string.IsNullOrEmpty(path) ? "（未选择背景）" : path;

            double t = Math.Max(0, Math.Min(100, _settings?.BackgroundOpacity ?? 0)) / 100.0;
            ApplyContentScrim(enable, t);

            if (!enable)
            {
                _bgLoadedPath = null;
                return;
            }

            // 只在路径变化时重新解码，拖动滑块不会每帧读盘
            if (_bgLoadedPath != path || BgImage.Source == null)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    BgImage.Source = bmp;
                    _bgLoadedPath = path;
                }
                catch
                {
                    BackgroundHost.Visibility = Visibility.Collapsed;
                    _bgLoadedPath = null;
                    return;
                }
            }

            double blur = Math.Max(0, Math.Min(60, _settings.BackgroundBlur));
            if (BgImage.Effect is System.Windows.Media.Effects.BlurEffect be)
                be.Radius = blur;
            else
                BgImage.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = blur };

            // 透明度 0~100：100 = 背景最清晰。遮罩保底 0.3，避免文字落在花背景上看不清
            BgScrim.Opacity = Math.Round(0.30 + (1 - t) * 0.50, 3);
        }

        /// <summary>内容遮罩跟随滑块：背景越清晰遮罩越薄，最薄处仍保留 0.70，保证列表文字可读。</summary>
        private void ApplyContentScrim(bool backgroundVisible, double t)
        {
            var baseBrush = FindResource("BrushContentBg") as SolidColorBrush;

            if (!backgroundVisible)
            {
                if (baseBrush != null) ContentHost.Background = baseBrush;
                return;
            }

            var c = baseBrush?.Color ?? Color.FromRgb(0x10, 0x12, 0x16);
            byte a = (byte)Math.Round(255 * (0.95 - 0.25 * t));
            ContentHost.Background = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
        }

        private async System.Threading.Tasks.Task<string> TryLocalizeModAsync(ModItem m)
        {
            if (m == null) return "没有选中项目";
            if (!m.IsWorkshop) return "只有创意工坊 mod 才能转为本地直读";

            if (_lastScan == null || string.IsNullOrEmpty(_lastScan.AddonsDir))
                return "还没扫描到游戏 addons 目录";

            if (_addonList == null)
                return "addonlist 尚未加载";

            string rootFile = Path.Combine(_lastScan.AddonsDir, m.FileName);
            if (!File.Exists(rootFile))
            {
                try
                {
                    string src = m.FullPath;
                    string dst = rootFile;
                    await System.Threading.Tasks.Task.Run(() => File.Copy(src, dst, false));
                }
                catch (Exception ex)
                {
                    return "复制失败：" + ex.Message;
                }
            }

            _addonList.SetLocalMode(m.FileName, m.FileName);
            return null;
        }

        private async void OnLocalizeSelected(object sender, RoutedEventArgs e)
        {
            if (!(ModList.SelectedItem is ModItem m)) return;

            string error = await TryLocalizeModAsync(m);
            if (error != null)
            {
                MessageBox.Show(this, error, "转为 addons 直读", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string backup = _addonList.Save(!_backupDone);
            if (backup != null) _backupDone = true;

            await ReloadAsync();
            StatusText.Text = "已切换为 addons 直读：" + m.DisplayName;
        }

        private async void OnRestoreWorkshopMode(object sender, RoutedEventArgs e)
        {
            if (!(ModList.SelectedItem is ModItem m) || _addonList == null) return;

            _addonList.SetWorkshopMode(m.FileName);
            string backup = _addonList.Save(!_backupDone);
            if (backup != null) _backupDone = true;

            await ReloadAsync();
            StatusText.Text = "已恢复 Workshop 读取：" + m.DisplayName;
        }

        private async void OnAddonsOnlyToggle(object sender, RoutedEventArgs e)
        {
            if (_syncAddonsOnly || _settings == null || _addonList == null ||
                _lastScan == null || string.IsNullOrEmpty(_lastScan.AddonsDir))
                return;

            if (BtnAddonsOnly.IsChecked == true) await EnableAddonsOnlyAsync();
            else await DisableAddonsOnlyAsync();
        }

        private void SyncAddonsOnlyToggle()
        {
            if (BtnAddonsOnly == null) return;
            _syncAddonsOnly = true;
            BtnAddonsOnly.IsChecked = _settings?.AddonsOnlyMode == true;
            _syncAddonsOnly = false;
        }

        /// <summary>每次扫描后兜底：模式开启时，工坊项一律保持禁用（游戏可能把状态改回 1）。</summary>
        private void ApplyAddonsOnlyIfNeeded()
        {
            SyncAddonsOnlyToggle();
            if (_settings?.AddonsOnlyMode != true || _addonList == null) return;

            var ws = _mods.Where(m => m.IsWorkshop).ToList();
            var turnedOff = ws.Where(m => m.Enabled).ToList();

            _bulkChange = true;
            foreach (var m in turnedOff) m.Enabled = false;
            _bulkChange = false;

            bool dirty = false;
            if (turnedOff.Count > 0)
            {
                foreach (var m in turnedOff) _addonList.SetState(m, false);
                dirty = true;
            }

            int pre = 0;
            foreach (var id in WorkshopAcf.ReadSubscribed(_gamePath))
            {
                if (ws.Any(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
                if (_addonList.Find("workshop\\" + id + ".vpk") != null) continue;
                if (!WorkshopAcf.HasContentCache(_gamePath, id)) continue;
                _addonList.SetRawState(true, id + ".vpk", false);
                pre++; dirty = true;
            }

            if (dirty)
            {
                string backup = _addonList.Save(!_backupDone);
                if (backup != null) _backupDone = true;
                UpdateWarnings();
                StatusText.Text = $"仅本地读取：已静默 {turnedOff.Count} 个工坊 mod" +
                                  (pre > 0 ? $"，预置 {pre} 个待落地订阅项为禁用。" : "。");
            }
        }

        private async System.Threading.Tasks.Task EnableAddonsOnlyAsync(bool confirm = true, bool reload = true)
        {
            var ws = _mods.Where(m => m.IsWorkshop).ToList();
            if (ws.Count == 0 && confirm)
            {
                MessageBox.Show(this, "当前没有创意工坊 mod，本来就是只读 addons。", "仅本地读取");
                SyncAddonsOnlyToggle();
                return;
            }

            if (confirm)
            {
                int subscribed = WorkshopAcf.ReadSubscribed(_gamePath).Count;
                var r = MessageBox.Show(this,
                    $"把所有 {ws.Count} 个创意工坊 VPK 在 addonlist 里设为禁用，游戏启动后只挂载 addons 根目录的 VPK。\n\n" +
                    $"只改配置：不移动、不删除任何文件，也不用去 Steam 取消订阅（当前订阅表里还有 {subscribed} 项）。\n" +
                    "Steam 仍会做常规校验；只有工坊文件被删掉时，它才会补下载。随时可以关掉这个开关恢复原状。\n\n继续吗？",
                    "开启仅本地读取", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) { SyncAddonsOnlyToggle(); return; }
            }

            BtnAddonsOnly.IsEnabled = false;
            SetBusy("正在禁用创意工坊挂载…");

            var snapshot = ws.Where(m => m.Enabled).Select(m => m.Id).ToList();
            _settings.AddonsOnlyMode = true;
            _settings.WorkshopSnapshot = string.Join(",", snapshot);
            _settings.Save();

            _bulkChange = true;
            foreach (var m in ws) m.Enabled = false;
            _bulkChange = false;
            foreach (var m in ws) _addonList.SetState(m, false);

            int pre = 0;
            foreach (var id in WorkshopAcf.ReadSubscribed(_gamePath))
            {
                if (ws.Any(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
                if (_addonList.Find("workshop\\" + id + ".vpk") != null) continue;
                if (!WorkshopAcf.HasContentCache(_gamePath, id)) continue;
                _addonList.SetRawState(true, id + ".vpk", false);
                pre++;
            }

            string backup = _addonList.Save(!_backupDone);
            if (backup != null) _backupDone = true;

            BtnAddonsOnly.IsEnabled = true;
            if (reload) await ReloadAsync();
            else SyncAddonsOnlyToggle();
            StatusText.Text = $"仅本地读取已开启：工坊 {ws.Count} 个全部禁用" +
                              (pre > 0 ? $"，预置 {pre} 个待落地订阅项。" : "。") +
                              "（文件都在，没有退订要求）";
        }

        /// <summary>给工坊页用：批量下载完直接开启「仅本地读取」，不再弹第二次确认。</summary>
        public async System.Threading.Tasks.Task TurnOnAddonsOnlyAsync()
        {
            if (_settings == null || _addonList == null) return;
            await EnableAddonsOnlyAsync(confirm: false, reload: false);
        }

        private async void OnWorkshopAddonsOnlyRequested(object sender, EventArgs e)
        {
            await ReloadAsync();
            await TurnOnAddonsOnlyAsync();
        }

        private async System.Threading.Tasks.Task DisableAddonsOnlyAsync()
        {
            var r = MessageBox.Show(this,
                "将恢复开启前的工坊启用状态，只改 addonlist，不删除任何文件。\n\n继续吗？",
                "关闭仅本地读取", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) { SyncAddonsOnlyToggle(); return; }

            BtnAddonsOnly.IsEnabled = false;
            SetBusy("正在恢复工坊挂载…");

            var snap = new HashSet<string>(
                (_settings.WorkshopSnapshot ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);

            // 先关掉模式标记，否则启用工坊项会被拦截逻辑立刻改回禁用
            _settings.AddonsOnlyMode = false;
            _settings.WorkshopSnapshot = null;
            _settings.Save();

            int restored = 0;
            _bulkChange = true;
            foreach (var m in _mods.Where(x => x.IsWorkshop))
            {
                if (!snap.Contains(m.Id)) continue;
                var root = _mods.FirstOrDefault(x => !x.IsWorkshop &&
                                                     string.Equals(x.FileName, m.FileName, StringComparison.OrdinalIgnoreCase));
                if (root != null && root.Enabled) continue;
                m.Enabled = true;
                restored++;
            }
            _bulkChange = false;

            foreach (var m in _mods.Where(x => x.IsWorkshop))
                _addonList.SetState(m, m.Enabled);

            string backup = _addonList.Save(!_backupDone);
            if (backup != null) _backupDone = true;

            BtnAddonsOnly.IsEnabled = true;
            await ReloadAsync();
            StatusText.Text = $"仅本地读取已关闭：恢复启用 {restored} 个工坊 mod。";
        }

        private void OnOpenRepo(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://github.com/SakuraAzusa/L4D2-Mod-Manager")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开浏览器：\n" + ex.Message, "GitHub");
            }
        }

        private void OnOpenLicense(object sender, RoutedEventArgs e)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "LICENSE");
            if (!File.Exists(path))
            {
                MessageBox.Show(this, "程序目录里没有找到 LICENSE 文件。", "开源协议");
                return;
            }
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "开源协议"); }
        }

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            if (_mods.Count == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "导出 mod 清单",
                FileName = "l4d2-mods-" + DateTime.Now.ToString("yyyyMMdd") + ".csv",
                Filter = "CSV 文件 (*.csv)|*.csv"
            };
            if (dlg.ShowDialog(this) != true) return;

            var sb = new StringBuilder();
            sb.AppendLine("ID,名称,分类,角色,大小,文件数,状态,作者,备注,路径");
            foreach (var m in _mods.OrderBy(x => x.Categories.FirstOrDefault()).ThenBy(x => x.DisplayName))
            {
                sb.AppendLine(string.Join(",",
                    Csv(m.Id), Csv(m.DisplayName), Csv(m.CategoryText), Csv(m.CharacterText),
                    Csv(m.SizeText), m.FileCount.ToString(), Csv(m.StateText), Csv(m.Author), Csv(m.Note), Csv(m.FullPath)));
            }
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            StatusText.Text = "已导出：" + dlg.FileName;
        }

        private static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        // ================= 配置 =================

        private void LoadCfgList()
        {
            _cfgFiles = _cfg?.ListFiles() ?? new List<CfgFileItem>();
            CfgList.ItemsSource = _cfgFiles;
            if (_cfgFiles.Count > 0)
            {
                var auto = _cfgFiles.FirstOrDefault(f => string.Equals(f.Name, "autoexec.cfg", StringComparison.OrdinalIgnoreCase));
                CfgList.SelectedItem = auto ?? _cfgFiles[0];
            }
        }

        private void OnCfgSelected(object sender, SelectionChangedEventArgs e)
        {
            if (CfgList.SelectedItem is not CfgFileItem f) return;
            if (_cfgDirty)
            {
                var r = MessageBox.Show(this, "当前文件有未保存修改，切换会丢失。继续？", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return;
            }
            _loading = true;
            try
            {
                _cfgEncoding = _cfg.LoadEncoding(f.Path, out _cfgHadBom);
                CfgEditor.Text = _cfg.Read(f.Path);
                CfgPathText.Text = f.Path;
                _cfgDirty = false;
            }
            catch (Exception ex)
            {
                CfgEditor.Text = "// 读取失败: " + ex.Message;
            }
            finally { _loading = false; }
        }

        private void OnReloadCfg(object sender, RoutedEventArgs e)
        {
            if (CfgList.SelectedItem is CfgFileItem f)
            {
                _cfgDirty = false;
                _loading = true;
                CfgEditor.Text = _cfg.Read(f.Path);
                _loading = false;
                _cfgDirty = false;
            }
        }

        private void OnBackupCfg(object sender, RoutedEventArgs e)
        {
            if (CfgList.SelectedItem is not CfgFileItem f) return;
            try
            {
                string p = _cfg.Backup(f.Path);
                MessageBox.Show(this, "已备份到：\n" + p, "备份完成");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "备份失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSaveCfg(object sender, RoutedEventArgs e)
        {
            if (CfgList.SelectedItem is not CfgFileItem f) return;
            try
            {
                string bak = _cfg.Backup(f.Path);
                _cfg.Write(f.Path, CfgEditor.Text, _cfgEncoding, _cfgHadBom);
                _cfgDirty = false;
                StatusText.Text = "已保存 " + f.Name + "（备份：" + Path.GetFileName(bak) + "）";
                LoadCfgList();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnOpenCfgFolder(object sender, RoutedEventArgs e)
        {
            if (_cfg == null) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _cfg.CfgDir + "\"") { UseShellExecute = true }); }
            catch { }
        }
    }
}
