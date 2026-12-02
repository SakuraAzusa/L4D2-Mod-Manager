using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace L4D2ModManager.Core
{
    public sealed class ModItem : INotifyPropertyChanged
    {
        private bool _enabled;
        private bool? _pendingEnabled;
        private string _workshopTitle;

        public string Id { get; set; }                 // 工坊 ID 或文件名
        public string FileName { get; set; }           // 3034954452.vpk
        public string FullPath { get; set; }
        public string AddonListKey { get; set; }       // workshop\xxx.vpk 或 xxx.vpk
        public bool IsWorkshop { get; set; }
        public string Title { get; set; }               // mod 自带（addoninfo）的标题
        public string Author { get; set; }
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }
        public List<string> Categories { get; set; } = new List<string>();
        public List<string> Characters { get; set; } = new List<string>();
        public bool HasScript { get; set; }
        public bool HasScriptEntry { get; set; }
        public string ImagePath { get; set; }
        public string ContentSummary { get; set; }
        public string Note { get; set; }               // 新增 / 失效 / 解析失败
        public bool InAddonList { get; set; }
        public bool ParseFailed { get; set; }
        public bool IsLocalCopy { get; set; }

        /// <summary>在管理器里给本地 mod 改过名：显示名跟随真实文件名，不再用 mod 内标题。</summary>
        public bool UseFileNameAsName { get; set; }

        private bool _isRenaming;
        private string _renameText;

        /// <summary>列表里正在内联改名（双击名称进入）。</summary>
        public bool IsRenaming
        {
            get => _isRenaming;
            set
            {
                if (_isRenaming == value) return;
                _isRenaming = value;
                OnPropertyChanged(nameof(IsRenaming));
            }
        }

        /// <summary>内联改名时输入框里的文字。</summary>
        public string RenameText
        {
            get => _renameText;
            set
            {
                if (_renameText == value) return;
                _renameText = value;
                OnPropertyChanged(nameof(RenameText));
            }
        }

        /// <summary>文件已经在磁盘上改名成功，把模型同步过去（不重新扫描）。</summary>
        public void ApplyRename(string newFileName, string newFullPath)
        {
            FileName = newFileName;
            FullPath = newFullPath;
            AddonListKey = newFileName;
            Id = System.IO.Path.GetFileNameWithoutExtension(newFileName);
            UseFileNameAsName = true;

            OnPropertyChanged(nameof(FileName));
            OnPropertyChanged(nameof(FileBaseName));
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(WorkshopIdText));
            OnPropertyChanged(nameof(NameSourceText));
        }

        /// <summary>工坊页面上作者写的真实标题（点按钮联网读取后缓存，平时只读本地缓存）。</summary>
        public string WorkshopTitle
        {
            get => _workshopTitle;
            set
            {
                if (string.Equals(_workshopTitle, value, StringComparison.Ordinal)) return;
                _workshopTitle = value;
                OnPropertyChanged(nameof(WorkshopTitle));
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(NameSourceText));
            }
        }

        /// <summary>文件落进 addons 的时间（取创建时间，取不到退回修改时间）。</summary>
        public DateTime AddedTime { get; set; }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                OnPropertyChanged(nameof(Enabled));
                OnPropertyChanged(nameof(EffectiveEnabled));
                OnPropertyChanged(nameof(StateText));
            }
        }

        /// <summary>
        /// 表头批量勾选只记「待保存」的值，不马上写 addonlist。
        /// 单个 mod 的勾选走 <see cref="EffectiveEnabled"/>，会立即落盘。
        /// </summary>
        public bool? PendingEnabled
        {
            get => _pendingEnabled;
            set
            {
                if (_pendingEnabled == value) return;
                _pendingEnabled = value;
                OnPropertyChanged(nameof(PendingEnabled));
                OnPropertyChanged(nameof(EffectiveEnabled));
                OnPropertyChanged(nameof(HasPending));
            }
        }

        public bool HasPending => _pendingEnabled.HasValue;

        /// <summary>列表显示值：有未保存改动时显示待保存值，否则就是真实状态。</summary>
        public bool EffectiveEnabled
        {
            get => _pendingEnabled ?? _enabled;
            set
            {
                // 用户单独点了这一行：当作明确操作，立即生效，并放弃这一行的待保存值
                if (_pendingEnabled.HasValue) PendingEnabled = null;
                Enabled = value;
            }
        }

        public string DisplayName => ResolveDisplayName();
        public string FileBaseName => string.IsNullOrEmpty(FileName)
            ? ""
            : Path.GetFileNameWithoutExtension(FileName);
        public string WorkshopIdText => IsWorkshop ? Id : "—";
        public bool CanRename => !IsWorkshop;
        public string CategoryText => Categories.Count > 0 ? string.Join(" · ", Categories) : "其他";
        public string CharacterText => Characters.Count > 0 ? string.Join("、", Characters) : "—";
        public string SizeText => FormatSize(SizeBytes);
        public string StateText => Enabled ? "启用" : "禁用";
        public string AddedText => FormatAdded(AddedTime);
        public string AddedFullText => AddedTime <= DateTime.MinValue.AddDays(1)
            ? "文件时间未知"
            : AddedTime.ToString("yyyy-MM-dd HH:mm");
        public string SourceText => IsWorkshop ? "创意工坊" : (IsLocalCopy ? "本地直读" : "手动安装");
        public string SourceGroup => IsWorkshop ? "创意工坊" : "本地 addons";

        /// <summary>详情页用：这个名字是从哪来的。</summary>
        public string NameSourceText
        {
            get
            {
                if (!IsWorkshop)
                {
                    if (UseFileNameAsName) return "文件名（已改名）";
                    return string.IsNullOrWhiteSpace(Title) ? "文件名" : "mod 内标题";
                }

                string winner = PickName(Title, WorkshopTitle);
                if (winner == null) return "文件名（还没读过工坊标题）";
                return string.Equals(winner, (WorkshopTitle ?? "").Trim(), StringComparison.Ordinal)
                    ? "工坊标题"
                    : "mod 内标题";
            }
        }

        private string ResolveDisplayName()
        {
            // 用户改过名的本地 mod：他用什么名字，列表就显示什么
            if (!IsWorkshop && UseFileNameAsName && !string.IsNullOrWhiteSpace(FileBaseName))
                return FileBaseName;

            string best = PickName(Title, WorkshopTitle);
            if (!string.IsNullOrWhiteSpace(best)) return best;
            return string.IsNullOrWhiteSpace(FileBaseName) ? FileName : FileBaseName;
        }

        /// <summary>
        /// 在若干候选标题里选一个：优先带中文的（作者可能给了多语言名字），
        /// 都没有中文就用第一个非空的。
        /// </summary>
        private static string PickName(params string[] candidates)
        {
            string fallback = null;
            foreach (var c in candidates)
            {
                if (string.IsNullOrWhiteSpace(c)) continue;
                string v = c.Trim();
                if (fallback == null) fallback = v;
                if (HasChinese(v)) return v;
            }
            return fallback;
        }

        /// <summary>是否含中日韩统一表意文字（用来判断「有没有中文名」）。</summary>
        public static bool HasChinese(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char ch in text)
                if (ch >= 0x3400 && ch <= 0x9FFF) return true;
            return false;
        }

        /// <summary>列表里显示的短文本：今天 / 昨天 / 3 天前 / 2026-11-20。</summary>
        private static string FormatAdded(DateTime time)
        {
            if (time <= DateTime.MinValue.AddDays(1)) return "—";

            int days = (DateTime.Today - time.Date).Days;
            if (days <= 0) return "今天 " + time.ToString("HH:mm");
            if (days == 1) return "昨天";
            if (days < 7) return days + " 天前";
            return time.ToString("yyyy-MM-dd");
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
            return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.00") + " GB";
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class CategoryFilter
    {
        public string Name { get; set; }
        public string Key { get; set; }   // 空 = 全部
        public int Count { get; set; }
        public string Group { get; set; }
        public int GroupOrder { get; set; }
        public int SortOrder { get; set; }
        public string Label => Count > 0 ? $"{Name}  ({Count})" : Name;
    }
}
