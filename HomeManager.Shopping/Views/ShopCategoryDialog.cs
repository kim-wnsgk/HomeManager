using HomeManager.Core.Services;
using HomeManager.Shopping.ViewModels;
using ShoppingData = HomeManager.Shopping.ViewModels.ShoppingData;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HomeManager.Shopping.Views
{
    /// <summary>
    /// 쇼핑 분류 편집 창: 이름 바꾸기(칸을 고치고 Enter/다른 곳 누르기)·순서(↑↓)·지우기(물건은 '기타'로)·추가.
    /// 바뀔 때마다 바로 저장 (맥·폰 ShopCategoryPage와 같음)
    /// </summary>
    public static class ShopCategoryDialog
    {
        private static Brush B(string key) => (Brush)Application.Current.Resources[key];
        private static Style S(string key) => (Style)Application.Current.Resources[key];

        public static void Show(LifeStore<ShoppingData> store)
        {
            var d = store.Data;
            var win = new Window
            {
                Title = "쇼핑 분류 편집", Width = 440, SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 80,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = B("BgBrush"),
            };
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
            if (owner != null && owner != win && owner.IsLoaded) { win.Owner = owner; win.Icon = Application.Current.MainWindow?.Icon; }
            else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var list = new StackPanel();
            var msg = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)), Margin = new Thickness(2, 6, 0, 0), TextWrapping = TextWrapping.Wrap };

            void Save(string what) { store.Save(what); Draw(); }
            void Error(string? e) => msg.Text = e ?? "";

            Button Icon(string glyph, string tip, Action act, bool enabled = true, string? color = null)
            {
                var b = new Button
                {
                    Style = S("IconButton"), ToolTip = tip, IsEnabled = enabled, Margin = new Thickness(2, 0, 0, 0),
                    Content = new TextBlock
                    {
                        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12,
                        Foreground = color != null ? (Brush)new BrushConverter().ConvertFromString(color)! : B("SubTextBrush"),
                        Opacity = enabled ? 1 : 0.3,
                    },
                };
                b.Click += (_, _) => act();
                return b;
            }

            void Draw()
            {
                list.Children.Clear();
                var cats = ShopCategories.Of(d);
                for (int i = 0; i < cats.Count; i++)
                {
                    var c = cats[i];
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var box = new TextBox { Style = S("InputBox"), Text = c, ToolTip = "고치고 Enter → 이름 바꾸기 (그 분류 물건도 같이 바뀜)" };
                    void Rename()
                    {
                        if (box.Text.Trim() == c) return;
                        var err = ShopCategories.Rename(d, c, box.Text);
                        Error(err);
                        if (err == null) Save($"쇼핑 분류 이름: {c} → {box.Text.Trim()}"); else box.Text = c;
                    }
                    box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); e.Handled = true; } };
                    box.LostKeyboardFocus += (_, _) => Rename();
                    g.Children.Add(box);

                    var n = ShopCategories.CountOf(d, c);
                    var count = new TextBlock { Text = n > 0 ? $"{n}개" : "", FontSize = 11.5, Foreground = B("SubTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), MinWidth = 30, TextAlignment = TextAlignment.Right };
                    Grid.SetColumn(count, 1); g.Children.Add(count);

                    var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var name = c;
                    btns.Children.Add(Icon("", "위로", () => { if (ShopCategories.Move(d, name, -1)) Save("쇼핑 분류 순서"); }, i > 0));
                    btns.Children.Add(Icon("", "아래로", () => { if (ShopCategories.Move(d, name, 1)) Save("쇼핑 분류 순서"); }, i < cats.Count - 1));
                    btns.Children.Add(Icon("", "지우기", () =>
                    {
                        var used = ShopCategories.CountOf(d, name);
                        if (used > 0 && MessageBox.Show(win, $"'{name}' 분류를 지울까요?\n이 분류의 물건 {used}개는 '{ShopCategories.MoveTarget(d, name)}'(으)로 옮겨져요.", "분류 지우기",
                                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        var err = ShopCategories.Delete(d, name);
                        Error(err);
                        if (err == null) Save($"쇼핑 분류 지움: {name}");
                    }, cats.Count > 1, "#E5484D"));
                    Grid.SetColumn(btns, 2); g.Children.Add(btns);
                    list.Children.Add(g);
                }
            }

            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            head.Children.Add(new TextBlock { Text = "쇼핑 분류 편집", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = B("TextBrush") });
            head.Children.Add(new TextBlock { Text = "이름을 고치고 Enter, ↑↓로 순서, 휴지통으로 지우기 (그 분류 물건은 '기타'로 옮겨져요)", FontSize = 12, Foreground = B("SubTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

            var addBox = new TextBox { Style = S("InputBox"), ToolTip = "새 분류 이름" };
            var addBtn = new Button { Style = S("PrimaryButton"), Content = "추가", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(8, 0, 0, 0) };
            void AddCat()
            {
                var err = ShopCategories.Add(d, addBox.Text);
                Error(err);
                if (err != null) return;
                var n = addBox.Text.Trim(); addBox.Text = "";
                Save($"쇼핑 분류 추가: {n}");
                addBox.Focus();
            }
            addBtn.Click += (_, _) => AddCat();
            addBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { AddCat(); e.Handled = true; } };
            var addRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(addBtn, Dock.Right);
            addRow.Children.Add(addBtn); addRow.Children.Add(addBox);

            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            var close = new Button { Style = S("SecondaryButton"), Content = "닫기", Padding = new Thickness(18, 7, 18, 7) };
            close.Click += (_, _) => win.Close();
            var reset = new Button { Style = S("LinkButton"), Content = "기본 분류로 되돌리기", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            reset.Click += (_, _) =>
            {
                if (MessageBox.Show(win, "분류 목록을 처음 기본 목록으로 되돌릴까요?\n(물건의 분류는 그대로예요)", "되돌리기", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                ShopCategories.Reset(d); Save("쇼핑 분류 기본으로");
            };
            DockPanel.SetDock(close, Dock.Right);
            foot.Children.Add(close); foot.Children.Add(reset);
            win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { win.Close(); e.Handled = true; } };

            Draw();
            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 440, Content = list });
            root.Children.Add(addRow);
            root.Children.Add(msg);
            root.Children.Add(foot);
            win.Content = new Border { Padding = new Thickness(22, 18, 22, 18), Child = root };
            Opened?.Invoke(win);
            win.ShowDialog();
        }

        /// <summary>테스트(스모크)에서 창을 잡아 사진 찍기용</summary>
        public static Action<Window>? Opened { get; set; }
    }
}
