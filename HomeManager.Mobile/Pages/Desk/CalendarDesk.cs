using HomeManager.Core.Helpers;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 "달력" 탭 — PC CalendarView(HomeManager.Transaction/Views/CalendarView.xaml)를 옮김.
/// 왼쪽: 월 달력(6주×7일, 칸마다 날짜·예정·수입·지출), 오른쪽 390: 고른 날 내역 + 예정
/// </summary>
public static class CalendarDesk
{
	private static LedgerStore Store => AppState.Store;

	private static readonly Color Sun = Color.FromArgb("#E74C3C");
	private static readonly Color Sat = Color.FromArgb("#4F6FA0");
	private static readonly Color CellBg = Color.FromArgb("#FAFBFC");
	private static readonly Color CellHover = Color.FromArgb("#F1F4F8");
	private static readonly Color TodayBg = Color.FromArgb("#FFF8E1");
	private static readonly Color SelBg = Color.FromArgb("#EBF1FA");

	/// <summary>달력 한 칸 (한 번 만들고 값만 바꿈 → 더블클릭이 끊기지 않음)</summary>
	private sealed class DayView
	{
		public DateTime Date;
		public bool InMonth, IsToday, IsSelected;
		public int Heat;
		public readonly Border Box;
		public readonly Label Day = new() { FontSize = 13, VerticalOptions = LayoutOptions.Start, HorizontalOptions = LayoutOptions.Start };
		public readonly Label Holiday = new() { FontSize = 10, TextColor = Sun, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
		public readonly Label Planned = new() { FontSize = 10, TextColor = DK.Warning, HorizontalOptions = LayoutOptions.End };
		public readonly Label Income = new() { FontSize = 11, TextColor = DK.Income, HorizontalOptions = LayoutOptions.End };
		public readonly Label Expense = new() { FontSize = 11, TextColor = DK.Expense, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.End };
		private bool _hover;

		public DayView(Action<DayView> onTap, Action<DayView> onDouble)
		{
			var top = new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Start, Children = { Day, Holiday } };
			var bottom = new VerticalStackLayout { VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.End, Children = { Planned, Income, Expense } };
			Box = new Border
			{
				Margin = 2, StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 6 },
				Padding = new Thickness(6, 4), Content = new Grid { Children = { top, bottom } },
			};
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => onTap(this);
			var dbl = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
			dbl.Tapped += (_, _) => onDouble(this);
			var ptr = new PointerGestureRecognizer();
			ptr.PointerEntered += (_, _) => { _hover = true; Paint(); };
			ptr.PointerExited += (_, _) => { _hover = false; Paint(); };
			Box.GestureRecognizers.Add(tap);
			Box.GestureRecognizers.Add(dbl);
			Box.GestureRecognizers.Add(ptr);
		}

		/// <summary>PC Border.Style 트리거 순서: 마우스 → 오늘 → 선택, 다른 달은 흐리게</summary>
		public void Paint()
		{
			Box.BackgroundColor = IsSelected ? SelBg : IsToday ? TodayBg : _hover ? CellHover : InMonth && Heat > 0 ? Color.FromArgb(MonthInsights.HeatColors[Heat]) : CellBg;   // 붉을수록 많이 쓴 날 (PC·폰과 같음)
			Box.Stroke = IsSelected ? Sat : Colors.Transparent;
			Box.Opacity = InMonth ? 1 : 0.4;
		}
	}

	public static Page Create()
	{
		var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var selectedDate = DateTime.Today;
		Action refresh = () => { };
		Action loadSelected = () => { };

		void select(DayView c)
		{
			if (!c.InMonth) { month = new DateTime(c.Date.Year, c.Date.Month, 1); selectedDate = c.Date; refresh(); return; }
			selectedDate = c.Date;
			loadSelected();
		}

		// ── 달력 머리 (◀ 2026년 11월 ▶ 오늘 · 수입/지출/합계) ──
		var monthLabel = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0) };
		DateJumpPicker.Attach(monthLabel, () => selectedDate, d => { month = new DateTime(d.Year, d.Month, 1); selectedDate = d; refresh(); });
		var todayBtn = HistoryDesk.SmallButton("오늘", () =>
		{
			month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
			selectedDate = DateTime.Today;
			refresh();
		});
		todayBtn.Margin = new Thickness(6, 0, 0, 0); todayBtn.VerticalOptions = LayoutOptions.Center;
		var nav = DK.Row(0,
			HistoryDesk.IconButton(HistoryDesk.ChevronLeft, () => { month = month.AddMonths(-1); refresh(); }),
			monthLabel,
			HistoryDesk.IconButton(HistoryDesk.ChevronRight, () => { month = month.AddMonths(1); refresh(); }),
			todayBtn);
		var monthSum = new Label { FontSize = 13, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End };
		var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, Margin = new Thickness(0, 0, 0, 8) };
		head.Add(nav, 0); head.Add(monthSum, 1);

		// ── 요일 ──
		var week = new Grid { Margin = new Thickness(0, 0, 0, 4) };
		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		for (int i = 0; i < 7; i++)
		{
			week.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			week.Add(new Label
			{
				Text = names[i], FontSize = 12, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center,
				TextColor = i == 0 ? Sun : i == 6 ? Sat : DK.Sub,
			}, i, 0);
		}

		// ── 6주 × 7일 ──
		var grid = new Grid();
		for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
		var cells = new List<DayView>();
		for (int i = 0; i < 42; i++)
		{
			var c = new DayView(select, d =>
			{
				select(d);
				_ = EntryPage.OpenAsync(new EntryEditorVM(null, d.Date, DefaultOwner()));
			});
			cells.Add(c);
			grid.Add(c.Box, i % 7, i / 7);
		}

		var hint = DK.SubText("날짜를 누르면 오른쪽에 그날 내역이 보여요 · 두 번 누르면 바로 추가 · ● 는 나갈 예정 금액");
		hint.Margin = new Thickness(2, 8, 0, 0);

		var calBody = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		calBody.Add(head, 0, 0); calBody.Add(week, 0, 1); calBody.Add(grid, 0, 2); calBody.Add(hint, 0, 3);
		var calCard = DK.Card(calBody, 14);

		// ── 고른 날 (오른쪽) ──
		var selLabel = new Label { FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		var daySum = new Label { FontSize = 13, Margin = new Thickness(0, 6, 0, 10) };
		var addBtn = DK.PrimaryButton("＋ 이 날짜에 추가", () => _ = EntryPage.OpenAsync(new EntryEditorVM(null, selectedDate, DefaultOwner())));
		addBtn.Margin = new Thickness(0, 0, 0, 12);
		var list = new VerticalStackLayout();
		var side = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		side.Add(DK.Stack(0, selLabel, daySum, addBtn), 0, 0);
		side.Add(new ScrollView { Content = list }, 0, 1);
		var sideCard = DK.Card(side);

		loadSelected = () =>
		{
			foreach (var c in cells) { c.IsSelected = c.Date == selectedDate.Date; c.Paint(); }
			var h = KoreanHolidays.Name(selectedDate);
			selLabel.Text = selectedDate.ToString("M월 d일 dddd") + (h != null ? $" · {h}" : "");

			var entries = Store.Query(selectedDate, selectedDate, AppState.Owner).OrderBy(e => e.CreatedAt).ToList();
			var inc = entries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
			var exp = entries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
			var fs = new FormattedString();
			fs.Spans.Add(new Span { Text = "수입 ", TextColor = DK.Sub });
			fs.Spans.Add(new Span { Text = $"{inc:N0}원", TextColor = DK.Income, FontAttributes = FontAttributes.Bold });
			fs.Spans.Add(new Span { Text = "      지출 ", TextColor = DK.Sub });
			fs.Spans.Add(new Span { Text = $"{exp:N0}원", TextColor = DK.Expense, FontAttributes = FontAttributes.Bold });
			daySum.FormattedText = fs;

			var ups = selectedDate >= DateTime.Today.AddDays(-60)
				? Store.GetUpcoming(selectedDate, AppState.Owner).Where(u => u.Date == selectedDate.Date).ToList()
				: new List<UpcomingItem>();

			list.Children.Clear();
			if (entries.Count == 0)
				list.Add(new Label { Text = "이 날은 기록이 없어요.", FontSize = 13, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 20) });
			foreach (var e in entries) list.Add(EntryRowView(e));
			if (ups.Count > 0)
			{
				list.Add(new Label { Text = "⏰ 이 날 예정", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(4, 10, 0, 4) });
				foreach (var u in ups) list.Add(UpcomingView(u));
			}
		};

		// ── 새로 그리기 (PC CalendarViewModel.Refresh) ──
		var (ownerSeg, ownerDraw) = HistoryDesk.OwnerSeg();
		refresh = () =>
		{
			ownerDraw(AppState.Owner);
			monthLabel.Text = month.ToString("yyyy년 M월") + " ▾";
			var first = month;
			var start = first.AddDays(-(int)first.DayOfWeek);
			var end = start.AddDays(41);
			var owner = AppState.Owner;
			var entries = Store.Query(start, end, owner).ToList();
			var byDay = entries.GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
			var upcoming = Store.GetUpcoming(end, owner).Where(u => u.Date >= start).GroupBy(u => u.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
			var maxExp = byDay.Where(kv => kv.Key.Month == first.Month).Select(kv => kv.Value.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount)).DefaultIfEmpty(0).Max();

			for (int i = 0; i < 42; i++)
			{
				var d = start.AddDays(i);
				var c = cells[i];
				var de = byDay.GetValueOrDefault(d) ?? new();
				var up = upcoming.GetValueOrDefault(d) ?? new();
				c.Date = d;
				c.InMonth = d.Month == first.Month;
				c.IsToday = d == DateTime.Today;
				c.IsSelected = d == selectedDate.Date;
				var hol = KoreanHolidays.Name(d);
				c.Day.Text = d.Day.ToString();
				c.Day.TextColor = d.DayOfWeek == DayOfWeek.Sunday || hol != null ? Sun : d.DayOfWeek == DayOfWeek.Saturday ? Sat : DK.Text;
				c.Day.FontAttributes = c.IsToday ? FontAttributes.Bold : FontAttributes.None;
				c.Holiday.Text = hol ?? "";
				var inc = de.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
				var exp = de.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
				c.Heat = MonthInsights.HeatLevel(exp, maxExp);
				var planned = up.Where(u => u.Type == EntryTypes.Expense).Sum(u => u.Amount);
				var plannedNames = string.Join(", ", up.Select(u => u.Name));
				c.Planned.Text = planned == 0 ? (plannedNames.Length > 0 ? "● 예정" : "") : $"● {planned:N0}";
				c.Income.Text = inc == 0 ? "" : $"+{inc:N0}";
				c.Expense.Text = exp == 0 ? "" : $"-{exp:N0}";
				c.Planned.IsVisible = c.Planned.Text != ""; c.Income.IsVisible = c.Income.Text != ""; c.Expense.IsVisible = c.Expense.Text != "";
				ToolTipProperties.SetText(c.Box, plannedNames.Length == 0 ? null! : "예정: " + plannedNames);
				c.Paint();
			}

			var mEnd = first.AddMonths(1).AddDays(-1);
			var inMonth = entries.Where(e => e.Date >= first && e.Date <= mEnd).ToList();
			var mi = inMonth.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
			var me = inMonth.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
			var fs = new FormattedString();
			fs.Spans.Add(new Span { Text = "수입 ", TextColor = DK.Sub });
			fs.Spans.Add(new Span { Text = $"{mi:N0}", TextColor = DK.Income, FontAttributes = FontAttributes.Bold });
			fs.Spans.Add(new Span { Text = "      지출 ", TextColor = DK.Sub });
			fs.Spans.Add(new Span { Text = $"{me:N0}", TextColor = DK.Expense, FontAttributes = FontAttributes.Bold });
			fs.Spans.Add(new Span { Text = "      합계 ", TextColor = DK.Sub });
			fs.Spans.Add(new Span { Text = $"{mi - me:N0}", TextColor = DK.Text, FontAttributes = FontAttributes.Bold });
			var noSpend = MonthInsights.NoSpendDays(Store, first, owner);
			if (noSpend > 0) fs.Spans.Add(new Span { Text = $"      무지출 {noSpend}일", TextColor = DK.Income, FontAttributes = FontAttributes.Bold });
			monthSum.FormattedText = fs;

			loadSelected();
		};

		var main = new Grid { ColumnDefinitions = { new(GridLength.Star), new(16), new(390) } };
		main.Add(calCard, 0); main.Add(sideCard, 2);
		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		var ownerRow = new Grid { Margin = new Thickness(0, -6, 0, 6), Children = { ownerSeg } };
		root.Add(ownerRow, 0, 0);
		root.Add(main, 0, 1);

		return new DK.DPage("달력", () => refresh()) { Content = root };
	}

	/// <summary>PC Root.DefaultOwner: 보는 사람이 '전체'면 이 기기 주인</summary>
	private static string DefaultOwner() => AppState.Owner == Owners.All ? AppState.Me : AppState.Owner;

	/// <summary>PC EntryRowTemplate (RowButton): 사람 뱃지 · 내용+분류 / 날짜+결제수단 · 금액</summary>
	private static View EntryRowView(LedgerEntry e)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = DK.OwnerBadge(e.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var t1 = new FormattedString();
		t1.Spans.Add(new Span { Text = HistoryDesk.Desc(e), FontAttributes = FontAttributes.Bold, TextColor = DK.Text, FontSize = 13 });
		t1.Spans.Add(new Span { Text = "  " + e.Category, TextColor = DK.Sub, FontSize = 11 });
		var t2 = new FormattedString();
		t2.Spans.Add(new Span { Text = e.Date.ToString("MM.dd (ddd)") + "  " + Store.EntryMethodLabel(e), TextColor = DK.Sub, FontSize = 11 });
		var texts = DK.Stack(0,
			new Label { FormattedText = t1, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 },
			new Label { FormattedText = t2, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 });
		if (DeskListKit.MemoLine(e.Memo) is { } memo) texts.Add(memo);   // 메모 둘째 줄
		g.Add(texts, 1);
		var amt = DK.T(HistoryDesk.AmountText(e), 14, true, HistoryDesk.TypeColor(e.Type));
		amt.Margin = new Thickness(10, 0, 0, 0);
		g.Add(amt, 2);
		var b = new Border { BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(8, 8), Content = g };
		Desktop.Tap(b, () => _ = EntryPage.OpenAsync(new EntryEditorVM(e, null, e.Owner)), DK.Hover);
		return b;
	}

	/// <summary>PC UpcomingTemplate: D-day·날짜 / 뱃지+이름 · 사람·출처·방법 / 금액 / 기록·건너뛰기</summary>
	private static View UpcomingView(UpcomingItem u)
	{
		var g = new Grid { ColumnDefinitions = { new(62), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
		g.Add(DK.Stack(0, DK.T(u.DDay, 12, true, DK.Primary), DK.T(u.DateText, 10, false, DK.Sub)), 0);

		var badge = new Border
		{
			BackgroundColor = DK.RowLine, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(6, 1),
			Margin = new Thickness(0, 0, 6, 0), VerticalOptions = LayoutOptions.Center, Content = DK.T(u.Badge, 10, false, DK.Sub),
		};
		var name = DK.T(u.Name, 13, true);
		name.LineBreakMode = LineBreakMode.TailTruncation;
		ToolTipProperties.SetText(name, "자세히 보기");
		Desktop.Tap(name, () => OpenUpcoming(u), null);
		var sub = DK.T(string.Join(" · ", new[] { u.Owner, u.Source, u.Method }), 11, false, DK.Sub);
		sub.LineBreakMode = LineBreakMode.TailTruncation; sub.Margin = new Thickness(0, 2, 0, 0);
		var mid = DK.Stack(0, DK.Row(0, badge, name), sub);
		mid.Margin = new Thickness(4, 0, 0, 0);
		g.Add(mid, 1);

		var amt = DK.T(u.AmountText, 13, true, HistoryDesk.TypeColor(u.Type));
		amt.Margin = new Thickness(8, 0);
		g.Add(amt, 2);

		var acts = new HorizontalStackLayout { WidthRequest = 122, VerticalOptions = LayoutOptions.Center, IsVisible = u.CanRecord };
		var rec = HistoryDesk.SmallButton(u.RecordText, () => _ = UpcomingActions.RecordAsync(u));
		ToolTipProperties.SetText(rec, "가계부에 기록 (잘못 누르면 위의 되돌리기)");
		acts.Add(rec);
		if (u.CanSkip)
		{
			var skip = HistoryDesk.SmallButton("건너뛰기", () => UpcomingActions.Skip(u), DK.Sub, Color.FromArgb("#F1F3F6"));
			skip.Margin = new Thickness(4, 0, 0, 0);
			ToolTipProperties.SetText(skip, "이번 회차는 기록하지 않음");
			acts.Add(skip);
		}
		g.Add(acts, 3);

		return new Border
		{
			BackgroundColor = u.IsOverdue ? Color.FromArgb("#FFF4E5") : Colors.Transparent, StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Margin = new Thickness(0, 0, 0, 2), Content = g,
		};
	}

	/// <summary>PC Root.OpenUpcoming: 고정 → 편집, 카드 → 카드 탭, 대출·만기 → 자산 탭</summary>
	private static void OpenUpcoming(UpcomingItem u)
	{
		if (u.Recurring != null) _ = HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(u.Recurring));
		else if (u.Card != null) Desktop.GoTo("cards");
		else if (u.Loan != null || u.IsMaturity) Desktop.GoTo("assets");
	}
}
