using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 맥(넓은 창) 전용 화면 도우미. 폰에서는 아무것도 바꾸지 않음.
/// 모양은 PC(WPF) 프로그램과 맞춤: 어두운 왼쪽 메뉴, 머리글(아이콘·제목·날짜·되돌리기·추가), 흰 알약 탭.
/// </summary>
public static class Desktop
{
	/// <summary>맥 앱(넓은 창)인지</summary>
	public static bool IsDesktop => DeviceInfo.Idiom == DeviceIdiom.Desktop;

	/// <summary>이 너비보다 넓으면 두 칸으로 배치</summary>
	public const double TwoColumnWidth = 900;

	// PC 프로그램(HomeManager.Shell/Resources/Styles.xaml)과 같은 색
	public static readonly Color Primary = Color.FromArgb("#3D63DD");
	public static readonly Color PrimaryLight = Color.FromArgb("#EEF2FD");
	public static readonly Color Bg = Color.FromArgb("#F3F5F9");
	public static readonly Color Sidebar = Color.FromArgb("#1E293B");
	public static readonly Color SidebarHover = Color.FromArgb("#2B3A52");
	public static readonly Color SidebarText = Color.FromArgb("#B6C2D4");
	public static readonly Color SidebarSub = Color.FromArgb("#6E7F99");
	public static readonly Color Text = Color.FromArgb("#1F2937");
	public static readonly Color SubText = Color.FromArgb("#6B7280");
	public static readonly Color Line = Color.FromArgb("#EBEEF3");

	// ── 최대 너비 ──
	private static readonly BindableProperty MaxWidthProperty = BindableProperty.CreateAttached("HmMaxWidth", typeof(double), typeof(Desktop), 960.0);

	/// <summary>
	/// 화면 내용이 너무 늘어나지 않게 최대 너비를 정하고 가운데 둠 (입력·설정 화면이 1600px로 늘어나는 것 방지)
	/// </summary>
	public static void Fit(ContentPage page, double maxWidth = 960)
	{
		if (!IsDesktop) return;
		page.SetValue(MaxWidthProperty, maxWidth);
		page.SizeChanged += (_, _) => UpdatePadding(page);
	}

	private static void UpdatePadding(ContentPage page)
	{
		var max = (double)page.GetValue(MaxWidthProperty);
		var framed = GetFramed(page);
		var min = framed ? 26 : 0;
		var side = Math.Max(min, (page.Width - max) / 2);
		page.Padding = new Thickness(side, framed ? 20 : 0, side, framed ? 18 : 0);
	}

	/// <summary>넓은 창에서 왼쪽/오른쪽 두 묶음을 나란히, 좁으면(폰) 위아래로 쌓음</summary>
	public static void TwoColumns(Grid grid, View left, View right, double spacing = 24)
	{
		void layout(bool wide)
		{
			grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
			if (wide)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
				grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
				grid.ColumnSpacing = spacing;
				Grid.SetRow(left, 0); Grid.SetColumn(left, 0);
				Grid.SetRow(right, 0); Grid.SetColumn(right, 1);
			}
			else
			{
				grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				grid.ColumnSpacing = 0;
				Grid.SetRow(left, 0); Grid.SetColumn(left, 0);
				Grid.SetRow(right, 1); Grid.SetColumn(right, 0);
			}
		}
		layout(false);
		if (!IsDesktop) return;
		bool? last = null;
		grid.SizeChanged += (_, _) =>
		{
			var wide = grid.Width >= TwoColumnWidth;
			if (wide == last) return;
			last = wide; layout(wide);
		};
	}

	// ── 선 아이콘 (PC의 Segoe 아이콘 대신. 색을 바꿀 수 있게 도형으로 그림) ──
	public static class Icons
	{
		public const string Wallet = "M3 7 H19 A2 2 0 0 1 21 9 V19 H3 Z M3 7 L16 3 V7 M16 13 H18";
		public const string Car = "M3 16 V11 L6 6 H18 L21 11 V16 Z M3 11 H21 M7 16 V19 M17 16 V19";
		public const string Memo = "M4 20 L8 19 L20 7 L17 4 L5 16 Z M15 6 L18 9";
		public const string Diary = "M5 3 H19 V21 H5 Z M9 3 V21";
		public const string Cart = "M2 3 H5 L8 15 H19 L21 7 H6 M9 19 A1.2 1.2 0 1 0 9.01 19 M18 19 A1.2 1.2 0 1 0 18.01 19";
		public const string Calendar = "M4 6 H20 V21 H4 Z M4 10 H20 M8 3 V7 M16 3 V7";
		public const string Home = "M3 10 L12 3 L21 10 V21 H15 V14 H9 V21 H3 Z";
		public const string List = "M8 6 H21 M8 12 H21 M8 18 H21 M3 6 H4 M3 12 H4 M3 18 H4";
		public const string Card = "M2 6 H22 V19 H2 Z M2 10 H22 M6 15 H10";
		public const string Bank = "M3 21 H21 M5 11 V18 M10 11 V18 M14 11 V18 M19 11 V18 M2 10 L12 3 L22 10 Z";
		public const string Repeat = "M17 2 L21 6 L17 10 M3 12 V10 A4 4 0 0 1 7 6 H21 M7 22 L3 18 L7 14 M21 12 V14 A4 4 0 0 1 17 18 H3";
		public const string Stats = "M3 21 H21 M6 18 V12 M11 18 V6 M16 18 V14 M20 18 V9";
		public const string Settings = "M4 6 H20 M4 12 H20 M4 18 H20 M9 4 V8 M15 10 V14 M7 16 V20";
		public const string Sync = "M20 11 A8 8 0 0 0 5 7 M4 3 V7 H8 M4 13 A8 8 0 0 0 19 17 M20 21 V17 H16";
		public const string Plus = "M12 5 V19 M5 12 H19";
		public const string Undo = "M9 14 L4 9 L9 4 M4 9 H15 A5 5 0 0 1 15 19 H11";
		public const string History = "M3 12 A9 9 0 1 0 6 5.3 M3 3 V8 H8 M12 7 V12 L15 14";
		public const string Redo = "M15 14 L20 9 L15 4 M20 9 H9 A5 5 0 0 0 9 19 H13";
		public const string Heart = "M12 20 L4 12 A4.5 4.5 0 0 1 12 6 A4.5 4.5 0 0 1 20 12 Z";
		public const string Plane = "M2 13 L22 6 L15 21 L12 14 Z M12 14 L22 6";
		public const string Camera = "M3 8 H7 L9 5 H15 L17 8 H21 V19 H3 Z M12 16.5 A3.5 3.5 0 1 0 12 9.5 A3.5 3.5 0 1 0 12 16.5";
	}

	public static Microsoft.Maui.Controls.Shapes.Path Icon(string data, Color color, double size = 16) => new()
	{
		Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
		Stroke = color, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
		Aspect = Stretch.Uniform, WidthRequest = size, HeightRequest = size, VerticalOptions = LayoutOptions.Center,
	};

	// ── 머리글 + 탭 ──
	public record Tab(string Key, string Title, string Icon);

	/// <summary>가계부 안의 탭 (PC와 같은 순서)</summary>
	public static readonly Tab[] LedgerTabs =
	{
		new("home", "한눈에", Icons.Home), new("calendar", "달력", Icons.Calendar), new("history", "내역", Icons.List),
		new("cards", "카드", Icons.Card), new("assets", "자산", Icons.Bank), new("upcoming", "고정·예정", Icons.Repeat),
		new("stats", "통계", Icons.Stats), new("settings", "설정", Icons.Settings),
	};

	/// <summary>메모·쇼핑 안의 탭 (PC·폰과 같음: 메뉴 하나에 탭 두 개)</summary>
	public static readonly Tab[] MemoShopTabs = { new("memo", "메모", Icons.Memo), new("shopping", "쇼핑 리스트", Icons.Cart) };

	private static readonly BindableProperty FramedProperty = BindableProperty.CreateAttached("HmFramed", typeof(bool), typeof(Desktop), false);
	private static bool GetFramed(BindableObject o) => (bool)o.GetValue(FramedProperty);

	/// <summary>
	/// 왼쪽 메뉴에서 여는 화면을 PC 모양으로 감쌈: 위쪽 기본 제목줄은 숨기고, 머리글(아이콘·제목·날짜·되돌리기·추가)과 탭을 붙임
	/// </summary>
	public static Page Frame(Page p, string title, string icon, string? activeTab, Func<Task>? add, string addText = "내역 추가", Tab[]? tabs = null)
	{
		if (p is not ContentPage page) return p;
		page.SetValue(FramedProperty, true);
		if ((double)page.GetValue(MaxWidthProperty) < 1500) page.SetValue(MaxWidthProperty, 1500.0);
		page.SizeChanged += (_, _) => UpdatePadding(page);
		page.BackgroundColor = Bg;
		Shell.SetNavBarIsVisible(page, false);

		var original = page.Content;
		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
		root.Add(Header(title, icon, add, addText, ownerFilter: activeTab != null && tabs == null), 0, 0);
		if (activeTab != null) root.Add(TabBar(activeTab, tabs ?? LedgerTabs), 0, 1);
		else root.Add(new ContentView { HeightRequest = 16 }, 0, 1);
		if (original != null)
		{
			// 머리글에 '내역 추가'가 있으면 폰용 둥근 + 버튼은 숨김 (PC에는 없음)
			if (add != null && original is Layout lay)
				foreach (var b in lay.Children.OfType<Button>().Where(b => b.Text == "+")) b.IsVisible = false;
			root.Add(original, 0, 2);
		}
		page.Content = root;
		return page;
	}

	private static View Header(string title, string icon, Func<Task>? add, string addText, bool ownerFilter = false)
	{
		var g = new Grid
		{
			ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
			ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 6),
		};
		var badge = new Border
		{
			WidthRequest = 40, HeightRequest = 40, StrokeThickness = 0, BackgroundColor = PrimaryLight,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Content = new Grid { Children = { Icon(icon, Primary, 19).Center() } },
		};
		g.Add(badge, 0);
		g.Add(new VerticalStackLayout
		{
			VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = title, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Text },
				new Label { Text = DateTime.Today.ToString("yyyy년 M월 d일 dddd"), FontSize = 12, TextColor = SubText },
			}
		}, 1);

		var right = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
		if (ownerFilter)
		{
			// PC LedgerView 머리글: 보는 사람 (전체/남편/아내/공동)
			var (owners, select) = Pages.Desk.LifeKit.OwnerRadio(new[] { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint }, AppState.Owner, o => AppState.Owner = o);
			owners.Margin = new Thickness(0, 0, 12, 0);
			AppState.Changed += () => select(AppState.Owner);
			right.Add(owners);
		}
		right.Add(SecondaryButton("되돌리기", Icons.Undo, () =>
		{
			var l = AppState.Store.Undo();
			Toast.Show(l != null ? $"되돌렸어요: {l}" : "되돌릴 작업이 없어요");
			if (l != null) AppState.RaiseChanged();
		}));
		right.Add(SecondaryButton(null, Icons.Redo, () =>
		{
			var l = AppState.Store.Redo();
			Toast.Show(l != null ? $"다시 했어요: {l}" : "다시 할 작업이 없어요");
			if (l != null) AppState.RaiseChanged();
		}));
		if (add != null && ownerFilter && ReceiptFlow.Available)
		{
			var rb = SecondaryButton("영수증으로 추가", Icons.Camera, () => _ = ReceiptFlow.StartAsync(AppState.Owner == Owners.All ? AppState.Me : AppState.Owner));
			rb.Margin = new Thickness(6, 0, 0, 0);
			right.Add(rb);
		}
		if (add != null)
		{
			var b = PillButton(addText, Icons.Plus, Primary, Colors.White, async () => await add());
			b.Margin = new Thickness(6, 0, 0, 0);
			right.Add(b);
		}
		g.Add(right, 2);
		return g;
	}

	private static View TabBar(string active, Tab[] tabs)
	{
		var row = new HorizontalStackLayout { Spacing = 2 };
		foreach (var t in tabs)
		{
			var on = t.Key == active;
			var fg = on ? Colors.White : SubText;
			var item = new Border
			{
				StrokeThickness = 0, BackgroundColor = on ? Primary : Colors.Transparent,
				StrokeShape = new RoundRectangle { CornerRadius = 9 }, Padding = new Thickness(14, 8),
				Content = new HorizontalStackLayout
				{
					Spacing = 7,
					Children =
					{
						Icon(t.Icon, fg, 14),
						new Label { Text = t.Title, FontSize = 14, TextColor = fg, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center },
					}
				}
			};
			if (!on) Tap(item, () => GoTo(t.Key), Color.FromArgb("#F3F5F9"));
			row.Add(item);
		}
		return new Border
		{
			BackgroundColor = Colors.White, Stroke = Line, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = 5, Margin = new Thickness(0, 8, 0, 16), HorizontalOptions = LayoutOptions.Start, Content = row,
		};
	}

	/// <summary>왼쪽 메뉴/탭 이동 (Shell의 숨은 항목으로)</summary>
	public static void GoTo(string route)
	{
		var shell = Shell.Current;
		var item = shell?.Items.FirstOrDefault(i => i.Route == route);
		if (shell != null && item != null) shell.CurrentItem = item;
	}

	public static Border SecondaryButton(string? text, string icon, Action onTap)
	{
		var h = new HorizontalStackLayout { Spacing = 6, Children = { Icon(icon, Text, 14) } };
		if (text != null) h.Add(new Label { Text = text, FontSize = 13.5, TextColor = Text, VerticalOptions = LayoutOptions.Center });
		var b = new Border
		{
			BackgroundColor = Colors.White, Stroke = Color.FromArgb("#D5DAE1"), StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(text == null ? 10 : 12, 8), Content = h,
		};
		Tap(b, onTap, Color.FromArgb("#F3F5F9"));
		return b;
	}

	public static Border PillButton(string text, string icon, Color bg, Color fg, Action onTap)
	{
		var b = new Border
		{
			BackgroundColor = bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(18, 9),
			Content = new HorizontalStackLayout
			{
				Spacing = 8,
				Children = { Icon(icon, fg, 13), new Label { Text = text, FontSize = 14, TextColor = fg, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center } }
			}
		};
		Tap(b, onTap, null);
		return b;
	}

	/// <summary>누르기 + 마우스 올리면 배경 바뀜</summary>
	public static void Tap(View v, Action onTap, Color? hover)
	{
		var t = new TapGestureRecognizer();
		t.Tapped += (_, _) => onTap();
		v.GestureRecognizers.Add(t);
		if (hover == null) return;
		var normal = v.BackgroundColor;
		var p = new PointerGestureRecognizer();
		p.PointerEntered += (_, _) => v.BackgroundColor = hover;
		p.PointerExited += (_, _) => v.BackgroundColor = normal;
		v.GestureRecognizers.Add(p);
	}

	private static View Center(this View v) { v.HorizontalOptions = LayoutOptions.Center; v.VerticalOptions = LayoutOptions.Center; return v; }

	/// <summary>새 내역 쓰기</summary>
	public static Task AddEntry() => EntryPage.OpenAsync(new EntryEditorVM(null, DateTime.Today, AppState.Owner));
}
