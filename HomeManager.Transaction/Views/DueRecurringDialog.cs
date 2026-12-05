using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HomeManager.Transaction.Views
{
    /// <summary>
    /// 날짜가 된 고정 지출·수입을 자동으로 넣지 않고 "빠져나갔나요?" 물어보는 창.
    /// 회차마다 [추가](그 날짜로 기록) / [아직](다음에 켤 때 다시 물음) / [취소](이번 회차는 안 빠져나감)
    /// </summary>
    public static class DueRecurringDialog
    {
        private static bool _open;
        /// <summary>테스트(스모크)에서 창이 막지 않게 끔</summary>
        public static bool Disabled { get; set; }

        /// <summary>물어볼 게 있으면 창을 띄움 (이미 떠 있으면 무시)</summary>
        public static void ShowIfAny()
        {
            if (_open || Disabled) return;
            var store = LedgerStore.Instance;
            var due = store.DueRecurrings();
            if (due.Count == 0) return;
            _open = true;
            try { Show(store, due); }
            finally { _open = false; }
        }

        private static Brush B(string key) => (Brush)Application.Current.Resources[key];
        private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

        private static void Show(LedgerStore store, List<LedgerStore.DueRecurring> due)
        {
            var list = new StackPanel();
            var win = new Window
            {
                Title = "고정 지출 확인", Width = 560, SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 80,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Background = B("BgBrush"),
            };
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
            if (owner != null && owner != win && owner.IsLoaded) { win.Owner = owner; win.Icon = Application.Current.MainWindow?.Icon; }
            else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            head.Children.Add(new TextBlock { Text = "빠져나갔나요?", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = B("TextBrush") });
            head.Children.Add(new TextBlock
            {
                Text = "날짜가 된 고정 항목이에요. 실제로 나갔으면 [추가], 아직이면 [아직](다음에 다시 물어요), 이번엔 안 나가면 [취소].",
                FontSize = 12, Foreground = B("SubTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });

            void Done(FrameworkElement row)
            {
                list.Children.Remove(row);
                if (list.Children.Count == 0) win.Close();
            }

            foreach (var d in due)
            {
                var r = d.Recurring;
                var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var icon = r.Type == EntryTypes.Expense && store.FindCard(r.CardId) is { } c ? BankIcons.ForCard(c)
                         : store.FindAccount(r.AccountId) is { } a ? BankIcons.ForAccount(a)
                         : r.Method == PayMethods.Cash ? BankIcons.For("현금") : null;
                if (icon != null)
                {
                    var ib = new Border
                    {
                        Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Hex(icon.Bg), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
                        Child = new Viewbox { Margin = new Thickness(4, 0, 4, 0), StretchDirection = StretchDirection.DownOnly, Child = new TextBlock { Text = icon.Text, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Hex(icon.Fg) } }
                    };
                    g.Children.Add(ib);
                }

                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var t1 = new TextBlock { FontSize = 14, Foreground = B("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
                t1.Inlines.Add(new System.Windows.Documents.Run(r.Name) { FontWeight = FontWeights.SemiBold });
                t1.Inlines.Add(new System.Windows.Documents.Run($"  {(r.Type == EntryTypes.Income ? "+" : "")}{r.Amount:N0}원") { FontWeight = FontWeights.Bold, Foreground = r.Type == EntryTypes.Income ? Hex("#1E9E6A") : B("TextBrush") });
                texts.Children.Add(t1);
                var method = r.Type == EntryTypes.Transfer ? $"{store.AccountName(r.AccountId)} → {store.AccountName(r.ToAccountId)}" : store.MethodLabel(r.Method, r.CardId, r.AccountId);
                texts.Children.Add(new TextBlock
                {
                    Text = string.Join(" · ", new[] { d.DateText, r.Owner, r.Category, method }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    FontSize = 11.5, Foreground = d.Date.Date < DateTime.Today ? Hex("#C27C00") : B("SubTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(texts, 1); g.Children.Add(texts);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                Button Btn(string text, string style, string tip) => new() { Content = text, Style = (Style)Application.Current.Resources[style], Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(12, 5, 12, 5), MinWidth = 0, ToolTip = tip };
                var add = Btn("추가", "PrimaryButton", $"{d.RecordDate:M월 d일}로 가계부에 기록");
                var later = Btn("아직", "SecondaryButton", "아직 안 빠져나감 — 다음에 켤 때 다시 물어요");
                var cancel = Btn("취소", "SecondaryButton", "이번 회차는 안 빠져나감 (건너뛰기, '고정·예정'에서 되돌릴 수 있음)");
                cancel.Foreground = Hex("#E5484D");
                btns.Children.Add(add); btns.Children.Add(later); btns.Children.Add(cancel);
                Grid.SetColumn(btns, 2); g.Children.Add(btns);

                var card = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8), BorderBrush = Hex("#E6E9EE"), BorderThickness = new Thickness(1), Child = g };
                g.Margin = new Thickness(0);
                add.Click += (_, _) => { store.ConfirmDue(d); Done(card); };
                later.Click += (_, _) => { LedgerStore.SnoozeDue(d); Done(card); };
                cancel.Click += (_, _) => { store.CancelDue(d); Done(card); };
                card.Tag = d;   // "모두 추가"는 아직 남아 있는 줄만
                list.Children.Add(card);
            }

            var foot = new DockPanel { Margin = new Thickness(0, 6, 0, 0), LastChildFill = false };
            var all = new Button { Content = "모두 추가", Style = (Style)Application.Current.Resources["PrimaryButton"], Padding = new Thickness(16, 7, 16, 7) };
            var close = new Button { Content = "나중에 (모두 아직)", Style = (Style)Application.Current.Resources["SecondaryButton"], Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(all, Dock.Right); DockPanel.SetDock(close, Dock.Right);
            foot.Children.Add(all); foot.Children.Add(close);
            all.Click += (_, _) =>
            {
                foreach (var d in list.Children.OfType<Border>().Select(b => b.Tag).OfType<LedgerStore.DueRecurring>().ToList()) store.ConfirmDue(d);
                list.Children.Clear(); win.Close();
            };
            close.Click += (_, _) => win.Close();
            // 그냥 닫으면 남은 것들은 "아직"
            win.Closed += (_, _) => { foreach (var d in list.Children.OfType<Border>().Select(b => b.Tag).OfType<LedgerStore.DueRecurring>()) LedgerStore.SnoozeDue(d); };
            win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { win.Close(); e.Handled = true; } };

            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 460, Content = list });
            root.Children.Add(foot);
            win.Content = new Border { Padding = new Thickness(22, 18, 22, 18), Child = root };
            win.ShowDialog();
        }
    }
}
