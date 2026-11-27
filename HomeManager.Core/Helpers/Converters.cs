using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace HomeManager.Core.Helpers
{
    /// <summary>값 == 파라미터 → true. RadioButton 그룹 바인딩용 (ConvertBack: true면 파라미터 반환)</summary>
    public class EqualsConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c) =>
            string.Equals(value?.ToString(), p?.ToString(), StringComparison.Ordinal);
        public object ConvertBack(object? value, Type t, object? p, CultureInfo c) =>
            value is true ? p! : Binding.DoNothing;
    }

    /// <summary>값 == 파라미터 → Visible. 파라미터를 '|'로 여러 개 지정 가능, '!'로 시작하면 반대</summary>
    public class EqualsToVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            var s = p?.ToString() ?? "";
            bool neg = s.StartsWith("!");
            if (neg) s = s[1..];
            bool eq = s.Split('|').Contains(value?.ToString() ?? "");
            return eq ^ neg ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>bool / 비어있지 않은 문자열 / 0이 아닌 숫자 / 항목 있는 컬렉션 → Visible. 파라미터 "!"면 반대</summary>
    public class TruthyToVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            bool truthy = value switch
            {
                null => false,
                bool b => b,
                string s => !string.IsNullOrWhiteSpace(s),
                int i => i != 0,
                decimal d => d != 0,
                double d => d != 0,
                ICollection col => col.Count > 0,
                _ => true
            };
            if (p?.ToString() == "!") truthy = !truthy;
            return truthy ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>지출/수입/이체 → 색상</summary>
    public class EntryTypeBrushConverter : IValueConverter
    {
        public static readonly Brush Expense  = Frozen("#E5484D");
        public static readonly Brush Income   = Frozen("#12A26B");
        public static readonly Brush Transfer = Frozen("#7F8C8D");
        public static readonly Brush CardPay  = Frozen("#7C5CD6");
        private static Brush Frozen(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

        public object Convert(object? value, Type t, object? p, CultureInfo c) => value?.ToString() switch
        {
            "수입" => Income, "이체" => Transfer, "카드대금" => CardPay, _ => Expense
        };
        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>남편/아내/공동 → 색상</summary>
    public class OwnerBrushConverter : IValueConverter
    {
        private static readonly Brush Husband = Make("#3D63DD");
        private static readonly Brush Wife    = Make("#DB5C8A");
        private static readonly Brush Joint   = Make("#8B6BD9");
        private static readonly Brush All     = Make("#475569");
        private static Brush Make(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
        public object Convert(object? value, Type t, object? p, CultureInfo c) => value?.ToString() switch
        {
            "남편" => Husband, "아내" => Wife, "전체" => All, _ => Joint
        };
        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>0~1 비율 × 파라미터(최대 길이)</summary>
    public class RatioToLengthConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            double r = value is double d ? d : value is decimal m ? (double)m : 0;
            double max = double.TryParse(p?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var x) ? x : 100;
            return Math.Max(0, Math.Min(1, r)) * max;
        }
        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }
}
