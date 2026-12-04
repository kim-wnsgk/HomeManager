using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using P = HomeManager.Mobile.Pages.Desk.DeskLedgerParts;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 '한눈에' 탭 — PC DashboardView.xaml / DashboardViewModel.cs를 옮김.
/// 월 이동 + 요약 타일 4개 + 왼쪽(예산·분류·결제수단) / 오른쪽(나갈 예정·최근 내역·자산 구성)
/// </summary>
public static class DashboardDesk
{
	public static Page Create()
	{
		var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var scroll = new ScrollView();
		DK.DPage? page = null;

		void Build()
		{
			var d = Compute(month);
			scroll.Content = View(d,
				() => { month = month.AddMonths(-1); Build(); },
				() => { month = month.AddMonths(1); Build(); },
				() => { month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); Build(); });
		}

		page = new DK.DPage("한눈에", Build) { Content = scroll };
		return page;
	}

	// ── 계산 (PC DashboardViewModel.Refresh와 같음) ──
	private sealed class Data
	{
		public DateTime Month;
		public bool IsThisMonth;
		public decimal Income, Expense, Net, TotalAssets, AssetsOnly, Debt, CardThisMonth, CheckThisMonth, CardPaidThisMonth, FixedRemaining;
		public string CompareText = "", PaceText = "", SavingRateText = "", AssetSubText = "";
		public List<(string Label, string Pct, string Text, string RemainText, double Ratio, Color Color)> Budgets = new();
		public List<DeskBar> CategoryBars = new(), MethodBars = new(), AssetBars = new();
		public List<UpcomingItem> Upcoming = new();
		public List<LedgerEntry> Recent = new();
	}

	private static Data Compute(DateTime month)
	{
		var store = AppState.Store;
		var data = store.Data;
		var owner = AppState.Owner;
		var d = new Data { Month = month, IsThisMonth = month.Year == DateTime.Today.Year && month.Month == DateTime.Today.Month };
		var from = month; var to = month.AddMonths(1).AddDays(-1);
		var entries = store.Query(from, to, owner).ToList();
		d.Income = entries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		d.Expense = entries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		d.Net = d.Income - d.Expense;
		d.SavingRateText = d.Income > 0 ? $"저축률 {d.Net / d.Income:P0}" : "";

		var daysIn = DateTime.DaysInMonth(month.Year, month.Month);
		if (d.IsThisMonth && DateTime.Today.Day < daysIn && d.Expense > 0)
		{
			var spentSoFar = entries.Where(e => e.Type == EntryTypes.Expense && e.Date.Date <= DateTime.Today).Sum(e => e.Amount);
			var perDay = spentSoFar / DateTime.Today.Day;
			d.PaceText = $"하루 평균 {perDay:N0}원 · 이대로면 월말 약 {Math.Round(perDay * daysIn / 1000m) * 1000m:N0}원";
		}
		else d.PaceText = d.Expense > 0 ? $"하루 평균 {d.Expense / daysIn:N0}원" : "";

		// 지난달 같은 기간 비교
		var today = DateTime.Today;
		var dayCut = d.IsThisMonth ? today.Day : daysIn;
		var pFrom = month.AddMonths(-1);
		var pTo = pFrom.AddDays(Math.Min(dayCut, DateTime.DaysInMonth(pFrom.Year, pFrom.Month)) - 1);
		var prev = store.Query(pFrom, pTo, owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		var cur = d.IsThisMonth ? store.Query(from, today, owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) : d.Expense;
		var diff = cur - prev;
		d.CompareText = prev == 0 && cur == 0 ? "" :
			(diff == 0 ? "지난달 같은 기간과 똑같이 썼어요" : $"지난달 같은 기간보다 {Math.Abs(diff):N0}원 {(diff > 0 ? "더 썼어요 ▲" : "덜 썼어요 ▼")}");

		// 예산 (PC BudgetRow)
		var daysLeft = d.IsThisMonth ? daysIn - today.Day + 1 : 0;
		d.Budgets = data.Budgets
			.Where(b => b.Amount > 0 && (owner == Owners.All || b.Owner == owner))
			.Select(b =>
			{
				var spent = store.Query(from, to, b.Owner)
					.Where(e => e.Type == EntryTypes.Expense && (b.Category == "전체" || e.Category == b.Category)).Sum(e => e.Amount);
				var ratio = b.Amount == 0 ? 0 : (double)(spent / b.Amount);
				var daily = daysLeft > 0 && b.Amount > spent ? $"남은 {daysLeft}일 동안 하루 {(b.Amount - spent) / daysLeft:N0}원씩 쓸 수 있어요" : "";
				var label = (b.Owner == Owners.All ? "" : $"[{b.Owner}] ") + (b.Category == "전체" ? "월 전체 예산" : b.Category);
				var text = $"{spent:N0} / {b.Amount:N0}원" + (daily == "" ? "" : $"  ·  {daily}");
				var remain = b.Amount - spent >= 0 ? $"{b.Amount - spent:N0}원 남음" : $"{spent - b.Amount:N0}원 초과";
				var color = Color.FromArgb(ratio >= 1 ? "#E2554F" : ratio >= 0.8 ? "#F39C12" : "#1E9E6A");
				return (b.Category, Row: (label, $"{ratio:P0}", text, remain, ratio, color));
			})
			.OrderBy(x => x.Category == "전체" ? 0 : 1).ThenByDescending(x => x.Row.ratio)
			.Select(x => x.Row).ToList();

		var exp = entries.Where(e => e.Type == EntryTypes.Expense).ToList();
		d.CategoryBars = DeskBar.From(exp.GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), d.Expense, "#E2554F").Take(8).ToList();
		d.MethodBars = DeskBar.From(exp
			.GroupBy(e => PayMethods.IsCard(e.Method) && store.FindCard(e.CardId) != null ? store.CardName(e.CardId) : e.Method)
			.Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), d.Expense, "#4F6FA0").Take(6).ToList();

		d.CardThisMonth = exp.Where(e => e.Method == PayMethods.Credit).Sum(e => e.Amount);
		d.CheckThisMonth = exp.Where(e => e.Method == PayMethods.Check).Sum(e => e.Amount);
		d.CardPaidThisMonth = entries.Where(e => e.Type == EntryTypes.CardPayment).Sum(e => e.Amount);

		// 자산
		var accounts = data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && !LedgerStore.IsLoan(a) && LedgerStore.OwnerMatch(a.Owner, owner)).ToList();
		var stocks = data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, owner) && store.IsUnlinkedStock(s)).ToList();
		var stockValue = Math.Round(stocks.Sum(s => StockQuoteService.ValueKrw(s, data.UsdKrw)), 0);
		decimal Bal(AccountInfo a) => store.AccountBalance(a) + store.StockValueOf(a);
		d.AssetsOnly = accounts.Sum(Bal) + stockValue;
		d.Debt = data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && LedgerStore.IsLoan(a) && LedgerStore.OwnerMatch(a.Owner, owner)).Sum(a => store.LoanRemaining(a));
		d.TotalAssets = d.AssetsOnly - d.Debt;
		d.AssetSubText = d.Debt > 0 ? $"자산 {d.AssetsOnly:N0} · 대출 {d.Debt:N0}" : "자세히 보기 ›";
		d.AssetBars = DeskBar.From(accounts.GroupBy(a => AccountKinds.GroupOf(a.Kind)).Select(g => (g.Key, g.Sum(Bal), $"{g.Count()}개"))
			.Concat(stocks.Count > 0 ? new[] { ("주식", stockValue, $"{stocks.Count}종목") } : Array.Empty<(string, decimal, string)>()),
			d.AssetsOnly, "#1E9E6A");

		// 예정
		var up = store.GetUpcoming(today.AddDays(30), owner);
		d.Upcoming = up.Take(8).ToList();
		var monthEnd = new DateTime(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
		d.FixedRemaining = up.Where(u => u.Date <= monthEnd && (u.Type == EntryTypes.Expense && !u.IsCardBill || u.IsLoan)).Sum(u => u.Amount);

		d.Recent = store.Query(new DateTime(2000, 1, 1), new DateTime(2100, 1, 1), owner)
			.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).Take(8).ToList();
		return d;
	}

	// ── 화면 ──
	private static View View(Data d, Action prev, Action next, Action thisMonth)
	{
		var root = new VerticalStackLayout { Margin = new Thickness(0, 0, 6, 10) };

		// 월 이동 + 지난달 비교 + 보는 사람
		var nav = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center };
		nav.Add(P.IconButton(P.Icons.Prev, prev));
		nav.Add(new Label { Text = d.Month.ToString("yyyy년 M월"), FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0) });
		nav.Add(P.IconButton(P.Icons.Next, next));
		var tm = P.SmallButton("이번 달", thisMonth); tm.Margin = new Thickness(6, 0, 0, 0);
		nav.Add(tm);
		var top = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 12) };
		top.Add(nav, 0);
		var cmp = DK.SubText(d.CompareText); cmp.HorizontalOptions = LayoutOptions.End; cmp.VerticalOptions = LayoutOptions.Center;
		top.Add(cmp, 1);
		top.Add(P.OwnerSeg(), 2);
		root.Add(top);

		// 요약 타일
		var t1 = DK.Card(P.TileHead(P.Icons.ArrowUp, "#E7F6EF", DK.Income, "이번 달 수입"), P.TileValue(DK.Won(d.Income), DK.Income));
		var t2s = DK.Stack(0,
			P.TileHead(P.Icons.ArrowDown, "#FDECEC", DK.Expense, "이번 달 지출"),
			P.TileValue(DK.Won(d.Expense), DK.Expense),
			P.Sub($"신용 {d.CardThisMonth:N0} · 체크 {d.CheckThisMonth:N0}", top: 4),
			P.Sub($"카드대금 납부 {d.CardPaidThisMonth:N0}원 (지출 미포함)", 11, top: 2));
		if (d.PaceText != "") t2s.Add(P.Sub(d.PaceText, 11, Color.FromArgb("#C27C00"), top: 2));
		var t2 = DK.Card(t2s);
		var t3s = DK.Stack(0, P.TileHead(P.Icons.Calc, "#EEF2FD", DK.Primary, "수입 - 지출"), P.TileValue(DK.Won(d.Net)));
		if (d.SavingRateText != "") t3s.Add(P.Sub(d.SavingRateText, 12, DK.Income, bold: true, top: 4));
		t3s.Add(P.Sub($"이번 달 남은 고정지출·대출 {d.FixedRemaining:N0}원", top: 4));
		var t3 = DK.Card(t3s);
		var t4 = DK.Card(P.TileHead(Desktop.Icons.Bank, "#F1ECFC", DK.CardPay, "순자산 (현재)"), P.TileValue(DK.Won(d.TotalAssets), DK.Primary), P.Sub(d.AssetSubText, top: 4));
		Desktop.Tap(t4, () => Desktop.GoTo("assets"), null);
		var tiles = P.Uniform(4, t1, t2, t3, t4);
		tiles.Margin = new Thickness(0, 0, 0, 12);
		root.Add(tiles);

		// 왼쪽
		var budget = DK.Stack(0, P.CardHead("예산", "예산 설정 ›", () => _ = HomeManager.Mobile.Services.Nav.Push(BudgetsPage.Create())));
		if (d.Budgets.Count == 0) budget.Add(P.Empty("예산을 정하면 얼마나 썼는지 여기서 보여드려요. [설정 › 예산]에서 추가하세요."));
		foreach (var b in d.Budgets)
		{
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(new Label
			{
				FontSize = 13, LineBreakMode = LineBreakMode.TailTruncation,
				FormattedText = new FormattedString
				{
					Spans =
					{
						new Span { Text = b.Label, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, FontSize = 13 },
						new Span { Text = " " + b.Pct, TextColor = DK.Sub, FontSize = 13 },
					}
				}
			}, 0);
			head.Add(new Label { Text = b.RemainText, FontSize = 12, TextColor = b.Color, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 1);
			var bar = DK.Bar(b.Ratio, b.Color); bar.Margin = new Thickness(0, 5, 0, 2);
			budget.Add(new VerticalStackLayout { Margin = new Thickness(0, 4, 0, 8), Children = { head, bar, P.Sub(b.Text, 11) } });
		}
		var cat = DK.Stack(0, P.CardHead("어디에 많이 썼나 (분류)"));
		if (d.CategoryBars.Count == 0) cat.Add(P.Empty("아직 지출 내역이 없어요."));
		cat.Add(P.Bars(d.CategoryBars));
		var method = DK.Stack(0, P.CardHead("무엇으로 결제했나"));
		if (d.MethodBars.Count == 0) method.Add(P.Empty("-"));
		method.Add(P.Bars(d.MethodBars));
		var left = DK.Stack(16, DK.Card(budget), DK.Card(cat), DK.Card(method));

		// 오른쪽
		var upc = DK.Stack(0, P.CardHead("나갈 예정 (30일)", "전체 보기 ›", () => Desktop.GoTo("upcoming")));
		if (d.Upcoming.Count == 0) upc.Add(P.Empty("예정된 항목이 없어요. 매달 나가는 돈은 [고정·예정] 탭에 등록하세요."));
		foreach (var u in d.Upcoming) upc.Add(P.UpcomingRow(u));
		var recent = DK.Stack(0, P.CardHead("최근 내역", "전체 내역 ›", () => Desktop.GoTo("history")));
		if (d.Recent.Count == 0) recent.Add(P.Empty("오른쪽 위 [＋ 내역 추가] 버튼으로 첫 내역을 적어보세요!"));
		foreach (var e in d.Recent) recent.Add(P.EntryRow(e));
		var assets = DK.Stack(0, P.CardHead("자산 구성"));
		if (d.AssetBars.Count == 0) assets.Add(P.Empty("[설정 › 계좌]에서 통장·예적금을 등록하면 자산이 보여요."));
		assets.Add(P.Bars(d.AssetBars));
		var right = DK.Stack(16, DK.Card(upc), DK.Card(recent), DK.Card(assets));

		root.Add(P.TwoCols(left, right));
		return root;
	}
}
