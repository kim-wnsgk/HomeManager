using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using P = HomeManager.Mobile.Pages.Desk.DeskLedgerParts;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 통계 탭의 '관리비·공과금'·'연말정산' — PC StatsView.xaml 두 패널을 옮김 (공통 UtilityTrend / YearEndTax)
/// </summary>
internal static class StatsDeskExtras
{
	public const string Spend = "지출 통계";
	public const string Utility = "관리비·공과금";
	public const string Tax = "연말정산";
	public const string Review = "올해 결산";
	public static readonly string[] Sections = { Spend, Utility, Tax, Review };
	public static int ReviewYear = DateTime.Today.Month <= 1 ? DateTime.Today.Year - 1 : DateTime.Today.Year;

	/// <summary>연말정산 연도 (1·2월에는 작년)</summary>
	public static int TaxYear = DateTime.Today.Month <= 2 ? DateTime.Today.Year - 1 : DateTime.Today.Year;

	private static Label Txt(string t, double size = 13, bool bold = false, Color? color = null) => new()
	{
		Text = t, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, TextColor = color ?? DK.Text,
		LineBreakMode = LineBreakMode.WordWrap, VerticalOptions = LayoutOptions.Center,
	};

	private static Border Box(View content, string bg, string line) => new()
	{
		BackgroundColor = Color.FromArgb(bg), Stroke = Color.FromArgb(line), StrokeThickness = 1,
		StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = 16, Content = content,
	};

	// ── 관리비·공과금 ──
	public static View UtilityView(DateTime to)
	{
		var store = AppState.Store;
		var m = new DateTime(to.Year, to.Month, 1);
		if (m > DateTime.Today) m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var r = UtilityTrend.Compute(store, m, AppState.Owner);
		var root = new VerticalStackLayout { Spacing = 16 };

		var t1 = DK.Card(P.TileLabel($"{r.Month:yyyy년 M월} 관리비·공과금"), P.TileValue(r.ThisText, DK.Expense, 19), DK.SubText(r.CompareText));
		var t2 = DK.Card(P.TileLabel("최근 12달 한 달 평균"), P.TileValue(DK.Won(r.MonthlyAvg), null, 19));
		var t3 = DK.Card(P.TileLabel("올해 누적 (작년 같은 기간)"), Txt(r.YearText, 15, true));
		root.Add(P.Uniform(3, t1, t2, t3));

		if (r.Alerts.Count > 0)
		{
			var a = DK.Stack(4, DK.CardTitle("많이 나온 항목"));
			foreach (var s in r.Alerts) a.Add(Txt(s));
			root.Add(Box(a, "#FFF6DD", "#F0D68A"));
		}

		// 최근 12달 막대
		var chart = new Grid { HeightRequest = 170 };
		for (int i = 0; i < r.Totals.Count; i++)
		{
			var t = r.Totals[i];
			chart.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var g = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
			g.Add(new Label { Text = t.Short, FontSize = 10, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center }, 0, 0);
			g.Add(new Border
			{
				WidthRequest = 20, HeightRequest = Math.Max(0, t.Ratio) * 120, StrokeThickness = 0,
				BackgroundColor = t.Selected ? DK.Primary : Color.FromArgb("#9DB7FF"),
				StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(3, 3, 0, 0) },
				VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.Center,
			}, 0, 1);
			g.Add(new Label { Text = t.Label, FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 4, 0, 0) }, 0, 2);
			ToolTipProperties.SetText(g, t.Tip);
			chart.Add(g, i, 0);
		}
		var chartCard = DK.Stack(0, DK.CardTitle("최근 12달 관리비·공과금 (막대에 마우스를 올리면 항목별)"));
		if (r.Empty) chartCard.Add(P.Empty("관리비·공과금 내역이 없어요. 분류를 주거/관리비·공과금·통신비로 넣고, 내용에 전기·가스·수도처럼 적으면 항목별로 나눠 보여요."));
		chartCard.Add(chart);
		root.Add(DK.Card(chartCard));

		// 항목별 표
		var cols = new[] { 130.0, -1, 110, 110, 110, 110, 190 };
		Grid RowGrid()
		{
			var g = new Grid { ColumnSpacing = 0 };
			foreach (var w in cols) g.ColumnDefinitions.Add(new ColumnDefinition(w < 0 ? GridLength.Star : new GridLength(w)));
			return g;
		}
		Label R(string s, Color? c = null, bool bold = false) { var l = Txt(s, 13, bold, c); l.HorizontalOptions = LayoutOptions.End; return l; }
		var table = DK.Stack(0, DK.CardTitle("항목별 비교 (누르면 그 달 내역)"));
		var head = RowGrid(); head.Margin = new Thickness(0, 0, 0, 6);
		head.Add(DK.SubText("항목"), 0);
		string[] hs = { "이번 달", "지난달", "3달 평균", "작년 같은 달", "변화" };
		for (int i = 0; i < hs.Length; i++) { var l = DK.SubText(hs[i]); l.HorizontalOptions = LayoutOptions.End; head.Add(l, i + 2); }
		table.Add(head);
		foreach (var row in r.Rows)
		{
			var x = row;
			var g = RowGrid(); g.Padding = new Thickness(0, 6);
			g.Add(Txt(x.Label), 0);
			var bar = new Grid { HeightRequest = 8, Margin = new Thickness(6, 0, 10, 0), VerticalOptions = LayoutOptions.Center,
				ColumnDefinitions = { new(new GridLength(Math.Max(0.001, x.Ratio), GridUnitType.Star)), new(new GridLength(Math.Max(0.001, 1 - x.Ratio), GridUnitType.Star)) } };
			bar.Add(new BoxView { CornerRadius = 4, Color = Color.FromArgb(x.ColorHex) });
			g.Add(bar, 1);
			g.Add(R(x.ThisText, bold: true), 2);
			g.Add(R(x.LastMonthText, DK.Sub), 3);
			g.Add(R(x.Avg3Text, DK.Sub), 4);
			g.Add(R(x.LastYearText, DK.Sub), 5);
			var ch = R(x.ChangeText, x.Up ? DK.Expense : DK.Sub, x.Up); ch.FontSize = 12;
			g.Add(ch, 6);
			g.GestureRecognizers.Add(new TapGestureRecognizer
			{
				Command = new Command(() =>
				{
					var list = UtilityTrend.EntriesOf(store, x.Kind, r.Month, AppState.Owner);
					if (list.Count == 1) { _ = EntryPage.OpenAsync(new EntryEditorVM(list[0], null, list[0].Owner)); return; }
					if (list.Count == 0) return;
					var cat = list[0].Category;
					_ = Nav.Push(StatsDesk.DrillPage(cat, r.Month, r.Month.AddMonths(1).AddDays(-1)));
				})
			});
			table.Add(g);
		}
		table.Add(new ContentView { Margin = new Thickness(0, 8, 0, 0), Content = DK.SubText("분류 주거/관리비·공과금·통신비 내역을 모아요. 내용에 전기·한전 / 가스·도시가스 / 수도 / 인터넷·휴대폰이 있으면 그 항목으로 나눠요.") });
		root.Add(DK.Card(table));
		return root;
	}

	// ── 올해 결산 (PC StatsView '올해 결산' 패널) ──
	public static View ReviewView(Action rebuild)
	{
		var store = AppState.Store;
		var r = YearReview.Compute(store, ReviewYear, AppState.Owner);
		var root = new VerticalStackLayout { Spacing = 16 };

		var years = new[] { DateTime.Today.Year, DateTime.Today.Year - 1, DateTime.Today.Year - 2 };
		var yp = new Picker { FontSize = 13, TextColor = DK.Text, ItemsSource = years.Select(y => $"{y}년").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(years, ReviewYear)) };
		yp.SelectedIndexChanged += (_, _) => { if (yp.SelectedIndex >= 0 && years[yp.SelectedIndex] != ReviewYear) { ReviewYear = years[yp.SelectedIndex]; rebuild(); } };
		var ypb = DK.Input(yp); ypb.WidthRequest = 100; ypb.VerticalOptions = LayoutOptions.Center;
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
		head.Add(Txt(r.Title, 20, true), 0); head.Add(ypb, 1);
		var hl = DK.Stack(4, head);
		foreach (var h in r.Highlights) hl.Add(Txt("• " + h, 14));
		root.Add(Box(hl, "#EEF2FD", "#C9D6FA"));
		if (r.Empty) return root;

		View Tile(string k, string v, Color? c, string sub) => DK.Card(P.TileLabel(k), P.TileValue(v, c, 19), DK.SubText(sub));
		root.Add(P.Uniform(4,
			Tile("지출", DK.Won(r.Expense), DK.Expense, r.ExpenseCompare),
			Tile("수입", DK.Won(r.Income), DK.Income, r.IncomeCompare),
			Tile("저축률 (남은 돈 / 수입)", r.SavingRateText, DK.Primary, $"남은 돈 {r.Net:N0}원"),
			Tile("무지출 날", r.NoSpendText, null, r.DailyText)));

		var chart = new Grid { HeightRequest = 170 };
		for (int i = 0; i < r.Months.Count; i++)
		{
			var m = r.Months[i];
			chart.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var g = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
			g.Add(new Label { Text = m.Short, FontSize = 10, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center }, 0, 0);
			g.Add(new Border
			{
				WidthRequest = 22, HeightRequest = Math.Max(0, m.Ratio) * 120, StrokeThickness = 0,
				BackgroundColor = m.Max ? DK.Expense : Color.FromArgb("#F3A5A3"),
				StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(3, 3, 0, 0) },
				VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.Center,
			}, 0, 1);
			g.Add(new Label { Text = m.Label, FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 4, 0, 0) }, 0, 2);
			ToolTipProperties.SetText(g, m.Tip);
			chart.Add(g, i, 0);
		}
		root.Add(DK.Card(DK.CardTitle("달별 지출 (가장 많이 쓴 달 진하게)"), chart));

		List<DeskBar> Bars(List<YearReview.Item> items) => items.Select(i => new DeskBar { Label = i.Name, Amount = i.Amount, Ratio = i.Ratio, Color = i.Color, Sub = i.Sub }).ToList();
		var cat = DK.Stack(0, DK.CardTitle("많이 쓴 분류 (누르면 그 해 내역)"),
			P.Bars(Bars(r.Categories), b => _ = Nav.Push(StatsDesk.DrillPage(b.Label, r.From, r.To))));
		var left = DK.Stack(16, DK.Card(cat), DK.Card(DK.CardTitle("누가 얼마나 썼나"), P.Bars(Bars(r.People))), DK.Card(DK.CardTitle("카드별"), P.Bars(Bars(r.Cards))));

		var etc = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, RowSpacing = 8, ColumnSpacing = 16 };
		for (int i = 0; i < 3; i++) etc.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
		Label Right(string t, bool bold = false) { var l = Txt(t, 13, bold); l.HorizontalOptions = LayoutOptions.End; l.HorizontalTextAlignment = TextAlignment.End; return l; }
		etc.Add(DK.SubText("가장 큰 지출"), 0, 0);
		var big = Right(r.BiggestText, true);
		if (r.Biggest is { } be) big.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => _ = EntryPage.OpenAsync(new EntryEditorVM(be, null, be.Owner))) });
		etc.Add(big, 1, 0);
		etc.Add(DK.SubText("순자산 (연초부터 있던 통장·대출)"), 0, 1); etc.Add(Right(r.NetWorthText), 1, 1);
		etc.Add(DK.SubText("함께한 일정"), 0, 2); etc.Add(Right($"{r.Schedules}개 · 여행 {r.Trips}번"), 1, 2);
		var right = DK.Stack(16,
			DK.Card(DK.CardTitle("돈을 가장 많이 쓴 곳 TOP 5"), P.Bars(Bars(r.Places))),
			DK.Card(DK.CardTitle("가장 자주 간 곳 TOP 5"), P.Bars(Bars(r.Frequent))),
			DK.Card(DK.CardTitle("그 밖에"), etc));
		root.Add(P.TwoCols(left, right));
		return root;
	}

	// ── 연말정산 ──
	public static View TaxView(Action rebuild)
	{
		var store = AppState.Store;
		var t = YearEndTax.Compute(store, TaxYear);
		var root = new VerticalStackLayout { Spacing = 16 };

		// 연도 · 총급여
		var years = new[] { DateTime.Today.Year, DateTime.Today.Year - 1, DateTime.Today.Year - 2 };
		var yp = new Picker { FontSize = 13, TextColor = DK.Text, ItemsSource = years.Select(y => $"{y}년").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(years, TaxYear)) };
		yp.SelectedIndexChanged += (_, _) => { if (yp.SelectedIndex >= 0 && years[yp.SelectedIndex] != TaxYear) { TaxYear = years[yp.SelectedIndex]; rebuild(); } };
		Entry Sal(string owner) => new() { FontSize = 13, TextColor = DK.Text, Keyboard = Keyboard.Numeric, Placeholder = "0",
			Text = YearEndTax.FindSalary(store.Data, TaxYear, owner) is { } s ? $"{s.Amount:N0}" : "" };
		var hb = Sal(Owners.Husband); var wb = Sal(Owners.Wife);
		View Field(string label, View input, double w)
		{
			var b = DK.Input(input); b.WidthRequest = w;
			return DK.Stack(3, DK.SubText(label), b);
		}
		var save = DK.PrimaryButton("총급여 저장", () =>
		{
			static decimal Num(string? s) => decimal.TryParse(new string((s ?? "").Where(char.IsDigit).ToArray()), out var v) ? v : 0;
			YearEndTax.SetSalary(store.Data, TaxYear, Owners.Husband, Num(hb.Text));
			YearEndTax.SetSalary(store.Data, TaxYear, Owners.Wife, Num(wb.Text));
			store.Save($"{TaxYear}년 총급여");
			rebuild();
		});
		save.VerticalOptions = LayoutOptions.End;
		var total = Txt($"{t.Year}년 예상 카드 소득공제 합계 {t.TotalDeduction:N0}원", 15, true, DK.Primary);
		total.VerticalOptions = LayoutOptions.End; total.Margin = new Thickness(0, 0, 0, 8);
		var bar = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.End };
		foreach (var v in new View[] { Field("연도", yp, 90), Field("남편 총급여 (원천징수영수증)", hb, 170), Field("아내 총급여", wb, 170), save, total })
		{ v.Margin = new Thickness(0, 0, 14, 4); bar.Add(v); }
		root.Add(DK.Card(bar));

		// 사람별 카드
		var cards = new List<View>();
		foreach (var p in t.People)
		{
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			var ot = DK.CardTitle(p.Owner); ot.TextColor = AppState.OwnerColor(p.Owner);
			head.Add(ot, 0); var st = DK.SubText(p.SalaryText); st.VerticalOptions = LayoutOptions.Start; head.Add(st, 1);
			var progress = new ProgressBar { Progress = p.ThresholdRatio, ProgressColor = DK.Primary, Margin = new Thickness(0, 0, 0, 10) };
			var lines = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, RowSpacing = 4 };
			void Line(int i, string k, string v, bool strong = false)
			{
				lines.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				var kl = strong ? Txt(k, 13, true) : DK.SubText(k);
				var vl = Txt(v, strong ? 15 : 13, strong, strong ? DK.Primary : DK.Text); vl.HorizontalOptions = LayoutOptions.End;
				lines.Add(kl, 0, i); lines.Add(vl, 1, i);
			}
			Line(0, "신용카드 (15%)", DK.Won(p.Credit));
			Line(1, "체크카드·간편결제 (30%)", DK.Won(p.Check));
			Line(2, "공제 안 되는 카드 사용 (관리비·보험 등)", DK.Won(p.Excluded));
			Line(3, "이 속도면 12월까지", DK.Won(p.ProjectedUsed));
			Line(4, "예상 소득공제", p.DeductionText, true);
			var med = DK.SubText(p.MedicalText); med.Margin = new Thickness(0, 8, 0, 0);
			var advice = new Border { BackgroundColor = DK.PrimaryLight, StrokeThickness = 0, Padding = new Thickness(10, 8), Margin = new Thickness(0, 10, 0, 0),
				StrokeShape = new RoundRectangle { CornerRadius = 8 }, Content = Txt(p.Advice) };
			var th = Txt(p.ThresholdText, 14, true); th.Margin = new Thickness(0, 2, 0, 6);
			cards.Add(DK.Card(head, th, progress, lines, med, advice));
		}
		if (cards.Count == 2) root.Add(P.TwoCols(cards[0], cards[1]));
		else foreach (var c in cards) root.Add(c);

		var tips = DK.Stack(4, DK.CardTitle("둘이 같이 보면"));
		foreach (var s in t.Tips) tips.Add(Txt("• " + s));
		var note = DK.SubText("가계부 내역으로 계산한 참고용 금액이에요. 실제 공제액은 홈택스 연말정산 간소화 자료로 확인하세요.");
		note.Margin = new Thickness(0, 8, 0, 0);
		tips.Add(note);
		root.Add(DK.Card(tips));
		return root;
	}
}
