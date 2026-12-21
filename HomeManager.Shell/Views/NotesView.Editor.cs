using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HomeManager.Notes;
using Inline = HomeManager.Notes.Inline;

namespace HomeManager.Shell.Views
{
    /// <summary>블록 편집기 — 페이지의 블록을 코드로 그림 (글 칸 하나 = TextBox, 꾸밈은 칸을 벗어나면 보여 줌)</summary>
    public partial class NotesView
    {
        private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
        private bool _dirty;
        private NotePage? _page;
        private List<NoteBlock>? _blocksRef;
        private TextBox? _titleBox;
        private StackPanel? _blocksPanel;
        private readonly Dictionary<string, TextBox> _boxes = new();
        private readonly Dictionary<(string, int, int), TextBox> _cells = new();
        private (string Id, int R, int C)? _focusCell;
        private string? _openSlashFor;
        private bool _suppress;
        private static readonly Dictionary<string, Stack<string>> _undo = new();

        private static readonly SolidColorBrush Ink = Br("#37352F");
        private static readonly SolidColorBrush Gray = Br("#91918E");
        private static readonly SolidColorBrush Faint = Br("#C7C6C3");
        private static readonly FontFamily Mono = new("Cascadia Mono, Consolas");
        private static readonly FontFamily DefaultFont = new("Segoe UI, Malgun Gothic");
        private static readonly FontFamily SerifFont = new("Batang, Georgia, Times New Roman");
        /// <summary>이 페이지 글꼴 (페이지 메뉴 → 글꼴)</summary>
        private FontFamily BodyFont => _page?.Font switch { "serif" => SerifFont, "mono" => Mono, _ => DefaultFont };
        private double Scale => _page?.SmallText == true ? 0.87 : 1;

        // ═════════ 저장 ═════════
        private void MarkDirty(NotePage? p = null)
        {
            p ??= _page;
            if (p != null) p.UpdatedAt = DateTime.Now;
            _dirty = true;
            _saveTimer.Stop(); _saveTimer.Start();
        }

        /// <summary>저장 안 한 편집을 저장 (다른 페이지로 갈 때·다시 읽기 전)</summary>
        private bool Flush()
        {
            _saveTimer.Stop();
            if (!_dirty || Vm is not { } vm) return false;
            _dirty = false;
            vm.Save(_page == null ? "노트 수정" : $"노트 수정: {NoteLogic.TitleOf(_page)}");
            if (_page != null) NoteHistory.Snapshot(_page);   // 버전 기록 (이 PC에만)
            vm.NotionRefresh();
            // 저장하면서 다른 기기 변경과 합쳐져 블록 목록이 바뀌었으면 다시 그림
            if (_page != null && !ReferenceEquals(_page.Blocks, _blocksRef)) Dispatcher.BeginInvoke(() => RenderKeepFocus());
            return true;
        }

        private void OnPageChanged()
        {
            var p = Vm?.Sel;
            UpdateFav();
            if (p != null && p == _page && ReferenceEquals(p.Blocks, _blocksRef) && EditorHost.IsKeyboardFocusWithin) return;
            RenderKeepFocus();
        }

        private void RenderKeepFocus()
        {
            var f = Keyboard.FocusedElement as TextBox;
            if (f?.Tag is NoteBlock fb && _page == Vm?.Sel) Render(fb.Id, f.CaretIndex);
            else Render();
        }

        // ═════════ 되돌리기 (블록 구조) ═════════
        private void Snapshot()
        {
            if (_page == null) return;
            if (!_undo.TryGetValue(_page.Id, out var st)) _undo[_page.Id] = st = new();
            st.Push(JsonSerializer.Serialize(_page.Blocks));
            if (st.Count > 60) { var keep = st.Take(40).Reverse().ToList(); st.Clear(); foreach (var k in keep) st.Push(k); }
        }
        private void PageUndo()
        {
            if (_page == null || !_undo.TryGetValue(_page.Id, out var st) || st.Count == 0) { Vm?.Toast("되돌릴 게 없어요"); return; }
            var list = JsonSerializer.Deserialize<List<NoteBlock>>(st.Pop()) ?? new();
            _page.Blocks.Clear(); _page.Blocks.AddRange(list);
            MarkDirty(); Render();
            Vm?.Toast("↶ 되돌렸어요");
        }

        // ═════════ 그리기 ═════════
        private void Render(string? focusId = null, int caret = -1)
        {
            var vm = Vm;
            if (vm == null) return;
            _slash.IsOpen = false;
            if (_fmt != null) _fmt.IsOpen = false;
            PageLookup = id => vm.Data.Pages.FirstOrDefault(x => x.Id == id);
            _calcCells.Clear();
            var p = vm.ShowTrash ? null : vm.Sel;
            if (p != _page) { Flush(); }
            _page = p; _blocksRef = p?.Blocks;
            _boxes.Clear(); _cells.Clear(); _titleBox = null;
            if (p == null) { EditorHost.Child = null; return; }

            bool wide = p.FullWidth || p.IsDatabase;
            var col = new StackPanel { MaxWidth = wide ? double.PositiveInfinity : 860, Margin = new Thickness(wide ? 56 : 48, 0, wide ? 40 : 48, 0) };
            var outer = new StackPanel();
            // 표지
            if (p.Cover != "")
            {
                var cover = new Border { Height = 170, Margin = new Thickness(0, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = "표지 바꾸기 (오른쪽 클릭: 없애기)" };
                if (p.Cover.StartsWith("#")) cover.Background = Br(p.Cover);
                else if (LoadImage(p.Cover, 1800) is { } img) cover.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                else cover.Background = Br("#E3E2E0");
                cover.MouseLeftButtonUp += (_, _) => CoverMenu(cover, p).IsOpen = true;
                cover.MouseRightButtonUp += (_, e) => { p.Cover = ""; MarkDirty(); Render(); e.Handled = true; };
                outer.Children.Add(cover);
            }
            outer.Children.Add(col);
            col.Children.Add(Header(p));

            // 데이터베이스 행이면 속성들
            var parent = NoteLogic.Find(vm.Data, p.ParentId);
            if (parent is { IsDatabase: true }) col.Children.Add(RowProps(parent, p));

            if (p.IsDatabase)
            {
                col.Children.Add(BuildDatabase(p, inline: false));
            }
            else
            {
                _blocksPanel = new StackPanel { Margin = new Thickness(-46, 8, 0, 0) };
                var hidden = NoteLogic.Hidden(p.Blocks);
                for (int i = 0; i < p.Blocks.Count; i++)
                {
                    if (hidden[i]) continue;
                    _blocksPanel.Children.Add(BuildRow(p, i));
                }
                col.Children.Add(_blocksPanel);
                // 빈 페이지: 템플릿으로 시작
                bool empty = p.Blocks.Count == 0 || (p.Blocks.Count == 1 && p.Blocks[0].Type == NoteLogic.Text && p.Blocks[0].Text == "");
                if (empty && !p.Locked) col.Children.Add(TemplatePanel(p));
                // 아래 빈 곳: 누르면 이어 쓰기
                var tail = new Border { MinHeight = 220, Background = Brushes.Transparent, Cursor = p.Locked ? Cursors.Arrow : Cursors.IBeam };
                if (!p.Locked) tail.MouseLeftButtonDown += (_, e) => { AddAtEnd(); e.Handled = true; };
                col.Children.Add(tail);
            }
            EditorHost.Child = outer;
            if (p.Locked) LockTree(outer);

            if (focusId != null || _focusCell != null || _openSlashFor != null)
            {
                var fc = _focusCell; _focusCell = null;
                var slashFor = _openSlashFor; _openSlashFor = null;
                bool Apply()
                {
                    if (fc is { } c && _cells.TryGetValue(c, out var cell)) { if (!cell.Focus()) return false; cell.CaretIndex = cell.Text.Length; return true; }
                    if (focusId != null && _boxes.TryGetValue(focusId, out var box))
                    {
                        if (!box.Focus()) return false;
                        box.CaretIndex = caret < 0 ? box.Text.Length : Math.Min(caret, box.Text.Length);
                        box.BringIntoView();
                        if (slashFor == focusId && box.Tag is NoteBlock sb) OpenSlash(sb, box, Math.Max(0, box.CaretIndex - 1));
                    }
                    return true;
                }
                // 바로 커서를 옮겨야 빠르게 친 다음 글자가 사라지지 않음 (안 되면 그려진 뒤에)
                EditorHost.UpdateLayout();
                if (!Apply()) Dispatcher.BeginInvoke(() => Apply(), DispatcherPriority.Input);
            }
        }

        // ═════════ 잠금 · 템플릿 ═════════
        /// <summary>잠긴 페이지: 글칸은 읽기만, 블록 손잡이 숨김</summary>
        private static void LockTree(DependencyObject root)
        {
            void Walk(DependencyObject d)
            {
                if (d is TextBox tb && System.Windows.Automation.AutomationProperties.GetName(tb) != "댓글 입력") tb.IsReadOnly = true;
                if (d is FrameworkElement { Tag: "handle" } h) h.Visibility = Visibility.Collapsed;
                for (int i = 0; i < LogicalTreeCount(d); i++) Walk(LogicalTreeChild(d, i));
            }
            Walk(root);
        }
        static int LogicalTreeCount(DependencyObject d) => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Count();
        static DependencyObject LogicalTreeChild(DependencyObject d, int i) => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().ElementAt(i);

        private FrameworkElement TemplatePanel(NotePage p)
        {
            var st = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            st.Children.Add(new TextBlock { Text = "템플릿으로 시작하기  (아니면 그냥 쓰기)", Foreground = Faint, FontSize = 13, Margin = new Thickness(2, 0, 0, 6) });
            foreach (var t in NoteLogic.Templates)
            {
                var b = new Button
                {
                    Cursor = Cursors.Hand, Focusable = false, Padding = new Thickness(6, 4, 10, 4), HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children =
                    {
                        new TextBlock { Text = t.Icon, FontFamily = EmojiFont, FontSize = 15, Width = 28, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = t.Name, FontSize = 14.5, Foreground = Gray, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = "   " + t.Hint, FontSize = 12, Foreground = Faint, VerticalAlignment = VerticalAlignment.Center },
                    } },
                };
                b.Template = LeftHoverTemplate("#F1F1EF");
                System.Windows.Automation.AutomationProperties.SetName(b, "템플릿 " + t.Name);
                var tt = t;
                b.Click += (_, _) =>
                {
                    Snapshot();
                    p.Blocks.Clear(); p.Blocks.AddRange(tt.Make());
                    if (p.Icon == "") { p.Icon = tt.Icon; Vm?.TitleChanged(p); }
                    if (p.Title == "") p.Title = tt.Name;
                    var first = p.Blocks.FirstOrDefault(x => NoteLogic.IsTextual(x.Type) && x.Text == "");
                    MarkDirty(); Render(first?.Id, 0);
                    Vm?.Refresh();
                };
                st.Children.Add(b);
            }
            return st;
        }

        private void AddAtEnd()
        {
            if (_page == null) return;
            var last = _page.Blocks.LastOrDefault();
            if (last != null && last.Type == NoteLogic.Text && last.Text == "" && last.Level == 0 && _boxes.ContainsKey(last.Id)) { _boxes[last.Id].Focus(); return; }
            Snapshot();
            var nb = new NoteBlock();
            _page.Blocks.Add(nb);
            MarkDirty(); Render(nb.Id, 0);
        }

        private void OnEditorBackground(object sender, MouseButtonEventArgs e) { }

        // ── 머리: 아이콘 · 제목 ──
        private FrameworkElement Header(NotePage p)
        {
            var st = new StackPanel { Margin = new Thickness(0, p.Cover != "" ? 0 : 36, 0, 0) };
            // 아이콘 (표지가 있으면 표지에 걸쳐서)
            if (p.Icon != "")
            {
                var icon = new Button
                {
                    Content = new TextBlock { Text = p.Icon, FontFamily = EmojiFont, FontSize = 58 }, Cursor = Cursors.Hand,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, p.Cover != "" ? -42 : 0, 0, 4), ToolTip = "아이콘 바꾸기", Padding = new Thickness(4),
                };
                icon.Template = FlatTemplate();
                icon.Click += (_, _) => EmojiPicker(icon, e => { p.Icon = e; MarkDirty(); Vm?.TitleChanged(p); Render(); });
                st.Children.Add(icon);
            }
            // 아이콘·표지 추가 (마우스를 올리면)
            var adds = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0, Margin = new Thickness(0, 0, 0, 2) };
            if (p.Icon == "")
            {
                var bi = SmallTextButton("☺  아이콘 추가");
                bi.Click += (_, _) => EmojiPicker(bi, e => { p.Icon = e; MarkDirty(); Vm?.TitleChanged(p); Render(); });
                adds.Children.Add(bi);
            }
            if (p.Cover == "")
            {
                var bc = SmallTextButton("🖼  표지 추가");
                bc.Click += (_, _) => { p.Cover = CoverColors[new Random().Next(CoverColors.Length)]; MarkDirty(); Render(); };
                adds.Children.Add(bc);
            }
            if (!p.IsDatabase && p.Comments.Count == 0)
            {
                var bm = SmallTextButton("💬  댓글 추가");
                bm.Click += (_, _) => { _commentFor = p.Id; Render(); };
                adds.Children.Add(bm);
            }
            if (adds.Children.Count > 0) st.Children.Add(adds);
            st.MouseEnter += (_, _) => adds.Opacity = 1;
            st.MouseLeave += (_, _) => adds.Opacity = 0;

            var title = new TextBox
            {
                Text = p.Title, FontSize = 38, FontWeight = FontWeights.Bold, Foreground = Ink, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0), FontFamily = BodyFont,
            };
            title.FocusVisualStyle = null;
            SpellCheck.SetIsEnabled(title, false);
            var hint = new TextBlock { Text = "제목 없음", FontSize = 38, FontWeight = FontWeights.Bold, Foreground = Br("#E1E1DF"), IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 0), FontFamily = BodyFont };
            hint.Visibility = p.Title == "" ? Visibility.Visible : Visibility.Collapsed;
            title.TextChanged += (_, _) =>
            {
                p.Title = title.Text;
                hint.Visibility = p.Title == "" ? Visibility.Visible : Visibility.Collapsed;
                MarkDirty(); Vm?.TitleChanged(p);
            };
            title.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Down && !p.IsDatabase && !p.Locked)
                {
                    e.Handled = true;
                    var first = p.Blocks.FirstOrDefault();
                    if (first != null && _boxes.TryGetValue(first.Id, out var fb)) { fb.Focus(); fb.CaretIndex = 0; }
                    else if (e.Key == Key.Enter) { Snapshot(); var nb = new NoteBlock(); p.Blocks.Insert(0, nb); MarkDirty(); Render(nb.Id, 0); }
                }
            };
            _titleBox = title;
            st.Children.Add(new Grid { Children = { hint, title } });
            // 노션에서 온 페이지 표시
            if (p.NotionId != "" && p.NotionSynced is { } ns)
                st.Children.Add(new TextBlock { Text = $"N  노션 페이지 · {ns:M월 d일 HH:mm}에 맞춤", Foreground = Faint, FontSize = 11.5, Margin = new Thickness(2, 4, 0, 0) });
            // 백링크: 이 페이지를 언급한 곳
            if (Vm is { } bvm && NoteLogic.Backlinks(bvm.Data, p) is { Count: > 0 } bl)
            {
                var exp = new Expander
                {
                    Header = new TextBlock { Text = $"↙  이 페이지를 언급한 곳 {bl.Count}개", Foreground = Gray, FontSize = 12.5 },
                    Margin = new Thickness(-2, 6, 0, 0), IsExpanded = false, Foreground = Gray,
                };
                var list = new StackPanel { Margin = new Thickness(18, 2, 0, 0) };
                foreach (var x in bl)
                {
                    var lb = SmallTextButton($"{NoteLogic.IconOf(x)}  {NoteLogic.TitleOf(x)}");
                    lb.HorizontalAlignment = HorizontalAlignment.Left;
                    var id = x.Id;
                    lb.Click += (_, _) => { Flush(); bvm.Open(id); };
                    list.Children.Add(lb);
                }
                exp.Content = list;
                st.Children.Add(exp);
            }
            if (p.Locked)
            {
                var lk = SmallTextButton("🔒  잠긴 페이지 · 누르면 풀기");
                lk.HorizontalAlignment = HorizontalAlignment.Left;
                lk.Margin = new Thickness(-6, 4, 0, 0);
                lk.Click += (_, _) => { p.Locked = false; MarkDirty(); Render(); };
                st.Children.Add(lk);
            }
            if (p.Comments.Count > 0 || _commentFor == p.Id) st.Children.Add(CommentsPanel(p));
            return st;
        }

        // ═════════ 댓글 ═════════
        private string? _commentFor;   // 댓글 칸을 열어 둘 페이지

        private FrameworkElement CommentsPanel(NotePage p)
        {
            var st = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            foreach (var c in p.Comments.OrderBy(c => c.Time))
            {
                var g = new Grid { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var who = c.Who == "" ? "?" : c.Who;
                var avatar = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Br(NoteLogic.ColorOf(NoteLogic.NameColor(who)).Bg), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = who[..1], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Br(NoteLogic.ColorOf(NoteLogic.NameColor(who)).Fg), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                var body = new StackPanel();
                body.Children.Add(new TextBlock { Inlines = { new Run(who) { FontWeight = FontWeights.SemiBold, Foreground = Ink }, new Run("   " + NoteLogic.Ago(c.Time)) { Foreground = Faint, FontSize = 12 } }, FontSize = 13.5 });
                var text = new TextBlock { FontSize = 14.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                FillInlines(text, c.Text, Ink);
                body.Children.Add(text);
                var del = new Button { Content = new TextBlock { Text = "\uE74D", FontFamily = IconFont, FontSize = 11, Foreground = Gray }, Width = 24, Height = 24, Cursor = Cursors.Hand, Focusable = false, ToolTip = "댓글 지우기", Opacity = 0, VerticalAlignment = VerticalAlignment.Top };
                del.Template = HoverTemplate("#EFEFED", 4);
                var cc = c;
                del.Click += (_, _) => { p.Comments.Remove(cc); MarkDirty(); Render(); Vm?.Toast("댓글을 지웠어요", () => { p.Comments.Add(cc); MarkDirty(); Render(); }); };
                g.MouseEnter += (_, _) => del.Opacity = 1; g.MouseLeave += (_, _) => del.Opacity = 0;
                Grid.SetColumn(body, 1); Grid.SetColumn(del, 2);
                g.Children.Add(avatar); g.Children.Add(body); g.Children.Add(del);
                st.Children.Add(g);
            }
            // 새 댓글
            var box = new TextBox { FontSize = 14, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 3, 0, 3), TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, FontFamily = BodyFont };
            box.FocusVisualStyle = null;
            System.Windows.Automation.AutomationProperties.SetName(box, "댓글 입력");
            var hint = new TextBlock { Text = "댓글 추가…  (Enter로 올리기)", Foreground = Faint, FontSize = 14, IsHitTestVisible = false, Margin = new Thickness(2, 3, 0, 3) };
            box.TextChanged += (_, _) => hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && box.Text.Trim() != "") { NoteLogic.AddComment(p, box.Text); _commentFor = p.Id; MarkDirty(); Flush(); Render(); FocusComment(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _commentFor = null; Render(); e.Handled = true; }
            };
            var me = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Br("#E9E9E7"), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0),
                Child = new TextBlock { Text = "\uE90A", FontFamily = IconFont, FontSize = 11, Foreground = Gray, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var ng = new Grid();
            ng.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            ng.ColumnDefinitions.Add(new ColumnDefinition());
            var input = new Grid { Children = { hint, box } };
            Grid.SetColumn(input, 1);
            ng.Children.Add(me); ng.Children.Add(input);
            st.Children.Add(ng);
            _commentBox = box;
            st.Children.Add(new Border { Height = 1, Background = Br("#EDEDEC"), Margin = new Thickness(0, 10, 0, 0) });
            if (_commentFor == p.Id && p.Comments.Count == 0) FocusComment();
            return st;
        }

        private TextBox? _commentBox;
        private void FocusComment() => Dispatcher.BeginInvoke(() => _commentBox?.Focus(), DispatcherPriority.Input);

        private static readonly string[] CoverColors = { "#F6D6C9", "#FBE7B2", "#D4E9D7", "#CFE3F1", "#E3D7EF", "#F4D9E3", "#E9E5E0", "#1F2937", "linear" };

        private ContextMenu CoverMenu(FrameworkElement target, NotePage p)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            foreach (var c in CoverColors.Where(c => c.StartsWith("#")))
            {
                var mi = new MenuItem { Header = new Border { Width = 120, Height = 18, Background = Br(c), CornerRadius = new CornerRadius(3) } };
                mi.Click += (_, _) => { p.Cover = c; MarkDirty(); Render(); };
                m.Items.Add(mi);
            }
            m.Items.Add(new Separator());
            var pick = new MenuItem { Header = "그림 파일…" };
            pick.Click += (_, _) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "그림|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp" };
                if (dlg.ShowDialog() == true) { p.Cover = NoteImport.SaveFile(p.Id, Path.GetFileName(dlg.FileName), File.ReadAllBytes(dlg.FileName)); MarkDirty(); Render(); }
            };
            m.Items.Add(pick);
            var rm = new MenuItem { Header = "표지 없애기" };
            rm.Click += (_, _) => { p.Cover = ""; MarkDirty(); Render(); };
            m.Items.Add(rm);
            return m;
        }

        // ═════════ 블록 한 줄 ═════════
        private FrameworkElement BuildRow(NotePage p, int i)
        {
            var b = p.Blocks[i];
            var row = new Grid { Margin = new Thickness(b.Level * 26, 1, 0, 1), Background = Brushes.Transparent, Tag = b, AllowDrop = true };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // 끌어 놓을 자리 표시
            var dropLine = new Border { Height = 3, Background = Br("#A8CBF2"), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden, IsHitTestVisible = false, CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(dropLine, 1);

            // 왼쪽 손잡이: + (아래에 블록 넣기) · ⋮⋮ (끌기 / 메뉴)
            double top = b.Type switch { NoteLogic.H1 => 26, NoteLogic.H2 => 18, NoteLogic.H3 => 12, NoteLogic.Callout => 12, NoteLogic.Code => 10, _ => 3 };
            var handle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, top, 2, 0), Opacity = 0, HorizontalAlignment = HorizontalAlignment.Right, Tag = "handle" };
            var plus = HandleButton("", "누르면 아래에 블록 넣기");
            plus.Click += (_, _) => InsertBelowWithSlash(b);
            var grip = HandleButton("", "끌어서 옮기기 · 누르면 메뉴");
            grip.Cursor = Cursors.SizeAll;
            Point down = default; bool pressed = false;
            grip.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); pressed = true; };
            grip.PreviewMouseMove += (_, e) =>
            {
                if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                var d = e.GetPosition(this) - down;
                if (Math.Abs(d.X) + Math.Abs(d.Y) < 6) return;
                pressed = false;
                Flush();
                DragDrop.DoDragDrop(grip, new DataObject("noteBlock", b.Id), DragDropEffects.Move);
            };
            grip.Click += (_, _) => { pressed = false; BlockMenu(b, grip).IsOpen = true; };
            handle.Children.Add(plus); handle.Children.Add(grip);
            row.Children.Add(handle);
            row.MouseEnter += (_, _) => handle.Opacity = 1;
            row.MouseLeave += (_, _) => handle.Opacity = 0;

            var content = BuildContent(p, b, i);
            Grid.SetColumn(content, 1);
            row.Children.Add(content);
            row.Children.Add(dropLine);

            // 끌어 놓기 (TextBox가 먼저 가로채지 않게 Preview로)
            row.PreviewDragOver += (_, e) =>
            {
                bool ours = e.Data.GetDataPresent("noteBlock"), files = e.Data.GetDataPresent(DataFormats.FileDrop);
                if (!ours && !files) return;
                e.Effects = ours ? DragDropEffects.Move : DragDropEffects.Copy;
                var y = e.GetPosition(row).Y;
                dropLine.VerticalAlignment = y < row.ActualHeight / 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                dropLine.Margin = dropLine.VerticalAlignment == VerticalAlignment.Top ? new Thickness(0, -2, 0, 0) : new Thickness(0, 0, 0, -2);
                dropLine.Visibility = Visibility.Visible;
                e.Handled = true;
            };
            row.PreviewDragLeave += (_, _) => dropLine.Visibility = Visibility.Hidden;
            row.PreviewDrop += (_, e) =>
            {
                dropLine.Visibility = Visibility.Hidden;
                var idx = p.Blocks.IndexOf(b);
                if (idx < 0) return;
                bool after = e.GetPosition(row).Y >= row.ActualHeight / 2;
                int to = after ? idx + NoteLogic.SubtreeCount(p.Blocks, idx) : idx;
                if (e.Data.GetData("noteBlock") is string id)
                {
                    e.Handled = true;
                    var from = p.Blocks.FindIndex(x => x.Id == id);
                    if (from < 0 || from == idx) return;
                    Snapshot();
                    NoteLogic.MoveBlock(p.Blocks, from, to);
                    MarkDirty(); Render(id);
                }
                else if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
                {
                    e.Handled = true;
                    InsertFiles(paths, to, b.Level);
                }
            };

            // 글 칸이 없는 블록(구분선·그림·표·페이지)은 눌러서 고르고 Delete로 지움
            if (!_boxes.ContainsKey(b.Id) && b.Type is NoteLogic.Divider or NoteLogic.Image or NoteLogic.PageLink or NoteLogic.Bookmark)
            {
                row.Focusable = true; row.FocusVisualStyle = null;
                row.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not TextBox) row.Focus(); };
                row.GotKeyboardFocus += (_, e) => { if (e.NewFocus == row) row.Background = Br("#E8F0FB"); };
                row.LostKeyboardFocus += (_, _) => row.Background = Brushes.Transparent;
                row.KeyDown += (_, e) =>
                {
                    if (e.Key is Key.Delete or Key.Back) { DeleteBlock(b); e.Handled = true; }
                    else if (e.Key == Key.Enter) { InsertAfter(b, new NoteBlock { Level = b.Level }); e.Handled = true; }
                    else if (e.Key == Key.Up) { FocusNeighbor(b, -1, double.NaN); e.Handled = true; }
                    else if (e.Key == Key.Down) { FocusNeighbor(b, 1, double.NaN); e.Handled = true; }
                };
            }
            return row;
        }

        private Button HandleButton(string glyph, string tip)
        {
            var btn = new Button
            {
                Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, Foreground = Br("#B4B3AF") },
                Width = 22, Height = 24, ToolTip = tip, Cursor = Cursors.Hand, Focusable = false,
            };
            btn.Template = HoverTemplate("#EBEBEA", 4);
            return btn;
        }

        private static ControlTemplate HoverTemplate(string hover, double radius, HorizontalAlignment align = HorizontalAlignment.Center)
        {
            var t = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, align);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            t.VisualTree = bd;
            var tr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, Br(hover), "bd"));
            t.Triggers.Add(tr);
            return t;
        }
        private static ControlTemplate FlatTemplate() => HoverTemplate("#F1F1EF", 6);

        private Button SmallTextButton(string text)
        {
            var b = new Button { Content = new TextBlock { Text = text, Foreground = Gray, FontSize = 13 }, Padding = new Thickness(8, 4, 8, 4), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 4, 0) };
            b.Template = HoverTemplate("#EFEFED", 4);
            return b;
        }

        // ═════════ 목차 ═════════
        private FrameworkElement TocBlock(NotePage p)
        {
            var st = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            var hs = NoteLogic.Headings(p);
            if (hs.Count == 0) st.Children.Add(new TextBlock { Text = "목차 — 제목 블록(제목 1·2·3)을 쓰면 여기에 생겨요", Foreground = Faint, FontSize = 14, Margin = new Thickness(2, 3, 0, 3) });
            foreach (var (h, depth) in hs)
            {
                var tb = new TextBlock { Text = Inline.Plain(h.Text), FontSize = 14, Foreground = Gray, TextTrimming = TextTrimming.CharacterEllipsis, TextDecorations = TextDecorations.Underline };
                var b = new Button { Content = tb, Cursor = Cursors.Hand, Focusable = false, Padding = new Thickness(4 + depth * 22, 3, 6, 3), HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = "이 제목으로 가기" };
                b.Template = LeftHoverTemplate("#F1F1EF");
                var id = h.Id;
                b.Click += (_, _) =>
                {
                    if (!_boxes.TryGetValue(id, out var box)) return;
                    box.BringIntoView();
                    box.Focus(); box.CaretIndex = box.Text.Length;
                };
                st.Children.Add(b);
            }
            return st;
        }

        // ═════════ 블록 내용 ═════════
        private FrameworkElement BuildContent(NotePage p, NoteBlock b, int i)
        {
            switch (b.Type)
            {
                case NoteLogic.Divider:
                    return new Border { Height = 1, Background = Br("#E3E2E0"), Margin = new Thickness(2, 12, 2, 12) };
                case NoteLogic.Image: return ImageBlock(p, b);
                case NoteLogic.Table: return TableBlock(b);
                case NoteLogic.PageLink: return PageLinkBlock(b);
                case NoteLogic.Bookmark: return BookmarkBlock(b);
                case NoteLogic.Code: return CodeBlock(b);
                case NoteLogic.Toc: return TocBlock(p);
            }

            var (fg, bg) = b.Color == "" ? ("#37352F", "") : b.Color.EndsWith("_background") ? ("#37352F", NoteLogic.ColorOf(b.Color).Bg) : (NoteLogic.ColorOf(b.Color).Fg, "");
            double size = Scale * b.Type switch { NoteLogic.H1 => 30, NoteLogic.H2 => 24, NoteLogic.H3 => 19.5, _ => 15.5 };
            var weight = b.Type is NoteLogic.H1 or NoteLogic.H2 or NoteLogic.H3 ? FontWeights.Bold : FontWeights.Normal;
            var editor = TextEditor(b, size, weight, Br(fg));

            var dock = new DockPanel();
            switch (b.Type)
            {
                case NoteLogic.Todo:
                {
                    var cb = new CheckBox { IsChecked = b.Checked, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 4, 8, 0), Focusable = false, Cursor = Cursors.Hand };
                    cb.Click += (_, _) => { b.Checked = cb.IsChecked == true; MarkDirty(); RefreshOverlay(b); };
                    DockPanel.SetDock(cb, Dock.Left); dock.Children.Add(cb);
                    break;
                }
                case NoteLogic.Bullet:
                {
                    var t = new TextBlock { Text = (b.Level % 3) switch { 0 => "•", 1 => "◦", _ => "▪" }, FontSize = 20, Width = 22, Foreground = Br(fg), Margin = new Thickness(0, -4, 2, 0), TextAlignment = TextAlignment.Center };
                    DockPanel.SetDock(t, Dock.Left); dock.Children.Add(t);
                    break;
                }
                case NoteLogic.Number:
                {
                    var n = NoteLogic.NumberOf(p.Blocks, i);
                    var label = (b.Level % 3) switch { 1 => ((char)('a' + (n - 1) % 26)).ToString(), 2 => Roman(n), _ => n.ToString() };
                    var t = new TextBlock { Text = label + ".", FontSize = 15.5, MinWidth = 22, Foreground = Br(fg), Margin = new Thickness(0, 1, 4, 0), TextAlignment = TextAlignment.Center };
                    DockPanel.SetDock(t, Dock.Left); dock.Children.Add(t);
                    break;
                }
                case NoteLogic.Toggle:
                {
                    var arrow = new Button
                    {
                        Content = new TextBlock { Text = b.Collapsed ? "" : "", FontFamily = IconFont, FontSize = 10, Foreground = Ink },
                        Width = 22, Height = 24, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(0, 0, 2, 0),
                    };
                    arrow.Template = HoverTemplate("#EBEBEA", 4);
                    arrow.Click += (_, _) => ToggleCollapse(b);
                    DockPanel.SetDock(arrow, Dock.Left); dock.Children.Add(arrow);
                    break;
                }
            }
            dock.Children.Add(editor);

            FrameworkElement result = dock;
            if (b.Type == NoteLogic.Quote)
                result = new Border { BorderBrush = Br(fg), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(14, 2, 0, 2), Child = dock, Margin = new Thickness(2, 4, 0, 4) };
            else if (b.Type == NoteLogic.Callout)
            {
                var emoji = new Button { Content = new TextBlock { Text = b.Emoji == "" ? "💡" : b.Emoji, FontFamily = EmojiFont, FontSize = 18 }, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -2, 10, 0), Cursor = Cursors.Hand, Focusable = false, Padding = new Thickness(2) };
                emoji.Template = HoverTemplate("#E3E2E0", 4);
                emoji.Click += (_, _) => EmojiPicker(emoji, e => { b.Emoji = e == "" ? "💡" : e; MarkDirty(); Render(b.Id); });
                DockPanel.SetDock(emoji, Dock.Left);
                dock.Children.Insert(0, emoji);
                result = new Border { Background = Br(bg != "" ? bg : b.Color != "" ? NoteLogic.ColorOf(b.Color).Bg : "#F1F1EF"), CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 14, 18, 14), Child = dock, Margin = new Thickness(0, 4, 0, 4) };
            }
            else if (bg != "")
                result = new Border { Background = Br(bg), CornerRadius = new CornerRadius(3), Padding = new Thickness(2, 0, 2, 0), Child = dock };

            if (b.Type is NoteLogic.H1) result.Margin = new Thickness(0, 22, 0, 2);
            else if (b.Type is NoteLogic.H2) result.Margin = new Thickness(0, 14, 0, 1);
            else if (b.Type is NoteLogic.H3) result.Margin = new Thickness(0, 8, 0, 1);

            // 펼친 빈 토글 안내
            if (b.Type == NoteLogic.Toggle && !b.Collapsed && (i + 1 >= p.Blocks.Count || p.Blocks[i + 1].Level <= b.Level))
            {
                var empty = new Button { Content = new TextBlock { Text = "빈 토글이에요. 눌러서 안에 블록 넣기", Foreground = Faint, FontSize = 14 }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(26, 2, 0, 0), Cursor = Cursors.Hand, Padding = new Thickness(4, 2, 4, 2), Focusable = false };
                empty.Template = HoverTemplate("#F1F1EF", 4);
                empty.Click += (_, _) => { Snapshot(); var nb = new NoteBlock { Level = b.Level + 1 }; p.Blocks.Insert(p.Blocks.IndexOf(b) + 1, nb); MarkDirty(); Render(nb.Id, 0); };
                return new StackPanel { Children = { result, empty } };
            }
            return result;
        }

        static string Roman(int n)
        {
            var map = new (int, string)[] { (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i") };
            var s = ""; foreach (var (v, r) in map) while (n >= v) { s += r; n -= v; }
            return s;
        }

        // ── 글 칸 (꾸밈 보이기 + 안내 글) ──
        private readonly Dictionary<string, Action> _overlay = new();

        private FrameworkElement TextEditor(NoteBlock b, double size, FontWeight weight, SolidColorBrush fg)
        {
            var box = new TextBox
            {
                Text = b.Text, FontSize = size, FontWeight = weight, Foreground = fg, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Padding = new Thickness(0, 1, 0, 1), TextWrapping = TextWrapping.Wrap, Tag = b, FontFamily = BodyFont, CaretBrush = Ink,
                SelectionBrush = Br("#2383E2"), SelectionOpacity = 0.25,
            };
            box.FocusVisualStyle = null;
            SpellCheck.SetIsEnabled(box, false);
            _boxes[b.Id] = box;
            var rendered = new TextBlock { FontSize = size, FontWeight = weight, Foreground = fg, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false, Margin = new Thickness(2, 1, 0, 1), FontFamily = BodyFont };
            var hint = new TextBlock { Text = NoteLogic.Placeholder(b), FontSize = size, FontWeight = weight, Foreground = Faint, IsHitTestVisible = false, Margin = new Thickness(2, 1, 0, 1), FontFamily = BodyFont, Visibility = Visibility.Collapsed };
            bool heading = b.Type is NoteLogic.H1 or NoteLogic.H2 or NoteLogic.H3 or NoteLogic.Todo or NoteLogic.Bullet or NoteLogic.Number or NoteLogic.Toggle or NoteLogic.Quote or NoteLogic.Callout;

            void Update()
            {
                bool focused = box.IsKeyboardFocusWithin;
                bool strike = b.Type == NoteLogic.Todo && b.Checked;
                bool marks = strike || HasMarks(b.Text);
                if (!focused && marks)
                {
                    FillInlines(rendered, b.Text, strike ? Gray : fg, strike);
                    rendered.Visibility = Visibility.Visible;
                    box.Foreground = Brushes.Transparent;
                }
                else { rendered.Visibility = Visibility.Collapsed; box.Foreground = strike ? Gray : fg; }
                hint.Visibility = b.Text == "" && (focused || heading) ? Visibility.Visible : Visibility.Collapsed;
            }
            _overlay[b.Id] = Update;
            box.GotKeyboardFocus += (_, _) => Update();
            box.LostKeyboardFocus += (_, _) => { Update(); if (_slashBlock == b && !_slashList.IsMouseOver) _slash.IsOpen = false; };
            box.TextChanged += (_, e) =>
            {
                OnBlockText(b, box, e);
                hint.Visibility = box.Text == "" && (box.IsKeyboardFocusWithin || heading) ? Visibility.Visible : Visibility.Collapsed;
            };
            box.PreviewKeyDown += (_, e) => OnBlockKey(b, box, e);
            box.SelectionChanged += (_, _) => FormatBar(b, box);
            box.LostKeyboardFocus += (_, _) => { if (_fmt is { IsOpen: true } f && !f.IsMouseOver && !(f.Child?.IsMouseOver ?? false)) f.IsOpen = false; };
            DataObject.AddPastingHandler(box, OnPaste);
            box.PreviewMouseLeftButtonDown += (_, e) =>
            {
                // 보기 모양(꾸민 글)일 때 링크·페이지 언급을 누르면 바로 열기 (노션처럼)
                if (rendered.Visibility == Visibility.Visible && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    try
                    {
                        if (rendered.GetPositionFromPoint(e.GetPosition(rendered), false) is { } tp && tp.Parent is Run { Tag: string link } && link != "")
                        {
                            e.Handled = true;
                            if (link.StartsWith("page:")) { Flush(); Vm?.Open(link[5..]); }
                            else OpenUrl(link);
                            return;
                        }
                    }
                    catch { }
                }
                // Ctrl+클릭: 링크 열기
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
                var at = box.GetCharacterIndexFromPoint(e.GetPosition(box), true);
                foreach (Match m in Regex.Matches(b.Text, @"\[([^\]]+)\]\(([^)\s]+)\)|https?://\S+"))
                    if (at >= m.Index && at <= m.Index + m.Length)
                    {
                        var u = m.Groups[2].Success ? m.Groups[2].Value : m.Value;
                        if (u.StartsWith("page:")) { Flush(); Vm?.Open(u[5..]); } else OpenUrl(u);
                        e.Handled = true; return;
                    }
            };
            Update();
            return new Grid { Children = { hint, rendered, box } };
        }

        private void RefreshOverlay(NoteBlock b) { if (_overlay.TryGetValue(b.Id, out var u)) u(); }

        static bool HasMarks(string t) => t.IndexOfAny(new[] { '*', '`', '~', '[', '<', '_' }) >= 0 && Inline.Parse(t).Any(s => s.Bold || s.Italic || s.Code || s.Strike || s.Link != "" || s.Underline);

        /// <summary>페이지 언급 이름 찾기 (Id → 페이지)</summary>
        internal static Func<string, NotePage?>? PageLookup;

        internal static void FillInlines(TextBlock tb, string text, Brush fg, bool strike = false)
        {
            tb.Inlines.Clear();
            foreach (var s in Inline.Parse(text))
            {
                var run = new Run(s.Text) { Foreground = fg };
                if (s.Bold) run.FontWeight = FontWeights.Bold;
                if (s.Italic) run.FontStyle = FontStyles.Italic;
                var deco = new TextDecorationCollection();
                if (s.Strike || strike) deco.Add(TextDecorations.Strikethrough);
                if (s.Underline || s.Link != "") deco.Add(TextDecorations.Underline);
                if (deco.Count > 0) run.TextDecorations = deco;
                if (s.Code) { run.FontFamily = Mono; run.Foreground = Br("#EB5757"); run.Background = Br("#F2F1EE"); run.FontSize = tb.FontSize * 0.88; }
                if (s.Link != "") { run.Foreground = Br("#6B6A66"); run.Tag = s.Link; }
                if (s.Link.StartsWith("page:"))
                {
                    // 페이지 언급: 지금 이름으로, 아이콘 붙여서
                    var target = PageLookup?.Invoke(s.Link[5..]);
                    run.Text = target == null ? s.Text : NoteLogic.TitleOf(target);
                    run.Foreground = Ink; run.FontWeight = FontWeights.SemiBold;
                    var deco2 = new TextDecorationCollection { new TextDecoration { Location = TextDecorationLocation.Underline, Pen = new Pen(Br("#D3D1CB"), 1), PenOffset = 1 } };
                    run.TextDecorations = deco2;
                    tb.Inlines.Add(new Run((target == null ? "📄" : NoteLogic.IconOf(target)) + " ") { FontFamily = EmojiFont, Tag = s.Link, FontSize = tb.FontSize * 0.9 });
                }
                tb.Inlines.Add(run);
            }
        }

        // ── 글이 바뀔 때: 줄임말·/ 메뉴 ──
        private static readonly string[] ShortcutHeads = { "# ", "## ", "### ", "[] ", "[ ] ", "[x] ", "- ", "* ", "+ ", "1. ", "> ", "\" ", "| ", "``` ", "```", "---", "! " };

        private void OnBlockText(NoteBlock b, TextBox box, TextChangedEventArgs e)
        {
            if (_suppress || _page == null) return;
            var text = box.Text;
            var caret = box.CaretIndex;
            b.Text = text;
            MarkDirty();
            // 줄 맨 앞 마크다운 줄임말 (방금 친 글자로 머리가 완성됐을 때만)
            if (b.Type != NoteLogic.Code && caret > 0 && caret <= 4 && ShortcutHeads.Contains(text[..caret]) && e.Changes.Sum(c => c.AddedLength) == 1)
            {
                var old = JsonSerializer.Serialize(_page.Blocks);
                var rest = NoteLogic.Shortcut(b, text);
                if (rest != null)
                {
                    if (!_undo.TryGetValue(_page.Id, out var st)) _undo[_page.Id] = st = new();
                    st.Push(old);
                    b.Text = rest;
                    if (b.Type == NoteLogic.Divider) { var nb = new NoteBlock { Level = b.Level }; _page.Blocks.Insert(_page.Blocks.IndexOf(b) + 1, nb); Render(nb.Id, 0); return; }
                    if (b.Type == NoteLogic.Code) { Render(b.Id, 0); return; }
                    Render(b.Id, 0);
                    return;
                }
            }
            // / 메뉴
            if (_slash.IsOpen && _slashBlock == b) UpdateSlash(box);
            else if (caret > 0 && text[caret - 1] is '/' or '@' && e.Changes.Sum(c => c.AddedLength) == 1 && (caret == 1 || char.IsWhiteSpace(text[caret - 2])) && b.Type != NoteLogic.Code)
                OpenSlash(b, box, caret - 1, text[caret - 1]);
        }

        // ── 키 ──
        private void OnBlockKey(NoteBlock b, TextBox box, KeyEventArgs e)
        {
            if (_page == null) return;
            var p = _page;
            var mods = Keyboard.Modifiers;
            bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift);
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            // 잠긴 페이지: 움직이기·복사만
            if (p.Locked)
            {
                if (key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown) && !(ctrl && key is Key.C or Key.A)) e.Handled = true;
                return;
            }

            if (_slash.IsOpen && _slashBlock == b)
            {
                if (key == Key.Down) { MoveSlash(1); e.Handled = true; return; }
                if (key == Key.Up) { MoveSlash(-1); e.Handled = true; return; }
                if (key is Key.Enter or Key.Tab)
                {
                    if (_slashList.SelectedItem is ListBoxItem { Tag: NoteLogic.BlockKind k }) ApplyKind(b, box, k);
                    else if (_slashList.SelectedItem is ListBoxItem { Tag: { } m } && _slashChar == '@') ApplyMention(b, box, m);
                    else _slash.IsOpen = false;
                    e.Handled = true; return;
                }
                if (key == Key.Escape) { _slash.IsOpen = false; e.Handled = true; return; }
            }

            int i = p.Blocks.IndexOf(b);
            if (i < 0) return;
            switch (key)
            {
                case Key.Enter when ctrl:
                    e.Handled = true;
                    if (b.Type == NoteLogic.Todo) { b.Checked = !b.Checked; MarkDirty(); Render(b.Id, box.CaretIndex); }
                    else if (b.Type == NoteLogic.Toggle) ToggleCollapse(b);
                    else InsertAfter(b, new NoteBlock { Level = b.Level });
                    return;
                case Key.Enter when shift && b.Type != NoteLogic.Code:
                {
                    // 칸 안에서 줄바꿈
                    e.Handled = true;
                    var c = box.CaretIndex;
                    box.SelectedText = "\n"; box.CaretIndex = c + 1; box.SelectionLength = 0;
                    return;
                }
                case Key.Enter when b.Type != NoteLogic.Code:
                    e.Handled = true;
                    Split(b, box);
                    return;
                case Key.Back when box.CaretIndex == 0 && box.SelectionLength == 0:
                    e.Handled = true;
                    BackAtStart(b, box);
                    return;
                case Key.Delete when box.CaretIndex == box.Text.Length && box.SelectionLength == 0:
                {
                    var j = NextVisible(i, 1);
                    if (j < 0) return;
                    var nx = p.Blocks[j];
                    if (!_boxes.ContainsKey(nx.Id) && nx.Type != NoteLogic.Divider) return;
                    e.Handled = true;
                    Snapshot();
                    var at = b.Text.Length;
                    if (nx.Type != NoteLogic.Divider) b.Text += nx.Text;
                    NoteLogic.RemoveBlock(p, j);
                    MarkDirty(); Render(b.Id, at);
                    return;
                }
                case Key.Up when !ctrl && !shift:
                {
                    int line = box.GetLineIndexFromCharacterIndex(box.CaretIndex);
                    if (line <= 0) { e.Handled = true; FocusNeighbor(b, -1, CaretX(box)); }
                    return;
                }
                case Key.Down when !ctrl && !shift:
                {
                    int line = box.GetLineIndexFromCharacterIndex(box.CaretIndex);
                    if (line < 0 || line >= box.LineCount - 1) { e.Handled = true; FocusNeighbor(b, 1, CaretX(box)); }
                    return;
                }
                case Key.Left when box.CaretIndex == 0 && box.SelectionLength == 0 && !shift:
                    if (FocusNeighbor(b, -1, double.PositiveInfinity)) e.Handled = true;
                    return;
                case Key.Right when box.CaretIndex == box.Text.Length && box.SelectionLength == 0 && !shift:
                    if (FocusNeighbor(b, 1, double.NegativeInfinity)) e.Handled = true;
                    return;
                case Key.Tab when b.Type != NoteLogic.Code || shift:
                    e.Handled = true;
                    Snapshot();
                    if (NoteLogic.Indent(p.Blocks, i, shift ? -1 : 1)) { MarkDirty(); Render(b.Id, box.CaretIndex); }
                    return;
                case Key.Tab when b.Type == NoteLogic.Code:
                    e.Handled = true;
                    box.SelectedText = "    "; box.CaretIndex += 4; box.SelectionLength = 0;
                    return;
                case Key.Escape:
                    e.Handled = true; Keyboard.ClearFocus(); EditorHost.Focus();
                    return;
                case Key.B when ctrl: e.Handled = true; Wrap(box, "**", "**"); return;
                case Key.I when ctrl: e.Handled = true; Wrap(box, "*", "*"); return;
                case Key.U when ctrl: e.Handled = true; Wrap(box, "<u>", "</u>"); return;
                case Key.E when ctrl: e.Handled = true; Wrap(box, "`", "`"); return;
                case Key.S when ctrl && shift: e.Handled = true; Wrap(box, "~~", "~~"); return;
                case Key.K when ctrl:
                    e.Handled = true; AddLink(box); return;
                case Key.D when ctrl:
                    e.Handled = true; DuplicateBlock(b); return;
                case Key.Up when ctrl && shift:
                    e.Handled = true; MoveUpDown(b, -1); return;
                case Key.Down when ctrl && shift:
                    e.Handled = true; MoveUpDown(b, 1); return;
                case Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5 or Key.D6 or Key.D7 or Key.D8 or Key.D9 or Key.D0 when ctrl && mods.HasFlag(ModifierKeys.Alt):
                {
                    e.Handled = true;
                    var t = key switch { Key.D0 => NoteLogic.Text, Key.D1 => NoteLogic.H1, Key.D2 => NoteLogic.H2, Key.D3 => NoteLogic.H3, Key.D4 => NoteLogic.Todo, Key.D5 => NoteLogic.Bullet, Key.D6 => NoteLogic.Number, Key.D7 => NoteLogic.Toggle, Key.D8 => NoteLogic.Code, _ => NoteLogic.Quote };
                    TurnInto(b, t);
                    return;
                }
                case Key.Z when ctrl && !shift && !box.CanUndo:
                    e.Handled = true; PageUndo(); return;
                case Key.V when ctrl && !shift:
                    if (!Clipboard.ContainsText() && (Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()))
                    {
                        e.Handled = true;
                        if (Clipboard.ContainsFileDropList()) InsertFiles(Clipboard.GetFileDropList().Cast<string>().ToArray(), i + NoteLogic.SubtreeCount(p.Blocks, i), b.Level, replace: b.Text == "" ? b : null);
                        else if (Clipboard.GetImage() is BitmapSource img)
                        {
                            using var ms = new MemoryStream();
                            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img)); enc.Save(ms);
                            Snapshot();
                            var nb = new NoteBlock { Type = NoteLogic.Image, Level = b.Level, Url = NoteImport.SaveFile(p.Id, $"붙여넣기_{DateTime.Now:yyyyMMdd_HHmmss}.png", ms.ToArray()) };
                            if (b.Text == "" && b.Type == NoteLogic.Text) p.Blocks[i] = nb; else p.Blocks.Insert(i + NoteLogic.SubtreeCount(p.Blocks, i), nb);
                            MarkDirty(); Render();
                        }
                    }
                    return;
            }
        }

        private static double CaretX(TextBox box)
        {
            try { return box.GetRectFromCharacterIndex(box.CaretIndex).X; } catch { return 0; }
        }

        private int NextVisible(int i, int dir)
        {
            if (_page == null) return -1;
            var hidden = NoteLogic.Hidden(_page.Blocks);
            for (int j = i + dir; j >= 0 && j < _page.Blocks.Count; j += dir) if (!hidden[j]) return j;
            return -1;
        }

        /// <summary>위·아래 블록의 글 칸으로 (x: 커서 가로 위치 유지, +∞ = 끝, -∞ = 처음)</summary>
        private bool FocusNeighbor(NoteBlock b, int dir, double x)
        {
            if (_page == null) return false;
            var i = _page.Blocks.IndexOf(b);
            for (int j = NextVisible(i, dir); j >= 0; j = NextVisible(j, dir))
            {
                var nb = _page.Blocks[j];
                if (_boxes.TryGetValue(nb.Id, out var box))
                {
                    box.Focus();
                    if (double.IsPositiveInfinity(x)) box.CaretIndex = box.Text.Length;
                    else if (double.IsNegativeInfinity(x)) box.CaretIndex = 0;
                    else if (double.IsNaN(x)) box.CaretIndex = dir < 0 ? box.Text.Length : 0;
                    else
                    {
                        var y = dir < 0 ? Math.Max(2, box.ActualHeight - 6) : 6;
                        var idx = box.GetCharacterIndexFromPoint(new Point(Math.Max(0, x), y), true);
                        box.CaretIndex = idx < 0 ? (dir < 0 ? box.Text.Length : 0) : idx;
                    }
                    box.BringIntoView();
                    return true;
                }
                if (nb.Type is NoteLogic.Divider or NoteLogic.Image or NoteLogic.PageLink or NoteLogic.Bookmark)
                {
                    // 글 칸 없는 블록 → 그 줄을 고름
                    var row = _blocksPanel?.Children.OfType<Grid>().FirstOrDefault(g => g.Tag == nb);
                    if (row != null) { row.Focus(); row.BringIntoView(); return true; }
                }
            }
            if (dir < 0 && _titleBox != null) { _titleBox.Focus(); _titleBox.CaretIndex = _titleBox.Text.Length; return true; }
            return false;
        }

        private void Split(NoteBlock b, TextBox box)
        {
            var p = _page!;
            var i = p.Blocks.IndexOf(b);
            if (box.SelectionLength > 0) box.SelectedText = "";
            var caret = box.CaretIndex;
            var text = box.Text;
            // 빈 목록 항목에서 Enter → 목록 끝 (내어쓰기 또는 글로)
            if (text == "" && NoteLogic.IsList(b.Type) || text == "" && b.Type is NoteLogic.Quote or NoteLogic.Callout)
            {
                Snapshot();
                if (b.Level > 0) NoteLogic.Indent(p.Blocks, i, -1); else b.Type = NoteLogic.Text;
                MarkDirty(); Render(b.Id, 0);
                return;
            }
            Snapshot();
            var before = text[..caret]; var after = text[caret..];
            // 글 맨 앞에서 Enter → 위에 빈 줄
            if (caret == 0 && text != "")
            {
                var up = new NoteBlock { Type = NoteLogic.IsList(b.Type) && b.Type != NoteLogic.Toggle ? b.Type : NoteLogic.Text, Level = b.Level };
                p.Blocks.Insert(i, up);
                MarkDirty(); Render(b.Id, 0);
                return;
            }
            b.Text = before;
            var nb = new NoteBlock { Type = NoteLogic.NextType(b.Type), Text = after, Level = b.Level };
            int at = i + 1;
            if (b.Type == NoteLogic.Toggle)
            {
                if (b.Collapsed) at = i + NoteLogic.SubtreeCount(p.Blocks, i);
                else nb.Level = b.Level + 1;   // 펼친 토글 → 안쪽 첫 줄
            }
            else if (b.Type is NoteLogic.Callout or NoteLogic.Quote) nb.Type = NoteLogic.Text;
            p.Blocks.Insert(at, nb);
            MarkDirty(); Render(nb.Id, 0);
        }

        private void BackAtStart(NoteBlock b, TextBox box)
        {
            var p = _page!;
            var i = p.Blocks.IndexOf(b);
            if (b.Type != NoteLogic.Text && b.Type != NoteLogic.Code)
            {
                Snapshot();
                b.Type = NoteLogic.Text;
                MarkDirty(); Render(b.Id, 0);
                return;
            }
            if (b.Level > 0)
            {
                Snapshot(); NoteLogic.Indent(p.Blocks, i, -1); MarkDirty(); Render(b.Id, 0);
                return;
            }
            var j = NextVisible(i, -1);
            if (j < 0)
            {
                if (b.Text == "" && p.Blocks.Count > 1) { Snapshot(); NoteLogic.RemoveBlock(p, i); MarkDirty(); Render(); _titleBox?.Focus(); }
                else if (_titleBox != null) { _titleBox.Focus(); _titleBox.CaretIndex = _titleBox.Text.Length; }
                return;
            }
            var prev = p.Blocks[j];
            Snapshot();
            if (prev.Type == NoteLogic.Divider) { NoteLogic.RemoveBlock(p, j); MarkDirty(); Render(b.Id, 0); return; }
            if (!_boxes.ContainsKey(prev.Id))
            {
                // 그림·표 위에서: 빈 줄이면 지우고 그 블록을 고름
                if (b.Text == "") { NoteLogic.RemoveBlock(p, i); MarkDirty(); Render(); }
                return;
            }
            var at = prev.Text.Length;
            prev.Text += b.Text;
            NoteLogic.RemoveBlock(p, i);
            MarkDirty(); Render(prev.Id, at);
        }

        private void AddLink(TextBox box)
        {
            var sel = box.SelectedText;
            var start = box.SelectionStart; var len = box.SelectionLength;
            var url = Ask.Text(Window.GetWindow(this), "링크", "주소 (https://…)", Clipboard.ContainsText() && Clipboard.GetText().StartsWith("http") ? Clipboard.GetText() : "");
            if (string.IsNullOrWhiteSpace(url)) return;
            box.Focus();
            box.Select(start, len);
            box.SelectedText = $"[{(sel == "" ? url.Trim() : sel)}]({url.Trim()})";
            box.CaretIndex = Math.Min(box.Text.Length, start + box.SelectedText.Length); box.SelectionLength = 0;
        }

        // ═════════ 글을 고르면 뜨는 꾸밈 막대 (노션처럼) ═════════
        private Popup? _fmt;
        private TextBox? _fmtBox;
        private NoteBlock? _fmtBlock;

        private void FormatBar(NoteBlock b, TextBox box)
        {
            if (box.SelectionLength == 0 || !box.IsKeyboardFocusWithin || b.Type == NoteLogic.Code || box.SelectedText.Trim() == "")
            {
                if (_fmt != null && _fmtBox == box) _fmt.IsOpen = false;
                return;
            }
            if (_fmt == null)
            {
                _fmt = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative, PopupAnimation = PopupAnimation.Fade };
                var bar = new StackPanel { Orientation = Orientation.Horizontal };
                Button Btn(string text, string tip, Action act, FontWeight? w = null, FontStyle? st = null, TextDecorationCollection? deco = null, FontFamily? ff = null)
                {
                    var t = new TextBlock { Text = text, FontSize = 13.5, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
                    if (w is { } ww) t.FontWeight = ww;
                    if (st is { } ss) t.FontStyle = ss;
                    if (deco != null) t.TextDecorations = deco;
                    if (ff != null) t.FontFamily = ff;
                    var bt = new Button { Content = t, MinWidth = 30, Height = 30, Padding = new Thickness(7, 0, 7, 0), Focusable = false, Cursor = Cursors.Hand, ToolTip = tip };
                    bt.Template = HoverTemplate("#EFEFED", 4);
                    System.Windows.Automation.AutomationProperties.SetName(bt, tip);
                    bt.Click += (_, _) => { if (_fmtBox != null) act(); };
                    bar.Children.Add(bt);
                    return bt;
                }
                Button turn = null!;
                turn = Btn("종류 ▾", "블록 종류 바꾸기", () =>
                {
                    var m = new ContextMenu { PlacementTarget = turn, Placement = PlacementMode.Bottom };
                    foreach (var k in NoteLogic.Kinds.Where(k => NoteLogic.IsTextual(k.Type) && k.Type is not ("database" or NoteLogic.Code or NoteLogic.Bookmark)))
                    {
                        var mi = new MenuItem { Header = $"{k.Icon}   {k.Name}", IsChecked = _fmtBlock?.Type == k.Type };
                        var kt = k.Type;
                        mi.Click += (_, _) => { if (_fmtBlock != null) { _fmt!.IsOpen = false; TurnInto(_fmtBlock, kt); } };
                        m.Items.Add(mi);
                    }
                    m.IsOpen = true;
                });
                bar.Children.Add(new Border { Width = 1, Background = Br("#E9E9E7"), Margin = new Thickness(3, 6, 3, 6) });
                Btn("B", "굵게 (Ctrl+B)", () => Wrap(_fmtBox!, "**", "**"), FontWeights.Bold);
                Btn("i", "기울임 (Ctrl+I)", () => Wrap(_fmtBox!, "*", "*"), null, FontStyles.Italic);
                Btn("U", "밑줄 (Ctrl+U)", () => Wrap(_fmtBox!, "<u>", "</u>"), null, null, TextDecorations.Underline);
                Btn("S", "취소선 (Ctrl+Shift+S)", () => Wrap(_fmtBox!, "~~", "~~"), null, null, TextDecorations.Strikethrough);
                Btn("</>", "코드 (Ctrl+E)", () => Wrap(_fmtBox!, "`", "`"), null, null, null, Mono);
                bar.Children.Add(new Border { Width = 1, Background = Br("#E9E9E7"), Margin = new Thickness(3, 6, 3, 6) });
                Btn("🔗 링크", "링크 (Ctrl+K)", () => { var bx = _fmtBox!; _fmt!.IsOpen = false; AddLink(bx); });
                Btn("📋", "고른 글 복사", () => { try { Clipboard.SetText(_fmtBox!.SelectedText); Vm?.Toast("복사했어요"); } catch { } });
                _fmt.Child = new Border
                {
                    Background = Brushes.White, BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(3), Margin = new Thickness(6),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.15 }, Child = bar,
                };
            }
            _fmtBox = box; _fmtBlock = b;
            Rect r;
            try { r = box.GetRectFromCharacterIndex(box.SelectionStart); } catch { r = new Rect(0, 0, 0, 0); }
            _fmt.PlacementTarget = box;
            _fmt.HorizontalOffset = Math.Max(0, r.X - 20);
            _fmt.VerticalOffset = r.Top - 48;
            if (!_fmt.IsOpen) _fmt.IsOpen = true;
        }

        private void Wrap(TextBox box, string l, string r)
        {
            var start = box.SelectionStart; var len = box.SelectionLength; var t = box.Text;
            // 이미 감싸져 있으면 풀기
            if (start >= l.Length && start + len + r.Length <= t.Length && t.Substring(start - l.Length, l.Length) == l && t.Substring(start + len, r.Length) == r)
            {
                box.Text = t.Remove(start + len, r.Length).Remove(start - l.Length, l.Length);
                box.Select(start - l.Length, len);
                return;
            }
            var sel = box.SelectedText;
            box.SelectedText = l + sel + r;
            if (len == 0) { box.CaretIndex = start + l.Length; box.SelectionLength = 0; }
            else box.Select(start + l.Length, len);
        }

        private void OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            if (sender is not TextBox { Tag: NoteBlock b } box || _page == null || b.Type == NoteLogic.Code) return;
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text) return;
            text = text.Replace("\r\n", "\n").TrimEnd('\n');
            // 한 줄 주소를 빈 줄에 붙이면 북마크
            if (!text.Contains('\n'))
            {
                if (b.Text == "" && b.Type == NoteLogic.Text && Regex.IsMatch(text.Trim(), @"^https?://\S+$"))
                {
                    e.CancelCommand();
                    Snapshot();
                    var u = text.Trim();
                    if (Regex.IsMatch(u, @"\.(png|jpe?g|gif|webp|bmp)(\?.*)?$", RegexOptions.IgnoreCase)) { b.Type = NoteLogic.Image; b.Url = u; }
                    else { b.Type = NoteLogic.Bookmark; b.Url = u; }
                    var nb = new NoteBlock { Level = b.Level };
                    _page.Blocks.Insert(_page.Blocks.IndexOf(b) + 1, nb);
                    MarkDirty(); Render(nb.Id, 0);
                }
                return;
            }
            // 여러 줄 → 마크다운으로 읽어서 블록 여러 개
            var blocks = NoteImport.ParseMarkdown(text);
            if (blocks.Count == 0) return;
            e.CancelCommand();
            Snapshot();
            if (box.SelectionLength > 0) box.SelectedText = "";
            var caret = box.CaretIndex;
            var before = box.Text[..caret]; var after = box.Text[caret..];
            var p = _page;
            var i = p.Blocks.IndexOf(b);
            foreach (var nb in blocks) nb.Level += b.Level;
            if (blocks[0].Type == NoteLogic.Text || before != "") { b.Text = before + (blocks[0].Type == NoteLogic.Text ? blocks[0].Text : ""); if (blocks[0].Type == NoteLogic.Text) blocks.RemoveAt(0); }
            else if (before == "" && b.Text == "") { p.Blocks.RemoveAt(i); i--; }
            else b.Text = before;
            p.Blocks.InsertRange(i + 1, blocks);
            var last = blocks.Count > 0 ? blocks[^1] : b;
            int focusAt;
            if (after != "")
            {
                if (_boxesTextual(last)) { focusAt = last.Text.Length; last.Text += after; }
                else { var tail = new NoteBlock { Text = after, Level = b.Level }; p.Blocks.Insert(p.Blocks.IndexOf(last) + 1, tail); last = tail; focusAt = 0; }
            }
            else focusAt = last.Text.Length;
            MarkDirty(); Render(last.Id, focusAt);
            Vm?.Toast($"블록 {blocks.Count + 1}개로 붙여 넣었어요", () => PageUndo());
        }
        static bool _boxesTextual(NoteBlock b) => NoteLogic.IsTextual(b.Type) && b.Type != NoteLogic.Code;

        // ═════════ 블록 다루기 ═════════
        private void InsertAfter(NoteBlock b, NoteBlock nb, bool slash = false)
        {
            var p = _page!;
            Snapshot();
            var i = p.Blocks.IndexOf(b);
            p.Blocks.Insert(i + NoteLogic.SubtreeCount(p.Blocks, i), nb);
            MarkDirty();
            if (slash) _openSlashFor = nb.Id;
            Render(nb.Id, nb.Text.Length);
        }

        private void InsertBelowWithSlash(NoteBlock b)
        {
            // 빈 글 줄이면 그 줄에서 바로 / 메뉴
            if (b.Type == NoteLogic.Text && b.Text == "" && _boxes.TryGetValue(b.Id, out var box))
            {
                box.Focus(); box.Text = "/"; box.CaretIndex = 1;
                return;
            }
            InsertAfter(b, new NoteBlock { Level = b.Level, Text = "/" }, slash: true);
        }

        private void DeleteBlock(NoteBlock b)
        {
            var p = _page!;
            var i = p.Blocks.IndexOf(b);
            if (i < 0) return;
            Snapshot();
            NoteLogic.RemoveBlock(p, i);
            MarkDirty();
            var j = Math.Min(i, p.Blocks.Count - 1);
            Render(j >= 0 ? p.Blocks[Math.Max(0, i - 1)].Id : null);
            Vm?.Toast("블록을 지웠어요", PageUndo);
        }

        private void DuplicateBlock(NoteBlock b)
        {
            var p = _page!;
            var i = p.Blocks.IndexOf(b);
            Snapshot();
            var n = NoteLogic.SubtreeCount(p.Blocks, i);
            var copy = p.Blocks.GetRange(i, n).Select(x => { var c = NoteLogic.Clone(x); c.Id = NoteLogic.NewId(); c.NotionId = ""; c.NotionHash = ""; c.NotionRowIds = new(); return c; }).ToList();
            p.Blocks.InsertRange(i + n, copy);
            MarkDirty(); Render(copy[0].Id);
        }

        private void MoveUpDown(NoteBlock b, int dir)
        {
            var p = _page!;
            var i = p.Blocks.IndexOf(b);
            var n = NoteLogic.SubtreeCount(p.Blocks, i);
            int to;
            if (dir < 0)
            {
                // 같은 단계의 앞 블록 앞으로
                int j = i - 1;
                while (j >= 0 && p.Blocks[j].Level > b.Level) j--;
                if (j < 0) return;
                to = j;
            }
            else
            {
                int j = i + n;
                if (j >= p.Blocks.Count) return;
                to = j + NoteLogic.SubtreeCount(p.Blocks, j);
            }
            Snapshot();
            var caret = _boxes.TryGetValue(b.Id, out var box) ? box.CaretIndex : -1;
            NoteLogic.MoveBlock(p.Blocks, i, to);
            MarkDirty(); Render(b.Id, caret);
        }

        private void TurnInto(NoteBlock b, string type)
        {
            if (b.Type == type) return;
            Snapshot();
            b.Type = type;
            if (type == NoteLogic.Callout && b.Emoji == "") b.Emoji = "💡";
            if (type == NoteLogic.Table) NoteLogic.EnsureTable(b);
            if (type == NoteLogic.Code) b.Text = Inline.Plain(b.Text);
            MarkDirty(); Render(b.Id, -1);
        }

        private void ToggleCollapse(NoteBlock b)
        {
            b.Collapsed = !b.Collapsed;
            MarkDirty();
            Render(b.Id, _boxes.TryGetValue(b.Id, out var box) ? box.CaretIndex : -1);
        }

        private void InsertFiles(string[] paths, int at, int level, NoteBlock? replace = null)
        {
            var p = _page!;
            Snapshot();
            var added = new List<NoteBlock>();
            foreach (var path in paths)
            {
                if (!File.Exists(path)) continue;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                var bytes = File.ReadAllBytes(path);
                if (ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp")
                    added.Add(new NoteBlock { Type = NoteLogic.Image, Level = level, Url = NoteImport.SaveFile(p.Id, Path.GetFileName(path), bytes) });
                else if (ext is ".md" or ".markdown" or ".txt")
                {
                    var bl = NoteImport.ParseMarkdown(File.ReadAllText(path));
                    foreach (var x in bl) x.Level += level;
                    added.AddRange(bl);
                }
                else added.Add(new NoteBlock { Type = NoteLogic.Bookmark, Level = level, Text = Path.GetFileName(path), Url = NoteImport.SaveFile(p.Id, Path.GetFileName(path), bytes) });
            }
            if (added.Count == 0) return;
            if (replace != null) { var ri = p.Blocks.IndexOf(replace); if (ri >= 0) { p.Blocks.RemoveAt(ri); if (at > ri) at--; } }
            p.Blocks.InsertRange(Math.Clamp(at, 0, p.Blocks.Count), added);
            MarkDirty(); Render();
            Vm?.Toast($"{added.Count}개 넣었어요", PageUndo);
        }

        private void InitDrop()
        {
            EditorScroll.AllowDrop = true;
            EditorScroll.DragOver += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("noteBlock")) { e.Effects = e.Data.GetDataPresent("noteBlock") ? DragDropEffects.Move : DragDropEffects.Copy; e.Handled = true; } };
            EditorScroll.Drop += (_, e) =>
            {
                if (_page == null || _page.IsDatabase) return;
                if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) InsertFiles(paths, _page.Blocks.Count, 0);
                else if (e.Data.GetData("noteBlock") is string id && _page.Blocks.FindIndex(x => x.Id == id) is int from and >= 0)
                {
                    Snapshot(); NoteLogic.MoveBlock(_page.Blocks, from, _page.Blocks.Count); MarkDirty(); Render(id);
                }
            };
        }

        // ── 블록 메뉴 (⋮⋮ 누르기) ──
        private ContextMenu BlockMenu(NoteBlock b, FrameworkElement target)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Left };
            MenuItem Add(ItemsControl parent, string header, string gesture, Action act)
            {
                var mi = new MenuItem { Header = header, InputGestureText = gesture };
                mi.Click += (_, _) => act();
                parent.Items.Add(mi);
                return mi;
            }
            var del = Add(m, "지우기", "Del", () => DeleteBlock(b));
            del.Foreground = Br("#D44C47");
            Add(m, "복제", "Ctrl+D", () => DuplicateBlock(b));
            m.Items.Add(new Separator());
            if (NoteLogic.IsTextual(b.Type) || b.Type == NoteLogic.Code)
            {
                var turn = new MenuItem { Header = "바꾸기" };
                foreach (var k in NoteLogic.Kinds.Where(k => k.Type is NoteLogic.Text or NoteLogic.H1 or NoteLogic.H2 or NoteLogic.H3 or NoteLogic.Todo or NoteLogic.Bullet or NoteLogic.Number or NoteLogic.Toggle or NoteLogic.Quote or NoteLogic.Callout or NoteLogic.Code))
                {
                    var mi = Add(turn, $"{k.Icon}   {k.Name}", "", () => TurnInto(b, k.Type));
                    mi.IsChecked = b.Type == k.Type;
                }
                m.Items.Add(turn);
                var color = new MenuItem { Header = "색" };
                color.Items.Add(new MenuItem { Header = "글자색", IsEnabled = false });
                foreach (var c in NoteLogic.ColorNames)
                {
                    var mi = Add(color, "      " + NoteLogic.ColorLabel(c), "", () => { b.Color = c; MarkDirty(); Render(b.Id); });
                    mi.Foreground = Br(NoteLogic.ColorOf(c).Fg); mi.IsChecked = b.Color == c;
                }
                color.Items.Add(new MenuItem { Header = "배경색", IsEnabled = false });
                foreach (var c in NoteLogic.ColorNames.Skip(1))
                {
                    var mi = Add(color, "      " + NoteLogic.ColorLabel(c) + " 배경", "", () => { b.Color = c + "_background"; MarkDirty(); Render(b.Id); });
                    mi.Background = Br(NoteLogic.ColorOf(c).Bg); mi.IsChecked = b.Color == c + "_background";
                }
                m.Items.Add(color);
            }
            if (b.Type == NoteLogic.Image)
            {
                Add(m, "다른 그림으로", "", () => PickImage(b));
                if (b.Url != "") Add(m, "원본 열기", "", () => OpenUrl(b.Url));
            }
            if (b.Type == NoteLogic.Toggle)
                Add(m, b.Collapsed ? "펼치기" : "접기", "Ctrl+Enter", () => ToggleCollapse(b));
            m.Items.Add(new Separator());
            Add(m, "위로", "Ctrl+Shift+↑", () => MoveUpDown(b, -1));
            Add(m, "아래로", "Ctrl+Shift+↓", () => MoveUpDown(b, 1));
            Add(m, "들여쓰기", "Tab", () => { Snapshot(); if (NoteLogic.Indent(_page!.Blocks, _page.Blocks.IndexOf(b), 1)) { MarkDirty(); Render(b.Id); } });
            Add(m, "내어쓰기", "Shift+Tab", () => { Snapshot(); if (NoteLogic.Indent(_page!.Blocks, _page.Blocks.IndexOf(b), -1)) { MarkDirty(); Render(b.Id); } });
            if (b.Type == NoteLogic.Text || NoteLogic.IsTextual(b.Type))
            {
                m.Items.Add(new Separator());
                Add(m, "글 복사", "", () => { try { Clipboard.SetText(Inline.Plain(b.Text)); } catch { } });
            }
            if (b.NotionId != "") m.Items.Add(new MenuItem { Header = b.NotionHash == NotionClient.Hash(b) ? "노션과 같음" : "노션으로 보낼 변경 있음", IsEnabled = false, FontSize = 11 });
            return m;
        }

        // ═════════ / 메뉴 ═════════
        private readonly Popup _slash = new() { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative };
        private readonly ListBox _slashList = new() { BorderThickness = new Thickness(0), Focusable = false, MaxHeight = 330, Width = 290 };
        private NoteBlock? _slashBlock;
        private int _slashAt;
        private bool _slashInit;

        private char _slashChar = '/';

        private void OpenSlash(NoteBlock b, TextBox box, int at, char ch = '/')
        {
            _slashChar = ch;
            if (!_slashInit)
            {
                _slashInit = true;
                ScrollViewer.SetHorizontalScrollBarVisibility(_slashList, ScrollBarVisibility.Disabled);
                _slash.Child = new Border
                {
                    Background = Brushes.White, CornerRadius = new CornerRadius(8), BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1),
                    Padding = new Thickness(4), Margin = new Thickness(6), Child = _slashList,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.18 },
                };
            }
            _slashBlock = b; _slashAt = at;
            _slash.PlacementTarget = box;
            try
            {
                var r = box.GetRectFromCharacterIndex(at);
                _slash.HorizontalOffset = Math.Max(0, r.X - 8); _slash.VerticalOffset = r.Bottom + 2;
            }
            catch { _slash.HorizontalOffset = 0; _slash.VerticalOffset = box.ActualHeight; }
            FillSlash("");
            _slash.IsOpen = true;
        }

        private void UpdateSlash(TextBox box)
        {
            var t = box.Text; var c = box.CaretIndex;
            if (_slashAt >= t.Length || t[_slashAt] != _slashChar || c <= _slashAt) { _slash.IsOpen = false; return; }
            var q = t.Substring(_slashAt + 1, c - _slashAt - 1);
            if (q.Contains('\n') || q.Length > 20) { _slash.IsOpen = false; return; }
            if (!FillSlash(q) && q.Length > 2) _slash.IsOpen = false;
        }

        private bool FillSlash(string q)
        {
            _slashList.Items.Clear();
            if (_slashChar == '@') return FillMention(q);
            foreach (var k in NoteLogic.Filter(q))
            {
                var icon = new Border
                {
                    Width = 38, Height = 38, CornerRadius = new CornerRadius(5), BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), Background = Brushes.White,
                    Child = new TextBlock { Text = k.Icon, FontFamily = EmojiFont, FontSize = k.Icon.Length > 2 ? 12 : 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink },
                    Margin = new Thickness(0, 0, 10, 0),
                };
                var item = new ListBoxItem
                {
                    Tag = k, Focusable = false, Padding = new Thickness(6, 4, 6, 4), Cursor = Cursors.Hand,
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = k.Name, FontSize = 14, Foreground = Ink }, new TextBlock { Text = k.Hint, FontSize = 11.5, Foreground = Gray } } } },
                    },
                };
                item.PreviewMouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (_slashBlock != null && _boxes.TryGetValue(_slashBlock.Id, out var bx)) ApplyKind(_slashBlock, bx, k);
                };
                _slashList.Items.Add(item);
            }
            if (_slashList.Items.Count > 0) _slashList.SelectedIndex = 0;
            return _slashList.Items.Count > 0;
        }

        // ── @ 언급: 페이지 · 오늘 날짜 ──
        private bool FillMention(string q)
        {
            var vm = Vm!;
            ListBoxItem Item(object tag, string icon, string name, string hint)
            {
                var item = new ListBoxItem
                {
                    Tag = tag, Focusable = false, Padding = new Thickness(8, 5, 8, 5), Cursor = Cursors.Hand,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children =
                    {
                        new TextBlock { Text = icon, FontFamily = EmojiFont, FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Center },
                        new StackPanel { Children = { new TextBlock { Text = name, FontSize = 14, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230 }, new TextBlock { Text = hint, FontSize = 11, Foreground = Gray, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230 } } },
                    } },
                };
                item.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; if (_slashBlock != null && _boxes.TryGetValue(_slashBlock.Id, out var bx)) ApplyMention(_slashBlock, bx, tag); };
                _slashList.Items.Add(item);
                return item;
            }
            var qq = q.Trim();
            foreach (var x in vm.Data.Pages.Where(x => !x.Trashed && x.Id != _page?.Id && (qq == "" || NoteLogic.TitleOf(x).Contains(qq, StringComparison.OrdinalIgnoreCase)))
                         .OrderByDescending(x => qq != "" && NoteLogic.TitleOf(x).StartsWith(qq, StringComparison.OrdinalIgnoreCase)).ThenByDescending(x => x.UpdatedAt).Take(8))
            {
                var path = string.Join(" / ", NoteLogic.PathOf(vm.Data, x).SkipLast(1).Select(NoteLogic.TitleOf));
                Item(x, NoteLogic.IconOf(x), NoteLogic.TitleOf(x), path == "" ? "페이지 언급" : path);
            }
            if (qq == "" || "오늘 today 날짜".Contains(qq)) Item("date:" + DateTime.Today.ToString("yyyy-MM-dd"), "📅", "오늘 " + DateTime.Today.ToString("M월 d일 (ddd)"), "날짜 넣기");
            if (qq == "" || "내일 tomorrow".Contains(qq)) Item("date:" + DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), "📅", "내일 " + DateTime.Today.AddDays(1).ToString("M월 d일 (ddd)"), "날짜 넣기");
            if (qq != "") Item("new:" + qq, "＋", $"'{qq}' 새 페이지 만들어 언급", "이 페이지 안에");
            if (_slashList.Items.Count > 0) _slashList.SelectedIndex = 0;
            return _slashList.Items.Count > 0;
        }

        private void ApplyMention(NoteBlock b, TextBox box, object tag)
        {
            _slash.IsOpen = false;
            var vm = Vm!;
            var t = box.Text; var c = Math.Max(box.CaretIndex, _slashAt + 1);
            if (_slashAt >= t.Length || t[_slashAt] != '@') return;
            string insert;
            switch (tag)
            {
                case NotePage pg: insert = $"[{NoteLogic.TitleOf(pg).Replace("]", ")")}](page:{pg.Id})"; break;
                case string sd when sd.StartsWith("date:"):
                    insert = DateTime.Parse(sd[5..]).ToString("yyyy년 M월 d일 (ddd)", System.Globalization.CultureInfo.GetCultureInfo("ko-KR")); break;
                case string sn when sn.StartsWith("new:") && _page != null:
                {
                    var np = vm.NewChild(_page, false);
                    np.Title = sn[4..];
                    _page.Blocks.RemoveAll(x => x.Type == NoteLogic.PageLink && x.PageId == np.Id);   // 본문에 하위 페이지 줄은 안 만듦 (언급만)
                    insert = $"[{np.Title.Replace("]", ")")}](page:{np.Id})";
                    vm.Refresh();
                    break;
                }
                default: return;
            }
            Snapshot();
            var nt = t.Remove(_slashAt, Math.Min(c, t.Length) - _slashAt).Insert(_slashAt, insert + " ");
            box.Text = nt;
            box.CaretIndex = _slashAt + insert.Length + 1;
            b.Text = nt;
            MarkDirty();
        }

        private void MoveSlash(int d)
        {
            if (_slashList.Items.Count == 0) return;
            _slashList.SelectedIndex = (_slashList.SelectedIndex + d + _slashList.Items.Count) % _slashList.Items.Count;
            _slashList.ScrollIntoView(_slashList.SelectedItem);
        }

        private void ApplyKind(NoteBlock b, TextBox box, NoteLogic.BlockKind k)
        {
            _slash.IsOpen = false;
            var p = _page!;
            var vm = Vm!;
            // "/검색어" 지우기
            var t = box.Text; var c = Math.Max(box.CaretIndex, _slashAt + 1);
            if (_slashAt < t.Length && t[_slashAt] == '/') t = t.Remove(_slashAt, Math.Min(c, t.Length) - _slashAt);
            _suppress = true; box.Text = t; _suppress = false;
            b.Text = t;
            Snapshot();
            var i = p.Blocks.IndexOf(b);
            var target = b;
            bool emptyLine = b.Text.Trim() == "";
            if (!emptyLine)
            {
                target = new NoteBlock { Level = b.Level };
                p.Blocks.Insert(i + NoteLogic.SubtreeCount(p.Blocks, i), target);
            }
            switch (k.Type)
            {
                case "page":
                case "database":
                {
                    var child = vm.NewChild(p, k.Type == "database");
                    p.Blocks.RemoveAll(x => x.Type == NoteLogic.PageLink && x.PageId == child.Id && x != target);
                    target.Type = NoteLogic.PageLink; target.PageId = child.Id; target.Text = "";
                    MarkDirty(); Flush();
                    if (k.Type == "page") { vm.Open(child.Id); vm.FocusTitle?.Invoke(); }
                    else { vm.Refresh(); Render(); }
                    return;
                }
                case NoteLogic.Image:
                    target.Type = NoteLogic.Image; target.Text = "";
                    MarkDirty(); Render();
                    PickImage(target);
                    return;
                case NoteLogic.Toc:
                case NoteLogic.Divider:
                {
                    target.Type = k.Type; target.Text = "";
                    var nb = new NoteBlock { Level = target.Level };
                    p.Blocks.Insert(p.Blocks.IndexOf(target) + 1, nb);
                    MarkDirty(); Render(nb.Id, 0);
                    return;
                }
                case NoteLogic.Table:
                    target.Type = NoteLogic.Table; target.Text = ""; target.Rows.Clear(); NoteLogic.EnsureTable(target);
                    _focusCell = (target.Id, 0, 0);
                    MarkDirty(); Render();
                    return;
                case NoteLogic.Bookmark:
                    target.Type = NoteLogic.Bookmark; target.Text = ""; target.Url = "";
                    MarkDirty(); Render();
                    Dispatcher.BeginInvoke(() => { if (_boxes.TryGetValue(target.Id + ":url", out var ub)) ub.Focus(); }, DispatcherPriority.Input);
                    return;
                default:
                    target.Type = k.Type;
                    if (k.Type == NoteLogic.Callout && target.Emoji == "") target.Emoji = "💡";
                    MarkDirty(); Render(target.Id, -1);
                    return;
            }
        }

        // ═════════ 특별한 블록 ═════════
        internal static BitmapImage? LoadImage(string url, int width = 1400)
        {
            try
            {
                var path = NoteImport.Resolve(url);
                var bi = new BitmapImage();
                bi.BeginInit();
                if (File.Exists(path)) { bi.UriSource = new Uri(Path.GetFullPath(path)); bi.CacheOption = BitmapCacheOption.OnLoad; }
                else if (Uri.TryCreate(path, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http")) bi.UriSource = u;
                else return null;
                bi.DecodePixelWidth = width;
                bi.EndInit();
                return bi;
            }
            catch { return null; }
        }

        private void PickImage(NoteBlock b)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "그림|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|모든 파일|*.*", Title = "그림 고르기" };
            if (dlg.ShowDialog() != true || _page == null) return;
            Snapshot();
            b.Url = NoteImport.SaveFile(_page.Id, Path.GetFileName(dlg.FileName), File.ReadAllBytes(dlg.FileName));
            b.Type = NoteLogic.Image;
            MarkDirty(); Render();
        }

        private FrameworkElement ImageBlock(NotePage p, NoteBlock b)
        {
            if (b.Url == "")
            {
                var pick = new Button { Content = "🖼  그림 파일 고르기", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand };
                pick.Click += (_, _) => PickImage(b);
                var url = new TextBox { Width = 320, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "그림 주소를 붙여 넣고 Enter" };
                _boxes[b.Id + ":url"] = url;
                url.KeyDown += (_, e) => { if (e.Key == Key.Enter && url.Text.Trim() != "") { b.Url = url.Text.Trim(); MarkDirty(); Render(); } };
                return new Border
                {
                    Background = Br("#F1F1EF"), CornerRadius = new CornerRadius(4), Padding = new Thickness(14), Margin = new Thickness(0, 4, 0, 4),
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { pick, new TextBlock { Text = "또는 주소", Foreground = Gray, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, url } },
                };
            }
            var st = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
            var src = LoadImage(b.Url);
            if (src == null)
                st.Children.Add(new TextBlock { Text = $"🖼 그림을 열 수 없어요: {b.Url}", Foreground = Gray, TextWrapping = TextWrapping.Wrap });
            else
            {
                var img = new Image { Source = src, Stretch = Stretch.Uniform, MaxHeight = 560, HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, ToolTip = "두 번 누르면 원본 열기" };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) OpenUrl(b.Url); };
                st.Children.Add(img);
            }
            var cap = new TextBox { Text = b.Text, FontSize = 13, Foreground = Gray, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap, Tag = b };
            cap.FocusVisualStyle = null;
            var capHint = new TextBlock { Text = "설명 쓰기…", FontSize = 13, Foreground = Faint, IsHitTestVisible = false, Margin = new Thickness(2, 4, 0, 0), Visibility = b.Text == "" ? Visibility.Visible : Visibility.Collapsed };
            capHint.Opacity = 0;
            st.MouseEnter += (_, _) => capHint.Opacity = 1; st.MouseLeave += (_, _) => capHint.Opacity = 0;
            cap.TextChanged += (_, _) => { b.Text = cap.Text; capHint.Visibility = b.Text == "" ? Visibility.Visible : Visibility.Collapsed; MarkDirty(); };
            st.Children.Add(new Grid { Children = { capHint, cap } });
            return st;
        }

        private FrameworkElement CodeBlock(NoteBlock b)
        {
            var box = new TextBox
            {
                Text = b.Text, FontFamily = Mono, FontSize = 13.5, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
                BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ink, Tag = b, CaretBrush = Ink,
            };
            box.FocusVisualStyle = null;
            SpellCheck.SetIsEnabled(box, false);
            _boxes[b.Id] = box;
            box.TextChanged += (_, e) => OnBlockText(b, box, e);
            box.PreviewKeyDown += (_, e) => OnBlockKey(b, box, e);
            var lang = new TextBox { Text = b.Lang, FontSize = 11.5, Foreground = Gray, BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinWidth = 60, ToolTip = "언어 (예: python, c#, json)" };
            lang.FocusVisualStyle = null;
            lang.TextChanged += (_, _) => { b.Lang = lang.Text.Trim(); MarkDirty(); };
            var langHint = new TextBlock { Text = "언어", FontSize = 11.5, Foreground = Faint, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 0), Visibility = b.Lang == "" ? Visibility.Visible : Visibility.Collapsed };
            lang.TextChanged += (_, _) => langHint.Visibility = lang.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            var copy = SmallTextButton("복사");
            copy.Click += (_, _) => { try { Clipboard.SetText(b.Text); Vm?.Toast("코드를 복사했어요"); } catch { } };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(copy, Dock.Right);
            top.Children.Add(copy);
            top.Children.Add(new Grid { Children = { langHint, lang }, HorizontalAlignment = HorizontalAlignment.Left });
            return new Border
            {
                Background = Br("#F7F6F3"), CornerRadius = new CornerRadius(4), Padding = new Thickness(18, 8, 14, 16), Margin = new Thickness(0, 4, 0, 4),
                Child = new StackPanel { Children = { top, box } },
            };
        }

        private FrameworkElement BookmarkBlock(NoteBlock b)
        {
            if (b.Url == "")
            {
                var url = new TextBox { Padding = new Thickness(8, 6, 8, 6), FontSize = 14, Background = Br("#F7F6F3"), BorderThickness = new Thickness(0) };
                _boxes[b.Id + ":url"] = url;
                var hint = new TextBlock { Text = "웹 주소를 붙여 넣고 Enter", Foreground = Faint, Margin = new Thickness(10, 6, 0, 0), IsHitTestVisible = false };
                url.TextChanged += (_, _) => hint.Visibility = url.Text == "" ? Visibility.Visible : Visibility.Collapsed;
                url.KeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter || url.Text.Trim() == "") return;
                    b.Url = url.Text.Trim();
                    MarkDirty();
                    InsertAfter(b, new NoteBlock { Level = b.Level });
                };
                return new Grid { Margin = new Thickness(0, 4, 0, 4), Children = { url, hint } };
            }
            string host = b.Url;
            try { host = new Uri(NoteImport.Resolve(b.Url)).Host; } catch { }
            if (host == "") host = Path.GetFileName(b.Url);
            var card = new Border
            {
                BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 10, 14, 10), Cursor = Cursors.Hand, Background = Brushes.White,
                Margin = new Thickness(0, 4, 0, 4), ToolTip = b.Url,
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = b.Text != "" ? Inline.Plain(b.Text) : host, FontSize = 14, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = "🔗 " + b.Url, FontSize = 12, Foreground = Gray, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            card.MouseEnter += (_, _) => card.Background = Br("#F7F6F3");
            card.MouseLeave += (_, _) => card.Background = Brushes.White;
            card.MouseLeftButtonUp += (_, _) => OpenUrl(b.Url);
            card.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                var m = new ContextMenu { PlacementTarget = card };
                var edit = new MenuItem { Header = "주소 바꾸기" };
                edit.Click += (_, _) => { if (Ask.Text(Window.GetWindow(this), "북마크", "주소", b.Url) is { Length: > 0 } u) { b.Url = u; MarkDirty(); Render(); } };
                var cap = new MenuItem { Header = "제목 바꾸기" };
                cap.Click += (_, _) => { if (Ask.Text(Window.GetWindow(this), "북마크", "제목 (비우면 주소)", b.Text) is { } t) { b.Text = t; MarkDirty(); Render(); } };
                var copy = new MenuItem { Header = "주소 복사" };
                copy.Click += (_, _) => { try { Clipboard.SetText(b.Url); } catch { } };
                var del = new MenuItem { Header = "지우기", Foreground = Br("#D44C47") };
                del.Click += (_, _) => DeleteBlock(b);
                m.Items.Add(edit); m.Items.Add(cap); m.Items.Add(copy); m.Items.Add(del);
                m.IsOpen = true;
            };
            return card;
        }

        private FrameworkElement PageLinkBlock(NoteBlock b)
        {
            var vm = Vm!;
            var target = NoteLogic.Find(vm.Data, b.PageId);
            if (target == null)
                return new TextBlock { Text = "📄 (없는 페이지 — ⋮⋮ 메뉴에서 지우세요)", Foreground = Faint, Margin = new Thickness(2, 4, 0, 4) };
            if (target.IsDatabase && !target.Trashed) return BuildDatabase(target, inline: true);
            var text = new TextBlock { FontSize = 15.5, Foreground = target.Trashed ? Faint : Ink, VerticalAlignment = VerticalAlignment.Center };
            text.Inlines.Add(new Run(NoteLogic.IconOf(target) + "  ") { FontFamily = EmojiFont });
            text.Inlines.Add(new Run(NoteLogic.TitleOf(target) + (target.Trashed ? " (휴지통)" : "")) { TextDecorations = TextDecorations.Underline, FontWeight = FontWeights.SemiBold });
            var btn = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Padding = new Thickness(2, 3, 2, 3), Focusable = false };
            btn.Template = HoverTemplate("#F1F1EF", 4, HorizontalAlignment.Left);
            btn.Click += (_, _) => { Flush(); if (target.Trashed) vm.ShowTrash = true; else vm.Open(target.Id); };
            return btn;
        }

        // ── 표 ──
        private FrameworkElement TableBlock(NoteBlock b)
        {
            NoteLogic.EnsureTable(b, 1, 1);
            int rows = b.Rows.Count, cols = b.Rows[0].Count;
            var grid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
            for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 90 });
            for (int r = 0; r < rows; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int c = 0; c < cols; c++)
                {
                    int rr = r, cc = c;
                    bool head = b.HeaderRow && r == 0;
                    var box = new TextBox
                    {
                        Text = b.Rows[r][c], BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(8, 6, 8, 6),
                        TextWrapping = TextWrapping.Wrap, FontSize = 14, FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Ink, FontFamily = BodyFont,
                    };
                    box.FocusVisualStyle = null;
                    SpellCheck.SetIsEnabled(box, false);
                    _cells[(b.Id, r, c)] = box;
                    box.TextChanged += (_, _) => { if (rr < b.Rows.Count && cc < b.Rows[rr].Count) { b.Rows[rr][cc] = box.Text; MarkDirty(); } };
                    box.PreviewKeyDown += (_, e) => TableKey(b, rr, cc, box, e);
                    box.ContextMenu = TableMenu(b, rr, cc);
                    var cell = new Border
                    {
                        BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(c == 0 ? 1 : 0, r == 0 ? 1 : 0, 1, 1),
                        Background = head ? Br("#F7F6F3") : Brushes.White, Child = box,
                    };
                    Grid.SetRow(cell, r); Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }
            var addRow = SmallTextButton("＋ 줄");
            addRow.Click += (_, _) => { Snapshot(); b.Rows.Add(Enumerable.Repeat("", cols).ToList()); _focusCell = (b.Id, b.Rows.Count - 1, 0); MarkDirty(); Render(); };
            var addCol = SmallTextButton("＋ 칸");
            addCol.Click += (_, _) => { Snapshot(); foreach (var row in b.Rows) row.Add(""); _focusCell = (b.Id, 0, cols); MarkDirty(); Render(); };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0, Children = { addRow, addCol } };
            var st = new StackPanel { Children = { grid, tools } };
            st.MouseEnter += (_, _) => tools.Opacity = 1; st.MouseLeave += (_, _) => tools.Opacity = 0;
            return st;
        }

        private void TableKey(NoteBlock b, int r, int c, TextBox box, KeyEventArgs e)
        {
            int rows = b.Rows.Count, cols = b.Rows[0].Count;
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            (int, int)? to = null;
            if (e.Key == Key.Tab) to = shift ? (c > 0 ? (r, c - 1) : r > 0 ? (r - 1, cols - 1) : null) : (c < cols - 1 ? (r, c + 1) : r < rows - 1 ? (r + 1, 0) : null);
            else if (e.Key == Key.Enter && !shift)
            {
                if (r == rows - 1) { Snapshot(); b.Rows.Add(Enumerable.Repeat("", cols).ToList()); _focusCell = (b.Id, r + 1, c); MarkDirty(); Render(); e.Handled = true; return; }
                to = (r + 1, c);
            }
            else if (e.Key == Key.Enter && shift) { var ci = box.CaretIndex; box.SelectedText = "\n"; box.CaretIndex = ci + 1; box.SelectionLength = 0; e.Handled = true; return; }
            else if (e.Key == Key.Up && box.GetLineIndexFromCharacterIndex(box.CaretIndex) <= 0) to = r > 0 ? (r - 1, c) : null;
            else if (e.Key == Key.Down && box.GetLineIndexFromCharacterIndex(box.CaretIndex) >= box.LineCount - 1) to = r < rows - 1 ? (r + 1, c) : null;
            else if (e.Key == Key.Escape) { Keyboard.ClearFocus(); e.Handled = true; return; }
            if (to is { } t && _cells.TryGetValue((b.Id, t.Item1, t.Item2), out var nx)) { nx.Focus(); nx.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Tab) e.Handled = true;
        }

        private ContextMenu TableMenu(NoteBlock b, int r, int c)
        {
            var m = new ContextMenu();
            void Add(string h, Action a) { var mi = new MenuItem { Header = h }; mi.Click += (_, _) => { Snapshot(); a(); MarkDirty(); Render(); }; m.Items.Add(mi); }
            Add("위에 줄 넣기", () => { b.Rows.Insert(r, Enumerable.Repeat("", b.Rows[0].Count).ToList()); _focusCell = (b.Id, r, c); });
            Add("아래에 줄 넣기", () => { b.Rows.Insert(r + 1, Enumerable.Repeat("", b.Rows[0].Count).ToList()); _focusCell = (b.Id, r + 1, c); });
            Add("왼쪽에 칸 넣기", () => { foreach (var row in b.Rows) row.Insert(c, ""); _focusCell = (b.Id, r, c); });
            Add("오른쪽에 칸 넣기", () => { foreach (var row in b.Rows) row.Insert(c + 1, ""); _focusCell = (b.Id, r, c + 1); });
            m.Items.Add(new Separator());
            Add("이 줄 지우기", () => { if (b.Rows.Count > 1) b.Rows.RemoveAt(r); });
            Add("이 칸 지우기", () => { if (b.Rows[0].Count > 1) foreach (var row in b.Rows) row.RemoveAt(c); });
            m.Items.Add(new Separator());
            Add(b.HeaderRow ? "첫 줄 머리글 끄기" : "첫 줄 머리글 켜기", () => b.HeaderRow = !b.HeaderRow);
            var del = new MenuItem { Header = "표 지우기", Foreground = Br("#D44C47") };
            del.Click += (_, _) => DeleteBlock(b);
            m.Items.Add(del);
            return m;
        }

        // ═════════ 이모지 고르기 ═════════
        private static readonly string[] Emojis =
        {
            "📄","📝","📒","📓","📔","📕","📗","📘","📙","📚","🗂","🗃","📁","📌","📍","📎","✏️","🖊","🗒","📅","📆","🗓","⏰","✅","☑️","⭐","🌟","✨","💡","🔥",
            "❤️","🧡","💛","💚","💙","💜","🤍","💕","💍","👰","🤵","💒","🏠","🏡","🛋","🛏","🍳","🍽","☕","🍰","🍎","🥗","🛒","🎁","🎉","🎈","🎂","🎄","🌸","🌷",
            "🌿","🍀","🌳","🌙","☀️","⛅","🌧","❄️","🌊","✈️","🚗","🚌","🚲","🧳","🗺","🏖","⛰","🏕","🎒","📷","🎬","🎵","🎮","📺","💻","📱","⌚","💰","💳","🏦",
            "📈","📊","🧾","💸","🪙","🏥","💊","🩺","🐶","🐱","🐰","🐻","🐼","🦊","🐣","🐟","🌈","👶","👪","🙌","👍","👀","🧠","💪","🎯","🏆","🔔","🔑","🧹","🧺",
        };

        private void EmojiPicker(FrameworkElement target, Action<string> pick)
        {
            var pop = new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            var wrap = new WrapPanel { Width = 372 };
            foreach (var e in Emojis)
            {
                var btn = new Button { Content = new TextBlock { Text = e, FontFamily = EmojiFont, FontSize = 20 }, Width = 36, Height = 36, Cursor = Cursors.Hand };
                btn.Template = HoverTemplate("#EFEFED", 4);
                btn.Click += (_, _) => { pop.IsOpen = false; pick(e); };
                wrap.Children.Add(btn);
            }
            var own = new TextBox { Width = 120, Padding = new Thickness(4, 3, 4, 3), ToolTip = "아무 글자·이모지 (Win+. 로 이모지 창)" };
            own.KeyDown += (_, e) => { if (e.Key == Key.Enter && own.Text.Trim() != "") { pop.IsOpen = false; pick(own.Text.Trim()); } };
            var rnd = SmallTextButton("무작위");
            rnd.Click += (_, _) => { pop.IsOpen = false; pick(Emojis[new Random().Next(Emojis.Length)]); };
            var rm = SmallTextButton("없애기");
            rm.Click += (_, _) => { pop.IsOpen = false; pick(""); };
            pop.Child = new Border
            {
                Background = Brushes.White, CornerRadius = new CornerRadius(8), BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(6),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.18 },
                Child = new StackPanel
                {
                    Children =
                    {
                        new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { own, rnd, rm } },
                        new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = wrap },
                    },
                },
            };
            pop.IsOpen = true;
        }
    }
}
