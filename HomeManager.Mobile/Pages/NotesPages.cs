using HomeManager.Core.Services;
using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;
using HomeManager.Notes;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

// ═══════════════════════════════ 노트 (폰: 보기 + 간단한 편집) ═══════════════════════════════
// PC 의 노션 같은 노트와 같은 pages.json 을 씀. 폰에서는 글 고치기·할 일 체크·블록 추가·하위 페이지·DB 행 보기까지.
public static class NotesStore
{
	private static LifeStore<NoteData>? _store;
	public static LifeStore<NoteData> Store => _store ??= new(NoteLogic.FileName);
	public static NoteData Data => Store.Data;
	public static void Save(string label) => Store.Save(label);
}

/// <summary>페이지 목록 (트리를 들여쓰기한 목록 + 찾기)</summary>
public class NotesPage : ContentPage
{
	private readonly VerticalStackLayout _list = new() { Spacing = 0 };
	private readonly Entry _search = new() { Placeholder = "페이지·내용 찾기", FontSize = 14.5, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
	private static readonly HashSet<string> Open = new();

	public static Page Create() => new NotesPage();

	public NotesPage()
	{
		Title = "노트";
		Shell.SetNavBarIsVisible(this, true);
		Shell.SetTabBarIsVisible(this, false);
		Desktop.Fit(this);
		_search.TextChanged += (_, _) => Draw();
		ToolbarItems.Add(new ToolbarItem { Text = "새 페이지", Command = new Command(async () => await NewPage("")) });
		var scroll = new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(0, 6, 0, 90), Children = { Pad(Box(_search), 16, 4, 8), Card(_list) } } };
		Content = new Grid { Children = { scroll, Fab(new Command(async () => await NewPage(""))) } };
	}

	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += Reload; Reload(); }
	protected override void OnDisappearing() { AppState.Changed -= Reload; base.OnDisappearing(); }
	private void Reload() => MainThread.BeginInvokeOnMainThread(() => { NotesStore.Store.ReloadIfChanged(); Draw(); });

	private async Task NewPage(string parentId)
	{
		var title = await DisplayPromptAsync("새 페이지", "제목", "만들기", "취소", "제목 없음");
		if (title == null) return;
		var p = NoteLogic.NewPage(NotesStore.Data, parentId, title.Trim());
		NotesStore.Save($"노트 추가: {NoteLogic.TitleOf(p)}");
		if (parentId != "") Open.Add(parentId);
		await VmPage.Push(new NoteViewPage(p.Id));
	}

	private void Draw()
	{
		_list.Children.Clear();
		var d = NotesStore.Data;
		NoteLogic.EnsureWelcome(d);
		var q = (_search.Text ?? "").Trim();
		if (q != "")
		{
			var found = NoteLogic.Search(d, q);
			if (found.Count == 0) _list.Children.Add(Pad(Hint("찾은 페이지가 없어요"), 4, 8, 8));
			foreach (var (p, snip) in found) _list.Children.Add(Row(p, 0, snip));
			return;
		}
		var favs = d.Pages.Where(p => p.Favorite && !p.Trashed).ToList();
		if (favs.Count > 0)
		{
			_list.Children.Add(Pad(Hint("즐겨찾기"), 4, 4, 2));
			foreach (var p in favs) _list.Children.Add(Row(p, 0));
			_list.Children.Add(Pad(Hint("페이지"), 4, 10, 2));
		}
		void Add(string parent, int depth)
		{
			foreach (var p in NoteLogic.TreeChildren(d, parent))
			{
				_list.Children.Add(Row(p, depth));
				if (Open.Contains(p.Id) && !p.IsDatabase) Add(p.Id, depth + 1);
			}
		}
		Add("", 0);
		if (_list.Children.Count == 0) _list.Children.Add(Pad(Hint("아직 페이지가 없어요. + 로 만들어요"), 4, 8, 8));
	}

	private View Row(NotePage p, int depth, string snippet = "")
	{
		var d = NotesStore.Data;
		bool hasKids = !p.IsDatabase && NoteLogic.TreeChildren(d, p.Id).Any();
		var arrow = new Label { Text = hasKids ? (Open.Contains(p.Id) ? "▾" : "▸") : "", FontSize = 14, TextColor = Col("Sub"), WidthRequest = 22, VerticalTextAlignment = TextAlignment.Center, HorizontalTextAlignment = TextAlignment.Center };
		if (hasKids)
		{
			var t = new TapGestureRecognizer();
			t.Tapped += (_, _) => { if (!Open.Remove(p.Id)) Open.Add(p.Id); Draw(); };
			arrow.GestureRecognizers.Add(t);
		}
		var title = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Text($"{NoteLogic.IconOf(p)}  {NoteLogic.TitleOf(p)}", 15) } };
		if (snippet != "") title.Children.Add(new Label { Text = snippet, Style = Sty("SubText"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, Padding = new Thickness(depth * 18, 9, 0, 9) };
		g.Add(arrow, 0); g.Add(title, 1);
		var tap = new TapGestureRecognizer();
		tap.Tapped += async (_, _) => await VmPage.Push(new NoteViewPage(p.Id));
		title.GestureRecognizers.Add(tap);
		return g;
	}
}

/// <summary>페이지 한 장: 블록 보기·고치기. 데이터베이스면 행 목록</summary>
public class NoteViewPage : ContentPage
{
	private readonly string _id;
	private readonly VerticalStackLayout _body = new() { Spacing = 2, Padding = new Thickness(18, 10, 18, 90) };
	private bool _dirty;
	private List<NoteBlock>? _blocksRef;

	public NoteViewPage(string id)
	{
		_id = id;
		Shell.SetNavBarIsVisible(this, true);
		Shell.SetTabBarIsVisible(this, false);
		Desktop.Fit(this);
		ToolbarItems.Add(new ToolbarItem { Text = "⋯", Command = new Command(async () => await Menu()) });
		Content = new ScrollView { Content = _body };
	}

	private NotePage? Page => NoteLogic.Find(NotesStore.Data, _id);

	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += Reload; SyncCenter.BeforeSync += FlushSync; Draw(); }
	protected override void OnDisappearing() { AppState.Changed -= Reload; SyncCenter.BeforeSync -= FlushSync; Flush(); base.OnDisappearing(); }
	private void FlushSync() => MainThread.BeginInvokeOnMainThread(Flush);
	private void Reload() => MainThread.BeginInvokeOnMainThread(() =>
	{
		if (_dirty) return;   // 고치는 중이면 덮어쓰지 않음
		NotesStore.Store.ReloadIfChanged();
		if (!ReferenceEquals(Page?.Blocks, _blocksRef)) Draw();
	});

	private void Changed() { _dirty = true; if (Page is { } p) NoteLogic.Touch(p); }
	private void Flush()
	{
		if (!_dirty) return;
		_dirty = false;
		if (Page is { } p) NotesStore.Save($"노트 수정: {NoteLogic.TitleOf(p)}");
	}

	private void Draw()
	{
		_body.Children.Clear();
		var p = Page;
		if (p == null || p.Trashed) { Title = "노트"; _body.Children.Add(Hint("지워진 페이지예요")); return; }
		_blocksRef = p.Blocks;
		var d = NotesStore.Data;
		Title = NoteLogic.TitleOf(p);
		var path = NoteLogic.PathOf(d, p);
		if (path.Count > 1) _body.Children.Add(new Label { Text = string.Join(" / ", path.SkipLast(1).Select(NoteLogic.TitleOf)), Style = Sty("SubText"), Margin = new Thickness(0, 0, 0, 4) });
		if (p.Icon != "") _body.Children.Add(new Label { Text = p.Icon, FontSize = 40 });
		var title = new NoteEditor { Text = p.Title, Placeholder = "제목 없음", FontSize = 26, FontAttributes = FontAttributes.Bold, AutoSize = EditorAutoSizeOption.TextChanges, BackgroundColor = Colors.Transparent };
		title.TextChanged += (_, e) => { p.Title = (e.NewTextValue ?? "").Replace("\n", " "); Title = NoteLogic.TitleOf(p); Changed(); };
		title.Unfocused += (_, _) => Flush();
		_body.Children.Add(title);
		// 댓글
		foreach (var c in p.Comments.OrderBy(c => c.Time))
			_body.Children.Add(new Border
			{
				Stroke = Col("Line"), StrokeThickness = 0.5, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(10, 6), Margin = new Thickness(0, 0, 0, 4),
				Content = new VerticalStackLayout { Children = {
					new Label { Text = $"💬 {c.Who} · {NoteLogic.Ago(c.Time)}", FontSize = 12, TextColor = Col("Sub") },
					new Label { Text = Inline.Plain(c.Text), FontSize = 14.5 } } },
			});

		// 데이터베이스 행이면 속성
		if (NoteLogic.Find(d, p.ParentId) is { IsDatabase: true } parentDb)
		{
			var props = new VerticalStackLayout { Spacing = 4, Margin = new Thickness(0, 0, 0, 8) };
			NoteLogic.Compute(d, parentDb);   // 수식·롤업·만든 때
			foreach (var pr in parentDb.Props)
			{
				var v = NoteLogic.Display(pr, NoteLogic.Value(p, pr.Id));
				var g = new Grid { ColumnDefinitions = { new(new GridLength(96)), new(GridLength.Star) } };
				g.Add(new Label { Text = $"{NoteLogic.PropTypeIcon(pr.Type)} {pr.Name}", Style = Sty("SubText") }, 0);
				var val = new Label { Text = v == "" ? "비어 있음" : v, FontSize = 14, TextColor = v == "" ? Col("Sub") : Col("Text") };
				var t = new TapGestureRecognizer();
				var prop = pr;
				t.Tapped += async (_, _) => await EditProp(p, prop);
				val.GestureRecognizers.Add(t);
				g.Add(val, 1);
				props.Children.Add(g);
			}
			_body.Children.Add(props);
			_body.Children.Add(new BoxView { HeightRequest = 1, Color = Col("Line"), Margin = new Thickness(0, 0, 0, 8) });
		}

		if (p.IsDatabase) { DrawDatabase(p); return; }

		if (p.Locked) _body.Children.Add(new Label { Text = "🔒 잠긴 페이지 (PC 페이지 메뉴에서 풀 수 있어요)", FontSize = 12.5, TextColor = Col("Sub"), Margin = new Thickness(0, 0, 0, 6) });
		var hidden = NoteLogic.Hidden(p.Blocks);
		for (int i = 0; i < p.Blocks.Count; i++)
			if (!hidden[i]) _body.Children.Add(BlockView(p, p.Blocks[i], i));
		// 빈 페이지: 템플릿으로 시작
		if (!p.Locked && (p.Blocks.Count == 0 || (p.Blocks.Count == 1 && p.Blocks[0].Type == NoteLogic.Text && p.Blocks[0].Text == "")))
		{
			_body.Children.Add(new Label { Text = "템플릿으로 시작하기", FontSize = 13, TextColor = Col("Sub"), Margin = new Thickness(0, 8, 0, 2) });
			foreach (var t in NoteLogic.Templates)
			{
				var tb = new Button { Text = $"{t.Icon}  {t.Name}", Style = Sty("Small"), HorizontalOptions = LayoutOptions.Start };
				var tt = t;
				tb.Clicked += (_, _) =>
				{
					p.Blocks.Clear(); p.Blocks.AddRange(tt.Make());
					if (p.Icon == "") p.Icon = tt.Icon;
					if (p.Title == "") p.Title = tt.Name;
					NoteLogic.Touch(p);
					NotesStore.Save($"노트 수정: {NoteLogic.TitleOf(p)}");
					Draw();
				};
				_body.Children.Add(tb);
			}
		}
		if (p.Locked)
		{
			foreach (var v in _body.Children.OfType<View>().SelectMany(Descend)) if (v is Editor ed) ed.IsReadOnly = true;
			return;
		}

		var add = new Button { Text = "+ 블록 추가", Style = Sty("Small"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 10, 0, 0) };
		add.Clicked += async (_, _) => await AddBlock(p, p.Blocks.Count);
		_body.Children.Add(add);
	}

	// ── 블록 하나 ──
	private View BlockView(NotePage p, NoteBlock b, int index)
	{
		var indent = b.Level * 20;
		View content;
		switch (b.Type)
		{
			case NoteLogic.Divider:
				content = new BoxView { HeightRequest = 1, Color = Col("Line"), Margin = new Thickness(0, 10) };
				break;
			case NoteLogic.Toc:
			{
				var toc = new VerticalStackLayout { Spacing = 2, Margin = new Thickness(0, 4) };
				foreach (var (h, depth) in NoteLogic.Headings(p))
					toc.Children.Add(new Label { Text = Inline.Plain(h.Text), FontSize = 14, TextColor = Col("Sub"), TextDecorations = TextDecorations.Underline, Margin = new Thickness(depth * 16, 2, 0, 2) });
				if (toc.Children.Count == 0) toc.Children.Add(new Label { Text = "목차 (제목 블록이 없어요)", FontSize = 14, TextColor = Col("Sub") });
				content = toc;
				break;
			}
			case NoteLogic.Image:
				var path = NoteImport.Resolve(b.Url);
				content = new VerticalStackLayout
				{
					Children =
					{
						new Image { Source = path.StartsWith("http") ? ImageSource.FromUri(new Uri(path)) : ImageSource.FromFile(path), Aspect = Aspect.AspectFit, MaximumHeightRequest = 360 },
						new Label { Text = b.Text, Style = Sty("SubText"), IsVisible = b.Text != "" },
					}
				};
				break;
			case NoteLogic.PageLink:
				var linked = NoteLogic.Find(NotesStore.Data, b.PageId);
				var lbl = new Label { Text = linked == null ? "📄 (없는 페이지)" : $"{NoteLogic.IconOf(linked)}  {NoteLogic.TitleOf(linked)}", FontSize = 15, TextDecorations = TextDecorations.Underline, Padding = new Thickness(0, 6) };
				if (linked != null) { var t = new TapGestureRecognizer(); t.Tapped += async (_, _) => { Flush(); await VmPage.Push(new NoteViewPage(linked.Id)); }; lbl.GestureRecognizers.Add(t); }
				content = lbl;
				break;
			case NoteLogic.Bookmark:
				var bm = new Label { Text = "🔗 " + (b.Text != "" ? b.Text : b.Url), FontSize = 14, TextColor = Col("Brand"), Padding = new Thickness(0, 6) };
				var bt = new TapGestureRecognizer(); bt.Tapped += async (_, _) => { try { await Launcher.OpenAsync(b.Url); } catch { } }; bm.GestureRecognizers.Add(bt);
				content = bm;
				break;
			case NoteLogic.Table:
				var grid = new Grid { ColumnSpacing = 0, RowSpacing = 0 };
				var cols = b.Rows.Count == 0 ? 0 : b.Rows.Max(r => r.Count);
				for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new(GridLength.Auto));
				for (int r = 0; r < b.Rows.Count; r++)
				{
					grid.RowDefinitions.Add(new(GridLength.Auto));
					for (int c = 0; c < cols; c++)
					{
						var cell = c < b.Rows[r].Count ? b.Rows[r][c] : "";
						grid.Add(new Border { Stroke = Col("Line"), StrokeThickness = 0.5, Padding = new Thickness(8, 5), BackgroundColor = r == 0 && b.HeaderRow ? Color.FromArgb("#F7F6F3") : Colors.Transparent, Content = new Label { Text = Inline.Plain(cell), FontSize = 13.5, FontAttributes = r == 0 && b.HeaderRow ? FontAttributes.Bold : FontAttributes.None } }, c, r);
					}
				}
				content = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = grid, Margin = new Thickness(0, 4) };
				break;
			default:
				content = TextBlock(p, b, index);
				break;
		}
		content.Margin = new Thickness(indent + content.Margin.Left, content.Margin.Top, content.Margin.Right, content.Margin.Bottom);
		var hold = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
		hold.Tapped += async (_, _) => { if (!p.Locked) await BlockMenu(p, b); };
		content.GestureRecognizers.Add(hold);
		return content;
	}

	static IEnumerable<View> Descend(View v)
	{
		yield return v;
		if (v is Layout l) foreach (var c in l.Children.OfType<View>()) foreach (var x in Descend(c)) yield return x;
		else if (v is ContentView cv && cv.Content != null) foreach (var x in Descend(cv.Content)) yield return x;
		else if (v is Border bd && bd.Content != null) foreach (var x in Descend(bd.Content)) yield return x;
	}

	private View TextBlock(NotePage p, NoteBlock b, int index)
	{
		var (size, bold) = b.Type switch { NoteLogic.H1 => (24.0, true), NoteLogic.H2 => (20.0, true), NoteLogic.H3 => (17.0, true), _ => (15.5, false) };
		var ed = new NoteEditor
		{
			Text = b.Text, Placeholder = b.Type == NoteLogic.Text ? "" : NoteLogic.Placeholder(b), FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
			AutoSize = EditorAutoSizeOption.TextChanges, BackgroundColor = Colors.Transparent,
			FontFamily = b.Type == NoteLogic.Code ? "monospace" : null,
		};
		if (b.Type == NoteLogic.Todo && b.Checked) { ed.TextColor = Col("Sub"); }
		ed.TextChanged += (_, e) => { b.Text = e.NewTextValue ?? ""; Changed(); };
		ed.Unfocused += (_, _) => Flush();

		// 꾸밈 글(**굵게** 등)이 있으면 읽기 모양을 보여주고, 누르면 고치기
		View main = ed;
		if (b.Text != Inline.Plain(b.Text) && b.Type != NoteLogic.Code)
		{
			var fs = new FormattedString();
			foreach (var s in Inline.Parse(b.Text))
				fs.Spans.Add(new Span
				{
					Text = s.Text, FontSize = size,
					FontAttributes = (s.Bold || bold ? FontAttributes.Bold : 0) | (s.Italic ? FontAttributes.Italic : 0),
					TextDecorations = (s.Strike ? TextDecorations.Strikethrough : 0) | (s.Underline || s.Link != "" ? TextDecorations.Underline : 0),
					TextColor = s.Link != "" ? Col("Brand") : s.Code ? Color.FromArgb("#EB5757") : null,
					BackgroundColor = s.Code ? Color.FromArgb("#F1F1EF") : null,
				});
			var view = new Label { FormattedText = fs, Padding = new Thickness(4, 8) };
			var grid = new Grid { Children = { ed, view } };
			ed.Opacity = 0;
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => { view.IsVisible = false; ed.Opacity = 1; ed.Focus(); };
			view.GestureRecognizers.Add(tap);
			ed.Unfocused += (_, _) => { ed.Opacity = 0; view.IsVisible = true; };
			main = grid;
		}

		string? lead = b.Type switch
		{
			NoteLogic.Bullet => "•",
			NoteLogic.Number => NoteLogic.NumberOf(p.Blocks, index) + ".",
			NoteLogic.Toggle => b.Collapsed ? "▸" : "▾",
			NoteLogic.Callout => b.Emoji != "" ? b.Emoji : "💡",
			_ => null,
		};
		if (b.Type == NoteLogic.Todo)
		{
			var cb = new CheckBox { IsChecked = b.Checked, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, -8, 0, 0) };
			cb.CheckedChanged += (_, e) => { b.Checked = e.Value; Changed(); Flush(); ed.TextColor = e.Value ? Col("Sub") : Col("Text"); };
			return Line(cb, main);
		}
		if (lead != null)
		{
			var l = new Label { Text = lead, FontSize = 15.5, WidthRequest = 26, HorizontalTextAlignment = TextAlignment.Center, Padding = new Thickness(0, 9, 0, 0) };
			if (b.Type == NoteLogic.Toggle)
			{
				var t = new TapGestureRecognizer();
				t.Tapped += (_, _) => { b.Collapsed = !b.Collapsed; Changed(); Flush(); Draw(); };
				l.GestureRecognizers.Add(t);
			}
			var row = Line(l, main);
			if (b.Type == NoteLogic.Callout) return new Border { Content = row, BackgroundColor = Color.FromArgb("#F1F1EF"), StrokeThickness = 0, Padding = new Thickness(6, 2), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 } };
			return row;
		}
		if (b.Type == NoteLogic.Quote)
			return new Grid { ColumnDefinitions = { new(new GridLength(3)), new(GridLength.Star) }, ColumnSpacing = 10, Children = { new BoxView { Color = Col("Text") } , Wrap(main, 1) } };
		if (b.Type == NoteLogic.Code)
			return new Border { Content = main, BackgroundColor = Color.FromArgb("#F7F6F3"), StrokeThickness = 0, Padding = new Thickness(8, 4) };
		return main;
	}

	private static View Wrap(View v, int col) { Grid.SetColumn(v, col); return v; }
	private static Grid Line(View lead, View main)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		g.Add(lead, 0); g.Add(main, 1);
		return g;
	}

	// ── 블록 추가·메뉴 ──
	private static readonly (string Type, string Name)[] AddKinds =
	{
		(NoteLogic.Text, "글"), (NoteLogic.H1, "제목 1"), (NoteLogic.H2, "제목 2"), (NoteLogic.H3, "제목 3"), (NoteLogic.Todo, "할 일"),
		(NoteLogic.Bullet, "글머리표"), (NoteLogic.Number, "번호 목록"), (NoteLogic.Toggle, "토글"), (NoteLogic.Quote, "인용"),
		(NoteLogic.Callout, "콜아웃"), (NoteLogic.Code, "코드"), (NoteLogic.Divider, "구분선"), (NoteLogic.Toc, "목차"), (NoteLogic.PageLink, "하위 페이지"),
	};

	private async Task AddBlock(NotePage p, int at)
	{
		var pick = await DisplayActionSheet("블록 추가", "취소", null, AddKinds.Select(k => k.Name).ToArray());
		var kind = AddKinds.FirstOrDefault(k => k.Name == pick);
		if (kind.Type == null) return;
		Flush();
		if (kind.Type == NoteLogic.PageLink)
		{
			var title = await DisplayPromptAsync("하위 페이지", "제목", "만들기", "취소", "제목 없음");
			if (title == null) return;
			var child = NoteLogic.NewPage(NotesStore.Data, p.Id, title.Trim());   // 부모 페이지에 링크 블록이 자동으로 붙음
			NotesStore.Save($"노트 추가: {NoteLogic.TitleOf(child)}");
			await VmPage.Push(new NoteViewPage(child.Id));
			return;
		}
		var b = new NoteBlock { Type = kind.Type };
		p.Blocks.Insert(Math.Min(at, p.Blocks.Count), b);
		Changed(); Flush(); Draw();
		if (NoteLogic.IsTextual(b.Type)) FocusBlock(b);
	}

	private void FocusBlock(NoteBlock b)
	{
		// 마지막에 넣은 블록의 입력 칸에 커서
		var eds = _body.Children.Reverse().Select(FindEditor).FirstOrDefault(e => e != null);
		eds?.Focus();
	}
	private static Editor? FindEditor(IView v) => v switch
	{
		Editor e => e,
		Layout l => l.Children.Select(FindEditor).FirstOrDefault(e => e != null),
		Border bd when bd.Content != null => FindEditor(bd.Content),
		_ => null,
	};

	private async Task BlockMenu(NotePage p, NoteBlock b)
	{
		var i = p.Blocks.IndexOf(b);
		if (i < 0) return;
		var pick = await DisplayActionSheet("블록", "취소", "지우기", "아래에 블록 추가", "위로", "아래로", "들여쓰기", "내어쓰기", "종류 바꾸기");
		Flush();
		switch (pick)
		{
			case "지우기": NoteLogic.RemoveBlock(p, i); break;
			case "아래에 블록 추가": await AddBlock(p, i + 1 + NoteLogic.SubtreeCount(p.Blocks, i)); return;
			case "위로": if (i > 0) NoteLogic.MoveBlock(p.Blocks, i, i - 1); break;
			case "아래로":
				var end = i + 1 + NoteLogic.SubtreeCount(p.Blocks, i);
				if (end < p.Blocks.Count) NoteLogic.MoveBlock(p.Blocks, i, end + 1 + NoteLogic.SubtreeCount(p.Blocks, end));
				break;
			case "들여쓰기": NoteLogic.Indent(p.Blocks, i, 1); break;
			case "내어쓰기": NoteLogic.Indent(p.Blocks, i, -1); break;
			case "종류 바꾸기":
				if (!NoteLogic.IsTextual(b.Type)) return;
				var kinds = AddKinds.Where(k => k.Type is not (NoteLogic.Divider or NoteLogic.PageLink or NoteLogic.Toc)).ToArray();
				var to = await DisplayActionSheet("어떤 블록으로?", "취소", null, kinds.Select(k => k.Name).ToArray());
				var k2 = kinds.FirstOrDefault(k => k.Name == to);
				if (k2.Type == null) return;
				b.Type = k2.Type;
				break;
			default: return;
		}
		Changed(); Flush(); Draw();
	}

	// ── 데이터베이스: 행 목록 ──
	private void DrawDatabase(NotePage db)
	{
		var d = NotesStore.Data;
		var view = db.Views.FirstOrDefault(v => v.Kind is NoteLogic.VTable or NoteLogic.VList) ?? db.Views.FirstOrDefault() ?? new NoteView();
		var rows = NoteLogic.Query(d, db, view);
		var shown = db.Props.Where(p => !view.Hidden.Contains(p.Id)).Take(3).ToList();
		_body.Children.Add(new Label { Text = $"{rows.Count}개 · PC 에서 표·보드·달력으로 볼 수 있어요", Style = Sty("SubText"), Margin = new Thickness(0, 0, 0, 6) });
		var list = new VerticalStackLayout { Spacing = 0 };
		foreach (var r in rows)
		{
			var vals = string.Join(" · ", shown.Select(p => NoteLogic.Display(p, NoteLogic.Value(r, p.Id))).Where(s => s != ""));
			var row = new VerticalStackLayout { Padding = new Thickness(4, 10), Children = { Text($"{(r.Icon != "" ? r.Icon + " " : "")}{NoteLogic.TitleOf(r)}", 15, true) } };
			if (vals != "") row.Children.Add(new Label { Text = vals, Style = Sty("SubText"), MaxLines = 2 });
			var t = new TapGestureRecognizer();
			var rr = r;
			t.Tapped += async (_, _) => await VmPage.Push(new NoteViewPage(rr.Id));
			row.GestureRecognizers.Add(t);
			list.Children.Add(row);
			list.Children.Add(new BoxView { HeightRequest = 1, Color = Col("Line") });
		}
		_body.Children.Add(list);
		var add = new Button { Text = "+ 새 행", Style = Sty("Small"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 10, 0, 0) };
		add.Clicked += async (_, _) =>
		{
			var title = await DisplayPromptAsync("새 행", "이름", "만들기", "취소");
			if (title == null) return;
			var r = NoteLogic.AddRow(d, db, view, title.Trim());
			NotesStore.Save($"노트 추가: {NoteLogic.TitleOf(r)}");
			Draw();
		};
		_body.Children.Add(add);
	}

	private async Task EditProp(NotePage row, NoteProp pr)
	{
		var cur = NoteLogic.Value(row, pr.Id);
		string? nv;
		if (NoteLogic.IsComputed(pr.Type)) { await DisplayAlert(pr.Name, (pr.Type == NoteLogic.PFormula && pr.Formula != "" ? $"수식: {pr.Formula}\n\n" : "") + "계산되는 칸이라 고칠 수 없어요. (수식·롤업 설정은 PC에서)", "확인"); return; }
		switch (pr.Type)
		{
			case NoteLogic.PRelation:
				if (NoteLogic.Find(NotesStore.Data, pr.RelationDb) is not { IsDatabase: true } other) { await DisplayAlert(pr.Name, "이을 데이터베이스는 PC에서 정해 주세요.", "확인"); return; }
				var linked = NoteLogic.Multi(cur);
				var cands = NoteLogic.RowsOf(NotesStore.Data, other).Where(x => !x.Trashed && x.Id != row.Id).Take(40).ToList();
				var choice = await DisplayActionSheet(pr.Name + " (누르면 잇고 끊기)", "취소", null, cands.Select(x => (linked.Contains(x.Id) ? "✓ " : "   ") + NoteLogic.TitleOf(x)).ToArray());
				if (choice == null || choice == "취소") return;
				var hit = cands[Array.IndexOf(cands.Select(x => (linked.Contains(x.Id) ? "✓ " : "   ") + NoteLogic.TitleOf(x)).ToArray(), choice)];
				if (!linked.Remove(hit.Id)) linked.Add(hit.Id);
				nv = string.Join(", ", linked);
				break;
			case NoteLogic.PCheck: nv = cur == "true" ? "" : "true"; break;
			case NoteLogic.PSelect:
				var pick = await DisplayActionSheet(pr.Name, "취소", "비우기", pr.Options.ToArray());
				nv = pick == "비우기" ? "" : pick == null || pick == "취소" ? null : pick;
				break;
			case NoteLogic.PMulti:
				var on = NoteLogic.Multi(cur);
				var opts = pr.Options.Select(o => (on.Contains(o) ? "✓ " : "   ") + o).ToArray();
				var m = await DisplayActionSheet(pr.Name + " (누르면 켜고 끄기)", "취소", null, opts);
				if (m == null || m == "취소") return;
				var o2 = m[3..];
				if (!on.Remove(o2)) on.Add(o2);
				nv = string.Join(", ", on);
				break;
			default:
				nv = await DisplayPromptAsync(pr.Name, pr.Type == NoteLogic.PDate ? "예: 2026-12-24 또는 2026-12-24 19:00" : "", "저장", "취소", initialValue: cur,
					keyboard: pr.Type == NoteLogic.PNumber ? Keyboard.Numeric : pr.Type == NoteLogic.PEmail ? Keyboard.Email : pr.Type == NoteLogic.PPhone ? Keyboard.Telephone : pr.Type == NoteLogic.PUrl ? Keyboard.Url : Keyboard.Default);
				if (nv != null && pr.Type == NoteLogic.PDate && nv.Trim() != "" && NoteImport.NormDate(nv.Trim()) is { } nd) nv = nd;
				break;
		}
		if (nv == null) return;
		NoteLogic.SetValue(row, pr.Id, nv.Trim());
		Changed(); Flush(); Draw();
	}

	// ── 페이지 메뉴 ──
	private async Task Menu()
	{
		var p = Page;
		if (p == null) return;
		var pick = await DisplayActionSheet(NoteLogic.TitleOf(p), "취소", "휴지통으로", p.Favorite ? "즐겨찾기 빼기" : "즐겨찾기", "하위 페이지 만들기", "댓글 쓰기", "마크다운 복사");
		Flush();
		switch (pick)
		{
			case "즐겨찾기 빼기": case "즐겨찾기":
				p.Favorite = !p.Favorite; NotesStore.Save($"노트 수정: {NoteLogic.TitleOf(p)}"); break;
			case "하위 페이지 만들기":
				var title = await DisplayPromptAsync("하위 페이지", "제목", "만들기", "취소", "제목 없음");
				if (title == null) return;
				var child = p.IsDatabase ? NoteLogic.AddRow(NotesStore.Data, p, null, title.Trim()) : NoteLogic.NewPage(NotesStore.Data, p.Id, title.Trim());
				NotesStore.Save($"노트 추가: {NoteLogic.TitleOf(child)}");
				await VmPage.Push(new NoteViewPage(child.Id));
				return;
			case "댓글 쓰기":
				var text = await DisplayPromptAsync("댓글", "", "올리기", "취소");
				if (string.IsNullOrWhiteSpace(text)) return;
				NoteLogic.AddComment(p, text);
				NotesStore.Save($"노트 댓글: {NoteLogic.TitleOf(p)}");
				break;
			case "마크다운 복사":
				await Clipboard.SetTextAsync(NoteLogic.ToMarkdown(NotesStore.Data, p));
				Toast.Show("마크다운으로 복사했어요");
				return;
			case "휴지통으로":
				if (!await DisplayAlert("휴지통으로", $"'{NoteLogic.TitleOf(p)}' 와 하위 페이지를 휴지통으로 옮길까요? PC 에서 되살릴 수 있어요.", "옮기기", "취소")) return;
				NoteLogic.Trash(NotesStore.Data, p);
				NotesStore.Save($"노트 삭제: {NoteLogic.TitleOf(p)}");
				await VmPage.Pop();
				return;
			default: return;
		}
		Draw();
	}
}

/// <summary>노트 글 칸: 안드로이드 기본 밑줄·테두리 없이 (노션처럼 글만 보이게)</summary>
public class NoteEditor : Editor
{
	static NoteEditor()
	{
		Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("HmNoteEditor", (h, v) =>
		{
			if (v is not NoteEditor) return;
#if ANDROID
			h.PlatformView.Background = null;
			h.PlatformView.SetPadding(4, 6, 4, 6);
#elif MACCATALYST || IOS
			h.PlatformView.BackgroundColor = UIKit.UIColor.Clear;
#endif
		});
	}
}
