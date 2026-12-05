using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using Microsoft.Maui.Controls.Shapes;
using MPages = HomeManager.Mobile.Pages;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 "자산" 탭. PC(WPF) HomeManager.Transaction/Views/AssetsView.xaml + AssetsViewModel.cs + AssetRows.cs를 옮김.
/// 순자산 요약 + 자산 구성 막대 + 종류 버튼 + 종류별(통장·현금 / 예금·적금 / 투자·주식 / 연금·보험 / 대출 / 카드) 묶음 + 순자산 추이
/// </summary>
public static class AssetsDesk
{
	public const string All = "전체";
	public const string CatCash = "통장·현금", CatSaving = "예금·적금", CatInvest = "투자·주식", CatPension = "연금·보험", CatLoan = "대출", CatCard = "카드";

	// 화면을 다시 만들어도 유지되는 보기 상태
	private static string _filter = All;
	private static bool _showClosed;
	private static AssetsVM? _quoteVm;
	private static DateTime _lastQuote;

	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	private static readonly Color Empty = Color.FromArgb("#A0A8B3");
	private static readonly Color DebtRed = Color.FromArgb("#D9434A");
	private static readonly Color Brown = Color.FromArgb("#C27C00");

	/// <summary>PC Segoe 아이콘 대신 쓰는 선 아이콘</summary>
	private static class Ico
	{
		public const string Coins = "M5 7 A7 3 0 1 0 19 7 A7 3 0 1 0 5 7 M5 7 V12 A7 3 0 0 0 19 12 V7 M5 12 V17 A7 3 0 0 0 19 17 V12";
		public const string Trend = "M3 17 L9 11 L13 15 L21 7 M15 7 H21 V13";
		public const string Shield = "M12 3 L20 6 V12 C20 16.5 16.5 20 12 21 C7.5 20 4 16.5 4 12 V6 Z";
		public const string Doc = "M6 3 H15 L19 7 V21 H6 Z M15 3 V7 H19 M9 12 H16 M9 16 H16";
		public const string Left = "M15 5 L8 12 L15 19";
		public const string Right = "M9 5 L16 12 L9 19";
	}

	public static Page Create()
	{
		var scroll = new ScrollView();
		void rebuild()
		{
			try { scroll.Content = Build(rebuildLater); }
			catch (Exception ex) { scroll.Content = new Label { Text = "자산 화면을 그리지 못했어요: " + ex.Message, TextColor = DK.Expense, Margin = 20 }; }
		}
		void rebuildLater() => MainThread.BeginInvokeOnMainThread(rebuild);

		var page = new DK.DPage("자산", rebuild) { Content = scroll };

		// 주식 시세: 열 때 1분 넘었으면 받고, 보고 있는 동안 1분마다 자동 (PC와 같음)
		IDispatcherTimer? timer = null;
		page.Appearing += (_, _) =>
		{
			_ = QuotesAsync(false, rebuildLater);
			if (timer == null)
			{
				timer = page.Dispatcher.CreateTimer();
				timer.Interval = TimeSpan.FromMinutes(1);
				timer.Tick += (_, _) => _ = QuotesAsync(false, rebuildLater);
			}
			timer.Start();
		};
		page.Disappearing += (_, _) => timer?.Stop();
		return page;
	}

	private static async Task QuotesAsync(bool manual, Action done)
	{
		if (Data.Stocks.Count == 0) { if (manual) Toast.Show("등록된 주식이 없어요."); return; }
		_quoteVm ??= new AssetsVM();
		if (_quoteVm.Quoting) return;
		var before = _quoteVm.QuoteText;
		try { await _quoteVm.QuotesAsync(manual); }
		catch (Exception ex) { if (manual) Toast.Show("시세를 받지 못했어요: " + ex.Message); return; }
		if (manual || _quoteVm.QuoteText != before)
		{
			_lastQuote = DateTime.Now;
			done();
		}
	}

	// ═════════════════════════════ 계산 (AssetsViewModel.Refresh 옮김) ═════════════════════════════
	private sealed class Model
	{
		public List<AccountRow> CashRows = new(), SavingRows = new(), InvestRows = new(), PensionRows = new();
		public List<LoanRow> LoanRows = new();
		public List<CardRow> Cards = new(), CreditCards = new(), CheckCards = new();
		public List<StockRow> Stocks = new();
		public List<StockGroup> StockGroups = new();
		public List<Category> Categories = new(), Composition = new();
		public List<TrendPoint> Trend = new();
		public decimal NetWorth, AssetTotal, DebtTotal, HusbandTotal, WifeTotal, JointTotal, NextBillTotal;
		public decimal CashSum, SavingSum, InvestSum, PensionSum, SavingInterest, LoanMonthly;
		public decimal StockTotal, StockCost, StockProfit;
		public string StockProfitText = "", QuoteTimeText = "", LoanSummary = "", NetWorthChangeText = "";
		public bool NetWorthUp = true;
		public bool IsEmpty;

		private bool Show(string cat, int count) => _filter == cat || (_filter == All && count > 0);
		public bool ShowCash => Show(CatCash, CashRows.Count);
		public bool ShowSaving => Show(CatSaving, SavingRows.Count);
		public bool ShowInvest => Show(CatInvest, InvestRows.Count + Stocks.Count);
		public bool ShowPension => Show(CatPension, PensionRows.Count);
		public bool ShowLoans => Show(CatLoan, LoanRows.Count);
		public bool ShowCards => Show(CatCard, Cards.Count);
		public bool ShowTrend => _filter == All && Trend.Count > 0;
	}

	private static Model Compute()
	{
		var m = new Model();
		var owner = AppState.Owner;
		var accounts = Data.Accounts.Where(a => (_showClosed || !a.IsClosed) && LedgerStore.OwnerMatch(a.Owner, owner) && !LedgerStore.IsLoan(a))
									.Select(a => new AccountRow(a)).ToList();
		static bool Counted(AccountRow r) => !r.Account.IsClosed && !r.Account.ExcludeFromTotal;
		List<AccountRow> Of(params string[] kinds) => accounts.Where(a => kinds.Contains(a.Account.Kind))
			.OrderBy(a => a.Account.IsClosed).ToList();   // 해지는 맨 뒤, 나머지는 저장된 순서 (끌어서 바꿈)

		m.CashRows = Of(AccountKinds.Checking, AccountKinds.Cash, AccountKinds.Etc);
		m.SavingRows = accounts.Where(a => AccountKinds.HasMaturity(a.Account.Kind))
							   .OrderBy(a => a.Account.IsClosed).ToList();
		m.InvestRows = Of(AccountKinds.Invest);
		m.PensionRows = Of(AccountKinds.Pension);
		m.LoanRows = Data.Accounts.Where(a => LedgerStore.IsLoan(a) && (_showClosed || !a.IsClosed) && LedgerStore.OwnerMatch(a.Owner, owner))
								  .Select(a => new LoanRow(a)).OrderBy(r => r.Account.IsClosed).ToList();

		// 주식
		var fx = Data.UsdKrw;
		m.Stocks = Data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, owner)).Select(s => new StockRow(s, fx)).OrderByDescending(r => r.ValueKrw).ToList();
		m.StockTotal = m.Stocks.Sum(r => r.ValueKrw);
		m.StockCost = m.Stocks.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.CostKrw);
		m.StockProfit = m.Stocks.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.ValueKrw - r.CostKrw);
		m.StockProfitText = m.StockCost > 0 ? $"{(m.StockProfit >= 0 ? "+" : "")}{m.StockProfit:N0}원 ({m.StockProfit / m.StockCost * 100:+0.00;-0.00}%)" : "";
		var latest = Data.Stocks.Where(s => s.PriceTime.HasValue).Select(s => s.PriceTime!.Value).DefaultIfEmpty().Max();
		var shown = _lastQuote != default ? _lastQuote : latest;
		m.QuoteTimeText = Data.Stocks.Count == 0 ? "" : latest == default ? "시세를 아직 못 받았어요"
			: $"{shown:HH:mm} 기준 시세" + (Data.Stocks.Any(s => s.Currency == "USD") && fx > 0 ? $" · 환율 {fx:N1}원/$" : "");
		m.StockGroups = m.Stocks.GroupBy(r => Store.IsUnlinkedStock(r.Holding) ? "" : r.Holding.AccountId)
			.Select(g => new StockGroup(g.Key == "" ? null : Store.FindAccount(g.Key), g.ToList()))
			.OrderBy(g => g.Account == null).ThenByDescending(g => g.Total).ToList();
		var unlinked = m.Stocks.Where(r => Store.IsUnlinkedStock(r.Holding)).ToList();

		// 합계 (계좌에 연결된 주식은 이미 그 계좌 잔액에 들어 있으니 연결 안 된 주식만 더함)
		m.CashSum = m.CashRows.Where(Counted).Sum(a => a.Balance);
		m.SavingSum = m.SavingRows.Where(Counted).Sum(a => a.Balance);
		m.InvestSum = m.InvestRows.Where(Counted).Sum(a => a.Balance) + unlinked.Sum(r => r.ValueKrw);
		m.PensionSum = m.PensionRows.Where(Counted).Sum(a => a.Balance);
		m.SavingInterest = m.SavingRows.Where(Counted).Sum(a => a.InterestAfter);
		var liveLoans = m.LoanRows.Where(l => !l.Account.IsClosed && !l.Account.ExcludeFromTotal).ToList();
		m.DebtTotal = liveLoans.Sum(l => l.Remaining);
		m.LoanMonthly = liveLoans.Sum(l => l.NextTotal);
		var debtForRate = liveLoans.Where(l => l.Account.InterestRate > 0).Sum(l => l.Remaining);
		m.LoanSummary = liveLoans.Count == 0 ? "" :
			$"{liveLoans.Count}건 · 매달 약 {m.LoanMonthly:N0}원 납입" + (debtForRate > 0
				? $" · 평균 금리 {liveLoans.Where(l => l.Account.InterestRate > 0).Sum(l => l.Account.InterestRate * l.Remaining) / debtForRate:0.##}%" : "");
		m.AssetTotal = m.CashSum + m.SavingSum + m.InvestSum + m.PensionSum;
		m.NetWorth = m.AssetTotal - m.DebtTotal;

		decimal OwnerNet(string o) =>
			accounts.Where(a => Counted(a) && a.Account.Owner == o).Sum(a => a.Balance)
			+ unlinked.Where(r => r.Holding.Owner == o).Sum(r => r.ValueKrw)
			- liveLoans.Where(l => l.Account.Owner == o).Sum(l => l.Remaining);
		m.HusbandTotal = OwnerNet(Owners.Husband);
		m.WifeTotal = OwnerNet(Owners.Wife);
		m.JointTotal = OwnerNet(Owners.Joint);

		// 카드
		var today = DateTime.Today;
		var mStart = new DateTime(today.Year, today.Month, 1);
		m.Cards = Data.Cards.Where(c => (_showClosed || !c.IsClosed) && LedgerStore.OwnerMatch(c.Owner, owner))
							.Select(c => new CardRow(c,
								Store.CardUsage(c.Id, mStart, mStart.AddMonths(1).AddDays(-1)),
								Store.CardUsage(c.Id, mStart.AddMonths(-1), mStart.AddDays(-1))))
							.ToList();
		m.CreditCards = m.Cards.Where(c => c.Card.Kind == PayMethods.Credit).ToList();
		m.CheckCards = m.Cards.Where(c => c.Card.Kind != PayMethods.Credit).ToList();
		m.NextBillTotal = m.CreditCards.Where(c => !c.Card.IsClosed).Sum(c => c.NextBill?.Remaining ?? 0);

		// 종류 버튼 + 구성 막대
		var cats = new List<Category>
		{
			new(All,        Desktop.Icons.Wallet, "#3D63DD", "#EEF2FD", m.NetWorth, 0, "순자산"),
			new(CatCash,    Desktop.Icons.Bank,   "#3D63DD", "#EEF2FD", m.CashSum, m.CashRows.Count),
			new(CatSaving,  Ico.Coins,            "#12A26B", "#E7F6EF", m.SavingSum, m.SavingRows.Count),
			new(CatInvest,  Ico.Trend,            "#F08C00", "#FFF1E0", m.InvestSum, m.InvestRows.Count + unlinked.Count, m.Stocks.Count > 0 ? $"{m.InvestRows.Count}계좌 · {m.Stocks.Count}종목" : null),
			new(CatPension, Ico.Shield,           "#7C5CD6", "#F1ECFC", m.PensionSum, m.PensionRows.Count),
			new(CatLoan,    Ico.Doc,              "#D9434A", "#FDECEC", -m.DebtTotal, m.LoanRows.Count, m.LoanRows.Count > 0 ? $"{m.LoanRows.Count}건" : "없음"),
			new(CatCard,    Desktop.Icons.Card,   "#0E8FB8", "#E0F4FA", m.NextBillTotal, m.Cards.Count, "다음 결제"),
		};
		foreach (var c in cats)
		{
			c.IsSelected = c.Name == _filter;
			c.Share = m.AssetTotal <= 0 || c.Name is All or CatLoan or CatCard ? 0 : (double)(Math.Max(0, c.Amount) / m.AssetTotal);
		}
		m.Categories = cats;
		m.Composition = cats.Where(c => c.Share > 0).ToList();

		// 순자산 추이 (최근 12개월 말 기준. 지난 시세는 모르니 과거 달은 계좌 잔액 기준)
		var points = new List<TrendPoint>();
		var firstOpen = Data.Accounts.Where(a => !a.IsClosed).Select(a => a.OpeningDate.Date).DefaultIfEmpty(today).Min();
		for (int k = 11; k >= 0; k--)
		{
			var mo = mStart.AddMonths(-k);
			var asOf = k == 0 ? today : mo.AddMonths(1).AddDays(-1);
			if (k > 0 && asOf < firstOpen) continue;
			var (assets, debt) = Store.NetWorth(owner, asOf, includeStocks: k == 0);
			points.Add(new TrendPoint { Month = mo, Value = assets - debt, Assets = assets, Debt = debt, IsNow = k == 0 });
		}
		var max = points.Count == 0 ? 0 : points.Max(p => Math.Abs(p.Value));
		foreach (var p in points) p.Ratio = max == 0 ? 0 : (double)(Math.Abs(p.Value) / max);
		m.Trend = points.Count >= 2 && points.Any(p => p.Value != 0) ? points : new();
		(m.NetWorthChangeText, m.NetWorthUp) = MonthInsights.NetWorthChange(Store, owner);
		m.IsEmpty = Data.Accounts.Count == 0 && Data.Stocks.Count == 0 && Data.Cards.Count == 0;
		return m;
	}

	// ═════════════════════════════ 화면 ═════════════════════════════
	private static View Build(Action rebuild)
	{
		var m = Compute();
		var root = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(0, 0, 6, 10) };

		root.Add(TopBar(rebuild));
		root.Add(SummaryCard(m));
		root.Add(CategoryTiles(m, rebuild));
		if (m.IsEmpty)
			root.Add(EmptyText("아직 등록된 자산이 없어요. 오른쪽 위 [＋ 계좌·자산]으로 통장·예적금·현금을, [＋ 대출]로 대출을 등록해 보세요.", 14, new Thickness(4, 0, 4, 14)));

		if (m.ShowCash) root.Add(Section(CashCard(m)));
		if (m.ShowSaving) root.Add(Section(SavingCard(m)));
		if (m.ShowInvest) root.Add(Section(InvestCard(m, rebuild)));
		if (m.ShowPension) root.Add(Section(PensionCard(m)));
		if (m.ShowLoans) root.Add(Section(LoanCard(m)));
		if (m.ShowCards) root.Add(CardsRow(m));
		if (m.ShowTrend) root.Add(Section(TrendCard(m)));
		return root;
	}

	private static View Section(View card) { card.Margin = new Thickness(0, 0, 0, 14); return card; }

	// ── 머리줄: (맥에만) 사람 고르기 + 안내 + 해지 보기 + 추가 버튼 ──
	private static View TopBar(Action rebuild)
	{
		var g = new Grid
		{
			ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
			ColumnSpacing = 14, Margin = new Thickness(0, 0, 0, 10),
		};
		var seg = DK.Seg(new[] { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint }, AppState.Owner, o => AppState.Owner = o);
		seg.View.VerticalOptions = LayoutOptions.Center;
		seg.View.Margin = new Thickness(0, 6, 0, 0);
		seg.View.IsVisible = false; // PC처럼 머리글(Desktop.Header)로 옮김
		g.Add(seg.View, 0);
		var hint = DK.SubText("잔액은 등록한 기준 잔액 + 이후 가계부 기록(입금·출금·이체)으로 자동 계산돼요.");
		hint.LineBreakMode = LineBreakMode.TailTruncation; hint.VerticalOptions = LayoutOptions.Center;
		g.Add(hint, 1);

		var right = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
		var chk = new CheckBox { IsChecked = _showClosed, Color = DK.Primary, VerticalOptions = LayoutOptions.Center };
		chk.CheckedChanged += (_, e) => { _showClosed = e.Value; rebuild(); };
		var chkLabel = DK.T("해지·상환 완료도 보기", 13);
		Desktop.Tap(chkLabel, () => chk.IsChecked = !chk.IsChecked, null);
		right.Add(new HorizontalStackLayout { Spacing = 2, Margin = new Thickness(0, 0, 8, 0), Children = { chk, chkLabel } });
		right.Add(DK.SecondaryButton("＋ 카드", AddCard));
		right.Add(DK.SecondaryButton("＋ 대출", AddLoan));
		right.Add(DK.PrimaryButton("＋ 계좌·자산", AddAccount));
		g.Add(right, 2);
		return g;
	}

	// ── 순자산 요약 ──
	private static View SummaryCard(Model m)
	{
		var g = new Grid
		{
			ColumnDefinitions = { new(GridLength.Star), new(new GridLength(28)), new(new GridLength(1.35, GridUnitType.Star)) },
		};
		var left = new VerticalStackLayout();
		left.Add(TileLabel("순자산 (자산 − 대출)"));
		left.Add(new Label { Text = DK.Won(m.NetWorth), FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, Margin = new Thickness(0, 2, 0, 0) });
		if (m.NetWorthChangeText != "")
			left.Add(new Label { Text = m.NetWorthChangeText, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(m.NetWorthUp ? "#12A26B" : "#3D63DD"), Margin = new Thickness(0, 2, 0, 0) });
		left.Add(new HorizontalStackLayout
		{
			Spacing = 26, Margin = new Thickness(0, 12, 0, 0),
			Children =
			{
				DK.Stack(0, TileLabel("자산"), DK.T(DK.Won(m.AssetTotal), 15, true)),
				DK.Stack(0, TileLabel("대출"), DK.T(DK.Won(m.DebtTotal), 15, true, DebtRed)),
			}
		});
		var owners = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, 12, 0, 0) };
		foreach (var (name, v) in new[] { (Owners.Husband, m.HusbandTotal), (Owners.Wife, m.WifeTotal), (Owners.Joint, m.JointTotal) })
			owners.Add(new Border
			{
				BackgroundColor = Color.FromArgb("#F4F6FA"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
				Padding = new Thickness(10, 5), Margin = new Thickness(0, 0, 6, 4),
				Content = Spans(12, (name + " ", DK.Sub, false), (DK.Won(v), DK.Text, true)),
			});
		left.Add(owners);
		g.Add(left, 0);

		var right = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
		var compLabel = TileLabel("자산 구성"); compLabel.Margin = new Thickness(0, 0, 0, 8);
		right.Add(compLabel);
		right.Add(ProportionBar(m.Composition, 16));
		if (m.Composition.Count == 0)
			right.Add(EmptyText("계좌·예적금·주식을 등록하면 구성이 보여요.", 13, new Thickness(0, 8, 0, 0)));
		else
		{
			var legend = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, Margin = new Thickness(0, 10, 0, 0) };
			for (int i = 0; i < m.Composition.Count; i++)
			{
				var c = m.Composition[i];
				if (i % 2 == 0) legend.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 3, 16, 3) };
				row.Add(new Ellipse { WidthRequest = 9, HeightRequest = 9, Fill = Color.FromArgb(c.Color), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 7, 0) }, 0);
				var name = Spans(12, (c.Name + " ", DK.Sub, false), (c.ShareText, DK.Sub, true));
				name.LineBreakMode = LineBreakMode.TailTruncation;
				row.Add(name, 1);
				row.Add(DK.T(c.AmountText, 12, true), 2);
				ToolTipProperties.SetText(row, c.Tip);
				legend.Add(row, i % 2, i / 2);
			}
			right.Add(legend);
		}
		g.Add(right, 2);
		return Section2(DK.Card(g, 0), new Thickness(22, 18), new Thickness(0, 0, 0, 12));
	}

	private static Border Section2(Border card, Thickness padding, Thickness margin) { card.Padding = padding; card.Margin = margin; return card; }

	/// <summary>PC ProportionBar: 둥근 한 줄 막대에 종류별 비율</summary>
	private static View ProportionBar(List<Category> items, double height)
	{
		var g = new Grid { HeightRequest = height, ColumnSpacing = 0 };
		for (int i = 0; i < items.Count; i++)
		{
			g.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(0.0001, items[i].Share), GridUnitType.Star)));
			var seg = new BoxView { Color = Color.FromArgb(items[i].Color), Margin = new Thickness(0, 0, i < items.Count - 1 ? 2 : 0, 0) };
			ToolTipProperties.SetText(seg, items[i].Tip);
			g.Add(seg, i, 0);
		}
		return new Border
		{
			BackgroundColor = DK.RowLine, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 },
			HeightRequest = height, Content = g,
		};
	}

	// ── 종류 고르기 (한 줄 7칸) ──
	private static View CategoryTiles(Model m, Action rebuild)
	{
		var g = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 0, 0, 10) };
		for (int i = 0; i < m.Categories.Count; i++)
		{
			var c = m.Categories[i];
			g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var color = Color.FromArgb(c.Color); var light = Color.FromArgb(c.Light);
			var amount = DK.T(c.AmountText, 14, true); amount.Margin = new Thickness(0, 7, 0, 0); amount.LineBreakMode = LineBreakMode.TailTruncation;
			var head = new HorizontalStackLayout
			{
				Spacing = 7,
				Children = { IconTile(c.Icon, color, light, 24, 7, 12), DK.T(c.Name, 12.5, true) },
			};
			var normalStroke = Color.FromArgb("#E6E9EF");
			var tile = new Border
			{
				BackgroundColor = c.IsSelected ? light : Colors.White, Stroke = c.IsSelected ? color : normalStroke, StrokeThickness = 1.5,
				StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(12, 10),
				Content = DK.Stack(0, head, amount, DK.T(c.Caption, 11, false, DK.Sub)),
			};
			ToolTipProperties.SetText(tile, c.Tip);
			var name = c.Name;
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => { _filter = name; rebuild(); };
			tile.GestureRecognizers.Add(tap);
			if (!c.IsSelected)
			{
				var p = new PointerGestureRecognizer();
				p.PointerEntered += (_, _) => tile.Stroke = Color.FromArgb("#C5CEDD");
				p.PointerExited += (_, _) => tile.Stroke = normalStroke;
				tile.GestureRecognizers.Add(p);
			}
			g.Add(tile, i, 0);
		}
		return g;
	}

	// ── 묶음 머리 (아이콘 + 제목/설명 + 오른쪽) ──
	private static View SectionHead(string icon, string color, string light, string title, string sub, View? right, double bottom = 8)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, bottom) };
		var tile = IconTile(icon, Color.FromArgb(color), Color.FromArgb(light), 32, 9, 15);
		tile.Margin = new Thickness(0, 0, 10, 0);
		g.Add(tile, 0);
		var titles = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
		titles.Add(DK.T(title, 16, true));
		if (!string.IsNullOrEmpty(sub)) { var s = DK.SubText(sub); s.FontSize = 11; titles.Add(s); }
		g.Add(titles, 1);
		if (right != null) { right.VerticalOptions = LayoutOptions.Center; g.Add(right, 2); }
		return g;
	}

	private static Label SectionSum(decimal v, Color? color = null, string? text = null) =>
		new() { Text = text ?? DK.Won(v), FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = color ?? DK.Text, HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center };

	// ── 통장·현금 ──
	private static View CashCard(Model m)
	{
		var s = DK.Stack(0, SectionHead(Desktop.Icons.Bank, "#3D63DD", "#EEF2FD", "통장·현금", "입출금 통장, 파킹통장, 현금, 기타", SectionSum(m.CashSum)));
		if (m.CashRows.Count == 0) s.Add(EmptyText("등록된 통장이 없어요. [＋ 계좌·자산]에서 '입출금'이나 '현금'을 골라 추가하세요."));
		foreach (var r in m.CashRows) s.Add(AccountRowView(r));
		return DK.Card(s);
	}

	// ── 연금·보험 ──
	private static View PensionCard(Model m)
	{
		var s = DK.Stack(0, SectionHead(Ico.Shield, "#7C5CD6", "#F1ECFC", "연금·보험", "연금저축, IRP, 저축성 보험 등 (해지환급금 기준으로 적어두면 좋아요)", SectionSum(m.PensionSum)));
		if (m.PensionRows.Count == 0) s.Add(EmptyText("[＋ 계좌·자산]에서 '연금/보험'을 골라 추가하세요."));
		foreach (var r in m.PensionRows) s.Add(AccountRowView(r));
		return DK.Card(s);
	}

	/// <summary>계좌 한 줄 (PC AccountRowT)</summary>
	private static View AccountRowView(AccountRow r)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
		var badge = DK.BankAndOwner(BankIcons.ForAccount(r.Account), r.Account.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var title = Spans(13.5, (r.Title, DK.Text, true, 13.5), (r.StatusText == "" ? "" : " " + r.StatusText, DK.Warning, false, 11.0));
		title.LineBreakMode = LineBreakMode.TailTruncation;
		var sub = Spans(11, (string.Join(" ", new[] { r.Account.Kind, r.NumberText, r.RateText }.Where(x => x != "")), DK.Sub, false),
						(r.BreakdownText == "" ? "" : " " + r.BreakdownText, Brown, false));
		sub.LineBreakMode = LineBreakMode.TailTruncation;
		var texts = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, sub } };
		if (r.Flow != "") texts.Add(DK.T(r.Flow, 11, false, Color.FromArgb("#4F6FA0")));
		g.Add(texts, 1);
		// 통장 내역 (PC "내역" 버튼과 같음) + 계좌번호가 있으면 복사 버튼
		var tools = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(8, 0, 0, 0) };
		var hist = new Border
		{
			BackgroundColor = Color.FromArgb("#E7F6EF"), StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(7, 2), VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = "내역", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#0E7C66") },
		};
		ToolTipProperties.SetText(hist, "이 통장에 그동안 들어오고 나간 내역");
		Desktop.Tap(hist, () => _ = HomeManager.Mobile.Services.Nav.Push(AccountStatementDesk.Create(r.Account)), Color.FromArgb("#D3EFE2"));
		tools.Add(hist);
		if (r.NumberText != "") tools.Add(Clip.Button(() => r.NumberText));
		g.Add(tools, 2);
		var bal = DK.T(r.BalanceText, 14.5, true); bal.Margin = new Thickness(10, 0, 0, 0);
		g.Add(bal, 3);
		return AccountDrag(RowButton(WithGrip(g), () => EditAccount(r.Account), "눌러서 수정"), r.Account);
	}

	// ── 예금·적금 (2칸) ──
	private static View SavingCard(Model m)
	{
		var sum = new VerticalStackLayout { Children = { SectionSum(m.SavingSum) } };
		if (m.SavingInterest != 0)
			sum.Add(new Label { Text = $"만기 세후 이자 약 {m.SavingInterest:N0}원", FontSize = 11, TextColor = DK.Income, HorizontalTextAlignment = TextAlignment.End });
		var s = DK.Stack(0, SectionHead(Ico.Coins, "#12A26B", "#E7F6EF", "예금·적금", "끌어서 순서 바꾸기 · 이자는 단리, 세후는 15.4% 뺀 금액", sum));
		if (m.SavingRows.Count == 0) s.Add(EmptyText("예금/적금을 등록하면 만기일·이자·남은 기간을 보여드려요."));
		else
		{
			var grid = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
			for (int i = 0; i < m.SavingRows.Count; i++)
			{
				if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				var v = SavingRowView(m.SavingRows[i]);
				v.Margin = new Thickness(0, 0, 8, 4); v.VerticalOptions = LayoutOptions.Start;
				grid.Add(v, i % 2, i / 2);
			}
			s.Add(grid);
		}
		return DK.Card(s);
	}

	private static View SavingRowView(AccountRow r)
	{
		var st = new VerticalStackLayout();
		var top = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = DK.BankAndOwner(BankIcons.ForAccount(r.Account), r.Account.Owner); badge.Margin = new Thickness(0, 0, 8, 0);
		top.Add(badge, 0);
		var title = Spans(13.5, (r.Title, DK.Text, true, 13.5), (" " + r.Account.Kind, DK.Sub, false, 11.0), (r.StatusText == "" ? "" : " " + r.StatusText, DK.Warning, false, 11.0));
		title.LineBreakMode = LineBreakMode.TailTruncation; title.VerticalOptions = LayoutOptions.Center;
		top.Add(title, 1);
		if (r.DDay != "") top.Add(Badge(r.DDay, "#E7F6EF", "#12A26B", 12, true), 2);
		st.Add(top);

		var mid = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 8, 0, 0) };
		var info = DK.T(string.Join(" ", new[] { r.RateText, r.MaturityAmountText }.Where(x => x != "")), 11, false, DK.Sub);
		info.VerticalOptions = LayoutOptions.End;
		mid.Add(info, 0);
		mid.Add(DK.T(r.BalanceText, 15, true), 1);
		st.Add(mid);
		if (r.HasMaturity) { var bar = DK.Bar(r.Progress, DK.Income, 6); bar.Margin = new Thickness(0, 6, 0, 4); st.Add(bar); }
		if (r.PeriodText != "") st.Add(DK.T(r.PeriodText, 11, false, DK.Sub));
		if (r.InterestText != "") st.Add(DK.T(r.InterestText, 11.5, false, DK.Income));
		if (r.ExpectedTotalText != "") { var e = DK.T(r.ExpectedTotalText, 12, true, DK.Primary); e.Margin = new Thickness(0, 2, 0, 0); st.Add(e); }
		return AccountDrag(RowButton(WithGrip(st), () => EditAccount(r.Account), "눌러서 수정"), r.Account);
	}

	// ── 투자·주식 ──
	private static View InvestCard(Model m, Action rebuild)
	{
		var right = new HorizontalStackLayout { Spacing = 8 };
		var refresh = DK.SecondaryButton("시세 새로고침", () => _ = QuotesAsync(true, () => MainThread.BeginInvokeOnMainThread(rebuild)), Desktop.Icons.Sync);
		ToolTipProperties.SetText(refresh, "지금 시세 다시 받기 (1분마다 자동)");
		right.Add(refresh);
		var add = DK.SecondaryButton("＋ 주식", AddStock); add.Margin = new Thickness(0, 0, 8, 0);
		right.Add(add);
		right.Add(SectionSum(m.InvestSum));
		var s = DK.Stack(0, SectionHead(Ico.Trend, "#F08C00", "#FFF1E0", "투자·주식", m.QuoteTimeText, right));

		if (m.InvestRows.Count > 0)
		{
			var list = new VerticalStackLayout { Margin = new Thickness(0, 0, 0, 8) };
			foreach (var r in m.InvestRows) list.Add(AccountRowView(r));
			s.Add(list);
		}

		if (m.Stocks.Count > 0)
		{
			var tiles = new HorizontalStackLayout { Spacing = 40, Margin = new Thickness(8, 4, 0, 10) };
			tiles.Add(DK.Stack(0, TileLabel("주식 평가금액"), DK.T(DK.Won(m.StockTotal), 20, true)));
			if (m.StockCost != 0) tiles.Add(DK.Stack(0, TileLabel("매수금액"), DK.T(DK.Won(m.StockCost), 20, true, DK.Sub)));
			if (m.StockProfitText != "") tiles.Add(DK.Stack(0, TileLabel("평가손익"), DK.T(m.StockProfitText, 20, true, Color.FromArgb(m.StockProfit >= 0 ? "#E5484D" : "#3D63DD"))));
			s.Add(tiles);
		}
		else
			s.Add(EmptyText("갖고 있는 주식을 [＋ 주식]으로 넣으면 (종목 + 수량) 실시간 시세로 평가금액과 손익을 보여주고 순자산에도 반영해요. 국내·미국 주식 모두 돼요."));

		foreach (var grp in m.StockGroups) s.Add(StockGroupView(grp));

		if (m.Stocks.Count > 0)
		{
			var note = DK.SubText("※ 시세는 네이버 증권(실패 시 Yahoo)에서 1분마다 받아와요. 미국 주식은 원/달러 환율로 원화 환산. 증권 계좌를 고른 종목은 그 계좌 잔액(예수금+주식)에 합쳐져요. 참고용 시세입니다.");
			note.FontSize = 11; note.Margin = new Thickness(8, 6, 0, 0);
			s.Add(note);
		}
		return DK.Card(s);
	}

	private static View StockGroupView(StockGroup grp)
	{
		var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var tile = IconTile(Desktop.Icons.Bank, Brown, Color.FromArgb("#FFF1E0"), 26, 7, 12.5);
		tile.Margin = new Thickness(0, 0, 10, 0);
		head.Add(tile, 0);
		var titleRow = new HorizontalStackLayout { Spacing = 8, Children = { DK.T(grp.Title, 14, true) } };
		if (grp.HasOwner) titleRow.Add(DK.OwnerBadge(grp.Owner));
		var sub = DK.T(grp.Sub, 11, false, DK.Sub); sub.LineBreakMode = LineBreakMode.TailTruncation;
		head.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { titleRow, sub } }, 1);
		var tot = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
		tot.Add(RightLabel(grp.TotalText, 15, true, DK.Text));
		if (grp.ProfitText != "") tot.Add(RightLabel(grp.ProfitText, 11.5, true, Color.FromArgb(grp.ProfitColor)));
		head.Add(tot, 2);

		var body = new VerticalStackLayout { Margin = new Thickness(4, 4, 4, 0) };
		foreach (var r in grp.Rows) body.Add(StockRowView(r));

		return new Border
		{
			Stroke = DK.Line, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(0, 0, 0, 4), BackgroundColor = Colors.White,
			Content = new VerticalStackLayout
			{
				Children =
				{
					new Border
					{
						BackgroundColor = Color.FromArgb("#F7F8FA"), StrokeThickness = 0,
						StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10, 10, 0, 0) }, Padding = new Thickness(14, 9), Content = head,
					},
					body,
				}
			}
		};
	}

	private static View StockRowView(StockRow r)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(new GridLength(150)), new(new GridLength(170)) } };
		var badge = DK.OwnerBadge(r.Holding.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var sub = DK.T(r.Sub, 11, false, DK.Sub); sub.LineBreakMode = LineBreakMode.TailTruncation;
		g.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { DK.T(r.Title, 14, true), sub } }, 1);
		var price = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 16, 0) };
		price.Add(RightLabel(r.PriceText, 13, true, DK.Text));
		var chg = Spans(11.5, (r.ChangeText, Color.FromArgb(r.ChangeColor), true), (r.StatusText == "" ? "" : " " + r.StatusText, DK.Sub, false));
		chg.HorizontalTextAlignment = TextAlignment.End;
		price.Add(chg);
		g.Add(price, 2);
		var val = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
		val.Add(RightLabel(r.ValueText, 14.5, true, DK.Text));
		if (r.ProfitText != "") val.Add(RightLabel(r.ProfitText, 11.5, true, Color.FromArgb(r.ProfitColor)));
		g.Add(val, 3);
		return RowButton(g, () => _ = HomeManager.Mobile.Services.Nav.Push(MPages.StockEditPage.Create(r.Holding)), "눌러서 수량·평단·계좌 수정");
	}

	// ── 대출 ──
	private static View LoanCard(Model m)
	{
		var right = new HorizontalStackLayout { Spacing = 0 };
		var add = DK.SecondaryButton("＋ 대출", AddLoan); add.Margin = new Thickness(0, 0, 16, 0);
		right.Add(add);
		right.Add(SectionSum(0, DebtRed, $"-{m.DebtTotal:N0}원"));
		var s = DK.Stack(0, SectionHead(Ico.Doc, "#D9434A", "#FDECEC", "대출", m.LoanSummary, right));
		if (m.LoanRows.Count == 0)
			s.Add(EmptyText("주택담보·전세·신용대출·마이너스통장 등을 [＋ 대출]로 등록하면 남은 잔액, 이번 달 낼 원금·이자, 상환률을 보여주고 순자산에서 빼서 계산해요."));
		foreach (var r in m.LoanRows) s.Add(LoanRowView(r));
		return DK.Card(s);
	}

	private static View LoanRowView(LoanRow r)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(new GridLength(20)), new(GridLength.Auto) } };

		var left = new VerticalStackLayout();
		var top = new HorizontalStackLayout { Spacing = 8 };
		top.Add(DK.BankAndOwner(BankIcons.ForAccount(r.Account), r.Account.Owner));
		top.Add(Badge(r.TypeText, "#FDECEC", "#D9434A", 11, true));
		top.Add(Spans(14, (r.Title, DK.Text, true, 14), (r.StatusText == "" ? "" : " " + r.StatusText, DK.Warning, false, 11.0)));
		left.Add(top);
		var sub = DK.T(r.Sub, 11, false, DK.Sub); sub.Margin = new Thickness(0, 4, 0, 0); sub.LineBreakMode = LineBreakMode.TailTruncation;
		left.Add(sub);
		if (r.HasProgress)
		{
			var bar = DK.Bar(r.Progress, Color.FromArgb(r.ProgressColor), 7); bar.Margin = new Thickness(0, 8, 0, 0);
			left.Add(bar);
			var pg = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 3, 0, 0) };
			pg.Add(DK.T(r.ProgressText, 11, false, DK.Sub), 0);
			pg.Add(DK.T(r.MaturityLeft, 11, false, DK.Sub), 1);
			left.Add(pg);
		}
		if (r.FutureInterestText != "") { var f = DK.T(r.FutureInterestText, 11, false, Brown); f.Margin = new Thickness(0, 2, 0, 0); left.Add(f); }
		var leftBtn = RowButton(left, () => EditAccount(r.Account), "눌러서 수정");
		leftBtn.Padding = 0;
		g.Add(leftBtn, 0);

		var right = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, MinimumWidthRequest = 190 };
		right.Add(RightLabel("남은 잔액", 11, false, DK.Sub));
		right.Add(RightLabel(r.RemainingText, 18, true, DebtRed));
		if (r.NextText != "") { var n = RightLabel(r.NextText, 12, true, DK.Text); n.Margin = new Thickness(0, 4, 0, 0); right.Add(n); }
		if (r.NextSub != "") right.Add(RightLabel(r.NextSub, 11, false, DK.Sub));
		if (r.CanPay)
		{
			var pay = DK.SecondaryButton("납입 기록", () => _ = HomeManager.Mobile.Services.Nav.Push(LoanPaymentPage.Create(r.Account, r.Next?.date)));
			pay.Padding = new Thickness(8, 3); pay.HorizontalOptions = LayoutOptions.End; pay.Margin = new Thickness(0, 6, 0, 0);
			ToolTipProperties.SetText(pay, "이번 회차 원금·이자를 가계부에 기록 (잔액이 줄어요)");
			right.Add(pay);
		}
		g.Add(right, 2);

		return AccountDrag(new Border
		{
			Stroke = Color.FromArgb("#EEE3E4"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 0, 8), Content = WithGrip(g), BackgroundColor = Colors.White,
		}, r.Account);
	}

	// ── 카드 (신용 | 체크) ──
	private static View CardsRow(Model m)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(new GridLength(16)), new(GridLength.Star) }, Margin = new Thickness(0, 0, 0, 14) };

		var sum = new VerticalStackLayout { Children = { SectionSum(m.NextBillTotal, DK.CardPay), RightLabel("다음 결제 합계", 11, false, DK.Sub) } };
		var credit = DK.Stack(0, SectionHead(Desktop.Icons.Card, "#0E8FB8", "#E0F4FA", "신용카드", "누르면 청구서(포함 내역)가 열려요", sum, 6));
		if (m.CreditCards.Count == 0) credit.Add(EmptyText("등록된 신용카드가 없어요."));
		foreach (var c in m.CreditCards) credit.Add(CreditRowView(c));
		var left = DK.Card(credit); left.VerticalOptions = LayoutOptions.Fill;
		g.Add(left, 0);

		var check = DK.Stack(0, SectionHead(Desktop.Icons.Card, "#12A26B", "#E7F6EF", "체크카드", "쓰는 즉시 연결 통장에서 빠져나가요", null, 6));
		if (m.CheckCards.Count == 0) check.Add(EmptyText("등록된 체크카드가 없어요."));
		foreach (var c in m.CheckCards) check.Add(CheckRowView(c));
		var right = DK.Card(check); right.VerticalOptions = LayoutOptions.Fill;
		g.Add(right, 2);
		return g;
	}

	private static View CreditRowView(CardRow c)
	{
		var st = new VerticalStackLayout();
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = DK.BankAndOwner(BankIcons.ForCard(c.Card), c.Card.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var sub = DK.T(c.Sub, 11, false, DK.Sub); sub.LineBreakMode = LineBreakMode.TailTruncation;
		g.Add(new VerticalStackLayout { Children = { DK.T(c.Title + (c.Card.IsClosed ? " (해지)" : ""), 13, true), sub } }, 1);
		g.Add(new VerticalStackLayout { Children = { RightLabel(c.NextBillText, 13, true, DK.CardPay), RightLabel(c.NextBillSub, 11, false, DK.Sub) } }, 2);
		st.Add(g);
		var use = Spans(11, ("이번 달 사용 ", DK.Sub, false), (c.ThisMonthText, DK.Expense, true), (" · " + c.LastMonthText, DK.Sub, false));
		use.Margin = new Thickness(0, 4, 0, 0);
		st.Add(use);
		if (c.HasTarget)
		{
			var bar = DK.Bar(c.TargetRatio, Color.FromArgb("#8E7CC3"), 6); bar.Margin = new Thickness(0, 6, 0, 0);
			st.Add(bar);
			var t = DK.T(c.TargetText, 11, false, DK.Sub); t.Margin = new Thickness(0, 2, 0, 0);
			st.Add(t);
		}
		return CardDrag(RowButton(WithGrip(st), () => _ = HomeManager.Mobile.Services.Nav.Push(CardStatementPage.Create(c.Card)), "청구서 보기"), c.Card);
	}

	private static View CheckRowView(CardRow c)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = DK.BankAndOwner(BankIcons.ForCard(c.Card), c.Card.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var sub = DK.T(c.Sub, 11, false, DK.Sub); sub.LineBreakMode = LineBreakMode.TailTruncation;
		g.Add(new VerticalStackLayout { Children = { DK.T(c.Title + (c.Card.IsClosed ? " (해지)" : ""), 13, true), sub } }, 1);
		g.Add(new VerticalStackLayout { Children = { RightLabel(c.ThisMonthText, 14, true, DK.Expense), RightLabel(c.LastMonthText, 11, false, DK.Sub) } }, 2);
		return CardDrag(RowButton(WithGrip(g), () => _ = HomeManager.Mobile.Services.Nav.Push(CardStatementPage.Create(c.Card)), "사용 내역 보기"), c.Card);
	}

	// ── 순자산 추이 ──
	private static View TrendCard(Model m)
	{
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 10) };
		var t = DK.CardTitle("순자산 추이 (최근 12개월)"); t.Margin = 0;
		head.Add(t, 0);
		var note = DK.SubText("과거 달은 계좌 잔액 기준 (주식 제외)"); note.FontSize = 11; note.VerticalOptions = LayoutOptions.Center;
		head.Add(note, 1);

		var chart = new Grid { HeightRequest = 160 };
		for (int i = 0; i < m.Trend.Count; i++)
		{
			var p = m.Trend[i];
			chart.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var cell = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, BackgroundColor = Colors.Transparent };
			cell.Add(new Label { Text = p.Short, FontSize = 10, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center }, 0, 0);
			var bar = new BoxView
			{
				WidthRequest = 22, HeightRequest = Math.Max(0, p.Ratio * 110), VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.Center,
				CornerRadius = new CornerRadius(4, 4, 0, 0),
				Color = Color.FromArgb(p.IsNegative ? "#F0A1A4" : p.IsNow ? "#3D63DD" : "#9DB2EE"),
			};
			cell.Add(bar, 0, 1);
			cell.Add(new Label { Text = p.Label, FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 4, 0, 0) }, 0, 2);
			ToolTipProperties.SetText(cell, p.Tip);
			chart.Add(cell, i, 0);
		}
		return DK.Card(DK.Stack(0, head, chart));
	}

	// ═════════════════════════════ 동작 ═════════════════════════════
	private static void AddAccount() => _ = HomeManager.Mobile.Services.Nav.Push(MPages.AccountEditPage.Create(null));
	private static void EditAccount(AccountInfo a) => _ = HomeManager.Mobile.Services.Nav.Push(MPages.AccountEditPage.Create(a));
	private static void AddCard() => _ = HomeManager.Mobile.Services.Nav.Push(MPages.CardEditPage.Create(null));
	private static void AddStock() => _ = HomeManager.Mobile.Services.Nav.Push(MPages.StockEditPage.Create(null));
	private static void AddLoan()
	{
		// 폰 계좌 편집 화면을 '대출' 종류로 미리 골라서 엶 (PC 전용 대출 편집창은 없음)
		var p = MPages.AccountEditPage.Create(null);
		if (p.BindingContext is MPages.AccountEditVM vm) vm.Kind = AccountKinds.Loan;
		_ = HomeManager.Mobile.Services.Nav.Push(p);
	}

	// ═════════════════════════════ 작은 부품 ═════════════════════════════
	private static Label TileLabel(string t) => new() { Text = t, FontSize = 12, TextColor = DK.Sub };

	private static Label EmptyText(string t, double size = 13, Thickness? margin = null) =>
		new() { Text = t, FontSize = size, TextColor = Empty, Margin = margin ?? new Thickness(4, 10), LineBreakMode = LineBreakMode.WordWrap };

	private static Label RightLabel(string t, double size, bool bold, Color color)
	{
		var l = DK.T(t, size, bold, color);
		l.HorizontalTextAlignment = TextAlignment.End; l.HorizontalOptions = LayoutOptions.End;
		return l;
	}

	private static Label Spans(double size, params (string Text, Color Color, bool Bold)[] parts) =>
		Spans(size, parts.Select(p => (p.Text, p.Color, p.Bold, size)).ToArray());

	private static Label Spans(double size, params (string Text, Color Color, bool Bold, double Size)[] parts)
	{
		var fs = new FormattedString();
		foreach (var p in parts.Where(p => !string.IsNullOrEmpty(p.Text)))
			fs.Spans.Add(new Span { Text = p.Text, TextColor = p.Color, FontSize = p.Size, FontAttributes = p.Bold ? FontAttributes.Bold : FontAttributes.None });
		return new Label { FormattedText = fs, FontSize = size, VerticalOptions = LayoutOptions.Center };
	}

	private static Border Badge(string text, string bg, string fg, double size, bool bold) => new()
	{
		BackgroundColor = Color.FromArgb(bg), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 },
		Padding = new Thickness(7, 1), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
		Content = new Label { Text = text, FontSize = size, TextColor = Color.FromArgb(fg), FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None },
	};

	private static Border IconTile(string icon, Color color, Color light, double size, double radius, double iconSize) => new()
	{
		WidthRequest = size, HeightRequest = size, BackgroundColor = light, StrokeThickness = 0,
		StrokeShape = new RoundRectangle { CornerRadius = radius }, VerticalOptions = LayoutOptions.Center,
		Content = new Grid { Children = { Center(Desktop.Icon(icon, color, iconSize)) } },
	};

	private static View Center(View v) { v.HorizontalOptions = LayoutOptions.Center; v.VerticalOptions = LayoutOptions.Center; return v; }

	// ── 끌어서 순서 바꾸기 (계좌·카드: 저장된 목록 순서 = 화면 순서) ──
	private static Grid WithGrip(View content)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		g.Add(Reorder.Handle(), 0); g.Add(content, 1);
		return g;
	}
	private static View AccountDrag(View row, AccountInfo a)
	{
		Reorder.Enable(row, a, (x, y) => DeskListKit.MoveAndSave(Data.Accounts, (AccountInfo)x, (AccountInfo)y, "계좌"));
		return row;
	}
	private static View CardDrag(View row, CardInfo c)
	{
		Reorder.Enable(row, c, (x, y) => DeskListKit.MoveAndSave(Data.Cards, (CardInfo)x, (CardInfo)y, "카드"));
		return row;
	}

	/// <summary>PC RowButton: 바탕 없음, 둥글기 6, 안쪽 8,7, 마우스 올리면 #F1F4F8</summary>
	private static Border RowButton(View content, Action onTap, string? tip = null)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(8, 7), Content = content,
		};
		Desktop.Tap(b, onTap, Color.FromArgb("#F1F4F8"));
		if (tip != null) ToolTipProperties.SetText(b, tip);
		return b;
	}

	// ═════════════════════════════ 줄 데이터 (AssetRows.cs / AssetsViewModel.cs 옮김) ═════════════════════════════
	private sealed class Category
	{
		public Category(string name, string icon, string color, string light, decimal amount, int count, string? caption = null)
		{ Name = name; Icon = icon; Color = color; Light = light; Amount = amount; Count = count; Caption = caption ?? $"{count}개"; }
		public string Name { get; }
		public string Icon { get; }
		public string Color { get; }
		public string Light { get; }
		public decimal Amount { get; }
		public int Count { get; }
		public string Caption { get; }
		public bool IsSelected { get; set; }
		public double Share { get; set; }
		public string AmountText => Amount < 0 ? $"-{Math.Abs(Amount):N0}원" : $"{Amount:N0}원";
		public string ShareText => Share > 0 ? $"{Share:P0}" : "";
		public string Tip => $"{Name} {AmountText}" + (Share > 0 ? $" ({Share:P1})" : "");
	}

	private sealed class TrendPoint
	{
		public DateTime Month { get; set; }
		public decimal Value { get; set; }
		public decimal Assets { get; set; }
		public decimal Debt { get; set; }
		public double Ratio { get; set; }
		public bool IsNow { get; set; }
		public bool IsNegative => Value < 0;
		public string Label => IsNow ? "지금" : Month.Month == 1 ? Month.ToString("yy.M월") : Month.ToString("M월");
		public string Short => Math.Abs(Value) >= 100_000_000 ? $"{Value / 100_000_000m:0.#}억" : Math.Abs(Value) >= 10_000 ? $"{Value / 10_000m:N0}만" : $"{Value:N0}";
		public string Tip => $"{(IsNow ? "지금" : Month.ToString("yyyy년 M월 말"))}\n순자산 {Value:N0}원\n자산 {Assets:N0}원 · 대출 {Debt:N0}원" + (IsNow ? "" : "\n(계좌 잔액 기준, 주식 제외)");
	}

	private sealed class AccountRow
	{
		public AccountInfo Account { get; }
		public decimal Balance { get; }
		public decimal InterestBefore { get; }
		public decimal InterestAfter { get; }
		public decimal Cash { get; }
		public decimal StockValue { get; }
		public AccountRow(AccountInfo a)
		{
			Account = a;
			Cash = Store.AccountBalance(a);
			StockValue = Store.StockValueOf(a);
			Balance = Cash + StockValue;
			(InterestBefore, InterestAfter) = Store.ExpectedInterest(a);
		}
		/// <summary>이번 달 들어온·나간 돈 (PC·폰과 같음)</summary>
		public string Flow => LedgerStore.IsLoan(Account) ? "" : MonthInsights.AccountMonthFlow(Store, Account);
		public string Title => string.IsNullOrWhiteSpace(Account.Name) ? Account.Bank : $"{Account.Bank} · {Account.Name}";
		public string NumberText => string.IsNullOrWhiteSpace(Account.Number) ? "" : Account.Number;
		public string BalanceText => $"{Balance:N0}원";
		public string BreakdownText => StockValue != 0 ? $"예수금 {Cash:N0} · 주식 {StockValue:N0}" : "";
		public bool HasMaturity => Account.MaturityDate.HasValue;
		public string RateText => Account.InterestRate > 0 ? $"연 {Account.InterestRate:0.###}%" : "";
		public string PeriodText => Account.MaturityDate.HasValue
			? $"{(Account.StartDate ?? Account.OpeningDate):yyyy.MM.dd} ~ {Account.MaturityDate:yyyy.MM.dd}" : "";
		public string DDay
		{
			get
			{
				if (!Account.MaturityDate.HasValue) return "";
				var d = (Account.MaturityDate.Value.Date - DateTime.Today).Days;
				return d > 0 ? $"D-{d}" : d == 0 ? "오늘 만기" : "만기 지남";
			}
		}
		public double Progress
		{
			get
			{
				if (!Account.MaturityDate.HasValue) return 0;
				var s = Account.StartDate ?? Account.OpeningDate;
				var total = (Account.MaturityDate.Value - s).TotalDays;
				return total <= 0 ? 1 : Math.Clamp((DateTime.Today - s).TotalDays / total, 0, 1);
			}
		}
		public string InterestText => InterestBefore > 0 ? $"예상 이자 {InterestBefore:N0}원 (세후 {InterestAfter:N0}원)" : "";
		public string MaturityAmountText => Account.Kind == AccountKinds.Savings && Account.MonthlyDeposit > 0 ? $"월 {Account.MonthlyDeposit:N0}원 납입" : "";
		public string ExpectedTotalText
		{
			get
			{
				if (!HasMaturity) return "";
				decimal principal = Balance;
				if (Account.Kind == AccountKinds.Savings && Account.MonthlyDeposit > 0)
				{
					var s = Account.StartDate ?? Account.OpeningDate;
					var m = Account.MaturityDate!.Value;
					int n = Math.Max(1, (m.Year - s.Year) * 12 + m.Month - s.Month);
					principal = Account.MonthlyDeposit * n;
				}
				return $"만기 예상 수령 {principal + InterestAfter:N0}원";
			}
		}
		public string StatusText => Account.IsClosed ? "해지" : Account.ExcludeFromTotal ? "합계 제외" : "";
	}

	private sealed class LoanRow
	{
		public AccountInfo Account { get; }
		public decimal Remaining { get; }
		public (DateTime date, decimal principal, decimal interest)? Next { get; }
		public decimal FutureInterest { get; }
		public decimal MonthlyInterest { get; }
		public string RepayAccount { get; }
		public LoanRow(AccountInfo a)
		{
			Account = a;
			Remaining = Store.LoanRemaining(a);
			Next = a.IsClosed ? null : Store.LoanNextPayment(a);
			FutureInterest = a.IsClosed ? 0 : Store.LoanFutureInterest(a);
			RepayAccount = Store.AccountName(a.RepayAccountId);
			if (Next == null && !a.IsClosed && Remaining > 0 && a.InterestRate > 0)
				MonthlyInterest = Math.Round(Remaining * a.InterestRate / 1200m, 0);
		}
		public decimal NextTotal => Next is { } n ? n.principal + n.interest : MonthlyInterest;
		public string Title => string.IsNullOrWhiteSpace(Account.Name) ? $"{Account.Bank} {Account.LoanType}".Trim() : $"{Account.Bank} · {Account.Name}";
		public string TypeText => string.IsNullOrEmpty(Account.LoanType) ? "대출" : Account.LoanType;
		public string Sub => string.Join(" · ", new[]
		{
			Account.InterestRate > 0 ? $"연 {Account.InterestRate:0.###}%" : "",
			Account.RepayMethod,
			Account.MaturityDate is { } m ? $"만기 {m:yyyy.MM.dd}" : "",
			string.IsNullOrEmpty(RepayAccount) ? "" : $"{RepayAccount}에서 출금",
		}.Where(s => !string.IsNullOrEmpty(s)));
		public string RemainingText => $"{Remaining:N0}원";
		public bool IsCreditLine => Account.LoanType == "마이너스통장";
		public double Progress => Account.LoanAmount <= 0 ? 0 : IsCreditLine
			? (double)Math.Clamp(Remaining / Account.LoanAmount, 0, 1)
			: (double)Math.Clamp(1 - Remaining / Account.LoanAmount, 0, 1);
		public string ProgressColor => IsCreditLine ? "#F08C00" : "#12A26B";
		public bool HasProgress => Account.LoanAmount > 0;
		public string ProgressText => Account.LoanAmount <= 0 ? "" : IsCreditLine
			? $"한도 {Account.LoanAmount:N0}원 중 {Progress:P0} 사용 · 남은 한도 {Math.Max(0, Account.LoanAmount - Remaining):N0}원"
			: $"{Progress:P0} 갚음 · 빌린 돈 {Account.LoanAmount:N0}원";
		public string NextText => Next is { } n
			? $"{n.date:M.d}({n.date:ddd}) 납입 {n.principal + n.interest:N0}원"
			: MonthlyInterest > 0 ? $"매달 이자 약 {MonthlyInterest:N0}원" : Account.IsClosed ? "상환 완료" : "";
		public string NextSub => Next is { } n
			? (n.principal > 0 ? $"원금 {n.principal:N0} + 이자 {n.interest:N0}" : $"이자 {n.interest:N0}") + DDayText(n.date)
			: "";
		private static string DDayText(DateTime d) { var x = (d.Date - DateTime.Today).Days; return x == 0 ? " · 오늘" : x > 0 ? $" · D-{x}" : $" · {-x}일 지남"; }
		public string FutureInterestText => FutureInterest > 0 ? $"만기까지 낼 이자 약 {FutureInterest:N0}원" : "";
		public string MaturityLeft
		{
			get
			{
				if (Account.MaturityDate is not { } m) return "";
				var months = (m.Year - DateTime.Today.Year) * 12 + m.Month - DateTime.Today.Month;
				return months <= 0 ? "만기" : months >= 12 ? $"{months / 12}년 {months % 12}개월 남음" : $"{months}개월 남음";
			}
		}
		public bool CanPay => !Account.IsClosed && Remaining > 0;
		public string StatusText => Account.IsClosed ? "상환 완료" : Account.ExcludeFromTotal ? "합계 제외" : "";
	}

	private sealed class CardRow
	{
		public CardInfo Card { get; }
		public decimal ThisMonth { get; }
		public decimal LastMonth { get; }
		public string LinkedAccount { get; }
		public LedgerStore.CardBill? NextBill { get; }
		public CardRow(CardInfo c, decimal thisMonth, decimal lastMonth)
		{
			Card = c; ThisMonth = thisMonth; LastMonth = lastMonth;
			LinkedAccount = Store.AccountName(c.LinkedAccountId);
			if (c.Kind == PayMethods.Credit) NextBill = Store.NextBill(c);
		}
		public string NextBillText => NextBill == null ? "" : NextBill.Remaining > 0
			? $"{NextBill.PayDate:M.d} 결제 예정 {NextBill.Remaining:N0}원"
			: $"{NextBill.PayDate:M.d} 결제분 없음";
		public string NextBillSub => NextBill == null ? "" : $"{NextBill.From:M.d}~{NextBill.To:M.d} 이용분";
		public string Title => Card.Display;
		public string Sub => string.Join(" · ", new[]
		{
			Card.Kind,
			string.IsNullOrWhiteSpace(Card.Last4) ? "" : $"끝자리 {Card.Last4}",
			Card.Kind == PayMethods.Credit ? $"매월 {Card.PaymentDay}일 결제" : "",
			LinkedAccount,
		}.Where(s => !string.IsNullOrEmpty(s)));
		public string ThisMonthText => $"{ThisMonth:N0}원";
		public string LastMonthText => $"지난달 {LastMonth:N0}원";
		public double TargetRatio => Card.MonthlyTarget > 0 ? (double)(ThisMonth / Card.MonthlyTarget) : 0;
		public string TargetText => Card.MonthlyTarget > 0
			? (ThisMonth >= Card.MonthlyTarget ? "실적 달성 ✔" : $"실적까지 {Card.MonthlyTarget - ThisMonth:N0}원") : "";
		public bool HasTarget => Card.MonthlyTarget > 0;
	}

	private sealed class StockRow
	{
		public StockHolding Holding { get; }
		public decimal ValueKrw { get; }
		public decimal CostKrw { get; }
		public StockRow(StockHolding s, decimal fx)
		{
			Holding = s;
			ValueKrw = Math.Round(StockQuoteService.ValueKrw(s, fx), 0);
			CostKrw = Math.Round(StockQuoteService.CostKrw(s, fx), 0);
		}
		private string Money(decimal v) => Holding.Currency == "KRW" ? $"{v:N0}원" : Holding.Currency == "USD" ? $"${v:N2}" : $"{v:N2} {Holding.Currency}";
		public string Title => Holding.Name;
		public string Sub => string.Join(" · ", new[] { Holding.Code, Holding.Market, $"{Holding.Quantity:0.####}주",
			Holding.AvgPrice > 0 ? $"평단 {Money(Holding.AvgPrice)}" : "" }.Where(x => !string.IsNullOrWhiteSpace(x)));
		public string PriceText => Holding.LastPrice > 0 ? Money(Holding.LastPrice) : "시세 없음";
		public string ChangeText => Holding.LastPrice > 0 ? $"{Holding.ChangePct:+0.00;-0.00;0.00}%" : "";
		public string ChangeColor => Holding.ChangePct > 0 ? "#E5484D" : Holding.ChangePct < 0 ? "#3D63DD" : "#6B7280";
		public string ValueText => $"{ValueKrw:N0}원";
		public decimal Profit => ValueKrw - CostKrw;
		public string ProfitText => Holding.AvgPrice > 0 && Holding.LastPrice > 0
			? $"{(Profit >= 0 ? "+" : "")}{Profit:N0}원 ({(CostKrw == 0 ? 0 : Profit / CostKrw * 100):+0.00;-0.00;0.00}%)" : "";
		public string ProfitColor => Profit > 0 ? "#E5484D" : Profit < 0 ? "#3D63DD" : "#6B7280";
		public string StatusText => Holding.MarketStatus ?? "";
	}

	private sealed class StockGroup
	{
		public AccountInfo? Account { get; }
		public List<StockRow> Rows { get; }
		public decimal Total { get; }
		public decimal Cost { get; }
		public decimal Profit { get; }
		public decimal Cash { get; }
		public StockGroup(AccountInfo? account, List<StockRow> rows)
		{
			Account = account;
			Rows = rows.OrderByDescending(r => r.ValueKrw).ToList();
			Total = Rows.Sum(r => r.ValueKrw);
			Cost = Rows.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.CostKrw);
			Profit = Rows.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.ValueKrw - r.CostKrw);
			if (account != null) Cash = Store.AccountBalance(account);
		}
		public string Title => Account == null ? "계좌 미지정" : string.IsNullOrWhiteSpace(Account.Bank) ? Account.Name : Account.Bank;
		public string Sub => Account == null
			? "증권 계좌를 고르면 그 계좌 잔액에 합쳐져요"
			: string.Join(" · ", new[] { Account.Bank == "" ? "" : Account.Name, Account.Number, $"{Rows.Count}종목", $"예수금 {Cash:N0}원" }.Where(x => !string.IsNullOrWhiteSpace(x)));
		public string Owner => Account?.Owner ?? "";
		public bool HasOwner => Account != null;
		public string TotalText => $"{Total:N0}원";
		public string ProfitText => Cost > 0 ? $"{(Profit >= 0 ? "+" : "")}{Profit:N0}원 ({Profit / Cost * 100:+0.00;-0.00;0.00}%)" : "";
		public string ProfitColor => Profit > 0 ? "#E5484D" : Profit < 0 ? "#3D63DD" : "#6B7280";
	}

	// ═════════════════════════════ 대출 납입 기록 (PC LoanPaymentViewModel 옮김) ═════════════════════════════
	private static class LoanPaymentPage
	{
		public static Page Create(AccountInfo loan, DateTime? payDate)
		{
			var today = DateTime.Today;
			var d = payDate ?? (loan.PaymentDay > 0 ? LedgerStore.LoanPayDate(loan, new DateTime(today.Year, today.Month, 1)) : today);
			var forMonth = new DateTime(d.Year, d.Month, 1);
			var (p0, i0) = Store.LoanPaymentEstimate(loan, d);

			var page = new ContentPage { Title = $"대출 납입: {loan.Display}", BackgroundColor = DK.Bg };
			Desktop.Fit(page, 560);

			var date = new DatePicker { Date = d <= today ? d : today, Format = "yyyy.MM.dd (ddd)", FontSize = 13, TextColor = DK.Text };
			var principal = new Entry { Text = p0.ToString("N0"), FontSize = 13, Keyboard = Keyboard.Numeric, TextColor = DK.Text };
			var interest = new Entry { Text = i0.ToString("N0"), FontSize = 13, Keyboard = Keyboard.Numeric, TextColor = DK.Text };
			var accounts = Data.Accounts.Where(a => !a.IsClosed && !LedgerStore.IsLoan(a))
				.OrderByDescending(a => a.Id == loan.RepayAccountId).ThenByDescending(a => a.Owner == loan.Owner).ToList();
			var picker = new Picker { FontSize = 13, TextColor = DK.Text, Title = "(선택 안 함)" };
			foreach (var a in accounts) picker.Items.Add($"{a.Display} ({a.Owner})");
			picker.SelectedIndex = accounts.FindIndex(a => a.Id == loan.RepayAccountId);

			var total = DK.T("", 13, true);
			var after = DK.T("", 12, false, DK.Sub);
			var error = DK.T("", 13, false, DK.Expense);
			void update()
			{
				var p = MoneyText.Parse(principal.Text) ?? 0; var i = MoneyText.Parse(interest.Text) ?? 0;
				total.Text = $"합계 {p + i:N0}원";
				var left = Store.LoanRemaining(loan) - p;
				after.Text = left <= 0 ? "이번 납입으로 다 갚아요! 🎉" : $"납입 후 남는 잔액 {left:N0}원";
			}
			principal.TextChanged += (_, _) => update();
			interest.TextChanged += (_, _) => update();
			update();

			var full = DK.LinkButton("전액 상환", () => principal.Text = Store.LoanRemaining(loan).ToString("N0"));
			var save = DK.PrimaryButton("기록", async () =>
			{
				var p = MoneyText.Parse(principal.Text) ?? 0; var i = MoneyText.Parse(interest.Text) ?? 0;
				if (p < 0 || i < 0 || p + i <= 0) { error.Text = "원금이나 이자 금액을 입력해 주세요."; return; }
				if (picker.SelectedIndex < 0) { error.Text = "돈이 빠져나간 통장을 골라 주세요."; return; }
				Store.RecordLoanPayment(loan, date.Date, p, i, accounts[picker.SelectedIndex].Id, forMonth);
				if (Store.LastError != null) { error.Text = Store.LastError; return; }
				Toast.Show($"✔ 대출 납입: {loan.Display} {p + i:N0}원");
				await HomeManager.Mobile.Services.Nav.Pop();
			});
			var cancel = DK.SecondaryButton("취소", () => _ = HomeManager.Mobile.Services.Nav.Pop());

			var sub = DK.SubText($"{forMonth:yyyy년 M월}분 · 남은 잔액 {Store.LoanRemaining(loan):N0}원 · {(loan.InterestRate > 0 ? $"연 {loan.InterestRate:0.###}%" : "금리 미입력")}");
			var principalRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
			principalRow.Add(DK.Input(principal), 0); principalRow.Add(full, 1);

			var form = DK.Stack(0,
				DK.CardTitle($"대출 납입: {loan.Display}"), sub,
				DK.Field("날짜", DK.Input(date)),
				DK.Field("원금 (통장 → 대출 이체)", principalRow),
				DK.Field("이자 ('대출이자' 지출)", DK.Input(interest)),
				DK.Field("출금 통장", DK.Input(picker)),
				new VerticalStackLayout { Margin = new Thickness(0, 12, 0, 0), Children = { total, after } },
				error,
				new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(0, 14, 0, 0), HorizontalOptions = LayoutOptions.End, Children = { cancel, save } });
			page.Content = new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(0, 16), Children = { DK.Card(form) } } };
			return page;
		}
	}

	// ═════════════════════════════ 카드 청구서 / 사용 내역 (PC CardStatementView 대신 간단히) ═════════════════════════════
	private static class CardStatementPage
	{
		public static Page Create(CardInfo card)
		{
			var credit = card.Kind == PayMethods.Credit;
			var today = DateTime.Today;
			// 신용: 결제 달 (다음 결제 기준), 체크: 사용 달
			var month = credit ? Store.NextBill(card).PayDate : today;
			month = new DateTime(month.Year, month.Month, 1);

			var scroll = new ScrollView();
			var page = new DK.DPage(card.Display, draw) { Content = scroll };   // 보일 때·데이터 바뀔 때 draw
			Shell.SetNavBarIsVisible(page, true);
			Desktop.Fit(page, 900);

			void draw()
			{
				DateTime from, to; LedgerStore.CardBill? bill = null;
				if (credit) { bill = Store.BillFor(card, month); from = bill.From; to = bill.To; }
				else { from = month; to = month.AddMonths(1).AddDays(-1); }
				var entries = Data.Entries.Where(e => e.Type == EntryTypes.Expense && e.CardId == card.Id && e.Date.Date >= from.Date && e.Date.Date <= to.Date)
										  .OrderBy(e => e.Date).ThenBy(e => e.CreatedAt).ToList();

				var nav = new HorizontalStackLayout { Spacing = 8 };
				nav.Add(DK.SecondaryButton("", () => { month = month.AddMonths(-1); draw(); }, Ico.Left));
				nav.Add(DK.T(credit ? $"{month:yyyy년 M월} 결제분" : $"{month:yyyy년 M월} 사용", 15, true));
				nav.Add(DK.SecondaryButton("", () => { month = month.AddMonths(1); draw(); }, Ico.Right));

				var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
				var titles = DK.Stack(2, nav, DK.SubText(credit && bill != null
					? $"{bill.From:yyyy.M.d} ~ {bill.To:yyyy.M.d} 이용분 · {bill.PayDate:M월 d일} 결제 · {Store.AccountName(card.LinkedAccountId)}"
					: $"{from:yyyy.M.d} ~ {to:yyyy.M.d} · {Store.AccountName(card.LinkedAccountId)}"));
				head.Add(titles, 0);
				var sums = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
				if (credit && bill != null)
				{
					sums.Add(RightLabel(DK.Won(bill.Usage), 20, true, DK.CardPay));
					sums.Add(RightLabel(bill.Paid > 0 ? $"이미 낸 대금 {bill.Paid:N0}원 · 남은 {bill.Remaining:N0}원" : "청구 금액", 11, false, DK.Sub));
				}
				else
				{
					sums.Add(RightLabel(DK.Won(entries.Sum(e => e.Amount)), 20, true, DK.Expense));
					sums.Add(RightLabel($"{entries.Count}건", 11, false, DK.Sub));
				}
				head.Add(sums, 1);

				var (table, _) = DK.Table(new List<DK.Col>
				{
					DK.TextCol("날짜", "100", o => ((LedgerEntry)o).Date.ToString("M.d (ddd)")),
					new("내용", "*", o => DeskListKit.WithMemo(DK.TextCol("", "*", x => ((LedgerEntry)x).Description).Cell(o), ((LedgerEntry)o).Memo)),
					DK.TextCol("분류", "120", o => ((LedgerEntry)o).Category, color: _ => DK.Sub),
					new("사람", "70", o => DK.OwnerBadge(((LedgerEntry)o).Owner)),
					DK.TextCol("금액", "130", o => DK.Won(((LedgerEntry)o).Amount), TextAlignment.End, bold: true),
				}, entries, o => _ = EntryPage.OpenAsync(new EntryEditorVM((LedgerEntry)o, null, ((LedgerEntry)o).Owner)), "이 기간 사용 내역이 없어요.");

				var buttons = new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(0, 14, 0, 0), HorizontalOptions = LayoutOptions.End };
				buttons.Add(DK.SecondaryButton("카드 수정", () => _ = HomeManager.Mobile.Services.Nav.Push(MPages.CardEditPage.Create(card))));
				if (credit && bill is { Remaining: > 0 })
				{
					var b = bill;
					buttons.Add(DK.PrimaryButton("대금 납부 기록", () =>
					{
						var date = b.PayDate <= today ? b.PayDate : today;
						_ = EntryPage.OpenAsync(new EntryEditorVM(Store.NewCardPayment(card, date, b.Remaining), null, card.Owner, isCopy: true));
					}));
				}
				scroll.Content = new VerticalStackLayout { Padding = new Thickness(0, 16), Children = { DK.Card(DK.Stack(0, head, table, buttons)) } };
			}
			return page;
		}
	}
}
