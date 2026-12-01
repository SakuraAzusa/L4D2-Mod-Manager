using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace L4D2ModManager.Core
{
    public sealed class AppSettings
    {
        public string GamePath { get; set; }
        public string LastTab { get; set; }
        public double WindowWidth { get; set; } = 1360;
        public double WindowHeight { get; set; } = 860;

        // 外观
        public bool DarkTheme { get; set; } = true;
        public bool BackgroundEnabled { get; set; }
        public string BackgroundPath { get; set; }
        public double BackgroundBlur { get; set; } = 20;
        public double BackgroundOpacity { get; set; } = 45;
        public bool ShowSourceGrouping { get; set; }
        public string SteamCmdPath { get; set; }

        // 仅 addons 模式：把所有工坊 VPK 在 addonlist 里禁用，游戏只挂载 addons 根目录。
        public bool AddonsOnlyMode { get; set; }
        public string WorkshopSnapshot { get; set; }   // 开启前处于启用状态的工坊 ID，逗号分隔

        // Mods / 来源 页共用的列宽（像素）：name / id / category / character / size / added / note
        public Dictionary<string, double> ColumnWidths { get; set; }

        // 名称列是否随窗口自动伸缩（用户手动拖过就变 false）
        public bool ColumnNameAutoFill { get; set; } = true;

        // 在管理器里改过名的本地 mod 文件名：列表按文件名显示，而不是 VPK 里的旧标题
        public List<string> RenamedFiles { get; set; }

        // 首次启动提示（介绍功能与数据位置）是否已经看过
        public bool FirstRunShown { get; set; }

        /// <summary>配置实际所在位置，供界面展示。</summary>
        [JsonIgnore]
        public string FilePath => AppPaths.SettingsFile;

        public static AppSettings Load()
        {
            AppPaths.EnsureMigrated();
            try
            {
                string path = AppPaths.SettingsFile;
                if (File.Exists(path))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
            }
            catch
            {
                // 配置损坏时回到默认值，不影响启动
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.WriteAllText(AppPaths.SettingsFile,
                    JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // 只读目录等情况静默失败，下次保存再试
            }
        }
    }
}
