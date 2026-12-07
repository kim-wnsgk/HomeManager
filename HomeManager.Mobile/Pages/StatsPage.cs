using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

/// <summary>통계: 기간별 수입·지출, 분류/결제수단/카드/사람/요일별, 월별 추이 (PC 통계와 같은 계산)</summary>
public partial class StatsVM : PageVM
{
	public static readonly string[] Periods = { "이번 달", "지난달", "최근 3개월", "올해", "작년" };
	[ObservableProperty] private string _period = "이번 달";
	[ObservableProperty] private List<Chip> _periodChips = new();
	[ObservableProperty] private string _rangeText = "";
	[ObservableProperty] private decimal _income;
	[ObservableProperty] private decimal _expense;
	[ObservableProperty] private string _avgText = "";
	[ObservableProperty] private List<Bar> _categoryBars = new();
	[ObservableProperty] private List<Bar> _incomeBars = new();
	[ObservableProperty] private List<Bar> _methodBars = new();
	[ObservableProperty] private List<Bar> _cardBars = new();
	[ObservableProperty] private List<Bar> _ownerBars = new();
	[ObservableProperty] private List<Bar> _weekdayBars = new();
	[ObservableProperty] private List<Bar> _monthBars = new();
	public string NetText => $"{(Income - Expense >= 0 ? "+" : "")}{Income - Expense:N0}원";
	partial void OnPeriodChanged(string value) => Refresh();
	[RelayCommand] private void SetPeriod(string p) => Period = p;
	private DateTime _from, _to;
	/// <summary>분류 막대를 누르면 그 기간·그 분류 지출만 내역 탭에서 (PC·맥 통계와 같음)</summary>
	[RelayCommand] private Task DrillCategory(Bar? b) => b == null ? Task.CompletedTask : HistoryVM.OpenFiltered(_from, _to, b.Name);

	public override void Refresh()
	{
		PeriodChips = Periods.Select(p => new Chip(p, p == Period)).ToList();
		var t = DateTime.Today; var m = new DateTime(t.Year, t.Month, 1);
		var (from, to) = Period switch
		{
			"지난달" => (m.AddMonths(-1), m.AddDays(-1)),
			"최근 3개월" => (m.AddMonths(-2), m.AddMonths(1).AddDays(-1)),
			"올해" => (new DateTime(t.Year, 1, 1), new DateTime(t.Year, 12, 31)),
			"작년" => (new DateTime(t.Year - 1, 1, 1), new DateTime(t.Year - 1, 12, 31)),
			_ => (m, m.AddMonths(1).AddDays(-1))
		};
		_from = from; _to = to;
		RangeText = $"{from:yyyy.M.d} ~ {to:yyyy.M.d}";
		if (RefreshExtras(to)) return;
		var list = Store.Query(from, to, Owner).ToList();
		var exp = list.Where(e => e.Type == EntryTypes.Expense).ToList();
		Income = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		Expense = exp.Sum(e => e.Amount);
		OnPropertyChanged(nameof(NetText));
		var days = Math.Max(1, ((to < t ? to : t) - from).Days + 1);
		AvgText = $"하루 평균 지출 {Expense / days:N0}원";

		CategoryBars = Bar.From(exp.GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), "#E2554F");
		IncomeBars = Bar.From(list.Where(e => e.Type == EntryTypes.Income).GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), "#1E9E6A");
		MethodBars = Bar.From(exp.GroupBy(e => string.IsNullOrEmpty(e.Method) ? "기타" : e.Method).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), "#4F6FA0");
		CardBars = Bar.From(exp.Where(e => !string.IsNullOrEmpty(e.CardId)).GroupBy(e => e.CardId)
			.Select(g => (Store.CardName(g.Key) is var n && n != "" ? n : "(삭제된 카드)", g.Sum(e => e.Amount), $"{g.Count()}건")), "#8E7CC3");
		OwnerBars = Bar.From(exp.GroupBy(e => e.Owner).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), "#F0A500");
		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		var wd = exp.GroupBy(e => (int)e.Date.DayOfWeek).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
		var wdMax = wd.Count == 0 ? 1 : wd.Values.Max();
		WeekdayBars = Enumerable.Range(0, 7).Select(i => new Bar(names[i] + "요일", wd.GetValueOrDefault(i), wdMax == 0 ? 0 : (double)(wd.GetValueOrDefault(i) / wdMax), "", Color.FromArgb("#3D63DD"))).ToList();

		// 최근 12개월 지출 추이
		var start = m.AddMonths(-11);
		var all = Store.Query(start, m.AddMonths(1).AddDays(-1), Owner).Where(e => e.Type == EntryTypes.Expense).ToList();
		var months = Enumerable.Range(0, 12).Select(i => start.AddMonths(i))
			.Select(x => (x, all.Where(e => e.Date.Year == x.Year && e.Date.Month == x.Month).Sum(e => e.Amount))).ToList();
		var mm = months.Count == 0 ? 1 : Math.Max(1, months.Max(x => x.Item2));
		MonthBars = months.Select(x => new Bar(x.x.ToString("yy.M"), x.Item2, (double)(x.Item2 / mm), "", Color.FromArgb(x.x == m ? "#3D63DD" : "#9DB7FF"))).ToList();
	}
}

public static class StatsPage
{
	private static View Bars(string path, string title, System.Windows.Input.ICommand? tap = null)
	{
		var v = new VerticalStackLayout { Spacing = 8 };
		v.SetBinding(BindableLayout.ItemsSourceProperty, path);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var g = new Grid { ColumnDefinitions = { new(new GridLength(86)), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
			var n = Bound(nameof(Bar.Name), 13); n.LineBreakMode = LineBreakMode.TailTruncation; n.VerticalOptions = LayoutOptions.Center;
			var bar = new Grid { HeightRequest = 10, VerticalOptions = LayoutOptions.Center };
			var c0 = new ColumnDefinition(); c0.SetBinding(ColumnDefinition.WidthProperty, nameof(Bar.Fill));
			var c1 = new ColumnDefinition(); c1.SetBinding(ColumnDefinition.WidthProperty, nameof(Bar.Rest));
			bar.ColumnDefinitions.Add(c0); bar.ColumnDefinitions.Add(c1);
			var box = new BoxView { CornerRadius = 5 }; box.SetBinding(BoxView.ColorProperty, nameof(Bar.Color));
			bar.Add(box);
			var a = Bound(nameof(Bar.AmountText), 12.5); a.VerticalOptions = LayoutOptions.Center;
			g.Add(n); g.Add(bar, 1); g.Add(a, 2);
			if (tap != null) { g.Padding = new Thickness(0, 4); var tg = new TapGestureRecognizer { Command = tap }; tg.SetBinding(TapGestureRecognizer.CommandParameterProperty, "."); g.GestureRecognizers.Add(tg); }
			return g;
		}));
		return Card(CardTitle(title), v).Visible($"{path}.Count");
	}

	private static View Spend(params View[] children)
	{
		var v = new VerticalStackLayout();
		foreach (var c in children) v.Children.Add(c);
		return v.Visible(nameof(StatsVM.IsSpend));
	}

	public static Page Create()
	{
		var vm = new StatsVM();
		var page = new VmPage("통계", vm, vm.RefreshAll);
		var totals = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) } };
		totals.Add(new VerticalStackLayout { Children = { Hint("수입"), Bound(nameof(StatsVM.Income), 16, true, "Income", "{0:N0}") } });
		totals.Add(new VerticalStackLayout { Children = { Hint("지출"), Bound(nameof(StatsVM.Expense), 16, true, "Expense", "{0:N0}") } }, 1);
		totals.Add(new VerticalStackLayout { Children = { Hint("남은 돈"), Bound(nameof(StatsVM.NetText), 16, true) } }, 2);
		// 지출 통계 / 관리비·공과금 / 연말정산 (공과금·연말정산은 코드로 그림)
		var extra = new ContentView();
		vm.ExtraChanged += () => extra.Content = vm.IsUtility ? StatsExtrasView.Utility(vm) : vm.IsTax ? StatsExtrasView.Tax(vm) : vm.IsReview ? StatsExtrasView.Review(vm) : null;
		page.Content = new ScrollView
		{
			Content = Stack(
				Pad(Chips(vm, nameof(StatsVM.SectionChips), nameof(StatsVM.SetSectionCommand)), 12, 6, 0),
				Pad(Chips(vm, nameof(StatsVM.OwnerChips), nameof(StatsVM.SetOwnerCommand)), 12, 0, 0).Visible(nameof(StatsVM.IsTax), invert: true),
				Pad(Chips(vm, nameof(StatsVM.PeriodChips), nameof(StatsVM.SetPeriodCommand)), 12, 0, 0).Visible(nameof(StatsVM.ShowPeriod)),
				extra,
				Spend(
				Card(BoundHint(nameof(StatsVM.RangeText)), totals, BoundHint(nameof(StatsVM.AvgText))),
				Bars(nameof(StatsVM.MonthBars), "최근 12개월 지출"),
				Bars(nameof(StatsVM.CategoryBars), "분류별 지출 (누르면 내역)", vm.DrillCategoryCommand),
				Bars(nameof(StatsVM.CardBars), "카드별 지출"),
				Bars(nameof(StatsVM.MethodBars), "결제수단별"),
				Bars(nameof(StatsVM.OwnerBars), "사람별 지출"),
				Bars(nameof(StatsVM.WeekdayBars), "요일별 지출"),
				Bars(nameof(StatsVM.IncomeBars), "수입 분류")))
		};
		return page;
	}
}
