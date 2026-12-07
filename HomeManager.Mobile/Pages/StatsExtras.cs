using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

/// <summary>폰 통계 위쪽 전환: 지출 통계 / 관리비·공과금 / 연말정산 (PC·맥과 같은 공통 계산)</summary>
public partial class StatsVM
{
	public static readonly string[] Sections = { "지출 통계", "관리비·공과금", "연말정산", "올해 결산" };
	[ObservableProperty] private string _section = "지출 통계";
	[ObservableProperty] private List<Chip> _sectionChips = new();
	public bool IsSpend => Section == Sections[0];
	public bool IsUtility => Section == Sections[1];
	public bool IsTax => Section == Sections[2];
	public bool IsReview => Section == Sections[3];
	public bool ShowPeriod => IsSpend || IsUtility;
	[RelayCommand] private void SetSection(string s) => Section = s;
	partial void OnSectionChanged(string value)
	{
		OnPropertyChanged(nameof(IsSpend)); OnPropertyChanged(nameof(IsUtility)); OnPropertyChanged(nameof(IsTax));
		OnPropertyChanged(nameof(IsReview)); OnPropertyChanged(nameof(ShowPeriod));
		Refresh();
	}

	public int TaxYear { get; private set; } = DateTime.Today.Month <= 2 ? DateTime.Today.Year - 1 : DateTime.Today.Year;
	[ObservableProperty] private List<Chip> _taxYearChips = new();
	[RelayCommand] private void SetTaxYear(string y) { if (int.TryParse(y, out var v)) { TaxYear = v; Refresh(); } }

	public int ReviewYear { get; private set; } = DateTime.Today.Month <= 1 ? DateTime.Today.Year - 1 : DateTime.Today.Year;
	[ObservableProperty] private List<Chip> _reviewYearChips = new();
	[RelayCommand] private void SetReviewYear(string y) { if (int.TryParse(y, out var v)) { ReviewYear = v; Refresh(); } }
	public YearReview.Result? Review { get; private set; }

	public UtilityTrend.Report? Utility { get; private set; }
	public YearEndTax.Result? Tax { get; private set; }
	/// <summary>공과금·연말정산 화면 다시 그리기 (코드로 그림)</summary>
	public event Action? ExtraChanged;

	/// <summary>Refresh 앞부분에서 부름: 지출 통계가 아니면 계산하고 true</summary>
	private bool RefreshExtras(DateTime to)
	{
		SectionChips = Sections.Select(s => new Chip(s, s == Section)).ToList();
		if (IsSpend) { ExtraChanged?.Invoke(); return false; }
		if (IsUtility)
		{
			var m = new DateTime(to.Year, to.Month, 1);
			if (m > DateTime.Today) m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
			Utility = UtilityTrend.Compute(Store, m, Owner);
		}
		else if (IsReview)
		{
			var y0 = DateTime.Today.Year;
			ReviewYearChips = new[] { y0, y0 - 1, y0 - 2 }.Select(v => new Chip($"{v}년", v == ReviewYear, value: v.ToString())).ToList();
			Review = YearReview.Compute(Store, ReviewYear, Owner);
		}
		else
		{
			var y = DateTime.Today.Year;
			TaxYearChips = new[] { y, y - 1, y - 2 }.Select(v => new Chip($"{v}년", v == TaxYear, value: v.ToString())).ToList();
			Tax = YearEndTax.Compute(Store, TaxYear);
		}
		ExtraChanged?.Invoke();
		return true;
	}

	public void SaveSalary(string husband, string wife)
	{
		static decimal P(string? s) => decimal.TryParse(new string((s ?? "").Where(char.IsDigit).ToArray()), out var v) ? v : 0;
		YearEndTax.SetSalary(Store.Data, TaxYear, Owners.Husband, P(husband));
		YearEndTax.SetSalary(Store.Data, TaxYear, Owners.Wife, P(wife));
		Store.Save($"{TaxYear}년 총급여");
		HomeManager.Mobile.Services.Toast.Show("총급여를 저장했어요");
		Refresh();
	}
}

/// <summary>공과금·연말정산 화면 (코드로 그림)</summary>
public static class StatsExtrasView
{
	private static Color C(string hex) => Color.FromArgb(hex);

	private static View BarLine(string name, string amount, double ratio, Color color, string? sub = null, Action? tap = null)
	{
		var g = new Grid { ColumnDefinitions = { new(new GridLength(92)), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(0, 3) };
		var n = Text(name, 13); n.LineBreakMode = LineBreakMode.TailTruncation; n.VerticalOptions = LayoutOptions.Center;
		var bar = new Grid { HeightRequest = 10, VerticalOptions = LayoutOptions.Center,
			ColumnDefinitions = { new(new GridLength(Math.Max(0.001, ratio), GridUnitType.Star)), new(new GridLength(Math.Max(0.001, 1 - ratio), GridUnitType.Star)) } };
		bar.Add(new BoxView { CornerRadius = 5, Color = color });
		var a = Text(amount, 12.5); a.VerticalOptions = LayoutOptions.Center;
		g.Add(n); g.Add(bar, 1); g.Add(a, 2);
		View v = g;
		if (sub != null)
		{
			var s = Hint(sub); s.FontSize = 11.5; s.Margin = new Thickness(100, -2, 0, 2);
			v = new VerticalStackLayout { Children = { g, s } };
		}
		if (tap != null) v.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(tap) });
		return v;
	}

	private static Border Notice(IEnumerable<string> lines, string bg = "#FFF6DD")
	{
		var v = new VerticalStackLayout { Spacing = 4 };
		foreach (var l in lines) v.Add(new Label { Text = l, FontSize = 13, TextColor = Col("Text") });
		return new Border { Style = Sty("Card"), BackgroundColor = C(bg), Content = v };
	}

	public static View Utility(StatsVM vm)
	{
		var r = vm.Utility;
		var root = new VerticalStackLayout { Spacing = 0 };
		if (r == null) return root;
		root.Add(Card(
			Hint($"{r.Month:yyyy년 M월} 관리비·공과금"),
			Text(r.ThisText, 22, true, "Expense"),
			Hint(r.CompareText),
			Hint($"최근 12달 한 달 평균 {r.MonthlyAvg:N0}원"),
			Hint(r.YearText)));
		if (r.Alerts.Count > 0) root.Add(Notice(new[] { "많이 나온 항목" }.Concat(r.Alerts)));
		if (r.Empty)
		{
			root.Add(Card(Hint("관리비·공과금 내역이 없어요. 분류를 주거/관리비·공과금·통신비로 넣고, 내용에 전기·가스·수도처럼 적으면 항목별로 나눠 보여요.")));
			return root;
		}

		var months = new VerticalStackLayout { Spacing = 2 };
		foreach (var t in r.Totals)
			months.Add(BarLine(t.Month.ToString("yy.M"), t.Total == 0 ? "-" : $"{t.Total:N0}원", t.Ratio, C(t.Selected ? "#3D63DD" : "#9DB7FF")));
		root.Add(Card(CardTitle("최근 12달"), months));

		var rows = new VerticalStackLayout { Spacing = 6 };
		foreach (var row in r.Rows)
		{
			var x = row;
			var sub = $"지난달 {x.LastMonthText} · 3달 평균 {x.Avg3Text} · 작년 {x.LastYearText}";
			if (x.ChangeText != "") sub += $"\n{x.ChangeText}";
			rows.Add(BarLine(x.Label, x.ThisText, x.Ratio, C(x.ColorHex), sub, () =>
			{
				var list = UtilityTrend.EntriesOf(AppState.Store, x.Kind, r.Month, AppState.Owner);
				if (list.Count == 0) return;
				var cat = list.All(e => e.Category == list[0].Category) ? list[0].Category : "전체";
				_ = HistoryVM.OpenFiltered(r.Month, r.Month.AddMonths(1).AddDays(-1), cat);
			}));
		}
		root.Add(Card(CardTitle("항목별 (누르면 그 달 내역)"), rows,
			Hint("분류 주거/관리비·공과금·통신비 내역을 모아요. 내용에 전기·한전 / 가스·도시가스 / 수도 / 인터넷·휴대폰이 있으면 그 항목으로 나눠요.")));
		return root;
	}

	public static View Review(StatsVM vm)
	{
		var r = vm.Review;
		var root = new VerticalStackLayout { Spacing = 0 };
		if (r == null) return root;
		root.Add(Pad(Chips(vm, nameof(StatsVM.ReviewYearChips), nameof(StatsVM.SetReviewYearCommand)), 12, 0, 0));
		var hl = new VerticalStackLayout { Spacing = 6 };
		hl.Add(Text(r.Title, 18, true));
		foreach (var h in r.Highlights) hl.Add(Text("• " + h, 14));
		root.Add(new Border { Style = Sty("Card"), BackgroundColor = C("#EEF2FD"), Content = hl });
		if (r.Empty) return root;

		var tiles = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) }, RowSpacing = 10, ColumnSpacing = 10 };
		View Tile(string k, string v, string color, string sub)
		{
			var s2 = Hint(sub); s2.FontSize = 11.5;
			return new VerticalStackLayout { Spacing = 1, Children = { Hint(k), Text(v, 17, true, color), s2 } };
		}
		tiles.Add(Tile("지출", $"{r.Expense:N0}원", "Expense", r.ExpenseCompare), 0, 0);
		tiles.Add(Tile("수입", $"{r.Income:N0}원", "Income", r.IncomeCompare), 1, 0);
		tiles.Add(Tile("저축률", r.SavingRateText, "Brand", $"남은 돈 {r.Net:N0}원"), 0, 1);
		tiles.Add(Tile("무지출 날", r.NoSpendText, "Text", r.DailyText), 1, 1);
		root.Add(Card(tiles));

		var months = new VerticalStackLayout { Spacing = 2 };
		foreach (var m in r.Months.Where(m => !m.Future))
			months.Add(BarLine(m.Month.ToString("M월"), m.Expense == 0 ? "-" : $"{m.Expense:N0}원", m.Ratio, C(m.Max ? "#E5484D" : "#F3A5A3")));
		root.Add(Card(CardTitle("달별 지출"), months));

		View Items(string title, List<YearReview.Item> items, Action<YearReview.Item>? tap = null)
		{
			var v = new VerticalStackLayout { Spacing = 4 };
			foreach (var i in items)
			{
				var x = i;
				v.Add(BarLine(x.Name, x.AmountText, x.Ratio, C(x.Color), x.Sub, tap == null ? null : () => tap(x)));
			}
			return Card(CardTitle(title), v);
		}
		if (r.Categories.Count > 0) root.Add(Items("많이 쓴 분류 (누르면 내역)", r.Categories, i => _ = HistoryVM.OpenFiltered(r.From, r.To, i.Name)));
		if (r.Places.Count > 0) root.Add(Items("돈을 가장 많이 쓴 곳", r.Places));
		if (r.Frequent.Count > 0) root.Add(Items("가장 자주 간 곳", r.Frequent));
		if (r.People.Count > 0) root.Add(Items("누가 얼마나 썼나", r.People));
		if (r.Cards.Count > 0) root.Add(Items("카드별", r.Cards));

		var etc = new VerticalStackLayout { Spacing = 6 };
		var big = Text($"가장 큰 지출  {r.BiggestText}", 13.5);
		if (r.Biggest is { } be) big.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => _ = EntryPage.OpenAsync(new EntryEditorVM(be, null, be.Owner))) });
		etc.Add(big);
		etc.Add(Text($"순자산 (연초부터 있던 통장·대출)  {r.NetWorthText}", 13.5));
		etc.Add(Text($"함께한 일정 {r.Schedules}개 · 여행 {r.Trips}번", 13.5));
		root.Add(Card(CardTitle("그 밖에"), etc));
		return root;
	}

	public static View Tax(StatsVM vm)
	{
		var t = vm.Tax;
		var root = new VerticalStackLayout { Spacing = 0 };
		if (t == null) return root;
		var store = AppState.Store;

		root.Add(Pad(Chips(vm, nameof(StatsVM.TaxYearChips), nameof(StatsVM.SetTaxYearCommand)), 12, 0, 0));
		Entry SalaryBox(string owner)
		{
			var s = YearEndTax.FindSalary(store.Data, t.Year, owner);
			return new Entry { Keyboard = Keyboard.Numeric, Placeholder = "원천징수영수증 총급여", Text = s == null ? "" : $"{s.Amount:N0}", FontSize = 14 };
		}
		var hb = SalaryBox(Owners.Husband); var wb = SalaryBox(Owners.Wife);
		var save = new Button { Text = "총급여 저장", Style = Sty("Primary") };
		save.Clicked += (_, _) => vm.SaveSalary(hb.Text, wb.Text);
		root.Add(Card(CardTitle($"{t.Year}년 총급여"), Field("남편", hb), Field("아내", wb), save,
			Text($"예상 카드 소득공제 합계 {t.TotalDeduction:N0}원", 15, true, "Brand")));

		foreach (var p in t.People)
		{
			var lines = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, RowSpacing = 4 };
			void Line(int i, string k, string v, bool bold = false)
			{
				lines.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				var kl = Hint(k); var vl = Text(v, bold ? 15 : 13.5, bold, bold ? "Brand" : "Text"); vl.HorizontalOptions = LayoutOptions.End;
				lines.Add(kl, 0, i); lines.Add(vl, 1, i);
			}
			Line(0, "신용카드 (15%)", $"{p.Credit:N0}원");
			Line(1, "체크카드·간편결제 (30%)", $"{p.Check:N0}원");
			Line(2, "공제 안 되는 카드 사용", $"{p.Excluded:N0}원");
			Line(3, "이 속도면 12월까지", $"{p.ProjectedUsed:N0}원");
			Line(4, "예상 소득공제", p.DeductionText, true);
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(Text(p.Owner, 16, true)); var st = Hint(p.SalaryText); st.VerticalOptions = LayoutOptions.Center; head.Add(st, 1);
			var bar = new ProgressBar { Progress = p.ThresholdRatio, ProgressColor = C("#3D63DD"), Margin = new Thickness(0, 4, 0, 8) };
			var advice = new Border { BackgroundColor = C("#EEF2FD"), StrokeThickness = 0, Padding = new Thickness(10, 8), Margin = new Thickness(0, 8, 0, 0),
				StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }, Content = Text(p.Advice, 13) };
			root.Add(Card(head, Text(p.ThresholdText, 14, true), bar, lines, Hint(p.MedicalText), advice));
		}
		root.Add(Notice(new[] { "둘이 같이 보면" }.Concat(t.Tips.Select(x => "• " + x))
			.Append("가계부 내역으로 계산한 참고용이에요. 실제 공제액은 홈택스 연말정산 간소화 자료로 확인하세요."), "#FFFFFF"));
		return root;
	}
}
