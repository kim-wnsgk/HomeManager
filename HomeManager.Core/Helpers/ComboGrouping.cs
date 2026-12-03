using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace HomeManager.Core.Helpers
{
    /// <summary>콤보박스 항목이 속한 묶음 (예: 계좌 종류 "입출금", 카드 종류 "신용카드")</summary>
    public interface IGroupedItem
    {
        string Group { get; }
        /// <summary>묶음 순서 (작을수록 위)</summary>
        int GroupOrder { get; }
    }

    /// <summary>
    /// 콤보박스 항목이 IGroupedItem이고 묶음이 있으면 종류별로 묶어 회색 굵은 머리글과 함께 보여줌
    /// (통장·카드 선택칸: 입출금 / 예금 / … / 신용카드 / 체크카드 — 맥·폰 GroupPicker와 같음).
    /// 모든 ComboBox에 기본 스타일로 켜져 있고, 묶음이 없는 목록은 그대로 둠.
    /// </summary>
    public static class ComboGrouping
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(ComboGrouping), new PropertyMetadata(false, OnEnabledChanged));
        public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject o, bool v) => o.SetValue(EnabledProperty, v);

        private static readonly DependencyPropertyDescriptor ItemsSourceDesc =
            DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(ComboBox));

        private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ComboBox cb) return;
            if (e.NewValue is true) { ItemsSourceDesc.AddValueChanged(cb, OnItemsSourceChanged); Apply(cb); }
            else ItemsSourceDesc.RemoveValueChanged(cb, OnItemsSourceChanged);
        }

        private static void OnItemsSourceChanged(object? sender, EventArgs e) { if (sender is ComboBox cb) Apply(cb); }

        private static void Apply(ComboBox cb)
        {
            if (cb.ItemsSource is not IList list || list.Count == 0) return;
            var items = list.OfType<IGroupedItem>().ToList();
            if (items.Count == 0 || items.All(i => string.IsNullOrEmpty(i.Group))) return;
            if (CollectionViewSource.GetDefaultView(list) is not ListCollectionView view) return;

            // 묶음 순서 → 원래 목록 순서 (사람 순서 등은 그대로)
            var index = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < list.Count; i++) if (list[i] is { } o) index.TryAdd(o, i);
            using (view.DeferRefresh())
            {
                view.CustomSort = new ByGroup(index);
                if (view.GroupDescriptions.Count == 0) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IGroupedItem.Group)));
            }
            if (cb.GroupStyle.Count == 0) cb.GroupStyle.Add(MakeGroupStyle());
        }

        private sealed class ByGroup : IComparer
        {
            private readonly Dictionary<object, int> _index;
            public ByGroup(Dictionary<object, int> index) => _index = index;
            public int Compare(object? x, object? y)
            {
                int Order(object? o) => o is IGroupedItem g ? (string.IsNullOrEmpty(g.Group) ? int.MinValue : g.GroupOrder) : int.MinValue;
                int Idx(object? o) => o != null && _index.TryGetValue(o, out var i) ? i : int.MaxValue;
                var c = Order(x).CompareTo(Order(y));
                return c != 0 ? c : Idx(x).CompareTo(Idx(y));
            }
        }

        // 묶음 머리글: 회색 굵은 글씨 (이름이 없는 묶음 = "(선택 안 함)" 같은 항목은 머리글 없음)
        private static GroupStyle MakeGroupStyle()
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            text.SetValue(TextBlock.FontSizeProperty, 11.5);
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            text.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x8A, 0x93, 0xA0)));
            text.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 8, 0, 3));
            var hide = new Style(typeof(TextBlock));
            var trig = new DataTrigger { Binding = new Binding("Name"), Value = "" };
            trig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            hide.Triggers.Add(trig);
            text.SetValue(FrameworkElement.StyleProperty, hide);
            return new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = text } };
        }
    }
}
