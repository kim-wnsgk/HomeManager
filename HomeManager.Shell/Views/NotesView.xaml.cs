using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HomeManager.Notes;
using HomeManager.Shell.ViewModels;

namespace HomeManager.Shell.Views
{
    /// <summary>노트 화면: 왼쪽 페이지 트리·검색·휴지통 + 오른쪽 편집기 (편집기·데이터베이스는 NotesView.Editor.cs / NotesView.Database.cs)</summary>
    public partial class NotesView : UserControl
    {
        private NotesViewModel? Vm => DataContext as NotesViewModel;

        public NotesView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is NotesViewModel old) { old.PageChanged -= OnPageChanged; old.FlushEditor = null; old.FocusTitle = null; }
                if (e.NewValue is NotesViewModel vm)
                {
                    vm.PageChanged += OnPageChanged;
                    vm.FlushEditor = Flush;
                    vm.FocusTitle = () => Dispatcher.BeginInvoke(() => { _titleBox?.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
                    Render();
                }
            };
            Unloaded += (_, _) => Flush();
            _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Flush(); };
            PreviewKeyDown += OnViewKey;
            InitDrop();
        }

        private void OnViewKey(object sender, KeyEventArgs e)
        {
            var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            if (ctrl && e.Key == Key.N && Vm is { } vm) { vm.NewPageCommand.Execute(null); e.Handled = true; }
            else if (ctrl && (e.Key == Key.P || (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)))) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.System && e.SystemKey == Key.Left && Vm is { CanBack: true } v2) { v2.BackCommand.Execute(null); e.Handled = true; }
            else if (ctrl && e.Key == Key.S) { Flush(); Vm?.Toast("저장했어요"); e.Handled = true; }
        }

        private void OnSearchKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && Vm != null) { Vm.SearchText = ""; e.Handled = true; }
            if (e.Key == Key.Enter && Vm?.Results.FirstOrDefault() is { } r) { Vm.Open(r.Page.Id); Vm.SearchText = ""; e.Handled = true; }
        }

        private void OnOpenSearch(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string id } && Vm != null) { Vm.Open(id); Vm.SearchText = ""; }
        }
        private void OnOpenNode(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { Tag: string id }) Vm?.Open(id); }
        private void OnCrumb(object sender, RoutedEventArgs e) { if (sender is FrameworkElement { Tag: string id }) Vm?.Open(id); }

        // ═════════ 트리: 누르기·메뉴·끌어서 옮기기 ═════════
        /// <summary>키보드(↑↓)·접근성 도구로 고른 페이지 열기</summary>
        private void OnTreeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is PageNode n && Vm != null && n.Id != Vm.SelectedId && PageTree.IsKeyboardFocusWithin | !IsMouseOver)
                Dispatcher.BeginInvoke(() => Vm.Open(n.Id), System.Windows.Threading.DispatcherPriority.Background);
        }
        private Point _downAt; private PageNode? _downNode;
        private void OnNodeDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { Tag: PageNode n }) { _downAt = e.GetPosition(this); _downNode = n; }
        }
        private void OnNodeClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { Tag: PageNode n } && e.OriginalSource is not Button) { Vm?.Open(n.Id); e.Handled = true; }
            _downNode = null;
        }
        private void OnNodeMove(object sender, MouseEventArgs e)
        {
            if (_downNode == null || e.LeftButton != MouseButtonState.Pressed) return;
            var d = e.GetPosition(this) - _downAt;
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 8) return;
            var n = _downNode; _downNode = null;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject("notePage", n.Page), DragDropEffects.Move);
            ClearDropLines();
        }

        private readonly List<Border> _lines = new();
        private void ClearDropLines() { foreach (var l in _lines) l.BorderThickness = new Thickness(0); _lines.Clear(); }

        private static int DropZone(FrameworkElement el, DragEventArgs e)
        {
            var y = e.GetPosition(el).Y; var h = el.ActualHeight;
            return y < h * 0.28 ? -1 : y > h * 0.72 ? 1 : 0;   // 앞 · 안 · 뒤
        }

        private void OnNodeDragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (sender is not Grid { Tag: PageNode target } g || e.Data.GetData("notePage") is not NotePage p || p == target.Page) { e.Effects = DragDropEffects.None; return; }
            e.Effects = DragDropEffects.Move;
            ClearDropLines();
            if (g.Children.OfType<Border>().FirstOrDefault() is Border line)
            {
                var z = DropZone(g, e);
                line.BorderThickness = z == -1 ? new Thickness(0, 2, 0, 0) : z == 1 ? new Thickness(0, 0, 0, 2) : new Thickness(1.5);
                line.Background = z == 0 ? new SolidColorBrush(Color.FromArgb(0x22, 0x23, 0x83, 0xE2)) : Brushes.Transparent;
                _lines.Add(line);
            }
        }
        private void OnNodeDragLeave(object sender, DragEventArgs e) => ClearDropLines();
        private void OnNodeDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            ClearDropLines();
            if (sender is not Grid { Tag: PageNode target } g || e.Data.GetData("notePage") is not NotePage p || p == target.Page || Vm == null) return;
            var z = DropZone(g, e);
            if (z == 0) Vm.MovePage(p, target.Id);
            else
            {
                if (NoteLogic.Descendants(Vm.Data, p).Any(x => x.Id == target.Page.ParentId)) { Vm.Toast("자기 안으로는 옮길 수 없어요"); return; }
                Vm.ReorderPage(p, target.Page, z == 1);
            }
        }
        private void OnRootDragOver(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent("notePage") ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; }
        private void OnRootDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData("notePage") is NotePage p && p.ParentId != "") Vm?.MovePage(p, "");
        }

        private void OnNodeMenu(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { Tag: PageNode n } el) { PageMenu(n.Page, el).IsOpen = true; e.Handled = true; }
        }
        private void OnNodeMoreClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: PageNode n } el) PageMenu(n.Page, el).IsOpen = true;
        }

        private void OnFavorite(object sender, RoutedEventArgs e) { Vm?.ToggleFavoriteCommand.Execute(null); UpdateFav(); }
        private void UpdateFav()
        {
            var fav = Vm?.Sel?.Favorite == true;
            FavIcon.Text = fav ? "" : "";
            FavIcon.Foreground = fav ? Br("#E9A23B") : Br("#37352F");
        }
        private void OnPageMore(object sender, RoutedEventArgs e)
        {
            if (Vm?.Sel is { } p) PageMenu(p, (FrameworkElement)sender, full: true).IsOpen = true;
        }

        /// <summary>페이지 메뉴 (트리 오른쪽 클릭 · ··· 버튼)</summary>
        private ContextMenu PageMenu(NotePage p, FrameworkElement target, bool full = false)
        {
            var vm = Vm!;
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            MenuItem Item(string header, string icon, Action act)
            {
                var mi = new MenuItem { Header = header, Icon = new TextBlock { Text = icon, FontFamily = IconFont, FontSize = 13 } };
                mi.Click += (_, _) => act();
                m.Items.Add(mi);
                return mi;
            }
            if (!p.IsDatabase) Item("안에 새 페이지", "", () => { vm.Open(p.Id); vm.NewPageCommand.Execute(new PageNode(p, 0)); });
            Item("이름 바꾸기", "", () =>
            {
                if (Ask.Text(Window.GetWindow(this), "이름 바꾸기", "페이지 이름", p.Title) is { } t) { p.Title = t; NoteLogic.Touch(p); vm.Save("노트 이름 바꿈"); vm.Refresh(); }
            });
            Item(p.Favorite ? "즐겨찾기에서 빼기" : "즐겨찾기에 넣기", p.Favorite ? "" : "", () => { vm.ToggleFavoriteCommand.Execute(p); UpdateFav(); });
            Item("복제", "", () => vm.DuplicateCommand.Execute(p));
            var move = new MenuItem { Header = "옮기기", Icon = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 13 } };
            m.Items.Add(move);
            var top = new MenuItem { Header = "맨 위로", IsEnabled = p.ParentId != "" };
            top.Click += (_, _) => vm.MovePage(p, "");
            move.Items.Add(top);
            move.Items.Add(new Separator());
            var banned = NoteLogic.Descendants(vm.Data, p).Select(x => x.Id).ToHashSet();
            void AddTargets(string parentId, int depth)
            {
                foreach (var c in NoteLogic.TreeChildren(vm.Data, parentId))
                {
                    if (banned.Contains(c.Id)) continue;
                    var mi = new MenuItem { Header = new string(' ', depth * 3) + NoteLogic.IconOf(c) + "  " + NoteLogic.TitleOf(c), IsEnabled = c.Id != p.ParentId };
                    var cid = c.Id;
                    mi.Click += (_, _) => vm.MovePage(p, cid);
                    move.Items.Add(mi);
                    if (depth < 4 && move.Items.Count < 80) AddTargets(c.Id, depth + 1);
                }
            }
            AddTargets("", 0);
            m.Items.Add(new Separator());
            Item("마크다운으로 복사", "", () =>
            {
                Flush();
                try { Clipboard.SetText(NoteLogic.ToMarkdown(vm.Data, p)); vm.Toast("마크다운으로 복사했어요"); } catch { }
            });
            if (full && !p.IsDatabase)
                Item("버전 기록…", "\uE81C", () =>
                {
                    Flush();
                    NoteHistory.Snapshot(p);
                    if (new HistoryDialog(vm, p) { Owner = Window.GetWindow(this) }.ShowDialog() == true) { vm.Save($"노트 되돌림: {NoteLogic.TitleOf(p)}"); Render(); vm.Refresh(); }
                });
            if (full)
            {
                Item(p.FullWidth ? "보통 너비" : "전체 너비", "", () => { p.FullWidth = !p.FullWidth; vm.Save("노트 너비"); Render(); });
                if (!p.IsDatabase)
                {
                    var font = new MenuItem { Header = "글꼴", Icon = new TextBlock { Text = "\uE8D2", FontFamily = IconFont, FontSize = 13 } };
                    foreach (var (key, name, ff) in new[] { ("", "기본", "Segoe UI, Malgun Gothic"), ("serif", "명조", "Batang, Georgia"), ("mono", "고정폭", "Cascadia Mono, Consolas") })
                    {
                        var fi = new MenuItem { Header = new TextBlock { Text = $"{name}   가나다 Ag", FontFamily = new FontFamily(ff) }, IsChecked = p.Font == key };
                        fi.Click += (_, _) => { p.Font = key; vm.Save("노트 글꼴"); Render(); };
                        font.Items.Add(fi);
                    }
                    m.Items.Add(font);
                    var small = Item("작은 글씨", "", () => { p.SmallText = !p.SmallText; vm.Save("노트 글씨 크기"); Render(); });
                    small.IsCheckable = true; small.IsChecked = p.SmallText;
                }
                Item(p.Locked ? "잠금 풀기" : "페이지 잠그기", p.Locked ? "\uE785" : "\uE72E", () => { p.Locked = !p.Locked; vm.Save(p.Locked ? "노트 잠금" : "노트 잠금 풂"); Render(); });
                Item("마크다운 파일로 저장…", "", () =>
                {
                    Flush();
                    var dlg = new Microsoft.Win32.SaveFileDialog { FileName = SafeName(NoteLogic.TitleOf(p)) + ".md", Filter = "마크다운|*.md" };
                    if (dlg.ShowDialog() == true) { System.IO.File.WriteAllText(dlg.FileName, NoteLogic.ToMarkdown(vm.Data, p)); vm.Toast("저장했어요"); }
                });
            }
            if (p.NotionUrl != "")
                Item("노션에서 열기", "", () => { try { Process.Start(new ProcessStartInfo(p.NotionUrl) { UseShellExecute = true }); } catch { } });
            if (p.NotionId != "")
                Item("노션 연결 끊기", "", () =>
                {
                    if (MessageBox.Show("이 페이지(와 그 안)의 노션 연결을 끊을까요? 내용은 그대로 남고 노션으로 보내기·받기만 안 돼요.", "노션 연결 끊기", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    foreach (var x in NoteLogic.Descendants(vm.Data, p)) { x.NotionId = ""; x.NotionUrl = ""; x.NotionSynced = null; x.NotionDeleted.Clear(); foreach (var b in x.Blocks) { b.NotionId = ""; b.NotionHash = ""; b.NotionRowIds.Clear(); } }
                    vm.Save("노션 연결 끊음"); vm.Refresh();
                });
            m.Items.Add(new Separator());
            var del = Item("휴지통으로", "", () => vm.TrashPage(p));
            del.Foreground = Br("#D44C47");
            if (full)
            {
                m.Items.Add(new Separator());
                m.Items.Add(new MenuItem { Header = $"만든 때 {p.CreatedAt:yyyy.M.d HH:mm} · 고친 때 {p.UpdatedAt:yyyy.M.d HH:mm}", IsEnabled = false, FontSize = 11 });
                var words = p.Blocks.Sum(b => Inline.Plain(b.Text).Length);
                m.Items.Add(new MenuItem { Header = $"블록 {p.Blocks.Count}개 · 글자 {words:N0}자", IsEnabled = false, FontSize = 11 });
            }
            return m;
        }

        static string SafeName(string s) => string.Concat(s.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        // ═════════ 가져오기 ═════════
        private void OnImport(object sender, RoutedEventArgs e)
        {
            var vm = Vm; if (vm == null) return;
            var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Top };
            void Add(string header, string sub, Action act)
            {
                var mi = new MenuItem { Header = new StackPanel { Children = { new TextBlock { Text = header }, new TextBlock { Text = sub, FontSize = 11, Foreground = Br("#91918E") } } } };
                System.Windows.Automation.AutomationProperties.SetName(mi, header);
                mi.Click += (_, _) => act();
                m.Items.Add(mi);
            }
            Add("노션 내보내기 파일 열기…", "노션 설정 → 내보내기 → Markdown & CSV로 받은 zip (또는 .md · .csv)", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "노션 내보내기|*.zip;*.md;*.csv;*.markdown;*.txt|모든 파일|*.*", Title = "노션 내보내기 파일" };
                if (dlg.ShowDialog() == true) vm.ImportFile(dlg.FileName);
            });
            Add("노션 내보내기 폴더 열기…", "zip을 풀어 둔 폴더째로", () =>
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "노션 내보내기를 풀어 둔 폴더" };
                if (dlg.ShowDialog() == true) vm.ImportFile(dlg.FolderName);
            });
            m.Items.Add(new Separator());
            Add("노션에서 바로 받기…", "노션 통합 토큰으로 페이지를 받아 오고, 고친 것을 다시 보낼 수 있어요", () =>
            {
                var dlg = new NotionDialog(vm) { Owner = Window.GetWindow(this) };
                dlg.ShowDialog();
            });
            m.IsOpen = true;
        }

        private async void OnNotionPull(object sender, RoutedEventArgs e) { Flush(); if (Vm != null) { await Vm.NotionPull(); Render(); } }
        private async void OnNotionPush(object sender, RoutedEventArgs e) { Flush(); if (Vm != null) { await Vm.NotionPush(); } }

        // ═════════ 작은 도우미 ═════════
        internal static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
        internal static readonly FontFamily EmojiFont = new("Segoe UI Emoji, Segoe UI");
        private static Dictionary<string, SolidColorBrush>? _brushes;   // 다른 partial 파일의 static 값이 먼저 부를 수 있어서 늦게 만듦
        internal static SolidColorBrush Br(string hex)
        {
            _brushes ??= new();
            if (_brushes.TryGetValue(hex, out var b)) return b;
            b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; b.Freeze();
            return _brushes[hex] = b;
        }
        internal static void OpenUrl(string url)
        {
            try
            {
                var u = NoteImport.Resolve(url);
                if (!u.Contains("://") && !System.IO.File.Exists(u) && !u.StartsWith("mailto:")) u = "https://" + u;
                Process.Start(new ProcessStartInfo(u) { UseShellExecute = true });
            }
            catch { }
        }
    }

    /// <summary>한 줄 입력 창</summary>
    public static class Ask
    {
        public static string? Text(Window? owner, string title, string label, string initial = "")
        {
            var w = new Window
            {
                Title = title, Owner = owner, Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.White,
            };
            var box = new TextBox { Text = initial, FontSize = 14, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 6, 0, 14) };
            string? result = null;
            var ok = new Button { Content = "확인", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(0, 5, 0, 5) };
            var cancel = new Button { Content = "취소", IsCancel = true, Width = 80, Padding = new Thickness(0, 5, 0, 5) };
            ok.Click += (_, _) => { result = box.Text.Trim(); w.DialogResult = true; };
            w.Content = new StackPanel
            {
                Margin = new Thickness(18),
                Children =
                {
                    new TextBlock { Text = label, Foreground = NotesView.Br("#5F5E5B") },
                    box,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
                },
            };
            w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
            return w.ShowDialog() == true ? result : null;
        }
    }
}
