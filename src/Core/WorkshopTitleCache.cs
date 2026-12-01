using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace L4D2ModManager.Core
{
    /// <summary>
    /// 工坊条目的真实标题缓存。只在用户点「读取工坊标题」时联网，
    /// 平时扫描完全走本地这份 JSON，不碰网络。
    /// </summary>
    public static class WorkshopTitleCache
    {
        private sealed class Entry
        {
            public string Title { get; set; }
            public long FetchedAt { get; set; }
        }

        private static readonly object Sync = new object();
        private static Dictionary<string, Entry> _map;
        private static bool _dirty;

        private static string FilePath => Path.Combine(AppPaths.DataDir, "workshop-titles.json");

        private static Dictionary<string, Entry> Map
        {
            get
            {
                if (_map != null) return _map;
                lock (Sync)
                {
                    if (_map != null) return _map;
                    try
                    {
                        if (File.Exists(FilePath))
                        {
                            var loaded = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath));
                            if (loaded != null)
                            {
                                _map = new Dictionary<string, Entry>(loaded, StringComparer.Ordinal);
                                return _map;
                            }
                        }
                    }
                    catch
                    {
                        // 缓存坏了就当空的，不影响使用
                    }
                    _map = new Dictionary<string, Entry>(StringComparer.Ordinal);
                    return _map;
                }
            }
        }

        /// <summary>读缓存里的标题，没有就返回 null（不联网）。</summary>
        public static string TryGet(string workshopId)
        {
            if (string.IsNullOrWhiteSpace(workshopId)) return null;
            lock (Sync)
            {
                return Map.TryGetValue(workshopId, out var e) && !string.IsNullOrWhiteSpace(e.Title)
                    ? e.Title
                    : null;
            }
        }

        public static void Put(string workshopId, string title)
        {
            if (string.IsNullOrWhiteSpace(workshopId) || string.IsNullOrWhiteSpace(title)) return;
            lock (Sync)
            {
                Map[workshopId] = new Entry
                {
                    Title = title.Trim(),
                    FetchedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                };
                _dirty = true;
            }
        }

        public static void Save()
        {
            lock (Sync)
            {
                if (!_dirty) return;
                try
                {
                    Prune();
                    Directory.CreateDirectory(AppPaths.DataDir);
                    File.WriteAllText(FilePath,
                        JsonSerializer.Serialize(Map, new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            DefaultIgnoreCondition = JsonIgnoreCondition.Never
                        }));
                    _dirty = false;
                }
                catch
                {
                    // 写不进去就下次再试
                }
            }
        }

        /// <summary>只保留最近 2000 条，别让缓存无限长。</summary>
        private static void Prune()
        {
            if (Map.Count <= 2000) return;
            var keep = Map.OrderByDescending(kv => kv.Value.FetchedAt).Take(2000)
                          .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            _map = keep;
        }

        public static int Count
        {
            get { lock (Sync) return Map.Count; }
        }
    }
}
