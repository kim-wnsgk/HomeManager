using HomeManager.Core.Services;
using HomeManager.Wedding;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HomeManager.Shell.Views
{
    /// <summary>
    /// 결혼 준비 분류 편집 창 (지금 장부만): 순서(▲▼)·이름 바꾸기·지우기·추가·기본으로, 결혼 장부는 '수입' 체크.
    /// 바뀔 때마다 바로 저장 → onChanged로 화면 새로. 맥 Pages/Desk/WeddingCategoryDesk.cs와 같음
    /// </summary>
    public static class WeddingCategoryDialog
    {
        private static Brush B(string key) => (Brush)Application.Current.Resources[key];
        private static Style S(string key) => (Style)Application.Current.Resources[key];
        private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));

        public static void Show(LifeStore<WeddingData> store, string book, Action onChanged)
        {
            var d = store.Data;
            var title = $"{WeddingBooks.Title(book)} 분류 편집";
            var win = new Window
            {
                Title = title, Width = 520, SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 80,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = B("BgBrush"),
            };
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
            if (owner != null && owner != win && owner.IsLoaded) { win.Owner = owner; win.Icon = Application.Current.MainWindow?.Icon; }
            else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var list = new StackPanel();
            var msg = new TextBlock { FontSize = 12, Foreground = Red, Margin = new Thickness(2, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            var isWedding = book == WeddingBooks.Wedding;
            string? renaming = null;   // 이름 바꾸는 중인 분류

            void Error(string? e) => msg.Text = e ?? "";
            void Save(string what)
            {
                store.Save($"{book} 분류: {what}");
                if (store.LastError != null) Error(store.LastError);
                onChanged();
                Draw();
            }

            Button Small(string text, string tip, Action act, bool enabled = true, Brush? color = null)
            {
                var b = new Button { Style = S("IconButton"), ToolTip = tip, IsEnabled = enabled, Margin = new Thickness(2, 0, 0, 0), Padding = new Thickness(6, 3, 6, 3) };
                b.Content = new TextBlock { Text = text, FontSize = 12, Foreground = color ?? B("SubTextBrush"), Opacity = enabled ? 1 : 0.3 };
                b.Click += (_, _) => act();
                return b;
            }

            void Draw()
            {
                list.Children.Clear();
                var cats = WeddingCategories.List(d, book);
                for (int i = 0; i < cats.Length; i++)
                {
                    var c = cats[i];
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 4), MinHeight = 32 };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    if (renaming == c)
                    {
                        // 이름 바꾸기: 칸 + 저장/취소
                        var box = new TextBox { Style = S("InputBox"), Text = c, Height = 30, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
                        void Apply()
                        {
                            var nw = box.Text.Trim();
                            if (nw == c) { renaming = null; Error(null); Draw(); return; }
                            var err = WeddingCategories.Rename(d, book, c, box.Text);
                            Error(err);
                            if (err != null) return;
                            renaming = null;
                            Save($"이름 '{c}' → '{nw}'");
                        }
                        box.KeyDown += (_, e) =>
                        {
                            if (e.Key == Key.Enter) { Apply(); e.Handled = true; }
                            else if (e.Key == Key.Escape) { renaming = null; Error(null); Draw(); e.Handled = true; }
                        };
                        g.Children.Add(box);
                        var ok = new Button { Style = S("SmallButton"), Content = "저장", Margin = new Thickness(6, 0, 0, 0) };
                        ok.Click += (_, _) => Apply();
                        var cancel = new Button { Style = S("SmallButton"), Content = "취소", Margin = new Thickness(4, 0, 0, 0) };
                        cancel.Click += (_, _) => { renaming = null; Error(null); Draw(); };
                        btns.Children.Add(ok); btns.Children.Add(cancel);
                        Grid.SetColumn(btns, 1); g.Children.Add(btns);
                        list.Children.Add(g);
                        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
                        continue;
                    }

                    var n = WeddingCategories.UseCount(d, book, c);
                    var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    name.Children.Add(new TextBlock { Text = c, FontSize = 13.5, Foreground = B("TextBrush"), VerticalAlignment = VerticalAlignment.Center });
                    name.Children.Add(new TextBlock { Text = $"{n}개", FontSize = 11.5, Foreground = B("SubTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
                    g.Children.Add(name);

                    if (isWedding)
                    {
                        var inc = new CheckBox
                        {
                            Content = "수입", IsChecked = WeddingCategories.IsIncome(d, book, c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
                            FontSize = 12, Foreground = B("SubTextBrush"), ToolTip = "받은 돈 (축의금·부모님 지원처럼)",
                        };
                        inc.Click += (_, _) =>
                        {
                            var on = inc.IsChecked == true;
                            WeddingCategories.SetIncome(d, book, c, on);
                            Save($"'{c}' {(on ? "수입으로" : "지출로")}");
                        };
                        btns.Children.Add(inc);
                    }
                    btns.Children.Add(Small("▲", "위로", () => { WeddingCategories.Move(d, book, c, -1); Save("순서"); }, i > 0));
                    btns.Children.Add(Small("▼", "아래로", () => { WeddingCategories.Move(d, book, c, 1); Save("순서"); }, i < cats.Length - 1));
                    btns.Children.Add(Small("이름 바꾸기", "이름 바꾸기 (그 분류 항목도 같이 바뀜)", () => { renaming = c; Error(null); Draw(); }, true, B("PrimaryBrush")));
                    btns.Children.Add(Small("지우기", "지우기", () =>
                    {
                        var used = WeddingCategories.UseCount(d, book, c);
                        var text = used > 0
                            ? $"'{c}' 분류의 항목 {used}개는 '{WeddingCategories.MoveTarget(d, book, c)}'(으)로 옮겨져요. 지울까요?"
                            : $"'{c}' 분류를 지울까요?";
                        if (MessageBox.Show(win, text, "분류 지우기", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        var err = WeddingCategories.Remove(d, book, c);
                        Error(err);
                        if (err == null) Save($"지움 '{c}'");
                    }, cats.Length > 1, Red));
                    Grid.SetColumn(btns, 1); g.Children.Add(btns);
                    list.Children.Add(g);
                }
            }

            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            head.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = B("TextBrush") });
            head.Children.Add(new TextBlock
            {
                Text = "▲▼로 순서, 이름을 바꾸면 그 분류 항목도 같이 바뀌어요. 지우면 항목은 '기타'로 옮겨져요." + (isWedding ? " '수입'은 받은 돈(축의금 등)이에요." : ""),
                FontSize = 12, Foreground = B("SubTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            });

            var addBox = new TextBox { Style = S("InputBox"), Height = 32, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "새 분류 이름" };
            var addBtn = new Button { Style = S("PrimaryButton"), Content = "추가", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(8, 0, 0, 0) };
            void AddCat()
            {
                var err = WeddingCategories.Add(d, book, addBox.Text);
                Error(err);
                if (err != null) return;
                var n = addBox.Text.Trim(); addBox.Text = "";
                Save($"추가 '{n}'");
                addBox.Focus();
            }
            addBtn.Click += (_, _) => AddCat();
            addBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { AddCat(); e.Handled = true; } };
            var addRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(addBtn, Dock.Right);
            addRow.Children.Add(addBtn); addRow.Children.Add(addBox);

            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            var close = new Button { Style = S("SecondaryButton"), Content = "닫기", Padding = new Thickness(18, 7, 18, 7) };
            close.Click += (_, _) => win.Close();
            var reset = new Button { Style = S("LinkButton"), Content = "기본으로 되돌리기", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            reset.Click += (_, _) =>
            {
                if (MessageBox.Show(win, "분류 목록을 처음 기본 목록으로 되돌릴까요?\n(항목의 분류는 그대로예요)", "기본으로 되돌리기", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                renaming = null;
                WeddingCategories.Reset(d, book); Error(null); Save("기본으로");
            };
            DockPanel.SetDock(close, Dock.Right);
            foot.Children.Add(close); foot.Children.Add(reset);
            // Esc: 이름 바꾸는 중이면 그것만 취소 (칸에서 처리), 아니면 닫기
            win.KeyDown += (_, e) => { if (e.Key == Key.Escape && !e.Handled) { win.Close(); e.Handled = true; } };

            Draw();
            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(new Border
            {
                Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 8, 4),
                Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 440, Content = list },
            });
            root.Children.Add(addRow);
            root.Children.Add(msg);
            root.Children.Add(foot);
            win.Content = new Border { Padding = new Thickness(22, 18, 22, 18), Child = root };
            win.ShowDialog();
        }
    }
}
