using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace HomeManager.Core.Helpers
{
    /// <summary>끌어서 놓았을 때 넘겨주는 값: 옮길 항목(Item)과 놓은 자리의 항목(Target)</summary>
    public record DragReorderArgs(object Item, object Target);

    /// <summary>
    /// 목록(ItemsControl·ListBox·DataGrid) 끌어서 순서 바꾸기.
    ///  · 목록에 DragReorder.IsEnabled="True", DragReorder.DropCommand="{Binding ...}" (매개변수 = DragReorderArgs)
    ///  · 줄 안의 손잡이(⋮⋮)에 DragReorder.IsHandle="True" — 손잡이를 잡고 몇 픽셀 움직여야 끌기 시작
    ///    (그냥 클릭·더블클릭·체크박스는 그대로 동작)
    ///  · Group이 같은 목록끼리는 서로 옮길 수 있음 (예: 장보기 분류별 목록)
    /// </summary>
    public static class DragReorder
    {
        public static readonly DependencyProperty IsEnabledProperty =
            DependencyProperty.RegisterAttached("IsEnabled", typeof(bool), typeof(DragReorder), new PropertyMetadata(false, OnIsEnabledChanged));
        public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(DependencyObject o, bool v) => o.SetValue(IsEnabledProperty, v);

        public static readonly DependencyProperty DropCommandProperty =
            DependencyProperty.RegisterAttached("DropCommand", typeof(ICommand), typeof(DragReorder), new PropertyMetadata(null));
        public static ICommand? GetDropCommand(DependencyObject o) => (ICommand?)o.GetValue(DropCommandProperty);
        public static void SetDropCommand(DependencyObject o, ICommand? v) => o.SetValue(DropCommandProperty, v);

        /// <summary>같은 Group 이름을 가진 다른 목록에서 끌어온 항목도 받음</summary>
        public static readonly DependencyProperty GroupProperty =
            DependencyProperty.RegisterAttached("Group", typeof(string), typeof(DragReorder), new PropertyMetadata(null));
        public static string? GetGroup(DependencyObject o) => (string?)o.GetValue(GroupProperty);
        public static void SetGroup(DependencyObject o, string? v) => o.SetValue(GroupProperty, v);

        /// <summary>끌기 손잡이 (마우스 모양이 위아래 화살표로 바뀜)</summary>
        public static readonly DependencyProperty IsHandleProperty =
            DependencyProperty.RegisterAttached("IsHandle", typeof(bool), typeof(DragReorder), new PropertyMetadata(false, OnIsHandleChanged));
        public static bool GetIsHandle(DependencyObject o) => (bool)o.GetValue(IsHandleProperty);
        public static void SetIsHandle(DependencyObject o, bool v) => o.SetValue(IsHandleProperty, v);

        private static void OnIsHandleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FrameworkElement fe && e.NewValue is true)
            {
                fe.Cursor = Cursors.SizeNS;
                if (fe.ToolTip == null) fe.ToolTip = "끌어서 순서 바꾸기";
                if (fe is TextBlock tb && tb.Background == null) tb.Background = Brushes.Transparent;   // 글자 사이 빈칸도 잡히게
            }
        }

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ItemsControl ic) return;
            ic.PreviewMouseLeftButtonDown -= OnMouseDown;
            ic.PreviewMouseMove -= OnMouseMove;
            ic.PreviewMouseLeftButtonUp -= OnMouseUp;
            ic.DragOver -= OnDragOver;
            ic.DragLeave -= OnDragLeave;
            ic.Drop -= OnDrop;
            if (e.NewValue is true)
            {
                ic.AllowDrop = true;
                ic.PreviewMouseLeftButtonDown += OnMouseDown;
                ic.PreviewMouseMove += OnMouseMove;
                ic.PreviewMouseLeftButtonUp += OnMouseUp;
                ic.DragOver += OnDragOver;
                ic.DragLeave += OnDragLeave;
                ic.Drop += OnDrop;
            }
        }

        // ── 끌기 시작 ──
        private sealed class Payload
        {
            public required ItemsControl Source { get; init; }
            public required object Item { get; init; }
        }

        private static ItemsControl? _pendingIc;
        private static object? _pendingItem;
        private static Point _start;

        private static void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            var ic = (ItemsControl)sender;
            _pendingIc = null; _pendingItem = null;
            var src = AsVisual(e.OriginalSource as DependencyObject);
            if (src == null || !IsInHandle(src, ic)) return;
            var (item, _) = FindRow(ic, src);
            if (item == null) return;
            _pendingIc = ic; _pendingItem = item;
            _start = e.GetPosition(ic);
            e.Handled = true;   // 손잡이를 누른 건 줄 선택·드래그 선택으로 넘기지 않음
        }

        private static void OnMouseUp(object sender, MouseButtonEventArgs e) { _pendingIc = null; _pendingItem = null; }

        private static void OnMouseMove(object sender, MouseEventArgs e)
        {
            var ic = (ItemsControl)sender;
            if (_pendingIc != ic || _pendingItem == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { _pendingIc = null; _pendingItem = null; return; }
            var p = e.GetPosition(ic);
            if (Math.Abs(p.X - _start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(p.Y - _start.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            var payload = new Payload { Source = ic, Item = _pendingItem };
            _pendingIc = null; _pendingItem = null;
            try { DragDrop.DoDragDrop(ic, new DataObject(typeof(Payload), payload), DragDropEffects.Move); }
            finally { ClearLine(); }
        }

        // ── 놓을 자리 표시 ──
        private static void OnDragOver(object sender, DragEventArgs e)
        {
            var ic = (ItemsControl)sender;
            var target = Resolve(ic, e, out var payload, out var row);
            if (payload == null) return;   // 다른 목록(안쪽 목록 등)이 처리하게 그대로 둠
            e.Handled = true;
            if (target == null || row == null || Equals(target, payload.Item))
            {
                e.Effects = target == null ? DragDropEffects.None : DragDropEffects.Move;
                ClearLine();
                return;
            }
            e.Effects = DragDropEffects.Move;
            // 같은 목록에서 아래로 끌면 놓을 줄의 아래쪽에, 위로 끌면 위쪽에 선
            var below = payload.Source == ic && ic.Items.IndexOf(payload.Item) < ic.Items.IndexOf(target);
            ShowLine(row, below);
            AutoScroll(ic, e);
        }

        private static void OnDragLeave(object sender, DragEventArgs e)
        {
            var ic = (ItemsControl)sender;
            var p = e.GetPosition(ic);
            if (p.X < 0 || p.Y < 0 || p.X >= ic.ActualWidth || p.Y >= ic.ActualHeight) ClearLine();
        }

        private static void OnDrop(object sender, DragEventArgs e)
        {
            var ic = (ItemsControl)sender;
            var target = Resolve(ic, e, out var payload, out _);
            if (payload == null) return;
            e.Handled = true;
            ClearLine();
            if (target == null || Equals(target, payload.Item)) return;
            var cmd = GetDropCommand(ic);
            var args = new DragReorderArgs(payload.Item, target);
            if (cmd?.CanExecute(args) == true) cmd.Execute(args);
        }

        /// <summary>이 목록이 받을 수 있는 끌기면 payload와 놓을 자리 항목을 찾아줌</summary>
        private static object? Resolve(ItemsControl ic, DragEventArgs e, out Payload? payload, out FrameworkElement? row)
        {
            row = null;
            payload = e.Data.GetDataPresent(typeof(Payload)) ? e.Data.GetData(typeof(Payload)) as Payload : null;
            if (payload == null) return null;
            if (payload.Source != ic)
            {
                var g = GetGroup(ic);
                if (string.IsNullOrEmpty(g) || g != GetGroup(payload.Source)) { payload = null; return null; }
            }
            var src = AsVisual(e.OriginalSource as DependencyObject);
            if (src == null) return null;
            var (item, r) = FindRow(ic, src);
            row = r;
            return item;
        }

        // ── 찾기 ──
        private static DependencyObject? AsVisual(DependencyObject? d)
        {
            while (d != null && d is not Visual && d is not System.Windows.Media.Media3D.Visual3D)
                d = d is FrameworkContentElement fce ? fce.Parent : LogicalTreeHelper.GetParent(d);
            return d;
        }

        private static DependencyObject? Parent(DependencyObject d) =>
            d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

        private static bool IsInHandle(DependencyObject src, ItemsControl ic)
        {
            for (var d = src; d != null && d != ic; d = Parent(d))
            {
                if (GetIsHandle(d)) return true;
                if (d is ItemsControl inner && GetIsEnabled(inner)) return false;   // 안쪽 목록의 손잡이
            }
            return false;
        }

        /// <summary>src가 속한 줄(이 목록의 항목)과 그 줄 전체 요소</summary>
        private static (object? item, FrameworkElement? row) FindRow(ItemsControl ic, DependencyObject src)
        {
            object? item = null; FrameworkElement? row = null;
            for (var d = src; d != null && d != ic; d = Parent(d))
            {
                if (d is ItemsControl inner && GetIsEnabled(inner) && item == null) return (null, null);
                if (d is not FrameworkElement fe) continue;
                var dc = fe.DataContext;
                if (item == null)
                {
                    if (dc != null && dc != ic.DataContext && ic.Items.Contains(dc)) { item = dc; row = fe; }
                }
                else if (Equals(dc, item)) row = fe;   // 같은 항목인 가장 바깥 요소 = 줄 전체
                else break;
            }
            return (item, row);
        }

        private static void AutoScroll(ItemsControl ic, DragEventArgs e)
        {
            var sv = FindChild<ScrollViewer>(ic) ?? FindAncestor<ScrollViewer>(ic);
            if (sv == null) return;
            var p = e.GetPosition(sv);
            if (p.Y < 24) sv.ScrollToVerticalOffset(sv.VerticalOffset - 12);
            else if (p.Y > sv.ActualHeight - 24) sv.ScrollToVerticalOffset(sv.VerticalOffset + 12);
        }

        private static T? FindChild<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T t) return t;
                if (FindChild<T>(c) is T r) return r;
            }
            return null;
        }

        private static T? FindAncestor<T>(DependencyObject d) where T : DependencyObject
        {
            for (var p = VisualTreeHelper.GetParent(d); p != null; p = VisualTreeHelper.GetParent(p))
                if (p is T t) return t;
            return null;
        }

        // ── 파란 선 (2px) ──
        private static InsertLine? _line;

        private static void ShowLine(FrameworkElement row, bool below)
        {
            if (_line != null && _line.AdornedElement == row && _line.Below == below) return;
            ClearLine();
            var layer = AdornerLayer.GetAdornerLayer(row);
            if (layer == null) return;
            _line = new InsertLine(row, below);
            layer.Add(_line);
        }

        private static void ClearLine()
        {
            if (_line == null) return;
            AdornerLayer.GetAdornerLayer(_line.AdornedElement)?.Remove(_line);
            _line = null;
        }

        private sealed class InsertLine : Adorner
        {
            private static readonly Pen LinePen = MakePen();
            public bool Below { get; }
            public InsertLine(UIElement row, bool below) : base(row) { Below = below; IsHitTestVisible = false; }

            private static Pen MakePen()
            {
                var p = new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x63, 0xDD)), 2);
                p.Freeze();
                return p;
            }

            protected override void OnRender(DrawingContext dc)
            {
                var size = AdornedElement.RenderSize;
                var y = Below ? size.Height - 1 : 1;
                dc.DrawLine(LinePen, new Point(0, y), new Point(size.Width, y));
            }
        }
    }
}
