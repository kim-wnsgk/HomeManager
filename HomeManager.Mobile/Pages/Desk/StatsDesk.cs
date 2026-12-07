using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using P = HomeManager.Mobile.Pages.Desk.DeskLedgerParts;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 '통계' 탭 — PC StatsView.xaml + PeriodBar.xaml / StatsViewModel.cs를 옮김.
/// 기간 선택 + 타일 5개 + 최근 12개월 추이 + 왼쪽(분류·사람·수입) / 오른쪽(결제수단·카드·요일·큰 지출)
/// </summary>
public static class StatsDesk
{
	// PC Periods.List
	private const string Monthly = "월별";
	private const string Custom = "직접 선택";
	private static readonly string[] PeriodList = { Monthly, "최근 3개월", "최근 6개월", "올해", "작년", "전체", Custom };

	private static (DateTime from, DateTime to) Range(string p)
	{
		var t = DateTime.Today;
		var m = new DateTime(t.Year, t.Month, 1);
		return p switch
		{
			"최근 3개월" => (m.AddMonths(-2), m.AddMonths(1).AddDays(-1)),
			"최근 6개월" => (m.AddMonths(-5), m.AddMonths(1).AddDays(-1)),
			"올해" => (new DateTime(t.Year, 1, 1), new DateTime(t.Year, 12, 31)),
			"작년" => (new DateTime(t.Year - 1, 1, 1), new DateTime(t.Year - 1, 12, 31)),
			"전체" => (new DateTime(2000, 1, 1), new DateTime(2100, 12, 31)),
			_ => (m, m.AddMonths(1).AddDays(-1)),
		};
	}

	/// <summary>기간 상태 (PC PeriodPageBase)</summary>
	private sealed class Period
	{
		public string Name = Monthly;
		public DateTime Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
		public DateTime From, To;
		public Period() { From = Month; To = Month.AddMonths(1).AddDays(-1); }
		public bool IsMonthMode => Name == Monthly;
		public bool IsCustomMode => Name == Custom;
		public bool IsThisMonth => Month.Year == DateTime.Today.Year && Month.Month == DateTime.Today.Month;
		public void SetMonth(DateTime m) { Name = Monthly; Month = m; From = m; To = m.AddMonths(1).AddDays(-1); }
		public void SetName(string p)
		{
			Name = p;
			if (p == Custom) return;
			if (p == Monthly) SetMonth(Month);
			else (From, To) = Range(p);
		}
	}

	public static Page Create()
	{
		var per = new Period();
		var sec = new[] { StatsDeskExtras.Spend };
		var scroll = new ScrollView();
		void Build() => scroll.Content = View(per, sec, () => MainThread.BeginInvokeOnMainThread(Build));
		return new DK.DPage("통계", Build) { Content = scroll };
	}

	private sealed class MonthBar
	{
		public DateTime Month;
		public decimal Income, Expense;
		public double IncomeRatio, ExpenseRatio;
		public string Label => Month.Month == 1 ? Month.ToString("yy.M월") : Month.ToString("M월");
		public string Tip => $"{Month:yyyy년 M월}\n수입 {Income:N0}원\n지출 {Expense:N0}원\n차액 {Income - Expense:N0}원";
		public string ExpenseShort => Expense == 0 ? "" : Expense >= 10000 ? $"{Expense / 10000m:0}만" : $"{Expense:N0}";
	}

	private static View View(Period per, string[] sec, Action rebuild)
	{
		// 지출 통계 / 관리비·공과금 / 연말정산 (PC StatsView 위쪽 전환)
		var (seg, _) = DK.Seg(StatsDeskExtras.Sections, sec[0], s => { if (s != sec[0]) { sec[0] = s; rebuild(); } });
		seg.Margin = new Thickness(0, 0, 0, 6);
		if (sec[0] != StatsDeskExtras.Spend)
		{
			var box = new VerticalStackLayout { Margin = new Thickness(0, 0, 6, 10) };
			box.Add(seg);
			if (sec[0] == StatsDeskExtras.Utility)
			{
				var h = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
				h.Add(PeriodBar(per, rebuild), 0);
				h.Add(P.OwnerSeg(), 1);
				box.Add(h);
				box.Add(StatsDeskExtras.UtilityView(per.To));
			}
			else if (sec[0] == StatsDeskExtras.Review)
			{
				var h = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
				h.Add(P.OwnerSeg(), 1);
				box.Add(h);
				box.Add(StatsDeskExtras.ReviewView(rebuild));
			}
			else box.Add(StatsDeskExtras.TaxView(rebuild));
			return box;
		}
		var store = AppState.Store;
		var owner = AppState.Owner;
		var from = per.From; var to = per.To;

		// ── 계산 (PC StatsViewModel.Refresh) ──
		var list = store.Query(from, to, owner).ToList();
		var exp = list.Where(e => e.Type == EntryTypes.Expense).ToList();
		var income = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		var expense = exp.Sum(e => e.Amount);
		var lastDay = to > DateTime.Today ? DateTime.Today : to;
		var firstDay = exp.Count > 0 && per.Name == "전체" ? exp.Min(e => e.Date) : from;
		var days = Math.Max(1, (lastDay.Date - firstDay.Date).Days + 1);
		var dailyAverage = Math.Round(expense / days, 0);
		var savingRate = income > 0 ? (income - expense) / income : 0;
		var savingRateText = income > 0 ? $"{savingRate:P0}" : "-";

		var categoryBars = DeskBar.From(exp.GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), expense, "#E2554F");
		var incomeBars = DeskBar.From(list.Where(e => e.Type == EntryTypes.Income).GroupBy(e => e.Category)
			.Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), income, "#1E9E6A");
		var methodBars = DeskBar.From(exp.GroupBy(e => e.Method).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), expense);
		var cardBars = DeskBar.From(exp.Where(e => !string.IsNullOrEmpty(e.CardId)).GroupBy(e => e.CardId)
			.Select(g => (store.CardName(g.Key) is var n && n != "" ? n : "(삭제된 카드)", g.Sum(e => e.Amount), $"{g.Count()}건")), null, "#8E7CC3");
		var ownerBars = DeskBar.From(exp.GroupBy(e => e.Owner).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), expense, "#F0A500");

		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		var wd = exp.GroupBy(e => (int)e.Date.DayOfWeek).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
		var wmax = wd.Count == 0 ? 0 : wd.Values.Max();
		var weekdayBars = Enumerable.Range(0, 7).Select(i => new DeskBar
		{
			Label = names[i], Amount = wd.GetValueOrDefault(i),
			Ratio = wmax == 0 ? 0 : (double)(wd.GetValueOrDefault(i) / wmax), Color = "#4F6FA0"
		}).ToList();

		// 최근 12개월 추이 (기간 끝 기준)
		var endMonth = new DateTime(Math.Min(to.Year, 2100), to.Month, 1);
		if (endMonth > DateTime.Today) endMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var months = Enumerable.Range(0, 12).Select(i => endMonth.AddMonths(i - 11)).ToList();
		var all = store.Query(months[0], endMonth.AddMonths(1).AddDays(-1), owner).ToList();
		var trend = months.Select(m =>
		{
			var me = all.Where(e => e.Date.Year == m.Year && e.Date.Month == m.Month).ToList();
			return new MonthBar
			{
				Month = m,
				Income = me.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount),
				Expense = me.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount)
			};
		}).ToList();
		var max = trend.Count == 0 ? 0 : trend.Max(b => Math.Max(b.Income, b.Expense));
		foreach (var b in trend)
		{
			b.IncomeRatio = max == 0 ? 0 : (double)(b.Income / max);
			b.ExpenseRatio = max == 0 ? 0 : (double)(b.Expense / max);
		}
		var top10 = exp.OrderByDescending(e => e.Amount).Take(10).ToList();

		// ── 화면 ──
		var root = new VerticalStackLayout { Margin = new Thickness(0, 0, 6, 10) };
		root.Add(seg);
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
		head.Add(PeriodBar(per, rebuild), 0);
		head.Add(P.OwnerSeg(), 1);
		root.Add(head);

		var tiles = P.Uniform(5,
			DK.Card(P.TileLabel("수입"), P.TileValue(DK.Won(income), DK.Income, 19)),
			DK.Card(P.TileLabel("지출"), P.TileValue(DK.Won(expense), DK.Expense, 19)),
			DK.Card(P.TileLabel("수입 - 지출"), P.TileValue(DK.Won(income - expense), null, 19)),
			DK.Card(P.TileLabel("하루 평균 지출"), P.TileValue(DK.Won(dailyAverage), null, 19)),
			DK.Card(P.TileLabel("저축률 (남은 돈 / 수입)"), P.TileValue(savingRateText, DK.Primary, 19)));
		tiles.Margin = new Thickness(0, 0, 0, 10);
		root.Add(tiles);

		// 월별 추이
		var legend = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 2, 0, 0) };
		legend.Add(Swatch(DK.Income)); legend.Add(LegendText("수입", 12));
		legend.Add(Swatch(DK.Expense)); legend.Add(LegendText("지출", 0));
		var th = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		th.Add(DK.CardTitle("최근 12개월 추이"), 0); th.Add(legend, 1);
		var chart = new Grid { HeightRequest = 190 };
		for (int i = 0; i < trend.Count; i++)
		{
			chart.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			chart.Add(TrendColumn(trend[i]), i, 0);
		}
		root.Add(new ContentView { Margin = new Thickness(0, 0, 0, 16), Content = DK.Card(th, chart) });

		// 왼쪽
		var cat = DK.Stack(0, DK.CardTitle("분류별 지출 (누르면 해당 내역)"));
		if (categoryBars.Count == 0) cat.Add(P.Empty("기간 내 지출이 없어요."));
		cat.Add(P.Bars(categoryBars, b => _ = HomeManager.Mobile.Services.Nav.Push(DrillPage(b.Label, from, to))));
		var who = DK.Stack(0, DK.CardTitle("누가 얼마나 썼나"), P.Bars(ownerBars));
		var inc = DK.Stack(0, DK.CardTitle("수입 구성"));
		if (incomeBars.Count == 0) inc.Add(P.Empty("기간 내 수입이 없어요."));
		inc.Add(P.Bars(incomeBars));
		var left = DK.Stack(16, DK.Card(cat), DK.Card(who), DK.Card(inc));

		// 오른쪽
		var method = DK.Stack(0, DK.CardTitle("결제수단별"), P.Bars(methodBars));
		var card = DK.Stack(0, DK.CardTitle("카드별"));
		if (cardBars.Count == 0) card.Add(P.Empty("카드 사용 내역이 없어요."));
		card.Add(P.Bars(cardBars));
		var week = DK.Stack(0, DK.CardTitle("요일별 지출"), P.Bars(weekdayBars));
		var topCard = DK.Stack(0, DK.CardTitle("큰 지출 TOP 10"));
		foreach (var e in top10) topCard.Add(P.EntryRow(e));
		var right = DK.Stack(16, DK.Card(method), DK.Card(card), DK.Card(week), DK.Card(topCard));

		root.Add(P.TwoCols(left, right));
		return root;
	}

	private static View Swatch(Color c) => new Border
	{
		WidthRequest = 10, HeightRequest = 10, BackgroundColor = c, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 2 },
		Margin = new Thickness(0, 0, 4, 0), VerticalOptions = LayoutOptions.Center,
	};
	private static Label LegendText(string t, double right) => new() { Text = t, FontSize = 12, TextColor = DK.Sub, Margin = new Thickness(0, 0, right, 0), VerticalOptions = LayoutOptions.Center };

	/// <summary>한 달 막대 두 개 (수입·지출, 최대 높이 140)</summary>
	private static View TrendColumn(MonthBar b)
	{
		var g = new Grid { BackgroundColor = Colors.Transparent, RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(new Label { Text = b.ExpenseShort, FontSize = 10, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center }, 0, 0);
		var bars = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End };
		bars.Add(Column(b.IncomeRatio, DK.Income, 2));
		bars.Add(Column(b.ExpenseRatio, DK.Expense, 0));
		g.Add(bars, 0, 1);
		g.Add(new Label { Text = b.Label, FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 4, 0, 0) }, 0, 2);
		ToolTipProperties.SetText(g, b.Tip);
		return g;
	}

	private static View Column(double ratio, Color c, double right) => new Border
	{
		WidthRequest = 12, HeightRequest = Math.Max(0, ratio) * 140, BackgroundColor = c, StrokeThickness = 0,
		StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(3, 3, 0, 0) },
		VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, right, 0),
	};

	// ── 기간 선택 (PC PeriodBar.xaml) ──
	private static View PeriodBar(Period per, Action rebuild)
	{
		var row = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center };
		var inner = new HorizontalStackLayout();
		inner.Add(P.IconButton(P.Icons.Prev, () => { per.SetMonth(per.Month.AddMonths(-1)); rebuild(); }, new Thickness(10, 4), "이전 달"));
		inner.Add(new Label
		{
			Text = per.IsMonthMode ? per.Month.ToString("yyyy년 M월") : per.Name,
			TextColor = per.IsMonthMode ? DK.Text : DK.Sub,
			FontSize = 15, FontAttributes = FontAttributes.Bold, MinimumWidthRequest = 104,
			HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center,
		});
		inner.Add(P.IconButton(P.Icons.Next, () => { per.SetMonth(per.Month.AddMonths(1)); rebuild(); }, new Thickness(10, 4), "다음 달"));
		row.Add(new Border
		{
			BackgroundColor = Colors.White, Stroke = DK.FieldLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = 2, HeightRequest = 36, Content = inner,
		});
		if (!per.IsThisMonth)
		{
			var tm = P.SmallButton("이번 달", () => { per.SetMonth(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)); rebuild(); }, padding: new Thickness(12, 0));
			tm.HeightRequest = 32; tm.Margin = new Thickness(8, 0, 0, 0);
			row.Add(tm);
		}

		var picker = new Picker { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, ItemsSource = PeriodList, SelectedItem = per.Name };
		picker.SelectedIndexChanged += (_, _) =>
		{
			if (picker.SelectedItem is string p && p != per.Name) { per.SetName(p); rebuild(); }
		};
		var pick = DK.Input(picker); pick.WidthRequest = 118; pick.Margin = new Thickness(10, 0, 0, 0); pick.VerticalOptions = LayoutOptions.Center;
		ToolTipProperties.SetText(pick, "여러 달을 한 번에 보기");
		row.Add(pick);

		if (per.IsCustomMode)
		{
			DateTime Clamp(DateTime d) => d.Year > 2099 ? new DateTime(2099, 12, 31) : d;
			var fromPick = new DatePicker { FontSize = 13, Format = "yyyy.MM.dd", TextColor = DK.Text, Date = Clamp(per.From), VerticalOptions = LayoutOptions.Center };
			var toPick = new DatePicker { FontSize = 13, Format = "yyyy.MM.dd", TextColor = DK.Text, Date = Clamp(per.To), VerticalOptions = LayoutOptions.Center };
			fromPick.DateSelected += (_, e) => { per.From = e.NewDate; rebuild(); };
			toPick.DateSelected += (_, e) => { per.To = e.NewDate; rebuild(); };
			var f = DK.Input(fromPick); f.WidthRequest = 130;
			var t = DK.Input(toPick); t.WidthRequest = 130;
			row.Add(new HorizontalStackLayout
			{
				Margin = new Thickness(10, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
				Children = { f, new Label { Text = "~", TextColor = DK.Sub, Margin = new Thickness(6, 0), VerticalOptions = LayoutOptions.Center }, t }
			});
		}
		else if (!per.IsMonthMode)
		{
			var r = DK.SubText($"{per.From:yyyy.MM.dd} ~ {per.To:yyyy.MM.dd}");
			r.VerticalOptions = LayoutOptions.Center; r.Margin = new Thickness(10, 0, 0, 0);
			row.Add(r);
		}
		return row;
	}

	// ── 분류 누르면: 그 기간·분류의 지출 내역 (PC는 내역 탭으로 필터해서 이동) ──
	internal static Page DrillPage(string category, DateTime from, DateTime to)
	{
		var scroll = new ScrollView();
		DK.DPage? page = null;
		void Build()
		{
			var store = AppState.Store;
			var rows = store.Query(from, to, AppState.Owner)
				.Where(e => e.Type == EntryTypes.Expense && e.Category == category)
				.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList();
			var cols = new List<DK.Col>
			{
				DK.TextCol("날짜", "120", o => ((LedgerEntry)o).Date.ToString("yyyy.MM.dd (ddd)")),
				new("사람", "70", o => DK.OwnerBadge(((LedgerEntry)o).Owner)),
				DK.TextCol("분류", "110", o => ((LedgerEntry)o).Category),
				new("내용", "*", o => DeskListKit.WithMemo(DK.TextCol("", "*", x => ((LedgerEntry)x).Description).Cell(o), ((LedgerEntry)o).Memo)),
				DK.TextCol("결제", "160", o => store.EntryMethodLabel((LedgerEntry)o), color: _ => DK.Sub),
				DK.TextCol("금액", "130", o => $"{((LedgerEntry)o).Amount:N0}원", TextAlignment.End, _ => DK.Expense, bold: true),
			};
			var (table, _) = DK.Table(cols, rows, o => _ = EntryPage.OpenAsync(new EntryEditorVM((LedgerEntry)o, null, ((LedgerEntry)o).Owner)), "내역이 없어요.");
			var back = DK.SecondaryButton("‹ 통계로", () => _ = HomeManager.Mobile.Services.Nav.Pop());
			var title = DK.SectionTitle($"{category} 지출"); title.Margin = new Thickness(12, 0, 0, 0); title.VerticalOptions = LayoutOptions.Center;
			var sum = DK.SubText($"{from:yyyy.MM.dd} ~ {to:yyyy.MM.dd} · {rows.Count}건 · 합계 {rows.Sum(e => e.Amount):N0}원");
			sum.VerticalOptions = LayoutOptions.Center; sum.Margin = new Thickness(12, 0, 0, 0);
			scroll.Content = new VerticalStackLayout
			{
				Padding = new Thickness(26, 20), Spacing = 16,
				Children = { DK.Row(0, back, title, sum), DK.Card(table, 0) }
			};
		}
		page = new DK.DPage($"{category} 지출", Build) { Content = scroll };
		return page;
	}
}
