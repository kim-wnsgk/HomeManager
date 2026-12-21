using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HomeManager.Notes;
using HomeManager.Shell.ViewModels;

namespace HomeManager.Shell.Views
{
    /// <summary>노션에서 바로 받기: 토큰(사용자가 직접 넣음) · 찾기 · 골라서 받기</summary>
    public class NotionDialog : Window
    {
        private readonly NotesViewModel _vm;
        private readonly PasswordBox _token = new() { Width = 340, Padding = new Thickness(6, 5, 6, 5), FontSize = 13 };
        private readonly TextBlock _tokenState = new() { Foreground = NotesView.Br("#91918E"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        private readonly TextBox _query = new() { Width = 300, Padding = new Thickness(6, 5, 6, 5), FontSize = 13 };
        private readonly StackPanel _list = new();
        private readonly TextBlock _status = new() { Foreground = NotesView.Br("#5F5E5B"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 };
        private readonly Button _pull = new() { Content = "고른 것 받기", Padding = new Thickness(14, 6, 14, 6), IsEnabled = false };
        private readonly List<(CheckBox Box, NotionClient.Item Item)> _items = new();
        private CancellationTokenSource? _cts;

        public NotionDialog(NotesViewModel vm)
        {
            _vm = vm;
            Title = "노션에서 바로 받기";
            Width = 720; Height = 760; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White;
            ShowInTaskbar = false;

            var root = new DockPanel { Margin = new Thickness(20) };
            // 안내
            var guide = new TextBlock { Text = NotionClient.Guide, TextWrapping = TextWrapping.Wrap, Foreground = NotesView.Br("#5F5E5B"), FontSize = 12.5, LineHeight = 19 };
            var guideBox = new Border { Background = NotesView.Br("#F7F6F3"), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10, 14, 10), Child = new ScrollViewer { MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = guide }, Margin = new Thickness(0, 0, 0, 14) };
            DockPanel.SetDock(guideBox, Dock.Top);
            root.Children.Add(guideBox);

            // 토큰
            var save = new Button { Content = "저장하고 확인", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
            save.Click += async (_, _) => await SaveToken();
            var clear = new Button { Content = "토큰 지우기", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0) };
            clear.Click += (_, _) => { _vm.Notion.SetToken(""); _vm.Notion.Save(); _tokenState.Text = "토큰을 지웠어요."; _pull.IsEnabled = false; _list.Children.Clear(); };
            _token.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await SaveToken(); };
            var tokenPanel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 14),
                Children =
                {
                    new TextBlock { Text = "노션 통합 토큰 (이 기기에만 암호화 저장)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) },
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { _token, save, clear } },
                    _tokenState,
                },
            };
            DockPanel.SetDock(tokenPanel, Dock.Top);
            root.Children.Add(tokenPanel);

            // 찾기
            var find = new Button { Content = "찾기", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
            find.Click += async (_, _) => await Search();
            _query.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Search(); };
            var all = new CheckBox { Content = "모두 고르기", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            all.Click += (_, _) => { foreach (var (b, _) in _items) b.IsChecked = all.IsChecked; };
            var searchPanel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8),
                Children =
                {
                    new TextBlock { Text = "가져올 페이지 찾기 (비우고 찾기 = 연결된 것 전부)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) },
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { _query, find, all } },
                },
            };
            DockPanel.SetDock(searchPanel, Dock.Top);
            root.Children.Add(searchPanel);

            // 아래 버튼
            var close = new Button { Content = "닫기", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            close.Click += (_, _) => { _cts?.Cancel(); Close(); };
            _pull.Click += async (_, _) => await Pull();
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Children = { _pull, close } };
            DockPanel.SetDock(btns, Dock.Right);
            bottom.Children.Add(btns);
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            root.Children.Add(new Border { BorderBrush = NotesView.Br("#E3E2E0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list, Padding = new Thickness(6) } });
            Content = root;
            // 버튼 모양을 노트 화면처럼 (기본 회색 단추 대신)
            foreach (var b in new[] { save, clear, find, close }) Flat(b, false);
            Flat(_pull, true);

            Loaded += async (_, _) =>
            {
                if (_vm.Notion.HasToken)
                {
                    _tokenState.Text = "저장된 토큰이 있어요. (바꾸려면 새로 넣고 '저장하고 확인')";
                    await Search();
                }
                else { _tokenState.Text = "아직 토큰이 없어요. 위 안내대로 만든 통합의 시크릿을 넣어 주세요."; _token.Focus(); }
            };
            Closed += (_, _) => _cts?.Cancel();
        }

        private string Token => _vm.Notion.GetToken();

        private async Task SaveToken()
        {
            var t = _token.Password.Trim();
            if (t == "") { _tokenState.Text = "토큰을 넣어 주세요."; return; }
            _tokenState.Text = "확인하는 중…";
            try
            {
                var name = await new NotionClient(t).Me();
                _vm.Notion.SetToken(t); _vm.Notion.Save();
                _token.Clear();
                _tokenState.Text = $"연결됐어요: {name}";
                await Search();
            }
            catch (Exception ex) { _tokenState.Text = ex.Message; }
        }

        private async Task Search()
        {
            if (Token == "") { _status.Text = "토큰을 먼저 넣어 주세요."; return; }
            _status.Text = "노션에서 찾는 중…";
            _list.Children.Clear(); _items.Clear();
            try
            {
                var res = await new NotionClient(Token).Search(_query.Text);
                // 데이터베이스 행은 데이터베이스를 받으면 같이 오니 따로 안 보임
                var shown = res.Where(r => r.ParentKind != "database_id").ToList();
                foreach (var it in shown)
                {
                    var have = _vm.Data.Pages.Any(p => p.NotionId.Replace("-", "") == it.Id.Replace("-", "") && !p.Trashed);
                    var line = new StackPanel { Orientation = Orientation.Horizontal };
                    line.Children.Add(new TextBlock { Text = it.Icon != "" ? it.Icon : it.Kind == "database" ? "🗃" : "📄", FontFamily = NotesView.EmojiFont, Width = 26, FontSize = 14 });
                    line.Children.Add(new TextBlock { Text = it.Title == "" ? "제목 없음" : it.Title, FontSize = 13.5, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis });
                    line.Children.Add(new TextBlock { Text = $"   {(it.Kind == "database" ? "데이터베이스 · " : "")}{it.Edited.ToLocalTime():yyyy.M.d} 고침" + (have ? " · 이미 받음(받으면 새로 덮어씀)" : "") + (it.ParentKind == "workspace" ? "" : " · 하위"), Foreground = NotesView.Br("#91918E"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
                    var cb = new CheckBox { Content = line, Margin = new Thickness(4, 4, 4, 4), IsChecked = false };
                    _items.Add((cb, it));
                    _list.Children.Add(cb);
                }
                _status.Text = shown.Count == 0 ? "찾은 게 없어요. 노션에서 그 페이지 ··· → 연결에 통합을 추가했는지 확인하세요." : $"{shown.Count}개 찾았어요. 받을 것을 고르세요 (하위 페이지는 자동으로 같이 와요).";
                _pull.IsEnabled = shown.Count > 0;
            }
            catch (Exception ex) { _status.Text = ex.Message; }
        }

        private async Task Pull()
        {
            var pick = _items.Where(x => x.Box.IsChecked == true).Select(x => x.Item).ToList();
            if (pick.Count == 0) { _status.Text = "받을 것을 골라 주세요."; return; }
            // 고른 것 중 다른 고른 것의 하위는 위 페이지를 받을 때 같이 오니 빼지 않아도 되지만, 두 번 받지 않게 순서대로
            _pull.IsEnabled = false;
            _cts = new CancellationTokenSource();
            var client = new NotionClient(Token) { Progress = s => Dispatcher.Invoke(() => _status.Text = s) };
            int pages = 0, rows = 0, images = 0; NotePage? first = null;
            try
            {
                _vm.FlushEditor?.Invoke();
                foreach (var it in pick)
                {
                    if (_vm.Data.Pages.Any(p => p.NotionId.Replace("-", "") == it.Id.Replace("-", "") && p.NotionSynced > DateTime.Now.AddMinutes(-1))) continue;   // 방금 위 페이지와 같이 받음
                    var parent = _vm.Data.Pages.FirstOrDefault(p => p.NotionId.Replace("-", "") == it.Id.Replace("-", ""))?.ParentId ?? "";
                    var r = await client.Pull(_vm.Data, it, parent, _cts.Token);
                    pages += r.Pages; rows += r.Rows; images += r.Images;
                    first ??= r.Top.FirstOrDefault();
                }
                _vm.Save($"노션에서 받음 (페이지 {pages}개)");
                _vm.Notion.LastPull = DateTime.Now; _vm.Notion.Save();
                _status.Text = $"받았어요 · 페이지 {pages} · 행 {rows} · 그림 {images}" + (client.Warnings.Count > 0 ? $" · 확인할 것 {client.Warnings.Count}: {string.Join(" / ", client.Warnings.Distinct().Take(3))}" : "");
                if (first != null) _vm.Open(first.Id); else _vm.Refresh();
            }
            catch (OperationCanceledException) { _status.Text = "멈췄어요"; _vm.Save("노션에서 받다 멈춤"); _vm.Refresh(); }
            catch (Exception ex) { _status.Text = ex.Message; _vm.Save("노션에서 받다 멈춤"); _vm.Refresh(); }
            finally { _pull.IsEnabled = true; }
        }
        internal static void Flat(Button b, bool primary)
        {
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, primary ? NotesView.Br("#2383E2") : Brushes.White);
            bd.SetValue(Border.BorderBrushProperty, primary ? NotesView.Br("#2383E2") : NotesView.Br("#DCDAD6"));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, primary ? NotesView.Br("#0B6BCB") : NotesView.Br("#F1F1EF"), "bd"));
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
            t.Triggers.Add(hover); t.Triggers.Add(off);
            b.Template = t;
            b.Foreground = primary ? Brushes.White : NotesView.Br("#37352F");
            b.Cursor = System.Windows.Input.Cursors.Hand;
        }
    }
}
