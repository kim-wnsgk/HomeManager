using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HomeManager.Notes;

namespace HomeManager.Shell.Views
{
    /// <summary>데이터베이스 속성 설정: 수식 · 관계형 · 롤업, 계산 칸 새로 고치기</summary>
    public partial class NotesView
    {
        // 화면에 있는 계산 칸 (값을 고치면 바로 다시 계산해서 보여 줌)
        private readonly List<(NotePage Db, TextBlock Tb, Action Show)> _calcCells = new();

        private void RefreshComputed(NotePage db)
        {
            if (Vm is not { } vm) return;
            if (!db.Props.Any(p => NoteLogic.IsComputed(p.Type)) && !_calcCells.Any(c => c.Db != db)) return;
            NoteLogic.Compute(vm.Data, db);
            // 이 데이터베이스를 롤업으로 보는 다른 데이터베이스도
            foreach (var other in _calcCells.Select(c => c.Db).Distinct().Where(o => o != db).ToList()) NoteLogic.Compute(vm.Data, other);
            foreach (var c in _calcCells) c.Show();
        }

        /// <summary>속성 종류를 고른 뒤 필요한 설정 (수식·관계형·롤업)</summary>
        private void ConfigureProp(NotePage db, NoteProp p, Action done)
        {
            if (p.Type == NoteLogic.PFormula && p.Formula == "") FormulaDialog(db, p, done);
            else if (p.Type == NoteLogic.PRelation && NoteLogic.Find(Vm!.Data, p.RelationDb) is not { IsDatabase: true }) PickRelationDb(db, p, done);
            else if (p.Type == NoteLogic.PRollup && p.RollupRelation == "") RollupDialog(db, p, done);
        }

        // ═════════ 관계형 ═════════
        private void PickRelationDb(NotePage db, NoteProp p, Action done)
        {
            var vm = Vm!;
            var dbs = vm.Data.Pages.Where(x => x.IsDatabase && !x.Trashed).OrderBy(x => x.Id == db.Id ? 0 : 1).ThenBy(NoteLogic.TitleOf).ToList();
            var w = SimpleDialog($"'{p.Name}' — 이을 데이터베이스", 380, 420);
            var list = new ListBox { BorderThickness = new Thickness(0), Margin = new Thickness(14, 4, 14, 4) };
            foreach (var x in dbs)
                list.Items.Add(new ListBoxItem { Tag = x, Padding = new Thickness(8, 6, 8, 6), IsSelected = x.Id == p.RelationDb,
                    Content = $"{NoteLogic.IconOf(x)}  {NoteLogic.TitleOf(x)}" + (x.Id == db.Id ? "  (이 데이터베이스)" : "") + $"  · {NoteLogic.RowsOf(vm.Data, x).Count()}개" });
            var ok = DialogButtons(w, () =>
            {
                if (list.SelectedItem is not ListBoxItem { Tag: NotePage t }) return false;
                if (p.RelationDb != t.Id) foreach (var r in NoteLogic.RowsOf(vm.Data, db)) r.Values.Remove(p.Id);   // 다른 곳을 이으면 예전 연결은 뜻이 없음
                p.RelationDb = t.Id;
                return true;
            });
            list.MouseDoubleClick += (_, _) => ok();
            ((DockPanel)w.Content).Children.Add(new TextBlock { Text = "이 속성으로 행을 이을 데이터베이스를 고르세요.", Foreground = Gray, Margin = new Thickness(16, 12, 16, 4) });
            ((DockPanel)w.Content).Children.Add(list);
            if (w.ShowDialog() == true) { MarkDirty(db); done(); }
        }

        private void RelationPopup(NotePage db, NotePage row, NoteProp p, FrameworkElement target, Action changed)
        {
            var vm = Vm!;
            if (NoteLogic.Find(vm.Data, p.RelationDb) is not { IsDatabase: true } other) { PickRelationDb(db, p, changed); return; }
            var pop = new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            var search = new TextBox { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 6) };
            var hint = new TextBlock { Text = $"{NoteLogic.TitleOf(other)}에서 찾기 · 새로 만들기", Foreground = Faint, Margin = new Thickness(8, 5, 0, 0), IsHitTestVisible = false };
            search.TextChanged += (_, _) => hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            var list = new StackPanel();
            bool touched = false;
            List<string> Cur() => NoteLogic.Multi(NoteLogic.Value(row, p.Id));
            void Fill()
            {
                list.Children.Clear();
                var q = search.Text.Trim();
                var cur = Cur();
                var rows = NoteLogic.RowsOf(vm.Data, other).Where(x => !x.Trashed && x.Id != row.Id)
                    .Where(x => q == "" || NoteLogic.TitleOf(x).Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => cur.Contains(x.Id) ? 0 : 1).Take(60).ToList();
                foreach (var x in rows)
                {
                    var cb = new CheckBox { IsChecked = cur.Contains(x.Id), Content = $"{NoteLogic.IconOf(x)}  {NoteLogic.TitleOf(x)}", Margin = new Thickness(2, 3, 2, 3), Cursor = Cursors.Hand };
                    var id = x.Id;
                    cb.Click += (_, _) =>
                    {
                        var c = Cur();
                        if (cb.IsChecked == true) { if (!c.Contains(id)) c.Add(id); } else c.Remove(id);
                        NoteLogic.SetValue(row, p.Id, string.Join(", ", c)); MarkDirty(row); touched = true;
                    };
                    list.Children.Add(cb);
                }
                if (rows.Count == 0) list.Children.Add(new TextBlock { Text = "없어요", Foreground = Faint, Margin = new Thickness(4) });
                if (q != "" && !NoteLogic.RowsOf(vm.Data, other).Any(x => x.Title == q))
                {
                    var add = SmallTextButton($"＋  '{q}' 새로 만들어 잇기");
                    add.HorizontalAlignment = HorizontalAlignment.Left;
                    add.Click += (_, _) =>
                    {
                        var nr = NoteLogic.AddRow(vm.Data, other, null, q);
                        var c = Cur(); c.Add(nr.Id);
                        NoteLogic.SetValue(row, p.Id, string.Join(", ", c)); MarkDirty(row); MarkDirty(other); touched = true;
                        search.Text = ""; Fill();
                    };
                    list.Children.Add(add);
                }
            }
            search.TextChanged += (_, _) => Fill();
            Fill();
            pop.Closed += (_, _) => { if (touched) changed(); };
            pop.Child = PopupCard(new StackPanel
            {
                Width = 300,
                Children = { new Grid { Children = { search, hint } }, new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } },
            });
            pop.Opened += (_, _) => search.Focus();
            pop.IsOpen = true;
        }

        // ═════════ 롤업 ═════════
        private void RollupDialog(NotePage db, NoteProp p, Action done)
        {
            var vm = Vm!;
            var rels = db.Props.Where(x => x.Type == NoteLogic.PRelation).ToList();
            if (rels.Count == 0)
            {
                MessageBox.Show(Window.GetWindow(this), "롤업은 관계형 속성으로 이은 행들의 값을 모아 계산해요.\n먼저 관계형 속성을 만들어 주세요.", "롤업");
                return;
            }
            var w = SimpleDialog($"'{p.Name}' — 롤업 설정", 420, 330);
            var relBox = new ComboBox { ItemsSource = rels.Select(r => r.Name).ToList(), SelectedIndex = Math.Max(0, rels.FindIndex(r => r.Id == p.RollupRelation)), Margin = new Thickness(0, 2, 0, 10) };
            var propBox = new ComboBox { Margin = new Thickness(0, 2, 0, 10) };
            var fnBox = new ComboBox { ItemsSource = NoteLogic.CalcFns.Where(f => f != "없음").ToList(), Margin = new Thickness(0, 2, 0, 10) };
            List<(string Id, string Name)> targets = new();
            void FillProps()
            {
                var rel = rels[Math.Max(0, relBox.SelectedIndex)];
                var other = NoteLogic.Find(vm.Data, rel.RelationDb);
                targets = new() { ("title", "이름") };
                if (other != null) targets.AddRange(other.Props.Select(x => (x.Id, $"{NoteLogic.PropTypeIcon(x.Type)} {x.Name}")));
                propBox.ItemsSource = targets.Select(t => t.Name).ToList();
                propBox.SelectedIndex = Math.Max(0, targets.FindIndex(t => t.Id == p.RollupProp));
            }
            relBox.SelectionChanged += (_, _) => FillProps();
            FillProps();
            fnBox.SelectedItem = NoteLogic.CalcFns.Contains(p.RollupFn) && p.RollupFn != "없음" ? p.RollupFn : "개수";
            var body = new StackPanel { Margin = new Thickness(18, 14, 18, 4) };
            body.Children.Add(new TextBlock { Text = "관계형 속성", Foreground = Gray }); body.Children.Add(relBox);
            body.Children.Add(new TextBlock { Text = "저쪽 속성", Foreground = Gray }); body.Children.Add(propBox);
            body.Children.Add(new TextBlock { Text = "계산", Foreground = Gray }); body.Children.Add(fnBox);
            DialogButtons(w, () =>
            {
                p.RollupRelation = rels[Math.Max(0, relBox.SelectedIndex)].Id;
                p.RollupProp = targets[Math.Max(0, propBox.SelectedIndex)].Id;
                p.RollupFn = fnBox.SelectedItem as string ?? "개수";
                return true;
            });
            ((DockPanel)w.Content).Children.Add(body);
            if (w.ShowDialog() == true) { MarkDirty(db); done(); }
        }

        // ═════════ 수식 ═════════
        private void FormulaDialog(NotePage db, NoteProp p, Action done)
        {
            var vm = Vm!;
            NoteLogic.Compute(vm.Data, db);
            var sample = NoteLogic.RowsOf(vm.Data, db).FirstOrDefault(r => !r.Trashed);
            var w = SimpleDialog($"'{p.Name}' — 수식", 640, 560);
            var box = new TextBox
            {
                Text = p.Formula, FontFamily = Mono, FontSize = 14, Padding = new Thickness(8), AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 64,
                BorderBrush = Br("#E3E2E0"), Margin = new Thickness(0, 4, 0, 6),
            };
            var preview = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            void Preview()
            {
                if (sample == null) { preview.Text = "행이 없어서 미리 볼 수 없어요"; preview.Foreground = Gray; return; }
                if (box.Text.Trim() == "") { preview.Text = "수식을 쓰면 첫 행으로 미리 계산해요"; preview.Foreground = Gray; return; }
                var r = NoteFormula.Run(box.Text, vm.Data, db, sample);
                preview.Text = $"'{NoteLogic.TitleOf(sample)}' →  {r}";
                preview.Foreground = r.StartsWith("⚠") ? Br("#D44C47") : Br("#0F7B6C");
            }
            box.TextChanged += (_, _) => Preview();
            Preview();
            void Insert(string t)
            {
                var at = box.CaretIndex;
                box.Text = box.Text.Insert(at, t);
                box.CaretIndex = at + t.Length;
                box.Focus();
            }
            // 속성 넣기
            var props = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            foreach (var x in db.Props.Where(x => x.Id != p.Id).Select(x => x.Name).Prepend("이름"))
            {
                var b = SmallTextButton(x);
                var name = x;
                b.Click += (_, _) => Insert($"prop(\"{name}\")");
                props.Children.Add(b);
            }
            // 함수 도움말
            var help = new StackPanel();
            foreach (var (name, hint) in NoteFormula.Help)
            {
                var b = new Button { Cursor = Cursors.Hand, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 3, 6, 3),
                    Content = new TextBlock { Inlines = { new System.Windows.Documents.Run(name) { FontFamily = Mono, Foreground = Ink }, new System.Windows.Documents.Run("   " + hint) { Foreground = Gray } } } };
                b.Template = LeftHoverTemplate("#F1F1EF");
                var ins = name.Split(' ')[0];
                ins = ins.Contains('(') ? ins[..(ins.IndexOf('(') + 1)] : ins + "(";
                b.Click += (_, _) => Insert(ins);
                help.Children.Add(b);
            }
            var body = new DockPanel { Margin = new Thickness(18, 12, 18, 4) };
            var top = new StackPanel();
            top.Children.Add(new TextBlock { Text = "예: prop(\"가격\") * prop(\"개수\")  ·  if(prop(\"완료\"), \"✅\", \"⏳\")  ·  dateBetween(prop(\"마감\"), today(), \"days\")", Foreground = Gray, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            top.Children.Add(box);
            top.Children.Add(preview);
            top.Children.Add(new TextBlock { Text = "속성 넣기", Foreground = Gray, FontSize = 12 });
            top.Children.Add(props);
            top.Children.Add(new TextBlock { Text = "함수 (누르면 넣기)", Foreground = Gray, FontSize = 12 });
            DockPanel.SetDock(top, Dock.Top);
            body.Children.Add(top);
            body.Children.Add(new ScrollViewer { Content = help, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            DialogButtons(w, () => { p.Formula = box.Text.Trim(); return true; });
            ((DockPanel)w.Content).Children.Add(body);
            w.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
            if (w.ShowDialog() == true) { MarkDirty(db); NoteLogic.Compute(vm.Data, db); done(); }
        }

        // ── 작은 창 부품 ──
        private Window SimpleDialog(string title, double width, double height) => new()
        {
            Title = title, Width = width, Height = height, Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Background = Brushes.White, FontFamily = BodyFont, ResizeMode = ResizeMode.CanResizeWithGrip,
            Content = new DockPanel { LastChildFill = true },
        };

        /// <summary>아래 "확인·취소" (확인: ok()가 true면 닫힘). 확인을 부르는 함수를 돌려줌</summary>
        private static Func<bool> DialogButtons(Window w, Func<bool> ok)
        {
            var yes = new Button { Content = "확인", Padding = new Thickness(18, 6, 18, 6), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var no = new Button { Content = "취소", Padding = new Thickness(18, 6, 18, 6), IsCancel = true };
            NotionDialog.Flat(yes, true); NotionDialog.Flat(no, false);
            bool Do() { if (!ok()) return false; w.DialogResult = true; return true; }
            yes.Click += (_, _) => Do();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14), Children = { yes, no } };
            DockPanel.SetDock(bar, Dock.Bottom);
            ((DockPanel)w.Content).Children.Add(bar);
            return Do;
        }
    }
}
