using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace L4D2ModManager.Core
{
    public sealed class ModItem : INotifyPropertyChanged
    {
        private bool _enabled;

        public string Id { get; set; }                 // 工坊 ID 或文件名
        public string FileName { get; set; }           // 3034954452.vpk
        public string FullPath { get; set; }
        public string AddonListKey { get; set; }       // workshop\xxx.vpk 或 xxx.vpk
        public bool IsWorkshop { get; set; }
        public string Title { get; set; }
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
                OnPropertyChanged(nameof(StateText));
            }
        }

        public string DisplayName => string.IsNullOrWhiteSpace(Title) ? FileName : Title;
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
