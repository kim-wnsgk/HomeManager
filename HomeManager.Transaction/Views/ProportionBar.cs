using HomeManager.Transaction.ViewModels;
using System.Collections;
using System.Windows;
using System.Windows.Media;

namespace HomeManager.Transaction.Views
{
    /// <summary>자산 구성 비율을 한 줄 막대로 그림 (AssetCategory.Share × Color)</summary>
    public class ProportionBar : FrameworkElement
    {
        public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
            nameof(Items), typeof(IEnumerable), typeof(ProportionBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public IEnumerable? Items { get => (IEnumerable?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var r = h / 2;
            var clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
            dc.PushClip(clip);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF5)), null, new Rect(0, 0, w, h));
            double x = 0;
            var items = Items?.OfType<AssetCategory>().Where(c => c.Share > 0).ToList() ?? new();
            for (int i = 0; i < items.Count; i++)
            {
                var seg = items[i].Share * w;
                if (i == items.Count - 1) seg = Math.Max(seg, w - x);   // 반올림 틈 메우기
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(items[i].Color)!;
                dc.DrawRectangle(brush, null, new Rect(x, 0, Math.Max(0, seg - (i < items.Count - 1 ? 2 : 0)), h));
                x += seg;
            }
            dc.Pop();
        }
    }
}
