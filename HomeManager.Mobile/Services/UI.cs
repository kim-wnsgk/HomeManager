using HomeManager.Mobile.ViewModels;
using System.Windows.Input;

namespace HomeManager.Mobile.Services;

/// <summary>목록 한 줄 (계좌, 카드, 메모, 일정, 차계부 기록 등 공통)</summary>
public class RowItem
{
	public string Title { get; init; } = "";
	public string Sub { get; init; } = "";
	public string Right { get; init; } = "";
	public string RightSub { get; init; } = "";
	public string Badge { get; init; } = "";
	public Color BadgeColor { get; init; } = Color.FromArgb("#8B6BD9");
	public Color RightColor { get; init; } = Color.FromArgb("#1F2A44");
	public Color Bg { get; init; } = Colors.Transparent;
	public string Icon { get; init; } = "";
	/// <summary>은행·카드사 동그란 아이콘 배경 (있으면 Icon 글자를 동그라미 안에)</summary>
	public Color? IconBg { get; init; }
	public Color IconFg { get; init; } = Colors.White;
	public bool HasBankIcon => IconBg != null && Icon != "";
	public bool HasPlainIcon => IconBg == null && Icon != "";
	public bool Done { get; init; }
	public object? Tag { get; init; }
	/// <summary>오른쪽 아래 작은 버튼 (예: 쇼핑 링크 "🔗 쿠팡") — 줄 누르기와 따로 동작</summary>
	public string Pill { get; init; } = "";
	public Action? PillTap { get; init; }
	public bool HasPill => Pill != "";
	public bool PillStrong { get; init; } = true;
	public Color PillBg => PillStrong ? Color.FromArgb("#E3F6EC") : Color.FromArgb("#F1F3F6");
	public Color PillFg => PillStrong ? Color.FromArgb("#12A26B") : Color.FromArgb("#6B7280");
	public bool HasBadge => Badge != "";
	public bool HasSub => Sub != "";
	public bool HasIcon => Icon != "";
	public bool HasRightSub => RightSub != "";
	public TextDecorations Strike => Done ? TextDecorations.Strikethrough : TextDecorations.None;
	public double Opacity => Done ? 0.55 : 1;
}

/// <summary>제목이 있는 목록 묶음</summary>
public class Section
{
	public Section(string title, IEnumerable<RowItem> rows, string right = "") { Title = title; Rows = rows.ToList(); Right = right; }
	public string Title { get; }
	public string Right { get; }
	public List<RowItem> Rows { get; }
	public bool HasTitle => Title != "";
}

/// <summary>코드로 화면 만들기 도우미 — 모든 화면이 같은 모양(카드, 칸, 동그란 버튼, 목록 줄)을 쓰도록</summary>
public static class UI
{
	public static Color Col(string key) => (Color)Application.Current!.Resources[key];
	public static Style Sty(string key) => (Style)Application.Current!.Resources[key];

	public static Label Text(string text, double size = 14, bool bold = false, string color = "Text") =>
		new() { Text = text, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, TextColor = Col(color) };
	public static Label Bound(string path, double size = 14, bool bold = false, string color = "Text", string? format = null)
	{
		var l = new Label { FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, TextColor = Col(color) };
		l.SetBinding(Label.TextProperty, new Binding(path, stringFormat: format));
		return l;
	}
	public static Label Hint(string text) => new() { Text = text, Style = Sty("SubText") };
	public static Label BoundHint(string path)
	{
		var l = new Label { Style = Sty("SubText") };
		l.SetBinding(Label.TextProperty, path);
		l.SetBinding(VisualElement.IsVisibleProperty, new Binding(path, converter: new HasValueConverter()));
		return l;
	}

	public static Border Card(params View[] children)
	{
		var v = new VerticalStackLayout { Spacing = 4 };
		foreach (var c in children) v.Children.Add(c);
		return new Border { Style = Sty("Card"), Content = v };
	}
	/// <summary>은행·카드사 동그란 아이콘 (크기에 맞춰 글자 줄임) — 폰·맥 고르기 칸·목록 공용</summary>
	public static Border BankIconView(HomeManager.Transaction.Models.BankIcons.Icon i, double size = 32) => new()
	{
		WidthRequest = size, HeightRequest = size, BackgroundColor = Color.FromArgb(i.Bg), StrokeThickness = 0,
		StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = size / 2 }, VerticalOptions = LayoutOptions.Center,
		Content = new Label
		{
			Text = i.Text, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(i.Fg), LineBreakMode = LineBreakMode.NoWrap,
			FontSize = size * (i.Text.Length <= 2 ? (i.Text.Any(c => c > 0x3000) ? 0.31 : 0.36) : i.Text.Length == 3 ? (i.Text.Any(c => c > 0x3000) ? 0.24 : 0.29) : 0.25),
			HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
		},
	};
	public static Label CardTitle(string text) => new() { Text = text, Style = Sty("CardTitle") };

	public static Border Box(View v) => new()
	{
		BackgroundColor = Colors.White, Stroke = Col("Line"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
		Padding = new Thickness(10, 0), Content = v
	};
	public static View Field(string label, View input, bool boxed = true) =>
		new VerticalStackLayout { Children = { new Label { Text = label, Style = Sty("Field") }, boxed ? Box(input) : input } };

	public static Entry Entry(string path, string placeholder = "", Keyboard? kb = null, bool password = false)
	{
		var e = new Entry { Placeholder = placeholder, FontSize = 15, Keyboard = kb ?? Keyboard.Default, IsPassword = password, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
		e.SetBinding(Microsoft.Maui.Controls.Entry.TextProperty, path);
		return e;
	}
	public static Entry Money(string path, string placeholder = "0") =>
		Entry(path, placeholder, Keyboard.Numeric);
	public static Editor Editor(string path, string placeholder = "", double minHeight = 120)
	{
		var e = new Editor { Placeholder = placeholder, FontSize = 15, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = minHeight };
		e.SetBinding(Microsoft.Maui.Controls.Editor.TextProperty, path);
		return e;
	}
	public static DatePicker Date(string path)
	{
		var d = new DatePicker { Format = "yyyy.MM.dd (ddd)", FontSize = 15 };
		d.SetBinding(DatePicker.DateProperty, path);
		return d;
	}
	public static View Picker(string itemsPath, string selectedPath, string? display = "Display", string title = "선택")
	{
		// 통장·카드(Opt) 목록은 종류별로 묶어 보여주는 GroupPicker
		if (display == "Display")
		{
			var gp = new GroupPicker { Title = title, FontSize = 15 };
			gp.SetBinding(GroupPicker.ItemsSourceProperty, itemsPath);
			gp.SetBinding(GroupPicker.SelectedItemProperty, selectedPath);
			return gp;
		}
		var p = new Picker { Title = title, FontSize = 15 };
		p.SetBinding(Microsoft.Maui.Controls.Picker.ItemsSourceProperty, itemsPath);
		p.SetBinding(Microsoft.Maui.Controls.Picker.SelectedItemProperty, selectedPath);
		if (display != null) p.ItemDisplayBinding = new Binding(display);
		return p;
	}
	public static Grid SwitchRow(string label, string path, string? hint = null)
	{
		var s = new Switch { OnColor = Col("Brand"), VerticalOptions = LayoutOptions.Center };
		s.SetBinding(Switch.IsToggledProperty, path);
		var left = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Text(label, 14.5) } };
		if (hint != null) left.Children.Add(Hint(hint));
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(0, 6) };
		g.Add(left); g.Add(s, 1);
		return g;
	}

	/// <summary>동그란 버튼 줄 (Chip 목록에 바인딩, 누르면 command(Value))</summary>
	public static FlexLayout Chips(object vm, string itemsPath, string commandPath)
	{
		var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		f.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(f, new DataTemplate(() =>
		{
			var b = new Button { Style = Sty("Chip") };
			b.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(Chip.Text));
			b.SetBinding(VisualElement.BackgroundColorProperty, nameof(Chip.Bg));
			b.SetBinding(Microsoft.Maui.Controls.Button.TextColorProperty, nameof(Chip.Fg));
			b.SetBinding(Microsoft.Maui.Controls.Button.BorderColorProperty, nameof(Chip.Border));
			b.SetBinding(Microsoft.Maui.Controls.Button.CommandProperty, new Binding(commandPath, source: vm));
			b.SetBinding(Microsoft.Maui.Controls.Button.CommandParameterProperty, nameof(Chip.Value));
			return b;
		}));
		return f;
	}

	public static Button Button(string text, string style, ICommand cmd, object? param = null) =>
		new() { Text = text, Style = Sty(style), Command = cmd, CommandParameter = param };
	public static Button BoundButton(string textPath, string style, ICommand cmd)
	{
		var b = new Button { Style = Sty(style), Command = cmd };
		b.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, textPath);
		return b;
	}

	public static T Visible<T>(this T v, string path, bool invert = false) where T : VisualElement
	{
		v.SetBinding(VisualElement.IsVisibleProperty, new Binding(path, converter: invert ? new IsZeroConverter() : new HasValueConverter()));
		return v;
	}

	/// <summary>목록 한 줄 모양 (뱃지 · 제목/설명 · 오른쪽 금액)</summary>
	public static View RowView(ICommand? tap)
	{
		var badge = new Border { Style = Sty("Badge"), Content = Bound(nameof(RowItem.Badge), 11, color: "Text") };
		((Label)badge.Content).TextColor = Colors.White;
		badge.SetBinding(VisualElement.BackgroundColorProperty, nameof(RowItem.BadgeColor));
		badge.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasBadge));
		var icon = Bound(nameof(RowItem.Icon), 20);
		icon.VerticalOptions = LayoutOptions.Center;
		icon.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasPlainIcon));
		var bankText = Bound(nameof(RowItem.Icon), 10.5, true);
		bankText.HorizontalOptions = LayoutOptions.Center; bankText.VerticalOptions = LayoutOptions.Center; bankText.LineBreakMode = LineBreakMode.NoWrap;
		bankText.SetBinding(Label.TextColorProperty, nameof(RowItem.IconFg));
		var bank = new Border { WidthRequest = 36, HeightRequest = 36, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, VerticalOptions = LayoutOptions.Center, Content = bankText, Margin = new Thickness(0, 0, 10, 0) };
		bank.SetBinding(VisualElement.BackgroundColorProperty, nameof(RowItem.IconBg));
		bank.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasBankIcon));
		var title = Bound(nameof(RowItem.Title), 14.5);
		title.LineBreakMode = LineBreakMode.TailTruncation;
		title.SetBinding(Label.TextDecorationsProperty, nameof(RowItem.Strike));
		var sub = Bound(nameof(RowItem.Sub), 12, color: "Sub");
		sub.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasSub));
		var right = Bound(nameof(RowItem.Right), 14.5, true);
		right.HorizontalOptions = LayoutOptions.End;
		right.SetBinding(Label.TextColorProperty, nameof(RowItem.RightColor));
		var rightSub = Bound(nameof(RowItem.RightSub), 11.5, color: "Sub");
		rightSub.HorizontalOptions = LayoutOptions.End;
		rightSub.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasRightSub));
		var pillText = Bound(nameof(RowItem.Pill), 11.5, true);
		pillText.SetBinding(Label.TextColorProperty, nameof(RowItem.PillFg));
		var pill = new Border
		{
			StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(9, 3),
			HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 3, 0, 0), Content = pillText,
		};
		pill.SetBinding(VisualElement.BackgroundColorProperty, nameof(RowItem.PillBg));
		pill.SetBinding(VisualElement.IsVisibleProperty, nameof(RowItem.HasPill));
		var pillTap = new TapGestureRecognizer();
		pillTap.Tapped += (_, _) => (pill.BindingContext as RowItem)?.PillTap?.Invoke();
		pill.GestureRecognizers.Add(pillTap);

		// 칸 사이 간격은 보이는 것에만 (아이콘·뱃지가 없는 줄이 왼쪽으로 밀려 들어가지 않게)
		icon.Margin = new Thickness(0, 0, 10, 0);
		badge.Margin = new Thickness(0, 0, 10, 0);
		var g = new Grid
		{
			ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
			ColumnSpacing = 0, Padding = new Thickness(0, 9)
		};
		g.Add(new Grid { Children = { icon, bank } }, 0); g.Add(badge, 1);
		g.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, sub } }, 2);
		g.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Margin = new Thickness(10, 0, 0, 0), Children = { right, rightSub, pill } }, 3);
		g.SetBinding(VisualElement.OpacityProperty, nameof(RowItem.Opacity));
		g.SetBinding(VisualElement.BackgroundColorProperty, nameof(RowItem.Bg));
		if (tap != null)
		{
			var t = new TapGestureRecognizer { Command = tap };
			t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
			g.GestureRecognizers.Add(t);
		}
		return g;
	}

	/// <summary>RowItem 목록 (BindableLayout)</summary>
	public static VerticalStackLayout Rows(string itemsPath, ICommand? tap)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() => RowView(tap)));
		return v;
	}

	/// <summary>Section 목록: 묶음마다 카드 하나</summary>
	public static VerticalStackLayout Sections(string itemsPath, ICommand? tap)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			var t = Bound(nameof(Section.Title), 15, true);
			var r = Bound(nameof(Section.Right), 13.5, true, "Sub");
			head.Add(t); head.Add(r, 1);
			head.SetBinding(VisualElement.IsVisibleProperty, nameof(Section.HasTitle));
			var rows = new VerticalStackLayout();
			rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(Section.Rows));
			BindableLayout.SetItemTemplate(rows, new DataTemplate(() => RowView(tap)));
			return new Border { Style = Sty("Card"), Content = new VerticalStackLayout { Children = { head, rows } } };
		}));
		return v;
	}

	/// <summary>‹ 2026년 11월 › 같은 이동 줄</summary>
	public static Grid Nav(string labelPath, ICommand prev, ICommand next, ICommand? tapLabel = null)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(4, 4) };
		var l = Bound(labelPath, 18, true);
		l.HorizontalOptions = LayoutOptions.Center; l.VerticalOptions = LayoutOptions.Center;
		if (tapLabel != null) l.GestureRecognizers.Add(new TapGestureRecognizer { Command = tapLabel });
		g.Add(new Button { Text = "‹", Style = Sty("NavArrow"), Command = prev }, 0);
		g.Add(l, 1);
		g.Add(new Button { Text = "›", Style = Sty("NavArrow"), Command = next }, 2);
		return g;
	}

	/// <summary>화면 아래 고정 버튼 + 위 스크롤 내용</summary>
	public static Grid WithBottomBar(View content, params Button[] buttons)
	{
		var bar = new Grid { ColumnSpacing = 8, Padding = new Thickness(16, 8, 16, 14), BackgroundColor = Colors.White };
		for (int i = 0; i < buttons.Length; i++)
		{
			bar.ColumnDefinitions.Add(new ColumnDefinition(i == buttons.Length - 1 ? new GridLength(2, GridUnitType.Star) : GridLength.Star));
			buttons[i].HeightRequest = 48;
			bar.Add(buttons[i], i);
		}
		var g = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(new ScrollView { Content = content }, 0, 0);
		g.Add(bar, 0, 1);
		return g;
	}

	/// <summary>떠 있는 + 버튼</summary>
	public static Button Fab(ICommand cmd) => new()
	{
		Text = "+", FontSize = 30, WidthRequest = 60, HeightRequest = 60, CornerRadius = 30, Padding = new Thickness(0, -4, 0, 0),
		BackgroundColor = Col("Brand"), TextColor = Colors.White, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End,
		Margin = new Thickness(0, 0, 18, 18), Command = cmd
	};

	public static VerticalStackLayout Stack(params View[] children)
	{
		var v = new VerticalStackLayout { Padding = new Thickness(0, 6, 0, 90) };
		foreach (var c in children) v.Children.Add(c);
		return v;
	}
	public static View Pad(View v, double h = 16, double top = 4, double bottom = 4) { v.Margin = new Thickness(h, top, h, bottom); return v; }
}

/// <summary>코드로 만든 화면의 공통 바탕: 보일 때 새로 그리고, 데이터가 바뀌면 다시 그림</summary>
public class VmPage : ContentPage
{
	private readonly Action? _refresh;
	public VmPage(string title, object vm, Action? refresh, bool navBar = true)
	{
		Title = title; BindingContext = vm; _refresh = refresh;
		Shell.SetNavBarIsVisible(this, navBar);
		Shell.SetTabBarIsVisible(this, false);
		Desktop.Fit(this);
	}
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _refresh?.Invoke(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _refresh?.Invoke();
	/// <summary>탭 묶음 화면(TabHostPage)에 들어갔을 때 다시 그리기</summary>
	public void Refresh() => _refresh?.Invoke();
	public static Task Push(Page p) => HomeManager.Mobile.Services.Nav.Push(p);
	public static Task Pop() => HomeManager.Mobile.Services.Nav.Pop();
}

/// <summary>
/// 위쪽 탭 여러 개를 가진 화면 (예: 메모·쇼핑). 각 탭은 원래 화면(VmPage)을 그대로 쓰고 내용만 옮겨 담음.
/// 탭을 처음 누를 때 만들고, 바꿔도 입력·스크롤 상태는 그대로
/// </summary>
public class TabHostPage : ContentPage
{
	private readonly (string Title, Func<Page> Make)[] _tabs;
	private readonly VmPage?[] _pages;
	private readonly View?[] _views;
	private readonly ContentView _body = new();
	private readonly Grid _bar = new() { ColumnSpacing = 8, Padding = new Thickness(12, 8, 12, 4) };
	private readonly Action<int>? _onSelect;
	private int _cur = -1;

	public TabHostPage(string title, (string Title, Func<Page> Make)[] tabs, int start = 0, Action<int>? onSelect = null)
	{
		Title = title; _tabs = tabs; _onSelect = onSelect;
		Shell.SetNavBarIsVisible(this, true);
		_pages = new VmPage?[tabs.Length]; _views = new View?[tabs.Length];
		Shell.SetTabBarIsVisible(this, false);
		Desktop.Fit(this);
		for (int i = 0; i < tabs.Length; i++) _bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		root.Add(_bar, 0, 0); root.Add(_body, 0, 1);
		Content = root;
		Select(start);
	}

	public void Select(int i)
	{
		if (i == _cur) return;
		_cur = i;
		if (_pages[i] == null)
		{
			var p = (VmPage)_tabs[i].Make();
			_pages[i] = p; _views[i] = p.Content; p.Content = null;
		}
		_body.Content = _views[i];
		_body.BindingContext = _pages[i]!.BindingContext;
		_pages[i]!.Refresh();
		DrawBar();
		_onSelect?.Invoke(i);
	}

	private void DrawBar()
	{
		_bar.Children.Clear();
		for (int i = 0; i < _tabs.Length; i++)
		{
			var on = i == _cur;
			var k = i;
			var b = new Button
			{
				Text = _tabs[i].Title, FontSize = 15, HeightRequest = 44, CornerRadius = 22, Padding = new Thickness(8, 0),
				FontAttributes = on ? FontAttributes.Bold : FontAttributes.None,
				BackgroundColor = on ? UI.Col("Brand") : Colors.White, TextColor = on ? Colors.White : UI.Col("Text"),
				BorderColor = on ? UI.Col("Brand") : UI.Col("Line"), BorderWidth = 1,
				Command = new Command(() => Select(k)),
			};
			_bar.Add(b, i, 0);
		}
	}

	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; if (_cur >= 0) _pages[_cur]?.Refresh(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() { if (_cur >= 0) _pages[_cur]?.Refresh(); }
}

/// <summary>달력 칸: 항상 7열 × 6줄 (줄바꿈 계산 오차로 요일이 밀리지 않게)</summary>
public class MonthGrid : Grid
{
	public static readonly BindableProperty ItemsProperty = BindableProperty.Create(nameof(Items), typeof(System.Collections.IList), typeof(MonthGrid),
		propertyChanged: (b, _, _) => ((MonthGrid)b).Fill());
	public System.Collections.IList? Items { get => (System.Collections.IList?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
	public DataTemplate? Template { get; set; }

	public MonthGrid()
	{
		for (int i = 0; i < 7; i++) ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int i = 0; i < 6; i++) RowDefinitions.Add(new RowDefinition(GridLength.Auto));
	}

	private void Fill()
	{
		if (Items == null || Template == null) return;
		if (Children.Count != Items.Count)
		{
			Children.Clear();
			for (int i = 0; i < Items.Count; i++) this.Add((View)Template.CreateContent(), i % 7, i / 7);
		}
		for (int i = 0; i < Items.Count; i++) ((BindableObject)Children[i]).BindingContext = Items[i];
	}
}
