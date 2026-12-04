using HomeManager.Core.Sync;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Services.Desktop;

namespace HomeManager.Mobile;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		Routing.RegisterRoute("entry", typeof(EntryPage));
		Routing.RegisterRoute("sync", typeof(SyncPage));
		Routing.RegisterRoute("upcoming", typeof(UpcomingPage));
		// 폰은 XAML의 하단 탭 그대로, 맥(넓은 창)은 PC 프로그램과 같은 왼쪽 메뉴로 바꿈
		if (IsDesktop) UseSideMenu();
	}

	private record Screen(string Route, Func<Page> Create);
	private record NavEntry(string Title, string Icon, string Route, string[] ActiveFor);

	private readonly List<(NavEntry Nav, Border View)> _navViews = new();
	private Label? _syncText;

	/// <summary>맥: 하단 탭 대신 PC(WPF)와 같은 어두운 왼쪽 메뉴 + 가계부 안의 탭</summary>
	private void UseSideMenu()
	{
		var ledgerKeys = LedgerTabs.Select(t => t.Key).ToArray();
		Page L(Page p, string tab) => Frame(p, "가계부", Icons.Wallet, tab, AddEntry);

		var screens = new[]
		{
			new Screen("home", () => L(Pages.Desk.DashboardDesk.Create(), "home")),
			new Screen("calendar", () => L(Pages.Desk.CalendarDesk.Create(), "calendar")),
			new Screen("history", () => L(Pages.Desk.HistoryDesk.Create(), "history")),
			new Screen("cards", () => L(Pages.Desk.CardsDesk.Create(), "cards")),
			new Screen("assets", () => L(Pages.Desk.AssetsDesk.Create(), "assets")),
			new Screen("upcoming", () => L(Pages.Desk.RecurringDesk.Create(), "upcoming")),
			new Screen("stats", () => L(Pages.Desk.StatsDesk.Create(), "stats")),
			new Screen("settings", () => L(Pages.Desk.SettingsDesk.Create(), "settings")),
			new Screen("car", () => Frame(Pages.Desk.CarDesk.Create(), "차계부", Icons.Car, null, null)),
			new Screen("memo", () => Frame(Pages.Desk.MemoDesk.Create(), "메모·쇼핑", Icons.Memo, "memo", null, tabs: MemoShopTabs)),
			new Screen("diary", () => Frame(Pages.Desk.DiaryDesk.Create(), "일기", Icons.Diary, null, null)),
			new Screen("shopping", () => Frame(Pages.Desk.ShoppingDesk.Create(), "메모·쇼핑", Icons.Cart, "shopping", null, tabs: MemoShopTabs)),
			new Screen("schedule", () => Frame(Pages.Desk.ScheduleDesk.Create(), "일정", Icons.Calendar, null, null)),
			new Screen("wedding", () => Frame(Pages.Desk.WeddingDesk.Create(HomeManager.Wedding.WeddingBooks.Wedding), "결혼가계부", Icons.Heart, null, null)),
			new Screen("dowry", () => Frame(Pages.Desk.WeddingDesk.Create(HomeManager.Wedding.WeddingBooks.Dowry), "혼수준비부", Icons.Home, null, null)),
			new Screen("honeymoon", () => Frame(Pages.Desk.WeddingDesk.Create(HomeManager.Wedding.WeddingBooks.Honeymoon), "신행부", Icons.Plane, null, null)),
			new Screen("changes", () => Frame(Pages.Desk.ChangeLogDesk.Create(), "변경 기록", Icons.History, null, null)),
			new Screen("appsettings", () => Frame(Pages.Desk.SettingsDesk.Create(app: true), "설정", Icons.Settings, null, null)),
		};

		Items.Clear();
		foreach (var s in screens)
		{
			var item = new FlyoutItem { Title = s.Route, Route = s.Route };
			var sc = new ShellContent { Route = s.Route + "_page", ContentTemplate = new DataTemplate(s.Create) };
			item.Items.Add(sc);
			Items.Add(item);
		}


		FlyoutBehavior = FlyoutBehavior.Locked;
		FlyoutWidth = 212;
		FlyoutBackgroundColor = Sidebar;
		SetBackgroundColor(this, Colors.White);
		SetNavBarHasShadow(this, false);

		// 맥 화면은 모두 Pages/Desk (PC WPF 화면을 옮긴 것). 폰 화면은 위 XAML 탭 그대로
		// ── 사이드바 (HomeManager.Shell/Views/MainWindow.xaml 과 같은 구성) ──
		var menu = new VerticalStackLayout();
		menu.Add(Logo());
		menu.Add(SectionTitle("돈 관리", 0));
		menu.Add(Nav(new NavEntry("가계부", Icons.Wallet, "home", ledgerKeys)));
		menu.Add(Nav(new NavEntry("차계부", Icons.Car, "car", new[] { "car" })));
		menu.Add(SectionTitle("생활", 18));
		// 메모·쇼핑: 메뉴 하나 + 위쪽 탭 두 개 (PC·폰과 같음)
		menu.Add(Nav(new NavEntry("메모·쇼핑", Icons.Memo, "memo", new[] { "memo", "shopping" })));
		menu.Add(Nav(new NavEntry("일기", Icons.Diary, "diary", new[] { "diary" })));
		menu.Add(Nav(new NavEntry("일정", Icons.Calendar, "schedule", new[] { "schedule" })));
		// 결혼 준비 (PC 사이드바와 같은 구성)
		menu.Add(SectionTitle("결혼 준비", 18));
		menu.Add(Nav(new NavEntry("결혼가계부", Icons.Heart, "wedding", new[] { "wedding" })));
		menu.Add(Nav(new NavEntry("혼수준비부", Icons.Home, "dowry", new[] { "dowry" })));
		menu.Add(Nav(new NavEntry("신행부", Icons.Plane, "honeymoon", new[] { "honeymoon" })));
		// 변경 기록: 누가·언제·무엇을 (다른 기기에서 받은 새 기록 수를 함께 표시)
		// 앱 전체: 변경 기록 + 설정(동기화·이 기기 사용자·업데이트·데이터·로그 — 가계부 설정 탭에서 뺀 것)
		menu.Add(SectionTitle("앱", 18));
		menu.Add(Nav(new NavEntry("변경 기록", Icons.History, "changes", new[] { "changes" })));
		menu.Add(Nav(new NavEntry("설정", Icons.Settings, "appsettings", new[] { "appsettings" })));

		var root = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, BackgroundColor = Sidebar };
		root.Add(menu, 0, 0);
		root.Add(Bottom(), 0, 1);
		FlyoutContent = root;

		Navigated += (_, _) => UpdateActive();
		AppState.SyncStateChanged += () => MainThread.BeginInvokeOnMainThread(UpdateSyncText);
		AppState.Changed += UpdateSyncText;
		ChangeLog.Changed += () => MainThread.BeginInvokeOnMainThread(UpdateActive);
		UpdateActive(); UpdateSyncText();
	}

	private static View Logo() => new HorizontalStackLayout
	{
		Margin = new Thickness(18, 24, 16, 22), Spacing = 10,
		Children =
		{
			new Border
			{
				WidthRequest = 38, HeightRequest = 38, StrokeThickness = 0, BackgroundColor = Primary, StrokeShape = new RoundRectangle { CornerRadius = 10 },
				Content = new Grid { Children = { new Label { Text = "H", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } } },
			},
			new VerticalStackLayout
			{
				VerticalOptions = LayoutOptions.Center,
				Children =
				{
					new Label { Text = "HomeManager", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
					new Label { Text = "우리 둘만의 생활관리", FontSize = 11, TextColor = Color.FromArgb("#8A9BB4"), Margin = new Thickness(0, 2, 0, 0) },
				}
			}
		}
	};

	private static View SectionTitle(string text, double top) =>
		new Label { Text = text, TextColor = SidebarSub, FontSize = 11, FontAttributes = FontAttributes.Bold, Margin = new Thickness(22, top, 0, 6) };

	private View Nav(NavEntry n)
	{
		var b = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(12, 11), Margin = new Thickness(10, 2) };
		_navViews.Add((n, b));
		Tap(b, () => GoTo(n.Route), null);
		var p = new PointerGestureRecognizer();
		p.PointerEntered += (_, _) => { if (!IsActive(n)) b.BackgroundColor = SidebarHover; };
		p.PointerExited += (_, _) => { if (!IsActive(n)) b.BackgroundColor = Colors.Transparent; };
		b.GestureRecognizers.Add(p);
		return b;
	}

	private bool IsActive(NavEntry n) => n.ActiveFor.Contains(CurrentItem?.Route ?? "");

	/// <summary>지금 화면에 맞춰 메뉴 강조 (PC: 파란 배경 + 흰 글씨)</summary>
	// 메뉴 줄 부품을 한 번만 만들고, 이동할 때는 색·굵기·배지만 바꿈 (매번 새로 만들면 이동이 느려짐)
	private readonly Dictionary<Border, (Microsoft.Maui.Controls.Shapes.Path Icon, Label Text, Border Badge, Label BadgeText)> _navParts = new();
	private readonly Dictionary<Border, bool> _navOn = new();

	private void UpdateActive()
	{
		var unseen = 0;
		try { unseen = ChangeLog.UnseenIds().Count; } catch { }
		foreach (var (n, b) in _navViews)
		{
			if (!_navParts.TryGetValue(b, out var parts))
			{
				var icon = Icon(n.Icon, SidebarText, 16);
				var text = new Label { Text = n.Title, FontSize = 14, TextColor = SidebarText, VerticalOptions = LayoutOptions.Center };
				var badgeText = new Label { FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
				var badge = new Border
				{
					BackgroundColor = Color.FromArgb("#E5484D"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 },
					Padding = new Thickness(7, 1), VerticalOptions = LayoutOptions.Center, IsVisible = false, Content = badgeText,
				};
				b.Content = new HorizontalStackLayout { Spacing = 10, Children = { new Grid { WidthRequest = 22, Children = { icon } }, text, badge } };
				parts = (icon, text, badge, badgeText);
				_navParts[b] = parts;
			}
			var on = IsActive(n);
			if (!_navOn.TryGetValue(b, out var was) || was != on)
			{
				_navOn[b] = on;
				var fg = on ? Colors.White : SidebarText;
				b.BackgroundColor = on ? Primary : Colors.Transparent;
				b.Shadow = on ? new Shadow { Brush = Primary, Opacity = 0.35f, Radius = 12, Offset = new Point(0, 2) } : null!;
				parts.Icon.Stroke = fg;
				parts.Text.TextColor = fg;
				parts.Text.FontAttributes = on ? FontAttributes.Bold : FontAttributes.None;
			}
			var showBadge = n.Route == "changes" && unseen > 0;
			if (parts.Badge.IsVisible != showBadge) parts.Badge.IsVisible = showBadge;
			if (showBadge) parts.BadgeText.Text = unseen > 99 ? "99+" : unseen.ToString();
		}
	}

	/// <summary>아래쪽: 동기화 버튼 + 상태 (PC와 같음)</summary>
	private View Bottom()
	{
		_syncText = new Label { FontSize = 10.5, TextColor = Color.FromArgb("#8A9BB4"), LineBreakMode = LineBreakMode.TailTruncation };
		var sync = new Border
		{
			BackgroundColor = Color.FromRgba(255, 255, 255, 0x26), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(12, 9), Margin = new Thickness(0, 0, 0, 10),
			Content = new HorizontalStackLayout
			{
				Spacing = 10,
				Children =
				{
					Icon(Icons.Sync, Color.FromArgb("#9DB7FF"), 15),
					new VerticalStackLayout { Children = { new Label { Text = "동기화", TextColor = Colors.White, FontSize = 13, FontAttributes = FontAttributes.Bold }, _syncText } },
				}
			}
		};
		Tap(sync, async () =>
		{
			if (!SyncSettings.Load().IsConfigured) { await HomeManager.Mobile.Services.Nav.Push(new SyncPage()); return; }
			await AppState.SyncAsync(quiet: false);
		}, Color.FromRgba(255, 255, 255, 0x3D));
		var version = new Label { Text = $"● 버전 {AppInfo.Current.VersionString}", TextColor = SidebarSub, FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
		return new VerticalStackLayout { Padding = new Thickness(12, 8, 12, 14), Children = { sync, version } };
	}

	private void UpdateSyncText()
	{
		if (_syncText == null) return;
		var s = SyncSettings.Load();
		_syncText.Text = AppState.Syncing ? "동기화 중..." : !s.IsConfigured ? "연결 안 됨 — 눌러서 설정" : s.LastSync is { } t ? $"마지막 {t:M.d HH:mm}" : "아직 안 함";
	}
}
