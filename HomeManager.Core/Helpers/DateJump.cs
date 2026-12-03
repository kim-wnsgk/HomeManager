using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 달력 제목("2026년 11월")을 누르면 날짜 고르기 창이 뜨게 하는 붙임 속성.
    /// 사용: &lt;TextBlock h:DateJump.Date="{Binding SelectedDate}" .../&gt;
    /// 월 고르기로 시작 → 위 "2026년"을 누르면 연도 고르기 → 연도 → 월 → 일 순서로 고름.
    /// 맥·폰은 HomeManager.Mobile/Services/DateJumpPicker.cs (같은 모양·순서).
    /// </summary>
    public static class DateJump
    {
        public static readonly DependencyProperty DateProperty = DependencyProperty.RegisterAttached(
            "Date", typeof(DateTime), typeof(DateJump),
            new FrameworkPropertyMetadata(DateTime.Today, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnAttach));

        public static DateTime GetDate(DependencyObject o) => (DateTime)o.GetValue(DateProperty);
        public static void SetDate(DependencyObject o, DateTime v) => o.SetValue(DateProperty, v);

        private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached("Hooked", typeof(bool), typeof(DateJump));

        private static void OnAttach(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement fe || (bool)fe.GetValue(HookedProperty)) return;
            fe.SetValue(HookedProperty, true);
            fe.Cursor = Cursors.Hand;
            if (fe is TextBlock tb)
            {
                Brush? normal = null;
                tb.MouseEnter += (_, _) => { normal = tb.Foreground; tb.Foreground = Brushes_.Primary; };
                tb.MouseLeave += (_, _) => { if (normal != null) tb.Foreground = normal; };
            }
            if (fe.ToolTip == null) fe.ToolTip = "눌러서 연도·월·일 고르기";
            fe.MouseLeftButtonUp += (_, _) => Open(fe);
        }

        private static void Open(FrameworkElement anchor)
        {
            var popup = new Popup
            {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom, VerticalOffset = 6,
                StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
            };
            var view = new JumpView(GetDate(anchor).Date, picked =>
            {
                popup.IsOpen = false;
                if (picked is { } d) anchor.SetCurrentValue(DateProperty, d);
            });
            popup.Child = view;
            popup.IsOpen = true;
        }

        private static class Brushes_
        {
            public static readonly Brush Primary = Freeze(new SolidColorBrush(Color.FromRgb(0x3D, 0x63, 0xDD)));
            public static readonly Brush PrimaryLight = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF2, 0xFD)));
            public static readonly Brush Text = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)));
            public static readonly Brush Sub = Freeze(new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)));
            public static readonly Brush Sun = Freeze(new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)));
            public static readonly Brush Line = Freeze(new SolidColorBrush(Color.FromRgb(0xE3, 0xE7, 0xEE)));
            private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        }

        /// <summary>창 안 내용 (연도 / 월 / 일 세 단계)</summary>
        private class JumpView : Border
        {
            private enum Mode { Year, Month, Day }

            private readonly DateTime _initial;
            private readonly Action<DateTime?> _done;
            private Mode _mode = Mode.Month;
            private int _year, _month, _yearPage;
            private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes_.Text, VerticalAlignment = VerticalAlignment.Center };
            private readonly TextBlock _caret = new() { Text = " ▾", FontSize = 11, Foreground = Brushes_.Sub, VerticalAlignment = VerticalAlignment.Center };
            private readonly UniformGrid _grid = new();

            public JumpView(DateTime initial, Action<DateTime?> done)
            {
                _initial = initial; _done = done;
                _year = initial.Year; _month = initial.Month; _yearPage = initial.Year - 4;

                Background = Brushes.White; BorderBrush = Brushes_.Line; BorderThickness = new Thickness(1);
                CornerRadius = new CornerRadius(12); Padding = new Thickness(12, 10, 12, 8); Margin = new Thickness(10);
                Width = 300;
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.16, Direction = 270 };

                var titleBtn = Btn(new StackPanel { Orientation = Orientation.Horizontal, Children = { _title, _caret } }, Up, padding: new Thickness(10, 5, 10, 5));
                titleBtn.HorizontalAlignment = HorizontalAlignment.Center;
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
                var prev = Arrow("‹", () => Move(-1)); DockPanel.SetDock(prev, Dock.Left);
                var next = Arrow("›", () => Move(1)); DockPanel.SetDock(next, Dock.Right);
                head.Children.Add(prev); head.Children.Add(next); head.Children.Add(titleBtn);

                var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var cancel = Btn(Txt("취소", Brushes_.Sub, true), () => _done(null), padding: new Thickness(10, 5, 10, 5)); DockPanel.SetDock(cancel, Dock.Right);
                var today = Btn(Txt("오늘", Brushes_.Primary, true), () => _done(DateTime.Today), padding: new Thickness(10, 5, 10, 5));
                today.HorizontalAlignment = HorizontalAlignment.Left;
                foot.Children.Add(cancel); foot.Children.Add(today);

                var stack = new StackPanel();
                stack.Children.Add(head); stack.Children.Add(_grid); stack.Children.Add(foot);
                Child = stack;
                Focusable = true;
                Loaded += (_, _) => Keyboard.Focus(this);
                KeyDown += (_, e) => { if (e.Key == Key.Escape) { _done(null); e.Handled = true; } };
                Draw();
            }

            private void Up()
            {
                if (_mode == Mode.Day) _mode = Mode.Month;
                else if (_mode == Mode.Month) { _mode = Mode.Year; _yearPage = _year - 4; }
                Draw();
            }

            private void Move(int dir)
            {
                switch (_mode)
                {
                    case Mode.Year: _yearPage += 12 * dir; break;
                    case Mode.Month: _year += dir; break;
                    default:
                        var m = new DateTime(_year, _month, 1).AddMonths(dir);
                        _year = m.Year; _month = m.Month; break;
                }
                Draw();
            }

            private void Draw()
            {
                _grid.Children.Clear();
                _caret.Visibility = _mode == Mode.Year ? Visibility.Collapsed : Visibility.Visible;
                if (_mode == Mode.Year)
                {
                    _title.Text = $"{_yearPage}년 ~ {_yearPage + 11}년";
                    _grid.Columns = 3; _grid.Rows = 4;
                    for (int i = 0; i < 12; i++)
                    {
                        int y = _yearPage + i;
                        _grid.Children.Add(Cell($"{y}", y == _year, y == DateTime.Today.Year, Brushes_.Text, 48, () => { _year = y; _mode = Mode.Month; Draw(); }));
                    }
                }
                else if (_mode == Mode.Month)
                {
                    _title.Text = $"{_year}년";
                    _grid.Columns = 3; _grid.Rows = 4;
                    for (int i = 0; i < 12; i++)
                    {
                        int m = i + 1;
                        bool sel = _year == _initial.Year && m == _initial.Month;
                        bool now = _year == DateTime.Today.Year && m == DateTime.Today.Month;
                        _grid.Children.Add(Cell($"{m}월", sel, now, Brushes_.Text, 48, () => { _month = m; _mode = Mode.Day; Draw(); }));
                    }
                }
                else
                {
                    _title.Text = $"{_year}년 {_month}월";
                    _grid.Columns = 7; _grid.Rows = 7;
                    string[] wd = { "일", "월", "화", "수", "목", "금", "토" };
                    for (int c = 0; c < 7; c++)
                        _grid.Children.Add(new TextBlock { Text = wd[c], FontSize = 11.5, Height = 24, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 4, 0, 0),
                            Foreground = c == 0 ? Brushes_.Sun : c == 6 ? Brushes_.Primary : Brushes_.Sub });
                    var first = new DateTime(_year, _month, 1);
                    int offset = (int)first.DayOfWeek, days = DateTime.DaysInMonth(_year, _month);
                    for (int i = 0; i < offset; i++) _grid.Children.Add(new Border());
                    for (int d = 1; d <= days; d++)
                    {
                        var date = new DateTime(_year, _month, d);
                        var fg = date.DayOfWeek == DayOfWeek.Sunday || KoreanHolidays.Name(date) != null ? Brushes_.Sun : date.DayOfWeek == DayOfWeek.Saturday ? Brushes_.Primary : Brushes_.Text;
                        _grid.Children.Add(Cell($"{d}", date == _initial, date == DateTime.Today, fg, 34, () => _done(date)));
                    }
                    while (_grid.Children.Count < 49) _grid.Children.Add(new Border());
                }
            }

            private static TextBlock Txt(string s, Brush fg, bool bold) =>
                new() { Text = s, FontSize = 13, Foreground = fg, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };

            private static Border Cell(string text, bool selected, bool today, Brush fg, double h, Action tap)
            {
                var b = new Border
                {
                    Height = h, Margin = new Thickness(2), CornerRadius = new CornerRadius(8),
                    Background = selected ? Brushes_.Primary : Brushes.Transparent,
                    BorderBrush = Brushes_.Primary, BorderThickness = new Thickness(today && !selected ? 1.5 : 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = text, FontSize = 13.5, FontWeight = selected || today ? FontWeights.Bold : FontWeights.Normal,
                        Foreground = selected ? Brushes.White : fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                if (!selected)
                {
                    b.MouseEnter += (_, _) => b.Background = Brushes_.PrimaryLight;
                    b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
                }
                b.MouseLeftButtonUp += (_, e) => { e.Handled = true; tap(); };
                return b;
            }

            private static Border Arrow(string s, Action tap) =>
                Btn(new TextBlock { Text = s, FontSize = 20, Foreground = Brushes_.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -4, 0, 0) }, tap, width: 34);

            private static Border Btn(UIElement content, Action tap, Thickness? padding = null, double width = double.NaN)
            {
                var b = new Border { Child = content, CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    Padding = padding ?? new Thickness(0, 4, 0, 4), Width = width, VerticalAlignment = VerticalAlignment.Center };
                b.MouseEnter += (_, _) => b.Background = Brushes_.PrimaryLight;
                b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonUp += (_, e) => { e.Handled = true; tap(); };
                return b;
            }
        }
    }
}
