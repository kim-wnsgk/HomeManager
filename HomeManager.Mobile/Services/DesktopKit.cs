using Microsoft.Maui.Controls.Shapes;
using System.Collections;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 맥 전용 화면 부품. PC(WPF) 스타일(HomeManager.Shell/Resources/Styles.xaml)을 그대로 옮김.
/// 맥 전용 화면(Pages/Desktop/*)은 이 부품만 써서 PC와 같은 모양을 냄. 폰 화면에서는 쓰지 않음.
/// </summary>
public static class DK
{
	// ── 색 (PC Styles.xaml과 같은 값) ──
	public static readonly Color Primary = Color.FromArgb("#3D63DD");
	public static readonly Color PrimaryLight = Color.FromArgb("#EEF2FD");
	public static readonly Color Accent = Color.FromArgb("#F0A500");
	public static readonly Color Bg = Color.FromArgb("#F3F5F9");
	public static readonly Color Text = Color.FromArgb("#1F2937");
	public static readonly Color Sub = Color.FromArgb("#6B7280");
	public static readonly Color Line = Color.FromArgb("#E5E8EE");
	public static readonly Color CardLine = Color.FromArgb("#EBEEF3");
	public static readonly Color FieldLine = Color.FromArgb("#D7DCE4");
	public static readonly Color ButtonLine = Color.FromArgb("#D5DAE1");
	public static readonly Color Hover = Color.FromArgb("#F1F4FA");
	public static readonly Color Error = Color.FromArgb("#E74C3C");
	public static readonly Color Warning = Color.FromArgb("#F39C12");
	public static readonly Color Success = Color.FromArgb("#27AE60");
	public static readonly Color Expense = Color.FromArgb("#E5484D");
	public static readonly Color Income = Color.FromArgb("#12A26B");
	public static readonly Color CardPay = Color.FromArgb("#7C5CD6");
	public static readonly Color HeaderBg = Color.FromArgb("#F3F5F8");
	public static readonly Color RowAlt = Color.FromArgb("#FAFBFC");
	public static readonly Color RowLine = Color.FromArgb("#EEF1F5");

	// ── 글자 ──
	/// <summary>PC SectionTitle: 20 굵게</summary>
	public static Label SectionTitle(string t) => new() { Text = t, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Text, Margin = new Thickness(0, 0, 0, 16) };
	/// <summary>PC CardTitle: 15 굵게, 아래 12</summary>
	public static Label CardTitle(string t) => new() { Text = t, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Text, Margin = new Thickness(0, 0, 0, 12) };
	/// <summary>PC FieldLabel: 12 회색, 위 10 아래 4</summary>
	public static Label FieldLabel(string t) => new() { Text = t, FontSize = 12, TextColor = Sub, Margin = new Thickness(0, 10, 0, 4) };
	/// <summary>PC SubText: 12 회색</summary>
	public static Label SubText(string t) => new() { Text = t, FontSize = 12, TextColor = Sub, LineBreakMode = LineBreakMode.WordWrap };
	public static Label T(string t, double size = 13, bool bold = false, Color? color = null) =>
		new() { Text = t, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, TextColor = color ?? Text, VerticalOptions = LayoutOptions.Center };
	/// <summary>바인딩 글자</summary>
	public static Label B(string path, double size = 13, bool bold = false, Color? color = null, string? format = null)
	{
		var l = T("", size, bold, color);
		l.SetBinding(Label.TextProperty, new Binding(path, stringFormat: format));
		return l;
	}

	// ── 카드 ──
	/// <summary>PC Card: 흰 바탕, 둥글기 12, 테두리 #EBEEF3, 안쪽 18, 옅은 그림자</summary>
	public static Border Card(View content, double padding = 18) => new()
	{
		BackgroundColor = Colors.White, Stroke = CardLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 },
		Padding = padding, Content = content,
		Shadow = new Shadow { Brush = Color.FromArgb("#1F2937"), Opacity = 0.05f, Radius = 14, Offset = new Point(0, 1) },
	};
	public static Border Card(params View[] children) => Card(Stack(0, children));

	public static VerticalStackLayout Stack(double spacing, params View[] children)
	{
		var s = new VerticalStackLayout { Spacing = spacing };
		foreach (var c in children) s.Add(c);
		return s;
	}
	public static HorizontalStackLayout Row(double spacing, params View[] children)
	{
		var s = new HorizontalStackLayout { Spacing = spacing };
		foreach (var c in children) s.Add(c);
		return s;
	}

	/// <summary>칸 너비를 정한 Grid. "*", "2*", "Auto", "120" 형식</summary>
	public static Grid Cols(string widths, double spacing = 0, params View[] children)
	{
		var g = new Grid { ColumnSpacing = spacing };
		foreach (var w in widths.Split(',')) g.ColumnDefinitions.Add(new ColumnDefinition(ParseLen(w.Trim())));
		for (int i = 0; i < children.Length; i++) g.Add(children[i], i, 0);
		return g;
	}
	public static GridLength ParseLen(string w) =>
		w == "Auto" ? GridLength.Auto : w.EndsWith('*') ? new GridLength(w == "*" ? 1 : double.Parse(w.TrimEnd('*')), GridUnitType.Star) : new GridLength(double.Parse(w));

	// ── 입력 ──
	/// <summary>PC InputBox: 흰 바탕, 테두리 #D7DCE4, 둥글기 8, 높이 34, 글자 13</summary>
	public static Border Input(View input)
	{
		var b = new Border
		{
			BackgroundColor = Colors.White, Stroke = FieldLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(10, 0), MinimumHeightRequest = 34, Content = input,
		};
		input.Focused += (_, _) => b.Stroke = Primary;
		input.Unfocused += (_, _) => b.Stroke = FieldLine;
		return b;
	}
	public static Border Entry(string path, string placeholder = "", Keyboard? kb = null, bool password = false)
	{
		var e = new Entry { FontSize = 13, Placeholder = placeholder, Keyboard = kb ?? Keyboard.Default, IsPassword = password, TextColor = Text, VerticalOptions = LayoutOptions.Center };
		e.SetBinding(Microsoft.Maui.Controls.Entry.TextProperty, path);
		return Input(e);
	}
	public static Border Editor(string path, string placeholder = "", double height = 90)
	{
		var e = new Editor { FontSize = 13, Placeholder = placeholder, TextColor = Text, HeightRequest = height };
		e.SetBinding(Microsoft.Maui.Controls.Editor.TextProperty, path);
		var b = Input(e); b.Padding = new Thickness(8, 4);
		return b;
	}
	public static Border Picker(string itemsPath, string selectedPath, string? display = null)
	{
		// 통장·카드(Opt) 목록은 종류별로 묶어 보여주는 GroupPicker
		if (display == "Display")
		{
			var gp = new GroupPicker { FontSize = 13 };
			gp.SetBinding(GroupPicker.ItemsSourceProperty, itemsPath);
			gp.SetBinding(GroupPicker.SelectedItemProperty, selectedPath);
			return Input(gp);
		}
		var p = new Picker { FontSize = 13, TextColor = Text, VerticalOptions = LayoutOptions.Center };
		p.SetBinding(Microsoft.Maui.Controls.Picker.ItemsSourceProperty, itemsPath);
		p.SetBinding(Microsoft.Maui.Controls.Picker.SelectedItemProperty, selectedPath);
		if (display != null) p.ItemDisplayBinding = new Binding(display);
		return Input(p);
	}
	public static Border Date(string path)
	{
		var d = new DatePicker { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = Text, VerticalOptions = LayoutOptions.Center };
		d.SetBinding(DatePicker.DateProperty, path);
		return Input(d);
	}
	/// <summary>라벨 + 입력칸 묶음</summary>
	public static View Field(string label, View input) => Stack(0, FieldLabel(label), input);

	// ── 버튼 ──
	/// <summary>PC PrimaryButton: 파란 바탕 흰 글씨, 둥글기 8</summary>
	public static Border PrimaryButton(string text, Action onTap, string? icon = null) =>
		ButtonCore(text, icon, Primary, Colors.White, null, Color.FromArgb("#3456C4"), onTap, bold: true);
	/// <summary>PC SecondaryButton: 흰 바탕, 회색 테두리</summary>
	public static Border SecondaryButton(string text, Action onTap, string? icon = null) =>
		ButtonCore(text, icon, Colors.White, Text, ButtonLine, Bg, onTap);
	/// <summary>PC LinkButton: 바탕 없이 파란 글씨</summary>
	public static Label LinkButton(string text, Action onTap)
	{
		var l = T(text, 13, false, Primary);
		Desktop.Tap(l, onTap, null);
		return l;
	}
	/// <summary>빨간 글씨 삭제 버튼 (흰 바탕)</summary>
	public static Border DangerButton(string text, Action onTap) =>
		ButtonCore(text, null, Colors.White, Expense, Color.FromArgb("#F3C2C4"), Color.FromArgb("#FDECEC"), onTap);

	private static Border ButtonCore(string text, string? icon, Color bg, Color fg, Color? stroke, Color hover, Action onTap, bool bold = false)
	{
		var row = new HorizontalStackLayout { Spacing = 7, HorizontalOptions = LayoutOptions.Center };
		if (icon != null) row.Add(Desktop.Icon(icon, fg, 13));
		row.Add(new Label { Text = text, FontSize = 13, TextColor = fg, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center });
		var b = new Border
		{
			BackgroundColor = bg, Stroke = stroke ?? Colors.Transparent, StrokeThickness = stroke == null ? 0 : 1,
			StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(14, 8), Content = row,
			HorizontalOptions = LayoutOptions.Start,
		};
		Desktop.Tap(b, onTap, hover);
		return b;
	}

	// ── 알약 선택 (PC SegRadio: 흰 바탕 테두리, 선택되면 파란 바탕 흰 글씨) ──
	/// <summary>고정 목록 알약. selected는 지금 값, onPick은 고를 때. 다시 그리려면 반환된 Refresh 호출</summary>
	public static (View View, Action<string> Refresh) Seg(IEnumerable<string> items, string selected, Action<string> onPick)
	{
		var list = items.ToList();
		// 몇 개 안 되면 한 줄(좁은 칸 안에서 줄바꿈 계산이 꼬여 세로로 서는 것 방지), 많으면 줄바꿈
		Layout row = list.Count <= 6 ? new HorizontalStackLayout() : new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		void draw(string sel)
		{
			row.Children.Clear();
			foreach (var it in list)
			{
				var on = it == sel;
				var b = new Border
				{
					BackgroundColor = on ? Primary : Colors.White, Stroke = on ? Primary : ButtonLine, StrokeThickness = 1,
					StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = new Thickness(14, 6), Margin = new Thickness(0, 0, 6, 6),
					Content = new Label { Text = it, FontSize = 13, TextColor = on ? Colors.White : Text, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None },
				};
				var v = it;
				Desktop.Tap(b, () => { onPick(v); draw(v); }, on ? null : Hover);
				row.Children.Add(b);
			}
		}
		draw(selected);
		return (row, draw);
	}

	// ── 왼쪽 하위 메뉴 (PC 설정 화면 왼쪽 목록 같은 것) ──
	public static (View View, Action<string> Select) SideList(IEnumerable<(string Key, string Title, string? Icon)> items, string selected, Action<string> onPick, double width = 180)
	{
		var stack = new VerticalStackLayout { Spacing = 2, WidthRequest = width };
		var list = items.ToList();
		void draw(string sel)
		{
			stack.Children.Clear();
			foreach (var (key, title, icon) in list)
			{
				var on = key == sel;
				var row = new HorizontalStackLayout { Spacing = 9 };
				if (icon != null) row.Add(Desktop.Icon(icon, on ? Primary : Sub, 15));
				row.Add(new Label { Text = title, FontSize = 13.5, TextColor = on ? Primary : Text, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center });
				var b = new Border
				{
					BackgroundColor = on ? PrimaryLight : Colors.Transparent, StrokeThickness = 0,
					StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(12, 9), Content = row,
				};
				var k = key;
				Desktop.Tap(b, () => { onPick(k); draw(k); }, on ? null : Hover);
				stack.Add(b);
			}
		}
		draw(selected);
		return (stack, draw);
	}

	// ── 표 (PC LedgerGrid: 머리줄 #F3F5F8, 줄 높이 34, 가로줄, 번갈아 #FAFBFC) ──
	public record Col(string Header, string Width, Func<object, View> Cell, TextAlignment Align = TextAlignment.Start);

	/// <summary>글자 칸 (값을 문자열로)</summary>
	public static Col TextCol(string header, string width, Func<object, string> value, TextAlignment align = TextAlignment.Start, Func<object, Color>? color = null, bool bold = false) =>
		new(header, width, o => new Label
		{
			Text = value(o), FontSize = 13, TextColor = color?.Invoke(o) ?? Text, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
			HorizontalTextAlignment = align, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation,
		}, align);

	/// <summary>
	/// 표 만들기. rows는 항목 목록, onOpen은 줄을 눌렀을 때(PC의 더블클릭). 다시 채우려면 반환된 Fill(rows) 호출.
	/// 줄 수가 많으면 scroll=true (표 안에서 스크롤)
	/// </summary>
	public static (View View, Action<IEnumerable> Fill) Table(IList<Col> cols, IEnumerable? rows = null, Action<object>? onOpen = null, string empty = "항목이 없어요.", bool scroll = false, double maxHeight = 0)
	{
		Grid header = RowGrid(cols);
		header.BackgroundColor = HeaderBg;
		for (int i = 0; i < cols.Count; i++)
			header.Add(new Label { Text = cols[i].Header, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Sub, HorizontalTextAlignment = cols[i].Align, VerticalOptions = LayoutOptions.Center }, i, 0);
		header.Padding = new Thickness(0, 8);

		var body = new VerticalStackLayout();
		var emptyLabel = new Label { Text = empty, FontSize = 12.5, TextColor = Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 18) };

		void fill(IEnumerable? items)
		{
			body.Children.Clear();
			int n = 0;
			foreach (var o in items ?? Array.Empty<object>())
			{
				var g = RowGrid(cols);
				g.MinimumHeightRequest = 34;
				var normal = n % 2 == 1 ? RowAlt : Colors.White;
				g.BackgroundColor = normal;
				for (int i = 0; i < cols.Count; i++) g.Add(cols[i].Cell(o), i, 0);
				var line = new BoxView { HeightRequest = 1, Color = RowLine };
				var cell = new VerticalStackLayout { Children = { g, line } };
				if (onOpen != null)
				{
					var item = o;
					Desktop.Tap(g, () => onOpen(item), Hover);
				}
				body.Add(cell);
				n++;
			}
			if (n == 0) body.Add(emptyLabel);
		}
		fill(rows);

		View content = body;
		if (scroll) content = new ScrollView { Content = body, MaximumHeightRequest = maxHeight > 0 ? maxHeight : double.PositiveInfinity };
		var root = new VerticalStackLayout { Children = { header, new BoxView { HeightRequest = 1, Color = Color.FromArgb("#E6E9EE") }, content } };
		return (root, fill);
	}

	private static Grid RowGrid(IList<Col> cols)
	{
		var g = new Grid { ColumnSpacing = 0, Padding = new Thickness(0, 0) };
		foreach (var c in cols) g.ColumnDefinitions.Add(new ColumnDefinition(ParseLen(c.Width)));
		// 칸 안쪽 여백 8 (PC DataGridCell Padding 8,0)
		g.ChildAdded += (_, e) => { if (e.Element is View v && v.Margin == default) v.Margin = new Thickness(8, 0); };
		return g;
	}

	// ── 막대 (PC Bar: 높이 10, 바탕 #EEF1F5, 둥글기 5) ──
	public static View Bar(double ratio, Color? color = null, double height = 10)
	{
		ratio = Math.Clamp(double.IsNaN(ratio) ? 0 : ratio, 0, 1);
		var g = new Grid { HeightRequest = height, ColumnDefinitions = { new(new GridLength(ratio, GridUnitType.Star)), new(new GridLength(1 - ratio, GridUnitType.Star)) } };
		var track = new Border { BackgroundColor = RowLine, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 } };
		g.Add(track, 0, 0); Grid.SetColumnSpan(track, 2);
		if (ratio > 0) g.Add(new Border { BackgroundColor = color ?? Primary, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 } }, 0, 0);
		return g;
	}

	/// <summary>사람(남편/아내/공동) 작은 표시 — PC OwnerBrush 색</summary>
	/// <summary>은행·카드사 동그란 아이콘 (PC BankIconT·폰과 같음)</summary>
	public static View BankIcon(HomeManager.Transaction.Models.BankIcons.Icon i, double size = 32) => UI.BankIconView(i, size);
	/// <summary>글자 앞에 작은 은행·카드사 아이콘 (내역 줄 결제수단, PC와 같음). 아이콘이 없으면 글자만</summary>
	public static View WithPayIcon(View text, HomeManager.Transaction.Models.BankIcons.Icon? i, double size = 16)
	{
		if (i == null) return text;
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = size > 18 ? 7 : 4, VerticalOptions = LayoutOptions.Center };
		g.Add(UI.BankIconView(i, size), 0); g.Add(text, 1);
		return g;
	}
	/// <summary>은행 아이콘 + 사람 뱃지</summary>
	public static View BankAndOwner(HomeManager.Transaction.Models.BankIcons.Icon i, string owner) =>
		new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { BankIcon(i), OwnerBadge(owner) } };

	public static View OwnerBadge(string owner) => new Border
	{
		BackgroundColor = AppState.OwnerColor(owner), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
		Padding = new Thickness(7, 2), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
		Content = new Label { Text = owner, FontSize = 11, TextColor = Colors.White },
	};

	/// <summary>돈 표시 (1,234,567원)</summary>
	public static string Won(decimal v) => $"{v:N0}원";

	/// <summary>
	/// 맥 전용 화면 바탕: 데이터가 바뀌면(저장·되돌리기·동기화) refresh 다시 호출. Desktop.Frame으로 머리글을 붙여 씀
	/// </summary>
	public class DPage : ContentPage
	{
		private readonly Action _refresh;
		private int _drawnVersion = -1;
		private DateTime _drawnDay;
		/// <summary>동기화 시작·끝에도 다시 그릴지 (동기화 상태를 보여주는 설정 화면만)</summary>
		public bool RefreshOnSyncState { get; set; }
		public DPage(string title, Action refresh)
		{
			Title = title; _refresh = refresh; BackgroundColor = Bg;
			Shell.SetNavBarIsVisible(this, false);
		}
		protected override void OnAppearing()
		{
			base.OnAppearing();
			AppState.Changed += OnChanged; AppState.SyncStateChanged += OnSyncState;
			// 데이터·보기 필터·날짜가 그대로면 지난번 화면을 그대로 보여줌 (메뉴 이동이 빨라짐)
			if (_drawnVersion != AppState.DataVersion || _drawnDay != DateTime.Today) Draw();
		}
		protected override void OnDisappearing() { AppState.Changed -= OnChanged; AppState.SyncStateChanged -= OnSyncState; base.OnDisappearing(); }
		private void OnChanged() => MainThread.BeginInvokeOnMainThread(Draw);
		private void OnSyncState() { if (RefreshOnSyncState) MainThread.BeginInvokeOnMainThread(Draw); }
		private void Draw()
		{
			_drawnVersion = AppState.DataVersion; _drawnDay = DateTime.Today;
			_refresh();
		}
	}
}
