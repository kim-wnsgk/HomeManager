using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Collections.ObjectModel;

namespace HomeManager.Mobile.ViewModels;

// ═══════════════════════ 내역 ═══════════════════════
public partial class HistoryVM : PageVM
{
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private string _search = "";
	[ObservableProperty] private string _typeFilter = "전체";
	[ObservableProperty] private List<DayGroup> _groups = new();
	[ObservableProperty] private string _summary = "";
	[ObservableProperty] private List<Chip> _typeChips = new();

	public string MonthLabel => Month.ToString("yyyy년 M월");
	public bool IsEmpty => Groups.Count == 0;

	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
	partial void OnSearchChanged(string value) => Refresh();
	partial void OnTypeFilterChanged(string value) => Refresh();
	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void SetType(string t) => TypeFilter = t;
	[RelayCommand] private Task Add() => EntryPage.OpenAsync(new EntryEditorVM(null, Month.Month == DateTime.Today.Month && Month.Year == DateTime.Today.Year ? DateTime.Today : Month, Owner));
	[RelayCommand] private Task Edit(EntryItem? i) => i == null ? Task.CompletedTask : EntryPage.OpenAsync(new EntryEditorVM(i.Entry, null, i.Entry.Owner));

	public override void Refresh()
	{
		TypeChips = new[] { "전체" }.Concat(EntryTypes.List).Select(t => new Chip(t, t == TypeFilter)).ToList();
		var q = Search.Trim();
		// 검색어가 있으면 전체 기간에서 찾음
		var (from, to) = q == "" ? (Month, Month.AddMonths(1).AddDays(-1)) : (new DateTime(2000, 1, 1), new DateTime(2100, 1, 1));
		var list = Store.Query(from, to, Owner)
			.Where(e => TypeFilter == "전체" || e.Type == TypeFilter)
			.Where(e => q == "" || e.Description.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(q) || e.Memo.Contains(q, StringComparison.OrdinalIgnoreCase)
						|| Store.EntryMethodLabel(e).Contains(q, StringComparison.OrdinalIgnoreCase) || e.Amount.ToString().Contains(q.Replace(",", "")))
			.ToList();
		var exp = list.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		var inc = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		Summary = $"{list.Count}건 · 수입 {inc:N0} · 지출 {exp:N0}";
		Groups = list.GroupBy(e => e.Date.Date).OrderByDescending(g => g.Key)
			.Select(g => new DayGroup(g.Key, g.OrderByDescending(e => e.CreatedAt).Select(e => new EntryItem(e)))).ToList();
		OnPropertyChanged(nameof(IsEmpty));
	}
}

// ═══════════════════════ 달력 ═══════════════════════
public class DayCell
{
	public DateTime Date { get; init; }
	public bool InMonth { get; init; }
	public bool IsToday { get; init; }
	public bool IsSelected { get; init; }
	public decimal Expense { get; init; }
	public decimal Income { get; init; }
	public string Holiday { get; init; } = "";
	public int Day => Date.Day;
	public string ExpenseText => Expense > 0 ? Short(Expense) : "";
	public string IncomeText => Income > 0 ? "+" + Short(Income) : "";
	private static string Short(decimal v) => v >= 10000 ? $"{v / 10000m:0.#}만" : $"{v:N0}";
	public Color DayColor => Color.FromArgb(!InMonth ? "#C5CAD3" : Date.DayOfWeek == DayOfWeek.Sunday || Holiday != "" ? "#E5484D" : Date.DayOfWeek == DayOfWeek.Saturday ? "#3D63DD" : "#1F2A44");
	public Color Bg => IsSelected ? Color.FromArgb("#E7EFFE") : Colors.Transparent;
	public Color TodayRing => IsToday ? Color.FromArgb("#3D63DD") : Colors.Transparent;
	public double Opacity => InMonth ? 1 : 0.45;
}

public partial class CalendarVM : PageVM
{
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private DateTime _selected = DateTime.Today;
	[ObservableProperty] private List<DayCell> _cells = new();
	[ObservableProperty] private List<EntryItem> _dayEntries = new();
	[ObservableProperty] private List<UpItem> _dayUpcoming = new();
	[ObservableProperty] private string _monthSummary = "";

	public string MonthLabel => Month.ToString("yyyy년 M월");
	public string SelectedLabel => Selected.ToString("M월 d일 dddd") + (KoreanHolidays.Name(Selected) is { } h ? $" · {h}" : "");
	public string DayTotal
	{
		get
		{
			var exp = DayEntries.Where(i => i.Entry.Type == EntryTypes.Expense).Sum(i => i.Entry.Amount);
			var inc = DayEntries.Where(i => i.Entry.Type == EntryTypes.Income).Sum(i => i.Entry.Amount);
			return string.Join("  ", new[] { inc > 0 ? $"수입 {inc:N0}" : "", exp > 0 ? $"지출 {exp:N0}" : "" }.Where(s => s != ""));
		}
	}
	public bool DayEmpty => DayEntries.Count == 0 && DayUpcoming.Count == 0;

	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
	partial void OnSelectedChanged(DateTime value)
	{
		OnPropertyChanged(nameof(SelectedLabel));
		if (value.Year != Month.Year || value.Month != Month.Month) Month = new(value.Year, value.Month, 1); else Refresh();
	}
	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void Today() => Selected = DateTime.Today;
	[RelayCommand] private void Pick(DayCell? c) { if (c != null) Selected = c.Date; }
	[RelayCommand] private Task Add() => EntryPage.OpenAsync(new EntryEditorVM(null, Selected, Owner));
	[RelayCommand] private Task Edit(EntryItem? i) => i == null ? Task.CompletedTask : EntryPage.OpenAsync(new EntryEditorVM(i.Entry, null, i.Entry.Owner));
	[RelayCommand] private Task Record(UpItem? u) => u == null ? Task.CompletedTask : UpcomingActions.RecordAsync(u.U);

	public override void Refresh()
	{
		var first = Month;
		var start = first.AddDays(-(int)first.DayOfWeek);
		var end = start.AddDays(41);
		var entries = Store.Query(start, end, Owner).ToList();
		var byDay = entries.GroupBy(e => e.Date.Date).ToDictionary(g => g.Key, g => g.ToList());
		Cells = Enumerable.Range(0, 42).Select(i =>
		{
			var d = start.AddDays(i);
			byDay.TryGetValue(d, out var l);
			return new DayCell
			{
				Date = d, InMonth = d.Month == Month.Month, IsToday = d == DateTime.Today, IsSelected = d == Selected.Date,
				Expense = l?.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) ?? 0,
				Income = l?.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount) ?? 0,
				Holiday = KoreanHolidays.Name(d) ?? ""
			};
		}).ToList();
		var monthEntries = entries.Where(e => e.Date.Month == Month.Month && e.Date.Year == Month.Year).ToList();
		MonthSummary = $"수입 {monthEntries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount):N0} · 지출 {monthEntries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount):N0}";
		DayEntries = byDay.TryGetValue(Selected.Date, out var dl) ? dl.OrderByDescending(e => e.CreatedAt).Select(e => new EntryItem(e)).ToList() : new();
		DayUpcoming = Selected.Date >= DateTime.Today
			? Store.GetUpcoming(Selected.Date, Owner).Where(u => u.Date.Date == Selected.Date).Select(u => new UpItem(u)).ToList()
			: new();
		OnPropertyChanged(nameof(DayTotal)); OnPropertyChanged(nameof(DayEmpty));
	}
}

// ═══════════════════════ 고정·예정 ═══════════════════════
public partial class UpcomingVM : PageVM
{
	[ObservableProperty] private List<UpItem> _items = new();
	[ObservableProperty] private List<RecurringLine> _recurrings = new();
	[ObservableProperty] private string _summary = "";

	[RelayCommand] private Task Record(UpItem? u) => u == null ? Task.CompletedTask : UpcomingActions.RecordAsync(u.U);
	[RelayCommand] private void Skip(UpItem? u) { if (u != null) UpcomingActions.Skip(u.U); }
	[RelayCommand] private Task AddRecurring() => Shell.Current.Navigation.PushAsync(RecurringEditPage.Create(null));
	[RelayCommand] private Task OpenRecurring(RecurringLine? r) => r == null ? Task.CompletedTask : Shell.Current.Navigation.PushAsync(RecurringEditPage.Create(r.R));

	public override void Refresh()
	{
		var up = Store.GetUpcoming(DateTime.Today.AddDays(60), Owner);
		Items = up.Select(u => new UpItem(u)).ToList();
		var monthEnd = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1).AddDays(-1);
		Summary = $"이번 달 남은 고정지출 {up.Where(u => u.Date <= monthEnd && (u.Type == EntryTypes.Expense && !u.IsCardBill || u.IsLoan)).Sum(u => u.Amount):N0}원 · " +
				  $"카드대금 {up.Where(u => u.Date <= monthEnd && u.IsCardBill).Sum(u => u.Amount):N0}원";
		Recurrings = Data.Recurrings.Where(r => r.IsActive && LedgerStore.OwnerMatch(r.Owner, Owner))
			.OrderBy(r => r.Type).ThenByDescending(r => r.Amount).Select(r => new RecurringLine(r)).ToList();
	}
}

public class RecurringLine
{
	public RecurringItem R { get; }
	public RecurringLine(RecurringItem r) => R = r;
	public string Name => R.Name;
	public string Sub => string.Join(" · ", new[] { R.CycleText, R.Category, AppState.Store.MethodLabel(R.Method, R.CardId, R.AccountId), R.AutoRecord ? "자동 기록" : "" }.Where(s => !string.IsNullOrWhiteSpace(s)));
	public string AmountText => $"{R.Amount:N0}원";
	public Color OwnerColor => AppState.OwnerColor(R.Owner);
	public string Owner => R.Owner;
}
