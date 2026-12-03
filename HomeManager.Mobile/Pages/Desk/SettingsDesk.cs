using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Sync;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using Microsoft.Maui.Controls.Shapes;
using System.Text;
using System.Text.Json;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 '설정' 화면 — PC(WPF) HomeManager.Transaction/Views/SettingsView.xaml을 옮김.
/// 왼쪽 하위 메뉴(계좌·자산/카드/분류/예산/동기화/데이터·백업/로그) + 오른쪽 카드 한 장.
/// </summary>
public static class SettingsDesk
{
	private const string Mono = "Menlo";
	private static readonly Color Soft = Color.FromArgb("#F7F8FA");

	private static class Ic
	{
		public const string User = "M12 12 A4 4 0 1 0 12 4 A4 4 0 1 0 12 12 M4 21 A8 8 0 0 1 20 21";
		public const string Check = "M5 12 L10 17 L19 7";
	}

	// ── 화면 상태 (PC SettingsViewModel과 같은 값들) ──
	private sealed class State
	{
		public string Section = "계좌";

		// 분류
		public string NewExpense = "", NewIncome = "";

		// 예산
		public List<BudgetRow> Budgets = new();
		public string BudgetMessage = "";

		// 동기화
		public string SyncOwner = "", SyncRepo = "", SyncBranch = "main", ClientId = "", Token = "", InviteName = "";
		public bool AutoStart = true, AutoExit = true, ShowAdvanced;
		public string SyncStatus = ""; public bool SyncStatusOk;
		public bool SyncBusy; public string LoginCode = "";
		public CancellationTokenSource? LoginCts;
		public string UpdateStatus = "";

		// 로그
		public string? LogDay; public string LogSearch = "";
		public bool LogErrorsOnly, LogHideScreens = true;
	}

	/// <summary>체크 상태 (화면에서만, 저장 안 함)</summary>
	private interface ICheck { bool IsChecked { get; set; } }

	private sealed class BudgetRow : ICheck
	{
		public string Owner = Owners.All, Category = "전체", AmountText = "";
		public bool IsChecked { get; set; }
	}

	private record AccRow(AccountInfo A, decimal Balance) : ICheck
	{
		public string Title => string.IsNullOrWhiteSpace(A.Name) ? A.Bank : $"{A.Bank} · {A.Name}";
		public string RateText => A.InterestRate > 0 ? $"연 {A.InterestRate:0.###}%" : "";
		public string StatusText => A.IsClosed ? "해지" : A.ExcludeFromTotal ? "합계 제외" : "";
		public bool IsChecked { get; set; }
	}
	private record CardRow(CardInfo C, string LinkedAccount, decimal ThisMonth) : ICheck
	{
		public bool IsChecked { get; set; }
	}
	private sealed class CatRow : ICheck
	{
		public CatRow(string name) { Name = name; }
		public string Name { get; }
		public bool IsChecked { get; set; }
	}

	/// <summary>
	/// 한 목록의 체크 선택 (PC CheckGroup과 같음): 줄마다 체크칸(Box), 머리줄 '전체 선택'(All), 빨간 '선택 삭제 (N)'(DeleteButton — 0개면 숨김)
	/// </summary>
	private sealed class Picks
	{
		private readonly List<(ICheck Row, CheckBox Box)> _rows = new();
		private readonly Label _delText;
		private bool _sync;
		public CheckBox All { get; }
		public Border DeleteButton { get; }

		public Picks(Func<Task> onDelete)
		{
			All = NewBox();
			All.CheckedChanged += (_, a) =>
			{
				if (_sync) return;
				_sync = true;
				foreach (var (r, b) in _rows) { r.IsChecked = a.Value; b.IsChecked = a.Value; }
				_sync = false;
				Update();
			};
			DeleteButton = DK.DangerButton("선택 삭제 (0)", () => _ = onDelete());
			_delText = (Label)((HorizontalStackLayout)DeleteButton.Content).Children[0];
			DeleteButton.IsVisible = false;
		}

		/// <summary>줄 하나의 체크칸</summary>
		public CheckBox Box(ICheck row)
		{
			var cb = NewBox();
			cb.IsChecked = row.IsChecked;
			cb.CheckedChanged += (_, a) => { CheckedAt = DateTime.Now; row.IsChecked = a.Value; if (!_sync) Update(); };
			_rows.Add((row, cb));
			return cb;
		}

		/// <summary>'전체 선택' + 글자 붙은 줄 (분류 목록 머리)</summary>
		public View AllWithLabel()
		{
			var l = DK.T("전체 선택", 12);
			Desktop.Tap(l, () => All.IsChecked = !All.IsChecked, null);
			return DK.Row(2, All, l);
		}

		public void Update()
		{
			var n = _rows.Count(x => x.Row.IsChecked);
			_delText.Text = $"선택 삭제 ({n})";
			DeleteButton.IsVisible = n > 0;
			_sync = true;
			All.IsChecked = _rows.Count > 0 && n == _rows.Count;
			_sync = false;
		}

		private static CheckBox NewBox() => new() { Color = DK.Primary, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
	}

	/// <summary>마지막으로 체크칸을 누른 때 — 체크칸을 누를 때 줄 열기(수정)가 같이 되지 않게</summary>
	private static DateTime CheckedAt;
	private static Action<object> OpenUnlessChecked(Action<object> open) => o =>
		Application.Current!.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(60), () =>
		{
			if ((DateTime.Now - CheckedAt).TotalMilliseconds > 400) open(o);
		});

	/// <summary>DK.Table 머리줄 첫 칸에 '전체 선택' 체크칸 넣기</summary>
	private static void PutHeaderCheck(View table, CheckBox all)
	{
		if (table is VerticalStackLayout v && v.Children.Count > 0 && v.Children[0] is Grid header)
		{
			ToolTipProperties.SetText(all, "전체 선택");
			header.Add(all, 0, 0);
		}
	}

	/// <summary>
	/// app=false: 가계부 › 설정 탭 (계좌·카드·분류·예산) / app=true: 왼쪽 메뉴 › 앱 › 설정 (동기화·데이터·로그 — 가계부와 상관없는 앱 전체 설정)
	/// </summary>
	public static Page Create(bool app = false)
	{
		var st = new State();
		if (app) st.Section = "동기화";
		var host = new ContentView();
		Action render = () => { };
		var page = new DK.DPage(app ? "앱 설정" : "설정", () => render()) { RefreshOnSyncState = app };

		var (side, _) = DK.SideList(app
			? new (string, string, string?)[] { ("동기화", "동기화·이 기기", null), ("데이터", "데이터·백업", null), ("로그", "로그(기록)", null) }
			: new (string, string, string?)[] { ("계좌", "계좌·자산", null), ("카드", "카드", null), ("분류", "분류", null), ("예산", "예산", null) },
			st.Section, k =>
		{
			st.Section = k;
			if (k == "동기화") LoadSync(st);
			if (k == "로그") st.LogDay = null;
			render();
		}, 154);

		render = () =>
		{
			host.Content = st.Section switch
			{
				"계좌" => AccountsSection(),
				"카드" => CardsSection(),
				"분류" => CategoriesSection(st, render),
				"예산" => BudgetsSection(st, render),
				"동기화" => SyncSection(st, render),
				"데이터" => DataSection(),
				"로그" => LogSection(st),
				_ => new ContentView(),
			};
		};
		LoadSync(st);

		var leftCard = DK.Card(side, 8);
		leftCard.VerticalOptions = LayoutOptions.Start;
		var grid = DK.Cols("170,16,*", 0, leftCard, new ContentView(), host);
		page.Content = new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(0, 0, 0, 12), Children = { grid } } };
		return page;
	}

	// ═════════════════════ 공통 부품 ═════════════════════
	private static Border Section(View content) => DK.Card(content);

	/// <summary>DockPanel 머리: 왼쪽 제목(+설명), 오른쪽 버튼</summary>
	private static View HeaderRow(string title, string? sub, View? right, double bottom = 10)
	{
		var left = new VerticalStackLayout();
		var t = DK.CardTitle(title); t.Margin = 0; left.Add(t);
		if (sub != null) { var s = DK.SubText(sub); s.Margin = new Thickness(0, 4, 0, 0); left.Add(s); }
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, bottom) };
		g.Add(left, 0);
		if (right != null) { right.VerticalOptions = LayoutOptions.Start; g.Add(right, 1); }
		return g;
	}

	private static Border TextInput(string value, Action<string> set, string placeholder = "", bool password = false, Action? enter = null, TextAlignment align = TextAlignment.Start)
	{
		var e = new Entry { Text = value, FontSize = 13, Placeholder = placeholder, IsPassword = password, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = align };
		e.TextChanged += (_, a) => set(a.NewTextValue ?? "");
		if (enter != null) e.Completed += (_, _) => enter();
		return DK.Input(e);
	}

	private static View Check(string text, bool value, Action<bool> set)
	{
		var cb = new CheckBox { IsChecked = value, Color = DK.Primary, VerticalOptions = LayoutOptions.Center };
		cb.CheckedChanged += (_, a) => set(a.Value);
		var l = DK.T(text, 13);
		Desktop.Tap(l, () => cb.IsChecked = !cb.IsChecked, null);
		return DK.Row(2, cb, l);
	}

	private static Label RedLink(string text, Action onTap)
	{
		var l = DK.LinkButton(text, onTap);
		l.TextColor = DK.Error;
		return l;
	}

	private static Border Box(View content, Color bg, double radius, Thickness padding, Thickness margin) => new()
	{
		BackgroundColor = bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = radius },
		Padding = padding, Margin = margin, Content = content,
	};

	private static Label Bold(string t, double size = 13.5) => DK.T(t, size, true);

	private static void OpenFolder(string path)
	{
		try
		{
			Directory.CreateDirectory(path);
#if MACCATALYST
			UIKit.UIApplication.SharedApplication.OpenUrl(Foundation.NSUrl.FromFilename(path), new UIKit.UIApplicationOpenUrlOptions(), null);
#else
			Toast.Show(path);
#endif
		}
		catch (Exception ex) { Toast.Show($"폴더를 열 수 없어요: {ex.Message}"); }
	}

	private static Task Push(Page p) => HomeManager.Mobile.Services.Nav.Push(p);

	// ═════════════════════ 계좌·자산 ═════════════════════
	private static View AccountsSection()
	{
		var s = AppState.Store;
		var rows = s.Data.Accounts.OrderBy(a => a.IsClosed).ThenBy(a => Array.IndexOf(AccountKinds.List, a.Kind))   // 같은 묶음 안은 저장된 순서 (끌어서 바꿈)
			.Select(a => new AccRow(a, s.AccountBalance(a) + s.StockValueOf(a))).ToList();
		// 체크한 계좌 한꺼번에 삭제 (한 개 삭제와 같은 방법 · 저장은 한 번)
		var picks = new Picks(async () =>
		{
			var list = rows.Where(r => r.IsChecked).Select(r => r.A).ToList();
			if (list.Count == 0) return;
			var ids = list.Select(a => a.Id).ToHashSet();
			var used = s.Data.Entries.Count(e => ids.Contains(e.AccountId) || ids.Contains(e.ToAccountId));
			var msg = $"{list.Count}개를 삭제할까요?" + (used > 0
				? $"\n\n선택한 계좌를 쓴 내역이 {used}건 있습니다.\n삭제하면 그 내역들에서 계좌 정보가 빠집니다. (내역 자체는 남음)\n삭제 대신 '해지됨'으로 표시하는 걸 추천해요."
				: "");
			if (!await Shell.Current.DisplayAlert("삭제 확인", msg, "삭제", "취소")) return;
			foreach (var a in list) s.Data.Accounts.Remove(a);
			foreach (var r in rows) r.IsChecked = false;
			AppState.Save($"계좌 삭제: {list.Count}개");
		});
		var cols = new List<DK.Col>
		{
			new("", "56", o => DeskListKit.GripCell(picks.Box((AccRow)o), o, (a, b) => DeskListKit.MoveAndSave(s.Data.Accounts, ((AccRow)a).A, ((AccRow)b).A, "계좌"))),
			new("사용자", "70", o => DK.OwnerBadge(((AccRow)o).A.Owner)),
			DK.TextCol("종류", "80", o => ((AccRow)o).A.Kind),
			DK.TextCol("은행 · 이름", "*", o => ((AccRow)o).Title),
			new("계좌번호", "190", o => NumberCell(((AccRow)o).A.Number)),
			DK.TextCol("이율", "80", o => ((AccRow)o).RateText),
			DK.TextCol("만기", "90", o => ((AccRow)o).A.MaturityDate?.ToString("yyyy.MM.dd") ?? ""),
			DK.TextCol("상태", "70", o => ((AccRow)o).StatusText),
			DK.TextCol("현재 잔액", "130", o => DK.Won(((AccRow)o).Balance), TextAlignment.End, bold: true),
			DK.TextCol("", "60", _ => "수정", color: _ => DK.Primary),
		};
		var (table, _) = DK.Table(cols, rows, OpenUnlessChecked(o => _ = Push(AccountEditPage.Create(((AccRow)o).A))), "등록된 계좌가 없어요.");
		PutHeaderCheck(table, picks.All);
		picks.Update();
		return Section(DK.Stack(0,
			HeaderRow("내 계좌·자산 목록", "입출금통장, 예금, 적금, 증권, 현금지갑 등을 등록하세요. 행을 누르면 수정합니다.",
				DK.Row(8, picks.DeleteButton, DK.PrimaryButton("＋ 계좌·자산 추가", () => _ = Push(AccountEditPage.Create(null))))),
			table));
	}

	// ═════════════════════ 카드 ═════════════════════
	private static View CardsSection()
	{
		var s = AppState.Store;
		var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var rows = s.Data.Cards.OrderBy(c => c.IsClosed).ThenBy(c => c.Kind != PayMethods.Credit)   // 같은 묶음 안은 저장된 순서 (끌어서 바꿈)
			.Select(c => new CardRow(c, c.Kind == PayMethods.EasyPay && s.CardName(c.LinkedCardId) is { Length: > 0 } via ? $"→ {via}" : s.AccountName(c.LinkedAccountId), s.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)))).ToList();
		// 체크한 카드 한꺼번에 삭제
		var picks = new Picks(async () =>
		{
			var list = rows.Where(r => r.IsChecked).Select(r => r.C).ToList();
			if (list.Count == 0) return;
			var ids = list.Select(c => c.Id).ToHashSet();
			var used = s.Data.Entries.Count(e => ids.Contains(e.CardId));
			var msg = $"{list.Count}개를 삭제할까요?" + (used > 0
				? $"\n\n선택한 카드로 쓴 내역이 {used}건 있습니다.\n삭제하면 통계에서 카드 이름이 사라집니다. 삭제 대신 '해지됨' 표시를 추천해요."
				: "");
			if (!await Shell.Current.DisplayAlert("삭제 확인", msg, "삭제", "취소")) return;
			foreach (var c in list) s.Data.Cards.Remove(c);
			foreach (var r in rows) r.IsChecked = false;
			AppState.Save($"카드 삭제: {list.Count}개");
		});
		var cols = new List<DK.Col>
		{
			new("", "56", o => DeskListKit.GripCell(picks.Box((CardRow)o), o, (a, b) => DeskListKit.MoveAndSave(s.Data.Cards, ((CardRow)a).C, ((CardRow)b).C, "카드"))),
			new("사용자", "70", o => DK.OwnerBadge(((CardRow)o).C.Owner)),
			DK.TextCol("종류", "80", o => ((CardRow)o).C.Kind),
			DK.TextCol("카드", "*", o => ((CardRow)o).C.Display),
			DK.TextCol("끝자리", "60", o => ((CardRow)o).C.Last4),
			DK.TextCol("결제일", "60", o => ((CardRow)o).C.Kind == PayMethods.Credit ? $"{((CardRow)o).C.PaymentDay}일" : "-"),   // 체크·간편결제는 결제일 없음
			DK.TextCol("결제/연결 계좌", "170", o => ((CardRow)o).LinkedAccount),
			DK.TextCol("이번 달 사용", "110", o => DK.Won(((CardRow)o).ThisMonth)),
			DK.TextCol("", "60", _ => "수정", color: _ => DK.Primary),
		};
		var (table, _) = DK.Table(cols, rows, OpenUnlessChecked(o => _ = Push(CardEditPage.Create(((CardRow)o).C))), "등록된 카드가 없어요.");
		PutHeaderCheck(table, picks.All);
		picks.Update();
		return Section(DK.Stack(0,
			HeaderRow("내 카드 목록", "카드사·카드 이름·결제일·결제 계좌를 등록해두면 입력할 때 골라 쓰기만 하면 돼요.",
				DK.Row(8, picks.DeleteButton, DK.PrimaryButton("＋ 카드 추가", () => _ = Push(CardEditPage.Create(null))))),
			table));
	}

	// ═════════════════════ 분류 ═════════════════════
	private static View CategoriesSection(State st, Action render)
	{
		var d = AppState.Store.Data;
		var reset = DK.LinkButton("기본값으로 되돌리기", async () =>
		{
			if (!await Shell.Current.DisplayAlert("분류 초기화", "분류를 기본값으로 되돌릴까요? (기존 내역의 분류 이름은 그대로 남습니다)", "예", "아니요")) return;
			d.ExpenseCategories = new(Defaults.ExpenseCategories);
			d.IncomeCategories = new(Defaults.IncomeCategories);
			AppState.Save("분류 기본값으로");
		});
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 10) };
		var title = DK.CardTitle("지출/수입 분류"); title.Margin = 0;
		head.Add(title, 0); head.Add(reset, 1);

		View column(string label, Color color, List<string> list, Func<string> get, Action<string> set, string kind)
		{
			void add()
			{
				var n = get().Trim();
				if (n == "" || list.Contains(n)) return;
				list.Add(n); set("");
				AppState.Save($"분류 추가: {n}");
				render();
			}
			var lbl = DK.T(label, 13, true, color); lbl.Margin = new Thickness(0, 0, 0, 6);
			var addBtn = DK.PrimaryButton("추가", add); addBtn.Padding = new Thickness(12, 6);
			var inputRow = DK.Cols("*,6,Auto", 0, TextInput(get(), set, enter: add), new ContentView(), addBtn);
			inputRow.Margin = new Thickness(0, 0, 0, 8);
			// 체크 선택 → 한꺼번에 삭제 (한 개 삭제와 같은 방법 · 저장은 한 번)
			var catRows = list.Select(c => new CatRow(c)).ToList();
			var picks = new Picks(async () =>
			{
				var names = catRows.Where(r => r.IsChecked).Select(r => r.Name).ToList();
				if (names.Count == 0) return;
				if (!await Shell.Current.DisplayAlert("삭제 확인", $"{names.Count}개를 삭제할까요?\n(이 분류로 적은 기존 내역은 그대로 남습니다)", "삭제", "취소")) return;
				int n = names.Count(list.Remove);
				foreach (var r in catRows) r.IsChecked = false;
				if (n > 0) AppState.Save($"분류 삭제: {n}개");
			});
			picks.DeleteButton.Padding = new Thickness(12, 5);
			var checkHead = DK.Cols("*,Auto", 0, picks.AllWithLabel(), picks.DeleteButton);
			checkHead.Margin = new Thickness(6, 0, 0, 6);
			checkHead.MinimumHeightRequest = 28;
			var items = new VerticalStackLayout();
			foreach (var cr in catRows)
			{
				var name = cr.Name;
				var right = DK.Row(12,
					RedLink("삭제", () => { if (list.Remove(name)) AppState.Save($"분류 삭제: {name}"); }));
				var box = picks.Box(cr);
				box.Margin = new Thickness(0, 0, 8, 0);
				var row = DK.Cols("Auto,Auto,*,Auto", 0, Reorder.Handle(), box, DK.T(name, 13), right);
				var line = new ContentView { Padding = new Thickness(6, 5), Content = row, BackgroundColor = Colors.White };
				Reorder.Enable(line, name, (a, b) => DeskListKit.MoveAndSave(list, (string)a, (string)b, kind + " 분류"));   // 끌어서 순서 바꾸기
				items.Add(new VerticalStackLayout
				{
					Children = { line, new BoxView { HeightRequest = 1, Color = DK.Line } }
				});
			}
			picks.Update();
			return DK.Stack(0, lbl, inputRow, checkHead, items);
		}

		var cols = DK.Cols("*,24,*", 0,
			column("지출 분류", DK.Expense, d.ExpenseCategories, () => st.NewExpense, v => st.NewExpense = v, "지출"),
			new ContentView(),
			column("수입 분류", DK.Income, d.IncomeCategories, () => st.NewIncome, v => st.NewIncome = v, "수입"));
		return Section(DK.Stack(0, head, cols));
	}

	// ═════════════════════ 예산 ═════════════════════
	private static bool BudgetsDirty(State st, LedgerData d) =>
		st.Budgets.Count != d.Budgets.Count ||
		st.Budgets.Zip(d.Budgets).Any(p => p.First.Owner != p.Second.Owner || p.First.Category != p.Second.Category
										|| (MoneyText.Parse(p.First.AmountText) ?? 0) != p.Second.Amount);

	private static View BudgetsSection(State st, Action render)
	{
		var d = AppState.Store.Data;
		if (st.Budgets.Count == 0 || !BudgetsDirty(st, d))
			st.Budgets = d.Budgets.Select(b => new BudgetRow { Owner = b.Owner, Category = b.Category, AmountText = b.Amount.ToString("N0") }).ToList();

		var owners = new List<string> { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint };
		var cats = new[] { "전체" }.Concat(d.ExpenseCategories).ToList();
		const string widths = "22,40,120,10,160,10,160,*";

		// 체크한 예산 줄 한꺼번에 지우기 — 한 줄 삭제처럼 목록에서만 빼고, [예산 저장]을 눌러야 반영
		var picks = new Picks(async () =>
		{
			var list = st.Budgets.Where(b => b.IsChecked).ToList();
			if (list.Count == 0) return;
			if (!await Shell.Current.DisplayAlert("삭제 확인", $"{list.Count}개를 삭제할까요?", "삭제", "취소")) return;
			foreach (var b in list) st.Budgets.Remove(b);
			st.BudgetMessage = $"{list.Count}줄을 지웠어요. [예산 저장]을 눌러야 반영돼요.";
			render();
		});
		ToolTipProperties.SetText(picks.All, "전체 선택");

		var title = DK.CardTitle("월 예산"); title.Margin = 0;
		var sub = DK.SubText("한 달에 쓸 금액을 정해두면 '한눈에' 화면에 막대로 보여주고, 80%/100%가 되면 알림을 드려요. 전체 예산 + 분류별 예산(예: 외식 30만원)을 섞어서 쓸 수 있어요.");
		sub.Margin = new Thickness(0, 4, 0, 12);
		var head = DK.Cols(widths, 0, new ContentView(), picks.All, DK.SubText("누구"), new ContentView(), DK.SubText("분류"), new ContentView(), DK.SubText("한 달 금액"));
		head.Margin = new Thickness(0, 0, 0, 4);

		Border pick(List<string> items, string sel, Action<string> set)
		{
			var list = items.Contains(sel) ? items : items.Append(sel).ToList();
			var p = new Picker { ItemsSource = list, SelectedItem = sel, FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
			p.SelectedIndexChanged += (_, _) => { if (p.SelectedItem is string v) set(v); };
			return DK.Input(p);
		}

		var rows = new VerticalStackLayout();
		foreach (var b in st.Budgets)
		{
			var r = b;
			var del = RedLink("삭제", () => { st.Budgets.Remove(r); render(); });
			del.Margin = new Thickness(8, 0, 0, 0);
			var g = DK.Cols(widths, 0,
				Reorder.Handle(),
				picks.Box(r),
				pick(owners, r.Owner, v => r.Owner = v), new ContentView(),
				pick(cats, r.Category, v => r.Category = v), new ContentView(),
				TextInput(r.AmountText, v => r.AmountText = v, align: TextAlignment.End), del);
			g.Margin = new Thickness(0, 0, 0, 6);
			// 끌어서 순서 바꾸기 — 편집 목록 안에서만, [예산 저장]을 눌러야 반영
			Reorder.Enable(g, r, (a, t) =>
			{
				if (!ListOrder.Move(st.Budgets, (BudgetRow)a, (BudgetRow)t)) return;
				st.BudgetMessage = "순서를 바꿨어요. [예산 저장]을 눌러야 반영돼요.";
				render();
			});
			rows.Add(g);
		}

		var msg = DK.T(st.BudgetMessage, 13, false, DK.Success); msg.Margin = new Thickness(12, 0, 0, 0);
		var addBtn = DK.SecondaryButton("＋ 예산 줄 추가", () => { st.Budgets.Add(new BudgetRow()); render(); });
		var saveBtn = DK.PrimaryButton("예산 저장", () =>
		{
			d.Budgets = st.Budgets.Select(b => new BudgetItem { Owner = b.Owner, Category = b.Category, Amount = MoneyText.Parse(b.AmountText) ?? 0 })
				.Where(b => b.Amount > 0)
				.GroupBy(b => (b.Owner, b.Category)).Select(g => g.Last()).ToList();
			st.BudgetMessage = $"예산 {d.Budgets.Count}개를 저장했어요 ✔";
			st.Budgets.Clear();
			AppState.Save("예산 변경");
			render();
		});
		picks.Update();
		var buttons = DK.Row(8, addBtn, saveBtn, picks.DeleteButton, msg);
		buttons.Margin = new Thickness(0, 8, 0, 0);
		return Section(DK.Stack(0, title, sub, head, rows, buttons));
	}

	// ═════════════════════ 동기화 ═════════════════════
	private static void LoadSync(State st)
	{
		var s = SyncSettings.Load();
		st.SyncOwner = s.Owner; st.SyncRepo = s.Repo; st.SyncBranch = s.Branch;
		st.AutoStart = s.AutoOnStart; st.AutoExit = s.AutoOnExit; st.ClientId = s.ClientId;
	}

	private static SyncSettings SaveSync(State st)
	{
		var s = SyncSettings.Load();
		s.Owner = st.SyncOwner.Trim(); s.Repo = st.SyncRepo.Trim();
		s.Branch = string.IsNullOrWhiteSpace(st.SyncBranch) ? "main" : st.SyncBranch.Trim();
		s.AutoOnStart = st.AutoStart; s.AutoOnExit = st.AutoExit; s.ClientId = st.ClientId.Trim();
		if (!string.IsNullOrWhiteSpace(st.Token)) { s.SetToken(st.Token.Trim()); st.Token = ""; s.Login = ""; }
		s.Save();
		return s;
	}

	private static bool IsOwner(SyncSettings s) =>
		s.TokenProtected != "" && string.Equals(s.Login, s.Owner, StringComparison.OrdinalIgnoreCase);

	private static void Status(State st, Action render, string msg, bool ok) { st.SyncStatus = msg; st.SyncStatusOk = ok; render(); }

	/// <summary>GitHub로 로그인 (기기 코드 방식) — PC LoginGitHub와 같은 흐름</summary>
	private static async Task LoginAsync(State st, Action render)
	{
		if (st.SyncBusy) return;
		var s = SaveSync(st);
		var clientId = GitHubAuth.EffectiveClientId(s);
		if (clientId == "")
		{
			st.ShowAdvanced = true;
			Status(st, render, "지금은 토큰으로 연결해요. 아래 '고급 설정'의 안내대로 토큰을 만들어 붙여넣고 [저장]을 눌러주세요.", false);
			return;
		}
		st.LoginCts?.Cancel();
		st.LoginCts = new CancellationTokenSource();
		try
		{
			st.SyncBusy = true; Status(st, render, "GitHub에 연결 중...", true);
			var dc = await GitHubAuth.StartAsync(clientId);
			st.LoginCode = dc.UserCode;
			try { await Clipboard.Default.SetTextAsync(dc.UserCode); } catch { }
			Status(st, render, $"열린 브라우저에 코드 {dc.UserCode} 를 붙여넣고(이미 복사됨) [Authorize]를 눌러주세요.", true);
			try { await Browser.Default.OpenAsync(dc.VerifyUrl, BrowserLaunchMode.SystemPreferred); } catch { }
			var token = await GitHubAuth.WaitForTokenAsync(clientId, dc, st.LoginCts.Token);
			var login = await GitHubAuth.GetLoginAsync(token) ?? "";
			s = SyncSettings.Load(); s.SetToken(token); s.Login = login; s.Save();
			st.LoginCode = "";
			AppLog.Info($"GitHub 로그인(맥): {login}");
			st.SyncBusy = false;
			await ConnectAsync(st, render, s);
		}
		catch (OperationCanceledException) { Status(st, render, "로그인을 취소했어요.", true); }
		catch (Exception ex) { AppLog.Warn($"GitHub 로그인 실패: {ex.Message}"); Status(st, render, $"로그인 실패: {ex.Message}", false); }
		finally { st.LoginCode = ""; st.SyncBusy = false; render(); }
	}

	/// <summary>로그인 직후: 연결 확인 → (주인이면 저장소가 없을 때 자동으로 만듦) → 첫 동기화</summary>
	private static async Task ConnectAsync(State st, Action render, SyncSettings s)
	{
		st.SyncBusy = true; Status(st, render, "데이터 저장소 확인 중...", true);
		var (ok, msg) = await GitHubSync.TestAsync(s);
		if (!ok && IsOwner(s) && msg.Contains("아직 없어요"))
		{
			var (made, m2) = await GitHubSync.CreateRepoAsync(s);
			if (made) (ok, msg) = await GitHubSync.TestAsync(s);
			else msg = m2;
		}
		st.SyncBusy = false; Status(st, render, msg, ok);
		if (ok) await SyncNowAsync(st, render);
	}

	private static async Task SyncNowAsync(State st, Action render)
	{
		if (st.SyncBusy) return;
		var s = SaveSync(st);
		if (!s.IsConfigured) { Status(st, render, "먼저 [GitHub로 로그인]을 해주세요.", false); return; }
		st.SyncBusy = true; Status(st, render, "동기화 중... (받기 → 합치기 → 올리기)", true);
		try
		{
			var r = await AppState.SyncAsync(quiet: true);
			if (r != null) { st.SyncStatus = r.Message; st.SyncStatusOk = r.Ok; }
			else if (AppState.Syncing) { st.SyncStatus = "이미 동기화 중이에요."; st.SyncStatusOk = true; }
			else { st.SyncStatus = "동기화하지 못했어요. 인터넷 연결을 확인해 주세요."; st.SyncStatusOk = false; }
		}
		finally { st.SyncBusy = false; render(); }
	}

	private static async Task SaveAndTestAsync(State st, Action render)
	{
		if (st.SyncBusy) return;
		var s = SaveSync(st);
		if (!s.IsConfigured) { Status(st, render, "먼저 [GitHub로 로그인]을 해주세요.", false); return; }
		st.SyncBusy = true; Status(st, render, "연결 확인 중...", true);
		try
		{
			if (s.Login == "") { s.Login = await GitHubAuth.GetLoginAsync(s.GetToken()) ?? ""; s.Save(); }
			var (ok, msg) = await GitHubSync.TestAsync(s);
			AppLog.Info($"동기화 설정 저장(맥): {s.Owner}/{s.Repo} → {msg}");
			st.SyncStatus = msg; st.SyncStatusOk = ok;
		}
		catch (Exception ex) { st.SyncStatus = $"연결 실패: {ex.Message}"; st.SyncStatusOk = false; }
		finally { st.SyncBusy = false; render(); }
	}

	private static async Task RepoActionAsync(State st, Action render, string busyText, Func<SyncSettings, Task<(bool ok, string message)>> act, Action? onOk = null)
	{
		if (st.SyncBusy) return;
		var s = SaveSync(st);
		st.SyncBusy = true; Status(st, render, busyText, true);
		try
		{
			var (ok, msg) = await act(s);
			st.SyncStatus = msg; st.SyncStatusOk = ok;
			if (ok) onOk?.Invoke();
		}
		catch (Exception ex) { st.SyncStatus = ex.Message; st.SyncStatusOk = false; }
		finally { st.SyncBusy = false; render(); }
	}

	private static async Task LogoutAsync(State st, Action render)
	{
		if (!await Shell.Current.DisplayAlert("로그아웃", "이 맥에서 GitHub 연결을 끊을까요? (데이터는 그대로 있어요)", "끊기", "취소")) return;
		var s = SyncSettings.Load();
		s.TokenProtected = ""; s.Login = ""; s.Save();
		TokenStore.Clear();
		Status(st, render, "이 맥에서 로그아웃했어요. (데이터는 그대로 있어요)", true);
	}

	private static async Task CheckUpdateAsync(State st, Action render)
	{
		st.UpdateStatus = "확인 중..."; render();
		var info = await MobileUpdater.CheckAsync();
		if (info == null) { st.UpdateStatus = $"최신 버전이에요 ({AppInfo.Current.VersionString})."; render(); return; }
		st.UpdateStatus = $"새 버전 {info.VersionText}이 있어요."; render();
		if (!await Shell.Current.DisplayAlert("새 버전", $"새 버전 {info.VersionText}이 나왔어요.", MobileUpdater.ActionText, "취소")) return;
		st.UpdateStatus = $"새 버전 {info.VersionText} 받는 중..."; render();
		var ok = await MobileUpdater.InstallAsync(info);
		st.UpdateStatus = ok ? $"새 버전 {info.VersionText}을 다운로드 폴더에 받아뒀어요." : "받기에 실패했어요. 잠시 후 다시 해주세요.";
		render();
	}

	private static View SyncSection(State st, Action render)
	{
		var s = SyncSettings.Load();
		var hasToken = s.TokenProtected != "";
		var login = hasToken ? s.Login : "";
		var owner = IsOwner(s);
		var last = s.LastSync is { } t ? $"마지막 동기화: {t:yyyy.MM.dd HH:mm} · {s.LastResult}" : "아직 동기화한 적 없어요";

		var root = new VerticalStackLayout();
		var title = DK.CardTitle("두 PC 동기화 (GitHub 비공개 저장소)"); title.Margin = 0;
		var intro = DK.SubText("각자 PC에서 따로 쓰다가 [동기화]를 누르면 GitHub 비공개 저장소에서 받아와(풀) 합치고 다시 올려요(푸시). 같은 내역을 양쪽에서 고쳤으면 칸 단위로 합치고, 같은 칸을 둘 다 고쳤으면 동기화를 누른 PC 기준이에요. 동기화 전 상태는 backup 폴더에 자동 보관돼요.");
		intro.Margin = new Thickness(0, 4, 0, 14);
		root.Add(title); root.Add(intro);

		// ① 로그인
		var step1 = new VerticalStackLayout { Children = { Bold("① GitHub 로그인 (PC마다 한 번)") } };
		if (!hasToken)
		{
			var help = DK.SubText("버튼을 누르면 브라우저가 열려요. 화면에 나온 코드를 붙여넣고(자동 복사됨) Authorize를 누르면 끝. 비밀번호는 브라우저에서만 입력하고 이 프로그램은 몰라요.");
			help.Margin = new Thickness(0, 8, 0, 0);
			step1.Add(help);
			var btns = DK.Row(8, DK.PrimaryButton("GitHub로 로그인", () => _ = LoginAsync(st, render), Ic.User));
			if (st.LoginCode != "") btns.Add(DK.LinkButton("취소", () => st.LoginCts?.Cancel()));
			btns.Margin = new Thickness(0, 10, 0, 0);
			step1.Add(btns);
			if (st.LoginCode != "")
			{
				step1.Add(new Border
				{
					BackgroundColor = Colors.White, Stroke = DK.FieldLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
					Padding = new Thickness(14, 10), Margin = new Thickness(0, 10, 0, 0), HorizontalOptions = LayoutOptions.Start,
					Content = DK.Stack(0,
						DK.SubText("브라우저에 넣을 코드"),
						new Label { Text = st.LoginCode, FontFamily = Mono, FontSize = 26, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary },
						DK.SubText("승인하면 자동으로 다음 단계로 넘어가요...")),
				});
			}
		}
		else
		{
			var fs = new FormattedString();
			fs.Spans.Add(new Span { Text = " 로그인됨: ", FontSize = 13, TextColor = DK.Text });
			fs.Spans.Add(new Span { Text = login, FontSize = 13, TextColor = DK.Text, FontAttributes = FontAttributes.Bold });
			fs.Spans.Add(new Span { Text = " (이 맥에 암호화돼 저장)", FontSize = 12, TextColor = Color.FromArgb("#8A94A6") });
			var info = DK.Row(4, Desktop.Icon(Ic.Check, DK.Success, 14), new Label { FormattedText = fs, VerticalOptions = LayoutOptions.Center });
			var row = DK.Cols("*,Auto", 8, info, DK.LinkButton("로그아웃", () => _ = LogoutAsync(st, render)));
			row.Margin = new Thickness(0, 8, 0, 0);
			step1.Add(row);
		}
		root.Add(Box(step1, Soft, 10, new Thickness(16, 14), 0));

		// ② 데이터 저장소
		var step2 = new VerticalStackLayout { Children = { Bold("② 함께 쓰는 데이터 저장소") } };
		var repoText = new FormattedString();
		repoText.Spans.Add(new Span { Text = "두 PC 모두 같은 저장소를 써요: " });
		repoText.Spans.Add(new Span { Text = $"{st.SyncOwner}/{st.SyncRepo}", FontAttributes = FontAttributes.Bold });
		repoText.Spans.Add(new Span { Text = " · 주인 계정으로 로그인하면 없을 때 자동으로 비공개로 만들어요. 다른 사람은 주인이 초대해야 들어올 수 있고, 초대는 로그인하면 자동 수락돼요." });
		step2.Add(new Label { FormattedText = repoText, FontSize = 12, TextColor = DK.Sub, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(0, 4, 0, 8) });
		if (owner)
		{
			var fl = DK.FieldLabel("함께 쓸 사람 초대 (아내 GitHub 아이디)"); fl.Margin = new Thickness(0, 0, 0, 4);
			var invInput = TextInput(st.InviteName, v => st.InviteName = v); invInput.WidthRequest = 220;
			step2.Add(fl);
			step2.Add(DK.Row(8, invInput,
				DK.SecondaryButton("초대하기", () =>
				{
					if (string.IsNullOrWhiteSpace(st.InviteName)) { Status(st, render, "초대할 GitHub 아이디를 넣어주세요.", false); return; }
					_ = RepoActionAsync(st, render, "초대 중...", x => GitHubSync.InviteAsync(x, st.InviteName.Trim()), () => st.InviteName = "");
				}),
				DK.LinkButton("저장소 만들기", () => _ = RepoActionAsync(st, render, "저장소 만드는 중...", GitHubSync.CreateRepoAsync))));
		}
		root.Add(Box(step2, Soft, 10, new Thickness(16, 14), new Thickness(0, 10, 0, 0)));

		// ③ 동기화
		var syncBtns = DK.Row(8,
			DK.PrimaryButton(AppState.Syncing || st.SyncBusy ? "동기화 중..." : "지금 동기화 (받기 + 올리기)", () => _ = SyncNowAsync(st, render), Desktop.Icons.Sync),
			DK.SecondaryButton("연결 확인", () => _ = SaveAndTestAsync(st, render)));
		syncBtns.Margin = new Thickness(0, 14, 0, 0);
		root.Add(syncBtns);
		var checks = DK.Row(20,
			Check("앱을 켤 때 자동 동기화", st.AutoStart, v => { st.AutoStart = v; SaveSync(st); }),
			Check("앱을 끌 때 자동 동기화", st.AutoExit, v => { st.AutoExit = v; SaveSync(st); }));
		checks.Margin = new Thickness(0, 12, 0, 0);
		root.Add(checks);
		if (st.SyncStatus != "")
			root.Add(Box(new Label { Text = st.SyncStatus, FontSize = 12.5, TextColor = DK.Text, LineBreakMode = LineBreakMode.WordWrap },
				Color.FromArgb(st.SyncStatusOk ? "#E7F6EF" : "#FFF4E5"), 8, new Thickness(12, 8), new Thickness(0, 12, 0, 0)));
		var lastLbl = DK.SubText(last); lastLbl.Margin = new Thickness(0, 8, 0, 0);
		root.Add(lastLbl);

		// 이 기기를 쓰는 사람 (폰 '더보기'에 있는 것)
		var me = DK.Seg(new[] { Owners.Husband, Owners.Wife }, AppState.Me, o => { AppState.Me = o; Toast.Show($"이 기기를 쓰는 사람: {o}"); });
		var meSub = DK.SubText("새 내역·메모·일기의 기본 사용자가 돼요."); meSub.Margin = new Thickness(0, 4, 0, 8);
		root.Add(Box(DK.Stack(0, Bold("이 기기를 쓰는 사람"), meSub, me.View), Soft, 10, new Thickness(16, 14, 16, 8), new Thickness(0, 20, 0, 0)));

		// 프로그램 업데이트
		var upTitle = new FormattedString();
		upTitle.Spans.Add(new Span { Text = "프로그램 업데이트 · 현재 버전 " });
		upTitle.Spans.Add(new Span { Text = AppInfo.Current.VersionString });
		var upSub = DK.SubText("새 버전이 나오면 켤 때 알려드려요. [지금 업데이트 확인]을 누르면 바로 확인하고, 받은 새 앱은 다운로드 폴더에 풀려요. 응용 프로그램 폴더의 앱과 바꾸면 끝이에요.");
		upSub.Margin = new Thickness(0, 4, 0, 8);
		var upRow = DK.Row(10, DK.SecondaryButton("지금 업데이트 확인", () => _ = CheckUpdateAsync(st, render)), DK.T(st.UpdateStatus, 12.5));
		root.Add(Box(DK.Stack(0, new Label { FormattedText = upTitle, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Text }, upSub, upRow),
			DK.PrimaryLight, 10, new Thickness(16, 12), new Thickness(0, 12, 0, 0)));

		// 고급
		var adv = Check("고급 설정 보기", st.ShowAdvanced, v => { st.ShowAdvanced = v; render(); });
		adv.Margin = new Thickness(0, 18, 0, 0);
		root.Add(adv);
		if (st.ShowAdvanced)
		{
			View field(string label, Border input) { var l = DK.FieldLabel(label); l.Margin = new Thickness(0, 0, 0, 4); return DK.Stack(0, l, input); }
			var grid = DK.Cols("*,12,*,12,110", 0,
				field("저장소 주인 (GitHub 아이디)", TextInput(st.SyncOwner, v => st.SyncOwner = v)), new ContentView(),
				field("데이터 저장소 이름 (비공개)", TextInput(st.SyncRepo, v => st.SyncRepo = v)), new ContentView(),
				field("브랜치", TextInput(st.SyncBranch, v => st.SyncBranch = v)));
			grid.Margin = new Thickness(0, 8, 0, 0);
			root.Add(grid);
			if (string.IsNullOrWhiteSpace(GitHubAuth.ClientId))
			{
				root.Add(DK.FieldLabel("OAuth App Client ID (로그인용, 공개값)"));
				root.Add(TextInput(st.ClientId, v => st.ClientId = v));
			}

			var how = new FormattedString();
			how.Spans.Add(new Span { Text = "· 저장소 주인 계정:", FontAttributes = FontAttributes.Bold });
			how.Spans.Add(new Span { Text = " 비공개 저장소 HomeManager-data를 먼저 만들고(Private 필수) → Fine-grained token → Only select repositories에서 그 저장소 선택 → Permissions의 Contents를 Read and write로.\n" });
			how.Spans.Add(new Span { Text = "· 다른 계정(아내):", FontAttributes = FontAttributes.Bold });
			how.Spans.Add(new Span { Text = " 주인이 저장소 Settings → Collaborators에서 초대 → 아내가 메일/알림에서 수락 → 아내 계정에서 Tokens (classic) → repo 체크. (Fine-grained 토큰은 남의 저장소에 못 들어가요)\n" });
			how.Spans.Add(new Span { Text = "· 만료일은 1년 정도로. 만료되면 새로 만들어 다시 붙여넣으면 돼요." });
			Border small(string text, string url) => DK.SecondaryButton(text, () => _ = Browser.Default.OpenAsync(url, BrowserLaunchMode.SystemPreferred));
			var links = DK.Row(6,
				small("저장소 만들기", "https://github.com/new?name=HomeManager-data&visibility=private"),
				small("Fine-grained 토큰 (주인)", "https://github.com/settings/personal-access-tokens/new"),
				small("Classic 토큰 (아내)", "https://github.com/settings/tokens/new?scopes=repo&description=HomeManager"));
			links.Margin = new Thickness(0, 8, 0, 0);
			root.Add(Box(DK.Stack(0,
					DK.T("토큰으로 연결하는 방법 (PC마다 한 번)", 13, true),
					new Label { FormattedText = how, FontSize = 12, TextColor = DK.Text, LineHeight = 1.4, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(0, 4, 0, 0) },
					links),
				DK.PrimaryLight, 10, new Thickness(14, 10), new Thickness(0, 12, 0, 0)));

			root.Add(DK.FieldLabel("토큰 붙여넣기"));
			root.Add(DK.Cols("*,8,Auto", 0,
				TextInput("", v => st.Token = v, "github_pat_로 시작하는 토큰", password: true), new ContentView(),
				DK.SecondaryButton("저장", () => _ = SaveAndTestAsync(st, render))));
		}
		return Section(root);
	}

	// ═════════════════════ 데이터·백업 ═════════════════════
	private static readonly JsonSerializerOptions BackupJson = new()
	{
		WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
	};

	private static string Downloads => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

	private static View DataSection()
	{
		var store = AppState.Store;
		var d = store.Data;
		string fileInfo;
		try
		{
			var fi = new FileInfo(store.FilePath);
			fileInfo = fi.Exists ? $"내역 {d.Entries.Count:N0}건 · 계좌 {d.Accounts.Count}개 · 카드 {d.Cards.Count}개 · 마지막 저장 {fi.LastWriteTime:yyyy.MM.dd HH:mm}" : "아직 저장된 파일이 없습니다";
		}
		catch { fileInfo = ""; }

		var root = new VerticalStackLayout();
		root.Add(DK.CardTitle("저장 위치"));
		root.Add(Box(new Label { Text = store.DataFolder, FontFamily = Mono, FontSize = 12, TextColor = DK.Text, LineBreakMode = LineBreakMode.CharacterWrap },
			DK.HeaderBg, 6, new Thickness(10, 8), 0));
		var fiLbl = DK.SubText(fileInfo); fiLbl.Margin = new Thickness(0, 6, 0, 0);
		root.Add(fiLbl);
		var btns = DK.Row(8, DK.SecondaryButton("폴더 열기", () => OpenFolder(store.DataFolder)));
		btns.Margin = new Thickness(0, 10, 0, 0);
		root.Add(btns);
		var note = new FormattedString();
		note.Spans.Add(new Span { Text = "맥에서는 저장 위치를 바꾸지 않아요\n", FontAttributes = FontAttributes.Bold });
		note.Spans.Add(new Span { Text = "PC·폰과 같이 쓰려면 [동기화] 메뉴에서 GitHub로 로그인하세요. 같은 비공개 저장소로 받아와 합치고 다시 올려요." });
		root.Add(Box(new Label { FormattedText = note, FontSize = 12, TextColor = DK.Text, LineHeight = 1.4, LineBreakMode = LineBreakMode.WordWrap },
			DK.PrimaryLight, 8, new Thickness(12, 10), new Thickness(0, 12, 0, 0)));

		var t2 = DK.CardTitle("백업 · 내보내기"); t2.Margin = new Thickness(0, 22, 0, 6);
		var sub = DK.SubText("저장할 때마다 이전 파일(.bak)과 날짜별 백업(backup 폴더)이 자동으로 만들어져요."); sub.Margin = new Thickness(0, 0, 0, 10);
		root.Add(t2); root.Add(sub);
		var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		foreach (var b in new[]
		{
			DK.SecondaryButton("지금 백업 파일 만들기", () => _ = BackupNowAsync()),
			DK.SecondaryButton("백업에서 복원", () => _ = RestoreAsync()),
			DK.SecondaryButton("전체 내역 엑셀(CSV)로", () => _ = ExportAllAsync()),
		})
		{ b.Margin = new Thickness(0, 0, 8, 8); wrap.Add(b); }
		root.Add(wrap);
		return Section(root);
	}

	private static async Task BackupNowAsync()
	{
		var store = AppState.Store;
		try
		{
			Directory.CreateDirectory(store.BackupFolder);
			var path = System.IO.Path.Combine(store.BackupFolder, $"가계부백업_{DateTime.Now:yyyyMMdd_HHmm}.json");
			File.WriteAllText(path, JsonSerializer.Serialize(store.Data, BackupJson));
			AppLog.Info($"백업 파일 만듦: {System.IO.Path.GetFileName(path)}");
			await Shell.Current.DisplayAlert("백업", $"백업 파일을 저장했습니다.\n{path}", "확인");
			OpenFolder(store.BackupFolder);
		}
		catch (Exception ex) { await Shell.Current.DisplayAlert("백업", $"백업 실패: {ex.Message}", "확인"); }
	}

	private static async Task RestoreAsync()
	{
		var store = AppState.Store;
		try
		{
			var file = await FilePicker.Default.PickAsync(new PickOptions
			{
				PickerTitle = "가계부 백업 파일 (.json)",
				FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
				{
					[DevicePlatform.MacCatalyst] = new[] { "public.json" },
					[DevicePlatform.Android] = new[] { "application/json" },
				}),
			});
			if (file == null) return;
			LedgerData? data;
			await using (var s = await file.OpenReadAsync()) data = await JsonSerializer.DeserializeAsync<LedgerData>(s);
			if (data == null) throw new Exception("빈 파일");
			if (!await Shell.Current.DisplayAlert("복원 확인",
					$"백업 내용: 내역 {data.Entries.Count}건, 계좌 {data.Accounts.Count}개, 카드 {data.Cards.Count}개\n\n현재 데이터를 이 백업으로 바꿀까요? (현재 데이터는 backup 폴더에 자동 보관됩니다)",
					"바꾸기", "취소")) return;
			Directory.CreateDirectory(store.BackupFolder);
			if (File.Exists(store.FilePath))
				File.Copy(store.FilePath, System.IO.Path.Combine(store.BackupFolder, $"복원전_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true);
			var d = store.Data;
			d.Accounts = data.Accounts; d.Cards = data.Cards; d.Entries = data.Entries; d.Recurrings = data.Recurrings;
			d.Budgets = data.Budgets; d.ExpenseCategories = data.ExpenseCategories; d.IncomeCategories = data.IncomeCategories;
			AppState.Save("백업에서 복원");
			await Shell.Current.DisplayAlert("복원", "복원했습니다.", "확인");
		}
		catch (Exception ex) { await Shell.Current.DisplayAlert("복원", $"복원 실패: {ex.Message}", "확인"); }
	}

	private static async Task ExportAllAsync()
	{
		var store = AppState.Store;
		try
		{
			Directory.CreateDirectory(Downloads);
			var path = System.IO.Path.Combine(Downloads, $"가계부_전체_{DateTime.Today:yyyyMMdd}.csv");
			static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
			var sb = new StringBuilder();
			sb.AppendLine("날짜,사용자,구분,분류,내용,금액,결제수단,카드,계좌,받는계좌/카드,할부,메모");
			foreach (var e in store.Data.Entries.OrderBy(e => e.Date))
				sb.AppendLine(string.Join(",",
					e.Date.ToString("yyyy-MM-dd"), Q(e.Owner), Q(e.Type), Q(e.Category), Q(e.Description),
					e.Amount.ToString("0"), Q(e.Type == EntryTypes.Expense ? e.Method : ""), Q(store.CardName(e.CardId)),
					Q(store.AccountName(e.AccountId)),
					Q(!string.IsNullOrEmpty(e.ToCardId) ? store.CardName(e.ToCardId) : store.AccountName(e.ToAccountId)),
					e.Installment > 1 ? e.Installment.ToString() : "", Q(e.Memo)));
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
			await Shell.Current.DisplayAlert("내보내기", $"{store.Data.Entries.Count}건을 저장했습니다.\n{path}", "확인");
			OpenFolder(Downloads);
		}
		catch (Exception ex) { await Shell.Current.DisplayAlert("내보내기", $"저장 실패: {ex.Message}", "확인"); }
	}

	// ═════════════════════ 로그 ═════════════════════
	private record LogLine(string Raw, string Time, string Level, string Machine, string Text)
	{
		private static readonly System.Text.RegularExpressions.Regex Rx = new(@"^\[(?<t>[^\]]+)\] \[(?<l>[A-Z ]+)\](?: \[(?<m>[^\]]*)\])? ?(?<x>.*)$");
		public string LevelText => Level switch { "ERROR" => "오류", "WARN" => "주의", _ => "정보" };
		public Color Color => Color.FromArgb(Level switch { "ERROR" => "#E5484D", "WARN" => "#F39C12", _ => "#6B7280" });
		public static LogLine Parse(string raw)
		{
			var m = Rx.Match(raw);
			if (!m.Success) return new LogLine(raw, "", "INFO", "", raw);
			var t = m.Groups["t"].Value;
			if (t.Length > 8) t = t[..8];
			return new LogLine(raw, t, m.Groups["l"].Value.Trim(), m.Groups["m"].Value, m.Groups["x"].Value);
		}
	}

	private const int MaxLogLines = 500;

	private static View LogSection(State st)
	{
		var days = AppLog.Files();
		if (st.LogDay == null || !days.Contains(st.LogDay)) st.LogDay = days.FirstOrDefault();

		var list = new VerticalStackLayout();
		void fill()
		{
			list.Children.Clear();
			if (st.LogDay == null) { list.Add(Empty()); return; }
			IEnumerable<LogLine> lines = AppLog.Read(st.LogDay).Select(LogLine.Parse);
			if (st.LogErrorsOnly) lines = lines.Where(l => l.Level != "INFO");
			if (st.LogHideScreens) lines = lines.Where(l => !l.Text.StartsWith("화면:") && !l.Text.StartsWith("보기 전환:") && !l.Text.StartsWith("상태 전이:"));
			if (!string.IsNullOrWhiteSpace(st.LogSearch)) lines = lines.Where(l => l.Raw.Contains(st.LogSearch.Trim(), StringComparison.OrdinalIgnoreCase));
			var all = lines.Reverse().ToList();
			if (all.Count == 0) { list.Add(Empty()); return; }
			foreach (var l in all.Take(MaxLogLines)) list.Add(LogRow(l));
			if (all.Count > MaxLogLines)
			{
				var more = DK.SubText($"최근 {MaxLogLines}줄만 보여요 (모두 {all.Count:N0}줄). 검색으로 좁혀 보세요.");
				more.Margin = new Thickness(6, 10); list.Add(more);
			}
		}
		static View Empty() => new Label { Text = "이 날짜에 맞는 기록이 없어요.", FontSize = 12.5, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 24) };

		var dayPicker = new Picker { ItemsSource = days, SelectedItem = st.LogDay, FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		dayPicker.SelectedIndexChanged += (_, _) => { st.LogDay = dayPicker.SelectedItem as string; fill(); };
		var dayBox = DK.Input(dayPicker); dayBox.WidthRequest = 140;
		var search = TextInput(st.LogSearch, v => { st.LogSearch = v; fill(); }, "검색 (예: 기록, 운전자보험, 오류)"); search.WidthRequest = 220;

		var header = HeaderRow("작업 기록 (로그)", null,
			DK.Row(8,
				DK.SecondaryButton("새로고침", () =>
				{
					var nd = AppLog.Files();
					dayPicker.ItemsSource = nd;
					if (st.LogDay == null || !nd.Contains(st.LogDay)) st.LogDay = nd.FirstOrDefault();
					dayPicker.SelectedItem = st.LogDay;
					fill();
				}),
				DK.SecondaryButton("로그 폴더 열기", () => OpenFolder(AppLog.Dir))), 0);
		var sub = DK.SubText("저장·기록·건너뛰기·삭제·되돌리기·자동 기록·오류가 모두 남아요. 최근 90일치를 보관합니다. 최신 기록이 맨 위.");
		sub.Margin = new Thickness(0, 4, 0, 10);
		var filters = new HorizontalStackLayout { Spacing = 0, Margin = new Thickness(0, 0, 0, 10) };
		dayBox.Margin = new Thickness(0, 0, 10, 0); search.Margin = new Thickness(0, 0, 12, 0);
		var c1 = Check("오류/주의만", st.LogErrorsOnly, v => { st.LogErrorsOnly = v; fill(); }); c1.Margin = new Thickness(0, 0, 14, 0);
		var c2 = Check("화면 이동 숨기기", st.LogHideScreens, v => { st.LogHideScreens = v; fill(); });
		filters.Add(dayBox); filters.Add(search); filters.Add(c1); filters.Add(c2);

		fill();
		return Section(DK.Stack(0, header, sub, filters, list));
	}

	private static View LogRow(LogLine l)
	{
		var g = new Grid
		{
			ColumnDefinitions = { new(new GridLength(70)), new(new GridLength(46)), new(GridLength.Star), new(GridLength.Auto) },
		};
		g.Add(new Label { Text = l.Time, FontFamily = Mono, FontSize = 12, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Start }, 0);
		g.Add(new Border
		{
			BackgroundColor = l.Color, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(6, 0),
			HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
			Content = new Label { Text = l.LevelText, FontSize = 11, TextColor = Colors.White },
		}, 1);
		g.Add(new Label { Text = l.Text, FontSize = 12.5, TextColor = DK.Text, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(6, 0, 8, 0) }, 2);
		g.Add(new Label { Text = l.Machine, FontSize = 11, TextColor = Color.FromArgb("#A0A8B3") }, 3);
		ToolTipProperties.SetText(g, l.Raw);

		var cell = new ContentView { Padding = new Thickness(6, 5), Content = g, BackgroundColor = Colors.Transparent };
		Desktop.Tap(cell, () => { }, Color.FromArgb("#F6F8FB"));
		return new VerticalStackLayout { Children = { cell, new BoxView { HeightRequest = 1, Color = Color.FromArgb("#F0F2F5") } } };
	}

	/// <summary>계좌번호 + 복사 버튼</summary>
	private static View NumberCell(string number) => string.IsNullOrWhiteSpace(number)
		? new ContentView()
		: new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, Children = { DK.T(number, 13), Clip.Button(() => number) } };
}
