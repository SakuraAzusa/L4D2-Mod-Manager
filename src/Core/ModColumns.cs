using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using System.Windows;

namespace L4D2ModManager.Core
{
    /// <summary>
    /// Mods 页与「来源」页共用的列宽（像素）。所有列都是固定宽度，最右边留一列星号空白，
    /// 所以拖动列边界时只有被拖的那一列变宽、后面的列整体右移——和 Excel 一样。
    /// </summary>
    public sealed class ModColumns : INotifyPropertyChanged
    {
        public static ModColumns Current { get; } = new ModColumns();

        public const double MinNameWidth = 140;

        private double _name = 300;
        private double _id = 76;
        private double _category = 88;
        private double _character = 72;
        private double _size = 74;
        private double _added = 76;
        private double _note = 68;

        /// <summary>名称列是否跟着窗口剩余空间伸缩；用户手动拖过之后就不再自动填。</summary>
        public bool NameAutoFill { get; set; } = true;

        public double NameWidth
        {
            get => _name;
            set => Set(ref _name, value, nameof(NameWidth));
        }

        public double IdWidth
        {
            get => _id;
            set => Set(ref _id, value, nameof(IdWidth));
        }

        public double CategoryWidth
        {
            get => _category;
            set => Set(ref _category, value, nameof(CategoryWidth));
        }

        public double CharacterWidth
        {
            get => _character;
            set => Set(ref _character, value, nameof(CharacterWidth));
        }

        public double SizeWidth
        {
            get => _size;
            set => Set(ref _size, value, nameof(SizeWidth));
        }

        public double AddedWidth
        {
            get => _added;
            set => Set(ref _added, value, nameof(AddedWidth));
        }

        public double NoteWidth
        {
            get => _note;
            set => Set(ref _note, value, nameof(NoteWidth));
        }

        /// <summary>拖完一次后触发，供窗口把宽度写进设置。</summary>
        public event EventHandler Changed;

        public event PropertyChangedEventHandler PropertyChanged;

        public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

        /// <summary>重置为默认列宽（设置页「只重置设置」用）。</summary>
        public void Reset()
        {
            NameWidth = 300;
            IdWidth = 76;
            CategoryWidth = 88;
            CharacterWidth = 72;
            SizeWidth = 74;
            AddedWidth = 76;
            NoteWidth = 68;
            NameAutoFill = true;
            RaiseChanged();
        }

        private static readonly Dictionary<string, double> MinWidths = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["name"] = MinNameWidth,
            ["id"] = 56,
            ["category"] = 64,
            ["character"] = 56,
            ["size"] = 50,
            ["added"] = 56,
            ["note"] = 56
        };

        private static readonly string[] Order = { "name", "id", "category", "character", "size", "added", "note" };

        private double Get(string key)
        {
            switch (key)
            {
                case "name": return NameWidth;
                case "id": return IdWidth;
                case "category": return CategoryWidth;
                case "character": return CharacterWidth;
                case "size": return SizeWidth;
                case "added": return AddedWidth;
                default: return NoteWidth;
            }
        }

        private void Set(string key, double value)
        {
            switch (key)
            {
                case "name": NameWidth = value; break;
                case "id": IdWidth = value; break;
                case "category": CategoryWidth = value; break;
                case "character": CharacterWidth = value; break;
                case "size": SizeWidth = value; break;
                case "added": AddedWidth = value; break;
                default: NoteWidth = value; break;
            }
        }

        public double Total()
        {
            double sum = 0;
            foreach (var k in Order) sum += Get(k);
            return sum;
        }

        private double SumExcept(string key)
        {
            double sum = 0;
            foreach (var k in Order)
                if (k != key) sum += Get(k);
            return sum;
        }

        /// <summary>
        /// 拖动某列右边缘：delta 是鼠标横向位移，available 是表头可用宽度。
        /// 只有被拖的列变宽，右侧各列跟着右移，最右侧空白列吸收宽度变化。
        /// </summary>
        public void Resize(string key, double delta, double available)
        {
            if (string.IsNullOrEmpty(key) || !MinWidths.ContainsKey(key)) return;
            if (double.IsNaN(delta) || double.IsInfinity(delta)) return;

            double min = MinWidths[key];
            double current = Get(key);
            double target = current + delta;

            // 和 Excel 一样：想拖多宽就多宽，装不下就出横向滚动条
            const double max = 900;
            target = Math.Max(min, Math.Min(max, target));
            if (Math.Abs(target - current) < 0.5) return;

            // 用户自己调过名称列，就别再让它自动占满
            if (key == "name") NameAutoFill = false;

            Set(key, Math.Round(target));
        }

        /// <summary>
        /// 名称列没被手动调过时，由它吸收窗口宽度变化（放不下也先收它，收到最小再出横向滚动条）。
        /// 用户拖过名称列之后就不再自动伸缩。
        /// </summary>
        public bool Fit(double available)
        {
            if (double.IsNaN(available) || available <= 0) return false;
            if (!NameAutoFill) return false;

            double delta = available - Total();
            if (Math.Abs(delta) < 1) return false;

            double target = Math.Max(MinNameWidth, NameWidth + delta);
            if (Math.Abs(target - NameWidth) < 0.5) return false;

            NameWidth = Math.Round(target);
            return true;
        }

        public Dictionary<string, double> ToMap() => new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["name"] = NameWidth,
            ["id"] = IdWidth,
            ["category"] = CategoryWidth,
            ["character"] = CharacterWidth,
            ["size"] = SizeWidth,
            ["added"] = AddedWidth,
            ["note"] = NoteWidth
        };

        public void Apply(IDictionary<string, double> map)
        {
            if (map == null) return;
            foreach (var kv in map)
            {
                if (!MinWidths.ContainsKey(kv.Key)) continue;
                if (double.IsNaN(kv.Value) || kv.Value <= 0) continue;
                Set(kv.Key, Math.Max(MinWidths[kv.Key], Math.Min(900, kv.Value)));
            }
        }

        private void Set(ref double field, double value, string name)
        {
            if (Math.Abs(field - value) < 0.01) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>把 double 宽度转成像素 GridLength，供 ColumnDefinition.Width 绑定。</summary>
    public sealed class PxWidthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            double px = 80;
            if (value is double d) px = d;
            else if (value != null) double.TryParse(value.ToString(), out px);
            return new GridLength(Math.Max(0, px), GridUnitType.Pixel);
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => Binding.DoNothing;
    }
}
