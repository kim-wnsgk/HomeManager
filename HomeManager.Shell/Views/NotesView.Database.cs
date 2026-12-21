using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HomeManager.Notes;
using Inline = HomeManager.Notes.Inline;
using Calendar = System.Windows.Controls.Calendar;

namespace HomeManager.Shell.Views
{
    /// <summary>데이터베이스: 보기(표·보드·달력·목록) · 거르기 · 정렬 · 속성 관리 · 칸 편집</summary>
    public partial class NotesView
    {
        private static readonly Dictionary<string, string> _curView = new();      // 데이터베이스 Id → 보기 Id
        private static readonly Dictionary<string, DateTime> _calMonth = new();   // 데이터베이스 Id → 달력 달
        private static readonly Dictionary<string, DateTime> _tlStart = new();    // 데이터베이스 Id → 타임라인 첫날

        private NoteView CurrentView(NotePage db)
        {
            if (db.Views.Count == 0) db.Views.Add(new NoteView { Name = "표", Kind = NoteLogic.VTable });
            return _curView.TryGetValue(db.Id, out var id) && db.Views.FirstOrDefault(v => v.Id == id) is { } v ? v : db.Views[0];
        }

        private static string ViewIcon(string kind) => kind switch { NoteLogic.VBoard => "", NoteLogic.VCalendar => "", NoteLogic.VList => "", _ => "" };
        private static string ViewName(string kind) => kind switch { NoteLogic.VBoard => "보드", NoteLogic.VCalendar => "달력", NoteLogic.VList => "목록", NoteLogic.VGallery => "갤러리", NoteLogic.VTimeline => "타임라인", _ => "표" };

        private FrameworkElement BuildDatabase(NotePage db, bool inline)
        {
            var vm = Vm!;
            var root = new StackPanel { Margin = new Thickness(0, inline ? 10 : 14, 0, inline ? 10 : 0) };
            var body = new ContentControl();
            void Redraw() { _calcCells.RemoveAll(c => c.Db == db); body.Content = DbBody(db, CurrentView(db), Redraw); }

            if (inline)
            {
                // 본문 안 데이터베이스: 제목 (누르면 열기)
                var t = new TextBlock { FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Ink, Cursor = Cursors.Hand, Margin = new Thickness(2, 0, 0, 6) };
                t.Inlines.Add(new System.Windows.Documents.Run(NoteLogic.IconOf(db) + " ") { FontFamily = EmojiFont });
                t.Inlines.Add(new System.Windows.Documents.Run(NoteLogic.TitleOf(db)));
                t.ToolTip = "전체 화면으로 열기";
                t.MouseLeftButtonUp += (_, _) => { Flush(); vm.Open(db.Id); };
                root.Children.Add(t);
            }

            // ── 보기 탭 + 도구 ──
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(tools, Dock.Right);
            bar.Children.Add(tools);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            bar.Children.Add(tabs);

            void BuildTabs()
            {
                tabs.Children.Clear();
                var cur = CurrentView(db);
                foreach (var v in db.Views)
                {
                    var on = v == cur;
                    var tb = new Button
                    {
                        Cursor = Cursors.Hand, Padding = new Thickness(8, 5, 8, 5), Focusable = false,
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Children =
                            {
                                new TextBlock { Text = ViewIcon(v.Kind), FontFamily = IconFont, FontSize = 12, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = on ? Ink : Gray },
                                new TextBlock { Text = v.Name, FontSize = 13.5, Foreground = on ? Ink : Gray, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal },
                            },
                        },
                    };
                    System.Windows.Automation.AutomationProperties.SetName(tb, v.Name);
                    tb.Template = HoverTemplate("#EFEFED", 4);
                    var underline = new Border { Height = 2, Background = on ? Ink : Brushes.Transparent, Margin = new Thickness(4, 0, 4, 0) };
                    tb.Click += (_, _) => { _curView[db.Id] = v.Id; BuildTabs(); BuildTools(); Redraw(); };
                    tb.MouseRightButtonUp += (_, e) => { e.Handled = true; ViewMenu(db, v, tb, () => { BuildTabs(); BuildTools(); Redraw(); }).IsOpen = true; };
                    tb.ToolTip = "오른쪽 클릭: 이름·종류 바꾸기, 지우기";
                    tabs.Children.Add(new StackPanel { Children = { tb, underline } });
                }
                var add = new Button { Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 11, Foreground = Gray }, Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.Hand, ToolTip = "보기 추가", Focusable = false, VerticalAlignment = VerticalAlignment.Top };
                add.Template = HoverTemplate("#EFEFED", 4);
                System.Windows.Automation.AutomationProperties.SetName(add, "보기 추가");
                add.Click += (_, _) =>
                {
                    var m = new ContextMenu { PlacementTarget = add, Placement = PlacementMode.Bottom };
                    foreach (var k in new[] { NoteLogic.VTable, NoteLogic.VBoard, NoteLogic.VCalendar, NoteLogic.VTimeline, NoteLogic.VList, NoteLogic.VGallery })
                    {
                        var mi = new MenuItem { Header = ViewName(k), Icon = new TextBlock { Text = ViewIcon(k), FontFamily = IconFont } };
                        mi.Click += (_, _) =>
                        {
                            var nv = new NoteView { Name = ViewName(k), Kind = k };
                            if (k == NoteLogic.VBoard) nv.GroupBy = db.Props.FirstOrDefault(p => p.Type is NoteLogic.PSelect or NoteLogic.PMulti or NoteLogic.PCheck)?.Id ?? "";
                            if (k is NoteLogic.VCalendar or NoteLogic.VTimeline)
                            {
                                var dp = db.Props.FirstOrDefault(p => p.Type == NoteLogic.PDate);
                                if (dp == null) { dp = new NoteProp { Name = "날짜", Type = NoteLogic.PDate }; db.Props.Add(dp); }
                                nv.DateProp = dp.Id;
                            }
                            if (k == NoteLogic.VBoard && nv.GroupBy == "")
                            {
                                var sp = new NoteProp { Name = "상태", Type = NoteLogic.PSelect, Options = { "할 일", "하는 중", "다 함" } };
                                db.Props.Add(sp); nv.GroupBy = sp.Id;
                            }
                            db.Views.Add(nv); _curView[db.Id] = nv.Id;
                            MarkDirty(db); BuildTabs(); BuildTools(); Redraw();
                        };
                        m.Items.Add(mi);
                    }
                    m.IsOpen = true;
                };
                tabs.Children.Add(add);
            }

            void BuildTools()
            {
                tools.Children.Clear();
                var v = CurrentView(db);
                Button Tool(string glyph, string text, bool active)
                {
                    var b = new Button
                    {
                        Cursor = Cursors.Hand, Padding = new Thickness(8, 5, 8, 5), Focusable = false, Margin = new Thickness(2, 0, 0, 0),
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Children =
                            {
                                new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = active ? Br("#2383E2") : Gray },
                                new TextBlock { Text = text, FontSize = 13, Foreground = active ? Br("#2383E2") : Gray },
                            },
                        },
                    };
                    b.Template = HoverTemplate("#EFEFED", 4);
                    tools.Children.Add(b);
                    return b;
                }
                var fText = v.FilterProp == "" ? "거르기" : $"{PropName(db, v.FilterProp)} {v.FilterOp}{(v.FilterOp is "비어 있음" or "안 비어 있음" ? "" : " " + v.FilterValue)}";
                var f = Tool("", fText.Length > 22 ? fText[..22] + "…" : fText, v.FilterProp != "");
                f.Click += (_, _) => FilterPopup(db, v, f, () => { BuildTools(); Redraw(); });
                var sText = v.SortProp == "" ? "정렬" : $"{PropName(db, v.SortProp)} {(v.SortDesc ? "↓" : "↑")}";
                var s = Tool("", sText, v.SortProp != "");
                s.Click += (_, _) => SortMenu(db, v, s, () => { BuildTools(); Redraw(); }).IsOpen = true;
                if (v.Kind == NoteLogic.VBoard)
                {
                    var g = Tool("", "묶기: " + (NoteLogic.GroupProp(db, v)?.Name ?? "없음"), false);
                    g.Click += (_, _) => PropPickMenu(db, g, p => p.Type is NoteLogic.PSelect or NoteLogic.PMulti or NoteLogic.PCheck, v.GroupBy, id => { v.GroupBy = id; MarkDirty(db); BuildTools(); Redraw(); }).IsOpen = true;
                }
                if (v.Kind == NoteLogic.VCalendar)
                {
                    var g = Tool("", "날짜: " + (NoteLogic.DateProp(db, v)?.Name ?? "없음"), false);
                    g.Click += (_, _) => PropPickMenu(db, g, p => p.Type == NoteLogic.PDate, v.DateProp, id => { v.DateProp = id; MarkDirty(db); BuildTools(); Redraw(); }).IsOpen = true;
                }
                var pr = Tool("", "속성", false);
                pr.Click += (_, _) => PropsPopup(db, v, pr, () => { BuildTools(); Redraw(); });
                var add = new Button
                {
                    Content = new TextBlock { Text = "새로 만들기", Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold },
                    Padding = new Thickness(10, 5, 10, 5), Cursor = Cursors.Hand, Margin = new Thickness(6, 0, 0, 0), Focusable = false, Background = Br("#2383E2"),
                };
                add.Template = RoundTemplate("#2383E2", "#0077D4");
                add.Click += (_, _) =>
                {
                    var row = NoteLogic.AddRow(vm.Data, db, v);
                    if (v.Kind is NoteLogic.VCalendar or NoteLogic.VTimeline && NoteLogic.DateProp(db, v) is { } dp) NoteLogic.SetValue(row, dp.Id, DateTime.Today.ToString("yyyy-MM-dd"));
                    MarkDirty(db); Flush();
                    vm.Open(row.Id); vm.FocusTitle?.Invoke();
                };
                tools.Children.Add(add);
            }

            BuildTabs(); BuildTools();
            root.Children.Add(bar);
            root.Children.Add(new Border { Height = 1, Background = Br("#EDEDEC"), Margin = new Thickness(0, 0, 0, 0) });
            Redraw();
            root.Children.Add(body);
            return root;
        }

        private static ControlTemplate RoundTemplate(string bg, string hover)
        {
            var t = HoverTemplate(hover, 5);
            t.VisualTree.SetValue(Border.BackgroundProperty, Br(bg));   // 새로 만든 틀이라 아직 봉인 전
            return t;
        }

        private static string PropName(NotePage db, string id) => id == "title" ? "이름" : db.Props.FirstOrDefault(p => p.Id == id)?.Name ?? "?";

        private ContextMenu ViewMenu(NotePage db, NoteView v, FrameworkElement target, Action changed)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            var rename = new MenuItem { Header = "이름 바꾸기" };
            rename.Click += (_, _) => { if (Ask.Text(Window.GetWindow(this), "보기 이름", "이름", v.Name) is { Length: > 0 } n) { v.Name = n; MarkDirty(db); changed(); } };
            m.Items.Add(rename);
            var kind = new MenuItem { Header = "보기 종류" };
            foreach (var k in new[] { NoteLogic.VTable, NoteLogic.VBoard, NoteLogic.VCalendar, NoteLogic.VTimeline, NoteLogic.VList, NoteLogic.VGallery })
            {
                var mi = new MenuItem { Header = ViewName(k), IsChecked = v.Kind == k };
                mi.Click += (_, _) => { v.Kind = k; MarkDirty(db); changed(); };
                kind.Items.Add(mi);
            }
            m.Items.Add(kind);
            var dup = new MenuItem { Header = "복제" };
            dup.Click += (_, _) => { var c = NoteLogic.Clone(v); c.Id = NoteLogic.NewId(); c.Name += " 사본"; db.Views.Insert(db.Views.IndexOf(v) + 1, c); _curView[db.Id] = c.Id; MarkDirty(db); changed(); };
            m.Items.Add(dup);
            var del = new MenuItem { Header = "보기 지우기", IsEnabled = db.Views.Count > 1, Foreground = Br("#D44C47") };
            del.Click += (_, _) => { db.Views.Remove(v); _curView.Remove(db.Id); MarkDirty(db); changed(); };
            m.Items.Add(del);
            return m;
        }

        private ContextMenu PropPickMenu(NotePage db, FrameworkElement target, Func<NoteProp, bool> ok, string current, Action<string> pick)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            foreach (var p in db.Props.Where(ok))
            {
                var mi = new MenuItem { Header = $"{NoteLogic.PropTypeIcon(p.Type)}  {p.Name}", IsChecked = p.Id == current };
                mi.Click += (_, _) => pick(p.Id);
                m.Items.Add(mi);
            }
            if (m.Items.Count == 0) m.Items.Add(new MenuItem { Header = "맞는 속성이 없어요 (속성에서 추가)", IsEnabled = false });
            return m;
        }

        private ContextMenu SortMenu(NotePage db, NoteView v, FrameworkElement target, Action changed)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            var none = new MenuItem { Header = "정렬 안 함 (만든 순서)", IsChecked = v.SortProp == "" };
            none.Click += (_, _) => { v.SortProp = ""; MarkDirty(db); changed(); };
            m.Items.Add(none);
            m.Items.Add(new Separator());
            foreach (var (id, name) in new[] { ("title", "이름") }.Concat(db.Props.Select(p => (p.Id, p.Name))))
            {
                foreach (var desc in new[] { false, true })
                {
                    var mi = new MenuItem { Header = $"{name} {(desc ? "↓ 내림차순" : "↑ 오름차순")}", IsChecked = v.SortProp == id && v.SortDesc == desc };
                    mi.Click += (_, _) => { v.SortProp = id; v.SortDesc = desc; MarkDirty(db); changed(); };
                    m.Items.Add(mi);
                }
            }
            return m;
        }

        private void FilterPopup(NotePage db, NoteView v, FrameworkElement target, Action changed)
        {
            var pop = new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            var props = new List<(string Id, string Name)> { ("", "(거르지 않음)"), ("title", "이름") };
            props.AddRange(db.Props.Select(p => (p.Id, p.Name)));
            var prop = new ComboBox { Width = 140, ItemsSource = props.Select(x => x.Name).ToList(), SelectedIndex = Math.Max(0, props.FindIndex(x => x.Id == v.FilterProp)), Margin = new Thickness(0, 0, 6, 0) };
            var op = new ComboBox { Width = 110, ItemsSource = NoteLogic.FilterOps, SelectedItem = NoteLogic.FilterOps.Contains(v.FilterOp) ? v.FilterOp : "포함", Margin = new Thickness(0, 0, 6, 0) };
            var val = new ComboBox { Width = 160, IsEditable = true, Text = v.FilterValue };
            void FillValues()
            {
                var pid = props[Math.Max(0, prop.SelectedIndex)].Id;
                var p = db.Props.FirstOrDefault(x => x.Id == pid);
                val.ItemsSource = p?.Type is NoteLogic.PSelect or NoteLogic.PMulti ? p.Options : p?.Type == NoteLogic.PCheck ? new List<string> { "true" } : new List<string>();
            }
            FillValues();
            void Apply()
            {
                v.FilterProp = props[Math.Max(0, prop.SelectedIndex)].Id;
                v.FilterOp = op.SelectedItem as string ?? "포함";
                v.FilterValue = val.Text ?? "";
                MarkDirty(db); changed();
            }
            prop.SelectionChanged += (_, _) => { FillValues(); Apply(); };
            op.SelectionChanged += (_, _) => Apply();
            val.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Apply()));
            val.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(Apply);
            var clear = SmallTextButton("지우기");
            clear.Click += (_, _) => { v.FilterProp = ""; v.FilterValue = ""; MarkDirty(db); pop.IsOpen = false; changed(); };
            pop.Child = PopupCard(new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "이 조건에 맞는 행만 보여요", Foreground = Gray, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) },
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { prop, op, val } },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { clear } },
                },
            });
            pop.IsOpen = true;
        }

        private static Border PopupCard(UIElement child) => new()
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(8), BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(6),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.18 }, Child = child,
        };

        /// <summary>속성 관리: 이름·종류·선택 항목·보기에서 숨기기·지우기·추가</summary>
        private void PropsPopup(NotePage db, NoteView v, FrameworkElement target, Action changed)
        {
            var pop = new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            var list = new StackPanel();
            void Fill()
            {
                list.Children.Clear();
                list.Children.Add(new TextBlock { Text = "속성 (체크 = 이 보기에 보임)", Foreground = Gray, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
                foreach (var p in db.Props.ToList())
                {
                    var show = new CheckBox { IsChecked = !v.Hidden.Contains(p.Id), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "이 보기에 보이기" };
                    show.Click += (_, _) => { if (show.IsChecked == true) v.Hidden.Remove(p.Id); else if (!v.Hidden.Contains(p.Id)) v.Hidden.Add(p.Id); MarkDirty(db); changed(); };
                    var name = new TextBox { Text = p.Name, Width = 130, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 6, 0) };
                    name.LostFocus += (_, _) => { if (name.Text.Trim() != "" && name.Text != p.Name) { p.Name = name.Text.Trim(); MarkDirty(db); changed(); } };
                    var type = new ComboBox { Width = 92, ItemsSource = NoteLogic.PropTypes.Select(NoteLogic.PropTypeName).ToList(), SelectedIndex = Array.IndexOf(NoteLogic.PropTypes, p.Type), Margin = new Thickness(0, 0, 6, 0) };
                    type.SelectionChanged += (_, _) =>
                    {
                        var nt = NoteLogic.PropTypes[Math.Max(0, type.SelectedIndex)];
                        if (nt == p.Type) return;
                        p.Type = nt;
                        if (nt is NoteLogic.PSelect or NoteLogic.PMulti)
                            foreach (var r in NoteLogic.RowsOf(Vm!.Data, db))
                                foreach (var o in nt == NoteLogic.PMulti ? NoteLogic.Multi(NoteLogic.Value(r, p.Id)) : new List<string> { NoteLogic.Value(r, p.Id) })
                                    if (o != "" && !p.Options.Contains(o)) p.Options.Add(o);
                        MarkDirty(db); Fill(); changed();
                        ConfigureProp(db, p, () => { Fill(); changed(); });
                    };
                    var del = new Button { Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12, Foreground = Br("#D44C47") }, Width = 26, Height = 26, ToolTip = "속성 지우기 (값도 지워짐)", Cursor = Cursors.Hand };
                    del.Template = HoverTemplate("#FDEBEC", 4);
                    del.Click += (_, _) =>
                    {
                        if (MessageBox.Show($"'{p.Name}' 속성과 모든 행의 값을 지울까요?", "속성 지우기", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        db.Props.Remove(p);
                        foreach (var r in NoteLogic.RowsOf(Vm!.Data, db)) r.Values.Remove(p.Id);
                        foreach (var vw in db.Views) { if (vw.GroupBy == p.Id) vw.GroupBy = ""; if (vw.DateProp == p.Id) vw.DateProp = ""; if (vw.SortProp == p.Id) vw.SortProp = ""; if (vw.FilterProp == p.Id) vw.FilterProp = ""; }
                        MarkDirty(db); Fill(); changed();
                    };
                    var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { show, name, type, del } };
                    list.Children.Add(line);
                    if (p.Type is NoteLogic.PSelect or NoteLogic.PMulti)
                    {
                        var opts = new TextBox { Text = string.Join(", ", p.Options), Width = 330, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(26, 0, 0, 8), FontSize = 12, ToolTip = "선택 항목 (쉼표로 나눠서)" };
                        opts.LostFocus += (_, _) => { p.Options = NoteLogic.Multi(opts.Text).Distinct().ToList(); MarkDirty(db); changed(); };
                        list.Children.Add(opts);
                    }
                }
                var add = SmallTextButton("＋ 속성 추가");
                add.Click += (_, _) => { db.Props.Add(new NoteProp { Name = $"속성 {db.Props.Count + 1}" }); MarkDirty(db); Fill(); changed(); };
                list.Children.Add(add);
            }
            Fill();
            pop.Child = PopupCard(new ScrollViewer { MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            pop.IsOpen = true;
        }

        // ═════════ 보기 내용 ═════════
        private FrameworkElement DbBody(NotePage db, NoteView v, Action redraw) => v.Kind switch
        {
            NoteLogic.VBoard => BoardView(db, v, redraw),
            NoteLogic.VCalendar => CalendarView(db, v, redraw),
            NoteLogic.VList => ListView(db, v, redraw),
            NoteLogic.VGallery => GalleryView(db, v, redraw),
            NoteLogic.VTimeline => TimelineView(db, v, redraw),
            _ => TableView(db, v, redraw),
        };

        private IEnumerable<NoteProp> Visible(NotePage db, NoteView v) => db.Props.Where(p => !v.Hidden.Contains(p.Id));

        private FrameworkElement TableView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var rows = NoteLogic.Query(vm.Data, db, v);
            var props = Visible(db, v).ToList();
            var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(db.TitleWidth, 120, 700)) });
            foreach (var p in props) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(70, p.Width)) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            var line = Br("#EDEDEC");

            // 머리 줄
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            void Head(int col, string icon, string name, NoteProp? p)
            {
                var b = new Button
                {
                    Cursor = Cursors.Hand, Focusable = false, Padding = new Thickness(8, 0, 8, 0), HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = icon, Foreground = Gray, FontSize = 12, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = name, Foreground = Gray, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis } } },
                };
                b.Template = LeftHoverTemplate("#EFEFED");
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                b.Click += (_, _) => HeadMenu(db, v, p, b, redraw).IsOpen = true;
                var cell = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, col == props.Count + 1 ? 0 : 1, 1), Child = b };
                Grid.SetColumn(cell, col);
                grid.Children.Add(cell);
                // 칸 오른쪽 끝을 끌어서 너비 바꾸기
                var colDef = grid.ColumnDefinitions[col];
                var grip = new Thumb { Width = 7, HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.SizeWE, Margin = new Thickness(0, 0, -4, 0), ToolTip = "끌어서 칸 너비 바꾸기" };
                var gf = new FrameworkElementFactory(typeof(Border), "g");
                gf.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                var gt = new ControlTemplate(typeof(Thumb)) { VisualTree = gf };
                var gh = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                gh.Setters.Add(new Setter(Border.BackgroundProperty, Br("#9CC7F2"), "g"));
                gt.Triggers.Add(gh);
                grip.Template = gt;
                grip.DragDelta += (_, e) => colDef.Width = new GridLength(Math.Clamp(colDef.ActualWidth + e.HorizontalChange, p == null ? 120 : 70, 700));
                grip.DragCompleted += (_, _) =>
                {
                    var w = Math.Round(colDef.ActualWidth);
                    if (p == null) db.TitleWidth = w; else p.Width = w;
                    MarkDirty(db);
                };
                Grid.SetColumn(grip, col);
                Panel.SetZIndex(grip, 5);
                grid.Children.Add(grip);
            }
            Head(0, "Aa", "이름", null);
            for (int c = 0; c < props.Count; c++) Head(c + 1, NoteLogic.PropTypeIcon(props[c].Type), props[c].Name, props[c]);
            var addProp = new Button { Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 11, Foreground = Gray }, Cursor = Cursors.Hand, Focusable = false, ToolTip = "속성 추가" };
            addProp.Template = HoverTemplate("#EFEFED", 0);
            addProp.Click += (_, _) => AddPropMenu(db, addProp, redraw).IsOpen = true;
            var apc = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, 0, 1), Child = addProp };
            Grid.SetColumn(apc, props.Count + 1);
            grid.Children.Add(apc);

            int r = 1;
            foreach (var row in rows)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
                var rowBg = new Border { Background = Brushes.Transparent };
                Grid.SetRow(rowBg, r); Grid.SetColumnSpan(rowBg, props.Count + 2);
                grid.Children.Add(rowBg);
                // 이름 칸: 글 + 열기
                var title = new TextBox { Text = row.Title, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(6, 7, 6, 7), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ink, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Center };
                title.FocusVisualStyle = null;
                var thisRow = row;
                title.TextChanged += (_, _) => { thisRow.Title = title.Text; MarkDirty(thisRow); };
                title.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Flush(); vm.Open(thisRow.Id); e.Handled = true; } };
                var open = new Button { Content = new TextBlock { Text = "열기", FontSize = 11.5, Foreground = Gray }, Padding = new Thickness(6, 2, 6, 2), Cursor = Cursors.Hand, Opacity = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), Focusable = false, Background = Brushes.White };
                open.Template = HoverTemplate("#EFEFED", 4);
                open.Click += (_, _) => { Flush(); vm.Open(thisRow.Id); };
                var icon = new TextBlock { Text = row.Icon, FontFamily = EmojiFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                var tdock = new DockPanel();
                DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(open, Dock.Right);
                tdock.Children.Add(icon); tdock.Children.Add(open); tdock.Children.Add(title);
                var tcell = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, 1, 1), Child = tdock, Background = Brushes.Transparent };
                tcell.MouseEnter += (_, _) => open.Opacity = 1; tcell.MouseLeave += (_, _) => open.Opacity = 0;
                tcell.ContextMenu = RowMenu(db, row, redraw);
                Grid.SetRow(tcell, r);
                grid.Children.Add(tcell);
                for (int c = 0; c < props.Count; c++)
                {
                    var cell = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, 1, 1), Child = CellEditor(db, row, props[c], redraw, compact: true), MinHeight = 34 };
                    Grid.SetRow(cell, r); Grid.SetColumn(cell, c + 1);
                    grid.Children.Add(cell);
                }
                var endCell = new Border { BorderBrush = line, BorderThickness = new Thickness(0, 0, 0, 1) };
                Grid.SetRow(endCell, r); Grid.SetColumn(endCell, props.Count + 1);
                grid.Children.Add(endCell);
                r++;
            }
            // 아래 계산 줄 (노션처럼 칸마다 개수·합계·평균 …)
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            void Foot(int col, NoteProp? p)
            {
                var id = p?.Id ?? "title";
                var fn = v.Calcs.TryGetValue(id, out var f) ? f : "";
                var vals = rows.Select(x => NoteLogic.Value(x, id)).ToList();
                var result = fn is "" or "없음" ? "" : NoteLogic.Calc(p, vals, fn);
                var label = new TextBlock { FontSize = 12, Foreground = Gray, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right };
                if (fn is "" or "없음") { label.Text = "계산 ▾"; label.Opacity = 0; }
                else { label.Inlines.Add(new System.Windows.Documents.Run(fn + "  ") { Foreground = Faint }); label.Inlines.Add(new System.Windows.Documents.Run(result) { Foreground = Ink, FontWeight = FontWeights.SemiBold }); }
                var b = new Button { Content = label, Cursor = Cursors.Hand, Focusable = false, Padding = new Thickness(8, 0, 8, 0), HorizontalContentAlignment = HorizontalAlignment.Right, ToolTip = "이 칸 계산" };
                b.Template = HoverTemplate("#F1F1EF", 0, HorizontalAlignment.Right);
                b.MouseEnter += (_, _) => label.Opacity = 1;
                b.MouseLeave += (_, _) => { if (fn is "" or "없음") label.Opacity = 0; };
                b.Click += (_, _) =>
                {
                    var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Top };
                    foreach (var c in NoteLogic.CalcFns.Where(c => c != "목록" && NoteLogic.CalcFits(c, p?.Type ?? NoteLogic.PText)))
                    {
                        var mi = new MenuItem { Header = c, IsChecked = c == (fn == "" ? "없음" : fn) };
                        mi.Click += (_, _) => { if (c == "없음") v.Calcs.Remove(id); else v.Calcs[id] = c; MarkDirty(db); redraw(); };
                        m.Items.Add(mi);
                    }
                    m.IsOpen = true;
                };
                Grid.SetRow(b, r); Grid.SetColumn(b, col);
                grid.Children.Add(b);
            }
            Foot(0, null);
            for (int c = 0; c < props.Count; c++) Foot(c + 1, props[c]);

            var st = new StackPanel();
            st.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid, PanningMode = PanningMode.HorizontalOnly });
            var add = SmallTextButton("＋  새로 만들기");
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += (_, _) =>
            {
                var row = NoteLogic.AddRow(vm.Data, db, v);
                MarkDirty(db); redraw();
                // 새 행 이름 칸에 바로 쓰기
                Dispatcher.BeginInvoke(() => FocusLastTitle(st), System.Windows.Threading.DispatcherPriority.Input);
            };
            st.Children.Add(add);
            st.Children.Add(new TextBlock { Text = $"{rows.Count}개" + (v.FilterProp != "" ? $" (전체 {NoteLogic.RowsOf(vm.Data, db).Count()}개 중)" : ""), Foreground = Faint, FontSize = 12, Margin = new Thickness(8, 2, 0, 0) });
            return st;
        }

        private static void FocusLastTitle(DependencyObject root)
        {
            TextBox? last = null;
            void Walk(DependencyObject d)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                {
                    var c = VisualTreeHelper.GetChild(d, i);
                    if (c is TextBox { FontWeight: var w } tb && w == FontWeights.SemiBold) last = tb;
                    Walk(c);
                }
            }
            Walk(root);
            last?.Focus();
        }

        private static ControlTemplate LeftHoverTemplate(string hover) => HoverTemplate(hover, 0, HorizontalAlignment.Left);

        private ContextMenu RowMenu(NotePage db, NotePage row, Action redraw)
        {
            var vm = Vm!;
            var m = new ContextMenu();
            var open = new MenuItem { Header = "열기" };
            open.Click += (_, _) => { Flush(); vm.Open(row.Id); };
            var dup = new MenuItem { Header = "복제" };
            dup.Click += (_, _) => { var c = NoteLogic.Duplicate(vm.Data, row); c.Title = row.Title; c.Order = row.Order + 0.5; MarkDirty(db); redraw(); };
            var del = new MenuItem { Header = "지우기 (휴지통)", Foreground = Br("#D44C47") };
            del.Click += (_, _) =>
            {
                var list = NoteLogic.Trash(vm.Data, row);
                MarkDirty(db); redraw();
                vm.Toast($"'{NoteLogic.TitleOf(row)}' 행을 지웠어요", () => { foreach (var x in list) x.Trashed = false; MarkDirty(db); Render(); });
            };
            m.Items.Add(open); m.Items.Add(dup); m.Items.Add(del);
            return m;
        }

        private ContextMenu AddPropMenu(NotePage db, FrameworkElement target, Action redraw)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            foreach (var t in NoteLogic.PropTypes)
            {
                var mi = new MenuItem { Header = $"{NoteLogic.PropTypeIcon(t)}   {NoteLogic.PropTypeName(t)}" };
                mi.Click += (_, _) =>
                {
                    var name = Ask.Text(Window.GetWindow(this), "속성 추가", $"새 {NoteLogic.PropTypeName(t)} 속성 이름", NoteLogic.PropTypeName(t));
                    if (string.IsNullOrWhiteSpace(name)) return;
                    var np = new NoteProp { Name = name, Type = t, Width = t is NoteLogic.PCheck ? 90 : 160 };
                    db.Props.Add(np);
                    MarkDirty(db); redraw();
                    ConfigureProp(db, np, redraw);
                };
                m.Items.Add(mi);
            }
            return m;
        }

        private ContextMenu HeadMenu(NotePage db, NoteView v, NoteProp? p, FrameworkElement target, Action redraw)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
            var id = p?.Id ?? "title";
            void Add(string h, Action a) { var mi = new MenuItem { Header = h }; mi.Click += (_, _) => a(); m.Items.Add(mi); }
            Add("↑ 오름차순 정렬", () => { v.SortProp = id; v.SortDesc = false; MarkDirty(db); Render(); });
            Add("↓ 내림차순 정렬", () => { v.SortProp = id; v.SortDesc = true; MarkDirty(db); Render(); });
            if (p != null)
            {
                m.Items.Add(new Separator());
                Add("이름 바꾸기", () => { if (Ask.Text(Window.GetWindow(this), "속성 이름", "이름", p.Name) is { Length: > 0 } n) { p.Name = n; MarkDirty(db); Render(); } });
                var type = new MenuItem { Header = "종류" };
                foreach (var t in NoteLogic.PropTypes)
                {
                    var mi = new MenuItem { Header = NoteLogic.PropTypeName(t), IsChecked = p.Type == t };
                    mi.Click += (_, _) =>
                    {
                        p.Type = t;
                        if (t is NoteLogic.PSelect or NoteLogic.PMulti)
                            foreach (var r in NoteLogic.RowsOf(Vm!.Data, db))
                                foreach (var o in t == NoteLogic.PMulti ? NoteLogic.Multi(NoteLogic.Value(r, p.Id)) : new List<string> { NoteLogic.Value(r, p.Id) })
                                    if (o != "" && !p.Options.Contains(o)) p.Options.Add(o);
                        MarkDirty(db); Render();
                        ConfigureProp(db, p, () => Render());
                    };
                    type.Items.Add(mi);
                }
                m.Items.Add(type);
                if (p.Type == NoteLogic.PFormula) Add("수식 고치기…", () => FormulaDialog(db, p, () => Render()));
                if (p.Type == NoteLogic.PRelation) Add("이을 데이터베이스 바꾸기…", () => PickRelationDb(db, p, () => Render()));
                if (p.Type == NoteLogic.PRollup) Add("롤업 설정…", () => RollupDialog(db, p, () => Render()));
                Add("칸 넓게", () => { p.Width = Math.Min(480, p.Width + 60); MarkDirty(db); redraw(); });
                Add("칸 좁게", () => { p.Width = Math.Max(90, p.Width - 60); MarkDirty(db); redraw(); });
                Add("이 보기에서 숨기기", () => { v.Hidden.Add(p.Id); MarkDirty(db); redraw(); });
                var del = new MenuItem { Header = "속성 지우기", Foreground = Br("#D44C47") };
                del.Click += (_, _) =>
                {
                    if (MessageBox.Show($"'{p.Name}' 속성과 모든 행의 값을 지울까요?", "속성 지우기", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    db.Props.Remove(p);
                    foreach (var r in NoteLogic.RowsOf(Vm!.Data, db)) r.Values.Remove(p.Id);
                    MarkDirty(db); Render();
                };
                m.Items.Add(del);
            }
            return m;
        }

        // ═════════ 칸 편집 ═════════
        private FrameworkElement Chip(string text, double size = 12.5)
        {
            return new Border
            {
                Background = Br(NoteLogic.OptionColor(text)), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(0, 2, 4, 2),
                Child = new TextBlock { Text = text, FontSize = size, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis },
            };
        }

        /// <summary>속성 값 고치는 칸 (표 칸 · 행 페이지 속성)</summary>
        private FrameworkElement CellEditor(NotePage db, NotePage row, NoteProp p, Action? redraw, bool compact)
        {
            var val = NoteLogic.Value(row, p.Id);
            void Set(string v) { NoteLogic.SetValue(row, p.Id, v); MarkDirty(row); RefreshComputed(db); }
            var pad = compact ? new Thickness(8, 6, 8, 6) : new Thickness(6, 5, 6, 5);
            switch (p.Type)
            {
                case NoteLogic.PCreated:
                case NoteLogic.PEdited:
                case NoteLogic.PFormula:
                case NoteLogic.PRollup:
                {
                    // 계산되는 칸: 읽기만 (값이 바뀌면 RefreshComputed가 고침)
                    var tb = new TextBlock { FontSize = 13.5, Margin = pad, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                    void Show()
                    {
                        var v = NoteLogic.Value(row, p.Id);
                        bool err = v.StartsWith("⚠");
                        tb.Text = v == "" ? (compact ? "" : "비어 있음") : NoteLogic.Display(p, v);
                        tb.Foreground = err ? Br("#D44C47") : v == "" ? Faint : p.Type is NoteLogic.PCreated or NoteLogic.PEdited ? Gray : Ink;
                        tb.TextAlignment = !err && NoteLogic.Num(v) != null && compact ? TextAlignment.Right : TextAlignment.Left;
                        tb.ToolTip = err ? v : p.Type == NoteLogic.PFormula ? (p.Formula != "" ? "수식: " + p.Formula : "노션에서 받은 값 (여기서 수식을 쓰려면 칸 이름 → 수식 고치기)") : null;
                    }
                    Show();
                    _calcCells.Add((db, tb, Show));
                    return tb;
                }
                case NoteLogic.PRelation:
                {
                    var wrap = new WrapPanel { Margin = new Thickness(6, 3, 6, 3), MinHeight = 24 };
                    var rel = NoteLogic.RelatedRows(Vm!.Data, val);
                    foreach (var t in rel)
                        wrap.Children.Add(new Border { Background = Br("#F1F1EF"), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 6, 1), Margin = new Thickness(0, 1, 4, 1),
                            Child = new TextBlock { Text = "↗ " + NoteLogic.TitleOf(t), FontSize = 12.5, Foreground = Ink, TextDecorations = TextDecorations.Underline } });
                    if (rel.Count == 0 && !compact) wrap.Children.Add(new TextBlock { Text = "비어 있음", Foreground = Faint, Margin = new Thickness(0, 3, 0, 0) });
                    var btn = new Button { Content = wrap, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = false };
                    btn.Template = LeftHoverTemplate("#F1F1EF");
                    btn.Click += (_, _) => RelationPopup(db, row, p, btn, () => { if (redraw != null) redraw(); else Render(); });
                    return btn;
                }
                case NoteLogic.PCheck:
                {
                    var cb = new CheckBox { IsChecked = val == "true", Margin = pad, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
                    cb.Click += (_, _) => Set(cb.IsChecked == true ? "true" : "");
                    return cb;
                }
                case NoteLogic.PSelect:
                case NoteLogic.PMulti:
                {
                    var wrap = new WrapPanel { Margin = new Thickness(6, 3, 6, 3), MinHeight = 24 };
                    var items = p.Type == NoteLogic.PMulti ? NoteLogic.Multi(val) : val == "" ? new() : new List<string> { val };
                    foreach (var o in items) wrap.Children.Add(Chip(o));
                    if (items.Count == 0 && !compact) wrap.Children.Add(new TextBlock { Text = "비어 있음", Foreground = Faint, Margin = new Thickness(0, 3, 0, 0) });
                    var btn = new Button { Content = wrap, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = false };
                    btn.Template = LeftHoverTemplate("#F1F1EF");
                    btn.Click += (_, _) =>
                    {
                        var m = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom, StaysOpen = p.Type == NoteLogic.PMulti };
                        foreach (var o in p.Options)
                        {
                            var mi = new MenuItem { Header = Chip(o, 13), IsCheckable = p.Type == NoteLogic.PMulti, IsChecked = items.Contains(o), StaysOpenOnClick = p.Type == NoteLogic.PMulti };
                            mi.Click += (_, _) =>
                            {
                                if (p.Type == NoteLogic.PMulti) { if (items.Contains(o)) items.Remove(o); else items.Add(o); Set(string.Join(", ", items)); }
                                else Set(o == val ? "" : o);
                            };
                            m.Items.Add(mi);
                        }
                        if (p.Options.Count > 0) m.Items.Add(new Separator());
                        var add = new MenuItem { Header = "＋ 새 항목…" };
                        add.Click += (_, _) =>
                        {
                            m.IsOpen = false;
                            if (Ask.Text(Window.GetWindow(this), p.Name, "새 항목 이름") is { Length: > 0 } n)
                            {
                                if (!p.Options.Contains(n)) p.Options.Add(n);
                                if (p.Type == NoteLogic.PMulti) { if (!items.Contains(n)) items.Add(n); Set(string.Join(", ", items)); } else Set(n);
                                MarkDirty(db);
                                if (redraw != null) redraw(); else Render();
                            }
                        };
                        m.Items.Add(add);
                        var clear = new MenuItem { Header = "비우기" };
                        clear.Click += (_, _) => { items.Clear(); Set(""); };
                        m.Items.Add(clear);
                        m.Closed += (_, _) => { if (redraw != null) redraw(); else Render(); };
                        m.IsOpen = true;
                    };
                    return btn;
                }
                case NoteLogic.PDate:
                {
                    var text = new TextBlock { Text = val == "" ? (compact ? "" : "비어 있음") : NoteLogic.Display(p, val), Foreground = val == "" ? Faint : Ink, FontSize = 13.5, Margin = pad, TextTrimming = TextTrimming.CharacterEllipsis };
                    var btn = new Button { Content = text, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = false };
                    btn.Template = LeftHoverTemplate("#F1F1EF");
                    btn.Click += (_, _) =>
                    {
                        var pop = new Popup { PlacementTarget = btn, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
                        var cur = NoteLogic.DateOf(val);
                        var cal = new Calendar { SelectedDate = cur?.Date, DisplayDate = cur ?? DateTime.Today };
                        var time = new TextBox { Width = 70, Text = cur is { } c0 && c0.TimeOfDay != TimeSpan.Zero ? c0.ToString("HH:mm") : "", ToolTip = "시간 (예: 14:30, 비우면 하루 종일)", Padding = new Thickness(4, 2, 4, 2) };
                        var end = val.Contains('→') ? val[(val.IndexOf('→') + 1)..].Trim() : "";
                        void Apply()
                        {
                            if (cal.SelectedDate is not { } d) return;
                            var s = d.ToString("yyyy-MM-dd");
                            if (TimeSpan.TryParse(time.Text.Trim(), out var ts)) s = (d + ts).ToString("yyyy-MM-dd HH:mm");
                            Set(end != "" ? $"{s} → {end}" : s);
                            text.Text = NoteLogic.Display(p, NoteLogic.Value(row, p.Id)); text.Foreground = Ink;
                        }
                        cal.SelectedDatesChanged += (_, _) => { Apply(); Mouse.Capture(null); };
                        time.LostFocus += (_, _) => Apply();
                        time.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Apply(); pop.IsOpen = false; } };
                        var today = SmallTextButton("오늘");
                        today.Click += (_, _) => { cal.SelectedDate = DateTime.Today; cal.DisplayDate = DateTime.Today; };
                        var clear = SmallTextButton("비우기");
                        clear.Click += (_, _) => { Set(""); text.Text = compact ? "" : "비어 있음"; text.Foreground = Faint; pop.IsOpen = false; };
                        pop.Closed += (_, _) => redraw?.Invoke();
                        pop.Child = PopupCard(new StackPanel
                        {
                            Children =
                            {
                                cal,
                                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { new TextBlock { Text = "시간", Foreground = Gray, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, time, today, clear } },
                            },
                        });
                        pop.IsOpen = true;
                    };
                    return btn;
                }
                default:
                {
                    var box = new TextBox
                    {
                        Text = val, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = pad, FontSize = 13.5, Foreground = p.Type is NoteLogic.PUrl or NoteLogic.PEmail or NoteLogic.PPhone ? Br("#2383E2") : Ink,
                        TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = p.Type == NoteLogic.PNumber && compact ? TextAlignment.Right : TextAlignment.Left,
                    };
                    box.FocusVisualStyle = null;
                    SpellCheck.SetIsEnabled(box, false);
                    if (!compact)
                    {
                        var hint = new TextBlock { Text = "비어 있음", Foreground = Faint, Margin = new Thickness(8, 5, 0, 0), IsHitTestVisible = false, Visibility = val == "" ? Visibility.Visible : Visibility.Collapsed };
                        box.TextChanged += (_, _) => hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
                        box.TextChanged += (_, _) => Set(box.Text);
                        LinkOpen(box, p);
                        return new Grid { Children = { hint, box } };
                    }
                    if (p.Type == NoteLogic.PNumber)
                    {
                        // 숫자: 고칠 때만 그대로, 평소엔 쉼표 넣어 보여 줌 (노션처럼)
                        bool editing = false;
                        void Pretty() { if (!editing) { var raw = NoteLogic.Value(row, p.Id); box.Tag = "pretty"; box.Text = NoteLogic.Display(p, raw); box.Tag = null; } }
                        box.GotKeyboardFocus += (_, _) => { editing = true; box.Tag = "pretty"; box.Text = NoteLogic.Value(row, p.Id); box.Tag = null; box.SelectAll(); };
                        box.LostKeyboardFocus += (_, _) => { editing = false; Pretty(); };
                        box.TextChanged += (_, _) => { if (box.Tag == null) Set(box.Text); };
                        Pretty();
                        return box;
                    }
                    box.TextChanged += (_, _) => Set(box.Text);
                    LinkOpen(box, p);
                    return box;
                }
            }
        }

        /// <summary>주소·이메일·전화 칸: 두 번 누르면 열기</summary>
        private static void LinkOpen(TextBox box, NoteProp p)
        {
            string? Target(string t) => t.Trim() == "" ? null : p.Type switch
            {
                NoteLogic.PUrl => t.Trim(),
                NoteLogic.PEmail => "mailto:" + t.Trim(),
                NoteLogic.PPhone => "tel:" + new string(t.Where(c => char.IsDigit(c) || c == '+').ToArray()),
                _ => null,
            };
            if (p.Type is not (NoteLogic.PUrl or NoteLogic.PEmail or NoteLogic.PPhone)) return;
            box.ToolTip = p.Type == NoteLogic.PEmail ? "두 번 누르면 메일 쓰기" : p.Type == NoteLogic.PPhone ? "두 번 누르면 전화 앱" : "두 번 누르면 열기";
            box.MouseDoubleClick += (_, _) => { if (Target(box.Text) is { } u) OpenUrl(u); };
        }

        /// <summary>행 페이지 위쪽 속성 목록</summary>
        private FrameworkElement RowProps(NotePage db, NotePage row)
        {
            NoteLogic.Compute(Vm!.Data, db);
            var st = new StackPanel { Margin = new Thickness(0, 12, 0, 4) };
            foreach (var p in db.Props)
            {
                var g = new Grid { Margin = new Thickness(0, 1, 0, 1), MinHeight = 32 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var label = new TextBlock { Text = $"{NoteLogic.PropTypeIcon(p.Type)}   {p.Name}", Foreground = Gray, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 7, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                var ed = CellEditor(db, row, p, null, compact: false);
                Grid.SetColumn(ed, 1);
                g.Children.Add(label); g.Children.Add(ed);
                st.Children.Add(g);
            }
            var add = SmallTextButton("＋  속성 추가");
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += (_, _) => AddPropMenu(db, add, () => { Flush(); Render(); }).IsOpen = true;
            st.Children.Add(add);
            var back = SmallTextButton($"← {NoteLogic.IconOf(db)} {NoteLogic.TitleOf(db)}");
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Click += (_, _) => { Flush(); Vm?.Open(db.Id); };
            st.Children.Add(back);
            st.Children.Add(new Border { Height = 1, Background = Br("#EDEDEC"), Margin = new Thickness(0, 8, 0, 4) });
            return st;
        }

        // ═════════ 보드 ═════════
        private FrameworkElement BoardView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var groups = NoteLogic.Board(vm.Data, db, v);
            var gp = NoteLogic.GroupProp(db, v);
            var lanes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var shown = Visible(db, v).Where(p => p != gp).ToList();
            foreach (var (group, rows) in groups)
            {
                var lane = new StackPanel { Width = 262, Margin = new Thickness(0, 0, 12, 0) };
                var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 8) };
                head.Children.Add(group.EndsWith(" 없음") || gp == null ? new TextBlock { Text = group, Foreground = Gray, FontSize = 13.5, Margin = new Thickness(0, 2, 6, 0) } : Chip(group, 13.5));
                head.Children.Add(new TextBlock { Text = rows.Count.ToString(), Foreground = Faint, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
                lane.Children.Add(head);
                var drop = new StackPanel { MinHeight = 40, Background = Brushes.Transparent, AllowDrop = true };
                var g0 = group;
                drop.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("noteRow") ? DragDropEffects.Move : DragDropEffects.None; drop.Background = Br("#F4F8FD"); e.Handled = true; };
                drop.DragLeave += (_, _) => drop.Background = Brushes.Transparent;
                drop.Drop += (_, e) =>
                {
                    drop.Background = Brushes.Transparent;
                    if (e.Data.GetData("noteRow") is NotePage r0) { NoteLogic.SetGroup(db, v, r0, g0); MarkDirty(r0); redraw(); }
                };
                foreach (var row in rows)
                {
                    var card = new Border
                    {
                        Background = Brushes.White, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand,
                        BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1),
                        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.06 },
                    };
                    var cst = new StackPanel();
                    cst.Children.Add(new TextBlock { Text = (row.Icon != "" ? row.Icon + " " : "") + NoteLogic.TitleOf(row), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = row.Title == "" ? Faint : Ink, TextWrapping = TextWrapping.Wrap });
                    foreach (var p in shown)
                    {
                        var val = NoteLogic.Value(row, p.Id);
                        if (val == "") continue;
                        if (p.Type is NoteLogic.PSelect or NoteLogic.PMulti)
                        {
                            var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                            foreach (var o in p.Type == NoteLogic.PMulti ? NoteLogic.Multi(val) : new() { val }) w.Children.Add(Chip(o, 11.5));
                            cst.Children.Add(w);
                        }
                        else cst.Children.Add(new TextBlock { Text = (p.Type == NoteLogic.PCheck ? p.Name + " " : "") + NoteLogic.Display(p, val), FontSize = 12, Foreground = Gray, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                    }
                    card.Child = cst;
                    var r = row;
                    Point down = default; bool pressed = false;
                    card.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); pressed = true; };
                    card.MouseMove += (_, e) =>
                    {
                        if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                        var d = e.GetPosition(this) - down;
                        if (Math.Abs(d.X) + Math.Abs(d.Y) < 6) return;
                        pressed = false;
                        DragDrop.DoDragDrop(card, new DataObject("noteRow", r), DragDropEffects.Move);
                    };
                    card.MouseLeftButtonUp += (_, _) => { if (pressed) { pressed = false; Flush(); vm.Open(r.Id); } };
                    card.MouseEnter += (_, _) => card.Background = Br("#FAFAF9");
                    card.MouseLeave += (_, _) => card.Background = Brushes.White;
                    card.ContextMenu = RowMenu(db, row, redraw);
                    drop.Children.Add(card);
                }
                var add = SmallTextButton("＋  새로 만들기");
                add.HorizontalAlignment = HorizontalAlignment.Left;
                add.Click += (_, _) =>
                {
                    var name = Ask.Text(Window.GetWindow(this), "새로 만들기", $"{g0}에 넣을 이름");
                    if (name == null) return;
                    var row = NoteLogic.AddRow(vm.Data, db, v, name);
                    NoteLogic.SetGroup(db, v, row, g0);
                    MarkDirty(db); redraw();
                };
                drop.Children.Add(add);
                lane.Children.Add(drop);
                lanes.Children.Add(lane);
            }
            if (gp == null) lanes.Children.Add(new TextBlock { Text = "보드로 묶을 선택 속성이 없어요. '속성'에서 선택 속성을 추가하세요.", Foreground = Gray, Margin = new Thickness(8) });
            return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = lanes };
        }

        // ═════════ 달력 ═════════
        private FrameworkElement CalendarView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var dp = NoteLogic.DateProp(db, v);
            if (dp == null) return new TextBlock { Text = "달력에 쓸 날짜 속성이 없어요. '속성'에서 날짜 속성을 추가하세요.", Foreground = Gray, Margin = new Thickness(8, 12, 0, 0) };
            var month = _calMonth.TryGetValue(db.Id, out var mm) ? mm : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var rows = NoteLogic.Query(vm.Data, db, v);
            var byDay = rows.Select(r => (Row: r, Date: NoteLogic.DateOf(NoteLogic.Value(r, dp.Id))))
                .Where(x => x.Date != null).GroupBy(x => x.Date!.Value.Date).ToDictionary(g => g.Key, g => g.Select(x => x.Row).ToList());
            var noDate = rows.Count(r => NoteLogic.DateOf(NoteLogic.Value(r, dp.Id)) == null);

            var st = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var nav = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(nav, Dock.Right);
            Button Nav(string t, Action a) { var b = SmallTextButton(t); b.Click += (_, _) => { a(); redraw(); }; nav.Children.Add(b); return b; }
            Nav("‹", () => _calMonth[db.Id] = month.AddMonths(-1));
            Nav("오늘", () => _calMonth[db.Id] = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
            Nav("›", () => _calMonth[db.Id] = month.AddMonths(1));
            head.Children.Add(nav);
            head.Children.Add(new TextBlock { Text = $"{month:yyyy년 M월}", FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center });
            st.Children.Add(head);

            var grid = new Grid();
            for (int c = 0; c < 7; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
            for (int c = 0; c < 7; c++)
            {
                var t = new TextBlock { Text = names[c], Foreground = c == 0 ? Br("#D44C47") : Gray, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 4), VerticalAlignment = VerticalAlignment.Bottom };
                Grid.SetColumn(t, c); grid.Children.Add(t);
            }
            var start = month.AddDays(-(int)month.DayOfWeek);
            var weeks = (int)Math.Ceiling(((int)month.DayOfWeek + DateTime.DaysInMonth(month.Year, month.Month)) / 7.0);
            for (int w = 0; w < weeks; w++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
                for (int c = 0; c < 7; c++)
                {
                    var day = start.AddDays(w * 7 + c);
                    bool inMonth = day.Month == month.Month, today = day == DateTime.Today;
                    var cell = new Border { BorderBrush = Br("#EDEDEC"), BorderThickness = new Thickness(c == 0 ? 1 : 0, w == 0 ? 1 : 0, 1, 1), MinHeight = 108, Background = inMonth ? Brushes.White : Br("#FBFBFA"), AllowDrop = true };
                    var inner = new StackPanel { Margin = new Thickness(4) };
                    var num = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(10), MinWidth = 22, Height = 22, Padding = new Thickness(5, 0, 5, 0),
                        Background = today ? Br("#EB5757") : Brushes.Transparent,
                        Child = new TextBlock { Text = day.Day == 1 ? $"{day.Month}월 1일" : day.Day.ToString(), FontSize = 12, Foreground = today ? Brushes.White : inMonth ? (c == 0 || KoreanHoliday(day) ? Br("#D44C47") : Ink) : Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    };
                    inner.Children.Add(num);
                    if (byDay.TryGetValue(day, out var list))
                    {
                        foreach (var r in list.Take(5))
                        {
                            var chip = new Border
                            {
                                Background = Brushes.White, BorderBrush = Br("#E3E2E0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 3), Margin = new Thickness(0, 3, 0, 0), Cursor = Cursors.Hand,
                                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Opacity = 0.06 },
                                Child = new TextBlock { Text = (r.Icon != "" ? r.Icon + " " : "") + NoteLogic.TitleOf(r), FontSize = 12, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis },
                                ToolTip = NoteLogic.TitleOf(r),
                            };
                            var rr = r;
                            Point down = default; bool pressed = false;
                            chip.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); pressed = true; e.Handled = true; };
                            chip.MouseMove += (_, e) =>
                            {
                                if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                                var d = e.GetPosition(this) - down;
                                if (Math.Abs(d.X) + Math.Abs(d.Y) < 6) return;
                                pressed = false;
                                DragDrop.DoDragDrop(chip, new DataObject("noteRow", rr), DragDropEffects.Move);
                            };
                            chip.MouseLeftButtonUp += (_, e) => { if (pressed) { pressed = false; Flush(); vm.Open(rr.Id); } e.Handled = true; };
                            chip.ContextMenu = RowMenu(db, r, redraw);
                            inner.Children.Add(chip);
                        }
                        if (list.Count > 5) inner.Children.Add(new TextBlock { Text = $"+{list.Count - 5}개 더", FontSize = 11.5, Foreground = Gray, Margin = new Thickness(4, 3, 0, 0) });
                    }
                    cell.Child = inner;
                    var d0 = day;
                    cell.MouseLeftButtonDown += (_, e) =>
                    {
                        if (e.ClickCount != 2) return;
                        var name = Ask.Text(Window.GetWindow(this), "새로 만들기", $"{d0:M월 d일}에 넣을 이름");
                        if (name == null) return;
                        var row = NoteLogic.AddRow(vm.Data, db, v, name);
                        NoteLogic.SetValue(row, dp.Id, d0.ToString("yyyy-MM-dd"));
                        MarkDirty(db); redraw();
                    };
                    cell.ToolTip = "두 번 누르면 이 날에 새로 만들기";
                    cell.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("noteRow") ? DragDropEffects.Move : DragDropEffects.None; cell.Background = Br("#F4F8FD"); e.Handled = true; };
                    cell.DragLeave += (_, _) => cell.Background = inMonth ? Brushes.White : Br("#FBFBFA");
                    cell.Drop += (_, e) =>
                    {
                        if (e.Data.GetData("noteRow") is not NotePage r0) return;
                        var old = NoteLogic.DateOf(NoteLogic.Value(r0, dp.Id));
                        var nv = old is { } o && o.TimeOfDay != TimeSpan.Zero ? (d0 + o.TimeOfDay).ToString("yyyy-MM-dd HH:mm") : d0.ToString("yyyy-MM-dd");
                        NoteLogic.SetValue(r0, dp.Id, nv);
                        MarkDirty(r0); redraw();
                    };
                    Grid.SetRow(cell, w + 1); Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }
            st.Children.Add(grid);
            if (noDate > 0) st.Children.Add(new TextBlock { Text = $"날짜가 없는 행 {noDate}개는 달력에 안 보여요 (표 보기에서 날짜를 넣으세요)", Foreground = Faint, FontSize = 12, Margin = new Thickness(4, 6, 0, 0) });
            return st;
        }

        static bool KoreanHoliday(DateTime d)
        {
            try { return HomeManager.Core.Helpers.KoreanHolidays.Name(d) != null; } catch { return false; }
        }

        // ═════════ 목록 ═════════
        private FrameworkElement ListView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var rows = NoteLogic.Query(vm.Data, db, v);
            var props = Visible(db, v).ToList();
            var st = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var row in rows)
            {
                var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(right, Dock.Right);
                foreach (var p in props)
                {
                    var val = NoteLogic.Value(row, p.Id);
                    if (val == "") continue;
                    if (p.Type is NoteLogic.PSelect or NoteLogic.PMulti) foreach (var o in p.Type == NoteLogic.PMulti ? NoteLogic.Multi(val) : new() { val }) right.Children.Add(Chip(o, 11.5));
                    else right.Children.Add(new TextBlock { Text = NoteLogic.Display(p, val), Foreground = Gray, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                }
                dock.Children.Add(right);
                dock.Children.Add(new TextBlock { Text = NoteLogic.IconOf(row) + "  " + NoteLogic.TitleOf(row), FontSize = 14.5, Foreground = row.Title == "" ? Faint : Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var btn = new Button { Content = dock, Cursor = Cursors.Hand, Padding = new Thickness(6, 6, 6, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false };
                btn.Template = HoverTemplate("#F1F1EF", 4, HorizontalAlignment.Stretch);
                var r = row;
                btn.Click += (_, _) => { Flush(); vm.Open(r.Id); };
                btn.ContextMenu = RowMenu(db, row, redraw);
                st.Children.Add(new Border { BorderBrush = Br("#EDEDEC"), BorderThickness = new Thickness(0, 0, 0, 1), Child = btn });
            }
            var add = SmallTextButton("＋  새로 만들기");
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += (_, _) =>
            {
                var name = Ask.Text(Window.GetWindow(this), "새로 만들기", "이름");
                if (name == null) return;
                NoteLogic.AddRow(vm.Data, db, v, name);
                MarkDirty(db); redraw();
            };
            st.Children.Add(add);
            return st;
        }
        // ═════════ 갤러리 (카드: 그림 + 제목 + 속성) ═════════
        private FrameworkElement GalleryView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var rows = NoteLogic.Query(vm.Data, db, v);
            var props = Visible(db, v).Take(4).ToList();
            var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var row in rows)
            {
                var card = new StackPanel();
                var imgUrl = NoteLogic.CardImage(row);
                var top = new Border { Height = 130, Background = Br("#F7F6F3"), CornerRadius = new CornerRadius(6, 6, 0, 0) };
                if (imgUrl != "" && LoadImage(imgUrl, 600) is { } img) top.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                else
                {
                    // 그림이 없으면 본문 앞부분을 흐리게 (노션 갤러리처럼)
                    var preview = string.Join("\n", row.Blocks.Where(b => NoteLogic.IsTextual(b.Type) && b.Text != "").Take(4).Select(b => Inline.Plain(b.Text)));
                    top.Child = new TextBlock { Text = preview, Foreground = Br("#A5A4A0"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 10, 12, 6), TextTrimming = TextTrimming.CharacterEllipsis };
                    if (preview == "" && row.Icon != "") top.Child = new TextBlock { Text = row.Icon, FontFamily = EmojiFont, FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
                card.Children.Add(top);
                var body = new StackPanel { Margin = new Thickness(10, 8, 10, 10) };
                body.Children.Add(new TextBlock { Text = (row.Icon != "" && imgUrl != "" ? row.Icon + " " : "") + NoteLogic.TitleOf(row), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = row.Title == "" ? Faint : Ink, TextTrimming = TextTrimming.CharacterEllipsis });
                foreach (var p in props)
                {
                    var val = NoteLogic.Value(row, p.Id);
                    if (val == "") continue;
                    if (p.Type is NoteLogic.PSelect or NoteLogic.PMulti)
                    {
                        var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                        foreach (var o in p.Type == NoteLogic.PMulti ? NoteLogic.Multi(val) : new() { val }) chips.Children.Add(Chip(o, 11));
                        body.Children.Add(chips);
                    }
                    else body.Children.Add(new TextBlock { Text = NoteLogic.Display(p, val), Foreground = Gray, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                }
                card.Children.Add(body);
                var btn = new Button { Content = card, Cursor = Cursors.Hand, Focusable = false, Width = 230, Margin = new Thickness(0, 0, 14, 14), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0) };
                btn.Template = CardTemplate();
                var r = row;
                btn.Click += (_, _) => { Flush(); vm.Open(r.Id); };
                btn.ContextMenu = RowMenu(db, row, redraw);
                wrap.Children.Add(btn);
            }
            var add = SmallTextButton("＋  새로 만들기");
            add.VerticalAlignment = VerticalAlignment.Top;
            add.Click += (_, _) =>
            {
                var name = Ask.Text(Window.GetWindow(this), "새로 만들기", "이름");
                if (name == null) return;
                NoteLogic.AddRow(vm.Data, db, v, name);
                MarkDirty(db); redraw();
            };
            wrap.Children.Add(add);
            return wrap;
        }

        /// <summary>테두리·그림자 있는 카드 단추 (마우스 올리면 진하게)</summary>
        private static ControlTemplate CardTemplate()
        {
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, Brushes.White);
            bd.SetValue(Border.BorderBrushProperty, Br("#E3E2E0"));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(UIElement.ClipToBoundsProperty, true);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, Br("#C9C8C4"), "bd"));
            hover.Setters.Add(new Setter(UIElement.EffectProperty, new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.12 }, "bd"));
            t.Triggers.Add(hover);
            return t;
        }
        // ═════════ 타임라인 (날짜 막대 · 끌어서 옮기기 · 끝을 끌어서 늘이기) ═════════
        private FrameworkElement TimelineView(NotePage db, NoteView v, Action redraw)
        {
            var vm = Vm!;
            var dp = NoteLogic.DateProp(db, v);
            if (dp == null) return new TextBlock { Text = "날짜 속성이 없어요. 속성에서 날짜를 추가하세요.", Foreground = Gray, Margin = new Thickness(0, 10, 0, 0) };
            const double DayW = 30, LabelW = 190, RowH = 34;
            const int Days = 42;
            var start = _tlStart.TryGetValue(db.Id, out var st0) ? st0 : DateTime.Today.AddDays(-7);
            var rows = NoteLogic.Query(vm.Data, db, v);
            var dated = rows.Select(r => (Row: r, S: NoteLogic.DateOf(NoteLogic.Value(r, dp.Id)), E: NoteLogic.EndOf(NoteLogic.Value(r, dp.Id)))).ToList();

            var outer = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            // 위: 기간 넘기기
            var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            nav.Children.Add(new TextBlock { Text = $"{start:yyyy년 M월 d일} – {start.AddDays(Days - 1):M월 d일}", FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            void NavBtn(string t, Func<DateTime> to)
            {
                var b = SmallTextButton(t);
                b.Click += (_, _) => { _tlStart[db.Id] = to(); redraw(); };
                nav.Children.Add(b);
            }
            NavBtn("‹ 2주", () => start.AddDays(-14));
            NavBtn("오늘", () => DateTime.Today.AddDays(-7));
            NavBtn("2주 ›", () => start.AddDays(14));
            outer.Children.Add(nav);

            var canvasW = LabelW + Days * DayW;
            var grid = new Grid { Width = canvasW, HorizontalAlignment = HorizontalAlignment.Left };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelW) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Days * DayW) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });

            // 날짜 머리 + 세로 줄 (주말 옅게, 오늘 빨간 줄)
            var head = new Canvas { Height = 40, ClipToBounds = true };
            var back = new Canvas { ClipToBounds = true };
            for (int i = 0; i < Days; i++)
            {
                var d = start.AddDays(i);
                bool weekend = d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                if (d.Day == 1 || i == 0)
                {
                    var mt = new TextBlock { Text = d.ToString("M월"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ink };
                    Canvas.SetLeft(mt, i * DayW + 3); Canvas.SetTop(mt, 2); head.Children.Add(mt);
                }
                var dt = new TextBlock { Text = d.Day.ToString(), FontSize = 11, Width = DayW, TextAlignment = TextAlignment.Center, Foreground = d.Date == DateTime.Today ? Brushes.White : weekend || KoreanHoliday(d) ? Br("#D44C47") : Gray };
                if (d.Date == DateTime.Today)
                {
                    var dot = new Border { Width = 22, Height = 18, CornerRadius = new CornerRadius(9), Background = Br("#EB5757") };
                    Canvas.SetLeft(dot, i * DayW + 4); Canvas.SetTop(dot, 19); head.Children.Add(dot);
                }
                Canvas.SetLeft(dt, i * DayW); Canvas.SetTop(dt, 20); head.Children.Add(dt);
                if (weekend) { var wb = new Border { Width = DayW, Background = Br("#FAFAF8") }; Canvas.SetLeft(wb, i * DayW); wb.SetBinding(HeightProperty, new System.Windows.Data.Binding("ActualHeight") { Source = back }); back.Children.Add(wb); }
            }
            var headBorder = new Border { BorderBrush = Br("#EDEDEC"), BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
            Grid.SetColumn(headBorder, 1); grid.Children.Add(headBorder);
            grid.Children.Add(new Border { BorderBrush = Br("#EDEDEC"), BorderThickness = new Thickness(0, 0, 0, 1), Child = new TextBlock { Text = NoteLogic.TitleOf(db) == "" ? "이름" : "이름", Foreground = Gray, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 6) } });

            int r = 1;
            var lanes = new List<(NotePage Row, DateTime? S, DateTime? E)>(dated.Where(x => x.S != null).OrderBy(x => x.S));
            lanes.AddRange(dated.Where(x => x.S == null));
            foreach (var (row, s0, e0) in lanes)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowH) });
                // 왼쪽 이름
                var name = new Button { Content = new TextBlock { Text = NoteLogic.IconOf(row) + "  " + NoteLogic.TitleOf(row), FontSize = 13, Foreground = row.Title == "" ? Faint : Ink, TextTrimming = TextTrimming.CharacterEllipsis }, Padding = new Thickness(6, 0, 6, 0), Cursor = Cursors.Hand, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
                name.Template = HoverTemplate("#F1F1EF", 4, HorizontalAlignment.Left);
                var rr = row;
                name.Click += (_, _) => { Flush(); vm.Open(rr.Id); };
                name.ContextMenu = RowMenu(db, row, redraw);
                Grid.SetRow(name, r); grid.Children.Add(name);
                // 오른쪽 막대
                var lane = new Canvas { ClipToBounds = true, Background = Brushes.Transparent };
                Grid.SetRow(lane, r); Grid.SetColumn(lane, 1); grid.Children.Add(lane);
                if (s0 is { } s)
                {
                    var e = e0 is { } ee && ee.Date >= s.Date ? ee : s;
                    double x = (s.Date - start).TotalDays * DayW, w = ((e.Date - s.Date).TotalDays + 1) * DayW;
                    var bar = new Border
                    {
                        Height = 24, Width = Math.Max(DayW - 4, w - 4), CornerRadius = new CornerRadius(5), Background = Br("#E7F3F8"), BorderBrush = Br("#9CC7F2"), BorderThickness = new Thickness(1),
                        Cursor = Cursors.SizeAll, ToolTip = $"{NoteLogic.TitleOf(row)} · {NoteLogic.Display(dp, NoteLogic.Value(row, dp.Id))}\n끌어서 옮기기 · 오른쪽 끝을 끌어서 늘이기 · 두 번 눌러 열기",
                    };
                    // 막대가 짧으면 이름을 막대 오른쪽에 (노션처럼)
                    bool inside = w >= 110;
                    var label = new TextBlock { Text = NoteLogic.TitleOf(row), FontSize = 12, Foreground = Ink, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
                    if (inside) bar.Child = label;
                    Canvas.SetLeft(bar, x + 2); Canvas.SetTop(bar, (RowH - 24) / 2);
                    lane.Children.Add(bar);
                    if (!inside) { Canvas.SetLeft(label, x + w); Canvas.SetTop(label, (RowH - 16) / 2); lane.Children.Add(label); }
                    var grip = new Border { Width = 8, Height = 24, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
                    Canvas.SetLeft(grip, x + 2 + bar.Width - 6); Canvas.SetTop(grip, (RowH - 24) / 2);
                    lane.Children.Add(grip);
                    // 끌기: 막대 = 옮기기, 끝 = 늘이기 (하루 단위로 맞춤)
                    void Drag(FrameworkElement handle, bool resize)
                    {
                        Point? from = null; double baseLeft = 0, baseW = 0;
                        handle.MouseLeftButtonDown += (_, ev) =>
                        {
                            if (ev.ClickCount == 2) { Flush(); vm.Open(rr.Id); ev.Handled = true; return; }
                            from = ev.GetPosition(lane); baseLeft = Canvas.GetLeft(bar); baseW = bar.Width; handle.CaptureMouse(); ev.Handled = true;
                        };
                        handle.MouseMove += (_, ev) =>
                        {
                            if (from == null) return;
                            var days = Math.Round((ev.GetPosition(lane).X - from.Value.X) / DayW);
                            if (resize) bar.Width = Math.Max(DayW - 4, baseW + days * DayW);
                            else Canvas.SetLeft(bar, baseLeft + days * DayW);
                            Canvas.SetLeft(grip, Canvas.GetLeft(bar) + bar.Width - 6);
                            if (!inside) Canvas.SetLeft(label, Canvas.GetLeft(bar) + bar.Width + 2);
                        };
                        handle.MouseLeftButtonUp += (_, ev) =>
                        {
                            if (from == null) return;
                            var days = (int)Math.Round((ev.GetPosition(lane).X - from.Value.X) / DayW);
                            from = null; handle.ReleaseMouseCapture();
                            if (days == 0) return;
                            var cur = NoteLogic.Value(rr, dp.Id);
                            if (resize)
                            {
                                var ne = e.AddDays(days);
                                if (ne.Date < s.Date) ne = s;
                                NoteLogic.SetValue(rr, dp.Id, NoteLogic.RangeText(s, ne));
                            }
                            else NoteLogic.SetValue(rr, dp.Id, NoteLogic.ShiftDate(cur, days));
                            MarkDirty(db); MarkDirty(rr); redraw();
                        };
                    }
                    Drag(bar, false); Drag(grip, true);
                }
                else
                {
                    // 날짜 없는 행: 칸을 두 번 누르면 그날로
                    var hint = new TextBlock { Text = "날짜 없음 · 두 번 눌러 그날로", FontSize = 11.5, Foreground = Faint, VerticalAlignment = VerticalAlignment.Center };
                    Canvas.SetLeft(hint, 8); Canvas.SetTop(hint, 9); lane.Children.Add(hint);
                }
                lane.MouseLeftButtonDown += (_, ev) =>
                {
                    if (ev.ClickCount != 2 || ev.Handled) return;
                    var day = start.AddDays(Math.Floor(ev.GetPosition(lane).X / DayW));
                    NoteLogic.SetValue(rr, dp.Id, NoteLogic.FormatDate(day));
                    MarkDirty(db); MarkDirty(rr); redraw();
                };
                var line = new Border { BorderBrush = Br("#F1F1EF"), BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
                Grid.SetRow(line, r); Grid.SetColumnSpan(line, 2); grid.Children.Add(line);
                r++;
            }
            // 주말 바탕은 막대 뒤에
            Grid.SetRow(back, 1); Grid.SetColumn(back, 1); Grid.SetRowSpan(back, Math.Max(1, r - 1)); Panel.SetZIndex(back, -1);
            grid.Children.Add(back);
            var todayX = (DateTime.Today - start).TotalDays * DayW + DayW / 2;
            if (todayX > 0 && todayX < Days * DayW)
            {
                var tl = new Border { Width = 1.5, Background = Br("#EB5757"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(todayX, 0, 0, 0), IsHitTestVisible = false, Opacity = 0.7 };
                Grid.SetRow(tl, 1); Grid.SetColumn(tl, 1); Grid.SetRowSpan(tl, Math.Max(1, r - 1)); grid.Children.Add(tl);
            }
            outer.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid });
            var add = SmallTextButton("＋  새로 만들기");
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += (_, _) =>
            {
                var nm = Ask.Text(Window.GetWindow(this), "새로 만들기", "이름");
                if (nm == null) return;
                var row = NoteLogic.AddRow(vm.Data, db, v, nm);
                NoteLogic.SetValue(row, dp.Id, NoteLogic.FormatDate(DateTime.Today));
                MarkDirty(db); redraw();
            };
            outer.Children.Add(add);
            return outer;
        }
    }
}
