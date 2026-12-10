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

	// ── 분류 필터: '한눈에'에서 분류 막대를 누르면 그 달·그 분류 지출만 ──
	[ObservableProperty] private string _categoryFilter = "";
	public bool HasCategoryFilter => CategoryFilter != "";
	// 통계에서 여러 달 기간으로 들어오면 그 기간 (분류 칩을 끄면 같이 풀림)
	private (DateTime From, DateTime To)? _range;
	public string CategoryFilterText => $"분류: {CategoryFilter}" + (_range is { } r ? $" · {r.From:yy.M.d}~{r.To:yy.M.d}" : "") + "  ✕";
	partial void OnCategoryFilterChanged(string value) { OnPropertyChanged(nameof(HasCategoryFilter)); OnPropertyChanged(nameof(CategoryFilterText)); Refresh(); }
	[RelayCommand] private void ClearCategory() { _range = null; CategoryFilter = ""; }
	private static (DateTime Month, string Category, (DateTime, DateTime)? Range)? _pending;
	/// <summary>내역 탭을 이 달(·분류)로 열기. 탭이 보일 때 적용</summary>
	public static Task OpenFiltered(DateTime month, string category)
	{
		_pending = (month, category, null);
		return Shell.Current.GoToAsync("//history");
	}
	/// <summary>내역 탭을 기간·분류로 열기 (통계에서)</summary>
	public static Task OpenFiltered(DateTime from, DateTime to, string category)
	{
		_pending = (from, category, (from, to));
		return Shell.Current.GoToAsync("//history");
	}
	/// <summary>보일 때 호출: 다른 화면에서 맡긴 필터 적용</summary>
	public void ApplyPending()
	{
		if (_pending is not { } p) return;
		_pending = null;
		Search = "";
		_range = p.Range;
		Month = new DateTime(p.Month.Year, p.Month.Month, 1);
		TypeFilter = p.Category == "" ? "전체" : EntryTypes.Expense;
		CategoryFilter = p.Category;
	}
	[RelayCommand] private void PrevMonth() { _range = null; Month = Month.AddMonths(-1); OnPropertyChanged(nameof(CategoryFilterText)); }
	[RelayCommand] private void NextMonth() { _range = null; Month = Month.AddMonths(1); OnPropertyChanged(nameof(CategoryFilterText)); }
	// 종류 칩: 한 번 누르면 그 종류만, 다시 누르면 전체
	[RelayCommand] private void SetType(string t) => TypeFilter = TypeFilter == t ? "전체" : t;
	[RelayCommand] private Task Add() => EntryPage.OpenAsync(new EntryEditorVM(null, Month.Month == DateTime.Today.Month && Month.Year == DateTime.Today.Year ? DateTime.Today : Month, Owner));
	[RelayCommand] private Task Edit(EntryItem? i) => i == null ? Task.CompletedTask : EntryPage.OpenAsync(new EntryEditorVM(i.Entry, null, i.Entry.Owner));

	// ── 선택 모드: 체크해서 여러 개 지우기 ──
	private List<HistoryItem> _items = new();
	[ObservableProperty] private bool _selectMode;
	[ObservableProperty] private int _checkedCount;
	public bool HasChecked => CheckedCount > 0;
	public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
	public bool AllChecked => _items.Count > 0 && CheckedCount == _items.Count;
	public string AllText => AllChecked ? "전체 해제" : "전체 선택";
	public bool ShowAdd => !SelectMode;
	partial void OnCheckedCountChanged(int value)
	{
		OnPropertyChanged(nameof(HasChecked)); OnPropertyChanged(nameof(DeleteCheckedText));
		OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllText));
	}
	partial void OnSelectModeChanged(bool value)
	{
		if (!value) foreach (var i in _items) i.IsChecked = false;
		UpdateChecked();
		OnPropertyChanged(nameof(ShowAdd));
	}
	private void UpdateChecked()
	{
		CheckedCount = _items.Count(i => i.IsChecked);
		OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllText));
	}
	/// <summary>"선택" ↔ "취소"</summary>
	[RelayCommand] private void ToggleSelect() => SelectMode = !SelectMode;
	/// <summary>줄 누르기: 선택 모드면 체크, 아니면 수정</summary>
	[RelayCommand] private Task Tap(EntryItem? i)
	{
		if (!SelectMode) return Edit(i);
		if (i is HistoryItem h) { h.IsChecked = !h.IsChecked; UpdateChecked(); }
		return Task.CompletedTask;
	}
	/// <summary>지금 보이는(필터된) 내역 모두 체크/해제</summary>
	[RelayCommand] private void ToggleAll()
	{
		var on = !AllChecked;
		foreach (var i in _items) i.IsChecked = on;
		UpdateChecked();
	}
	[RelayCommand] private async Task DeleteChecked()
	{
		var list = _items.Where(i => i.IsChecked).ToList();
		if (list.Count == 0) return;
		if (!await Shell.Current.DisplayAlert("삭제", $"{list.Count}개를 삭제할까요?\n(지운 뒤에도 되돌리기로 살릴 수 있어요)", "지우기", "취소")) return;
		// 한 개 삭제(EntryEditorVM.Delete)와 같은 방법으로 지우고 한 번만 저장
		foreach (var i in list) EntryWriter.Delete(Store, i.Entry);
		foreach (var i in list) i.IsChecked = false;
		AppState.Save($"삭제: {list.Count}개");
		UpdateChecked();
	}

	public override void Refresh()
	{
		TypeChips = EntryTypes.List.Select(t => new Chip(t, t == TypeFilter)).ToList();
		var q = Search.Trim();
		// 검색어가 있으면 전체 기간에서 찾음
		var (from, to) = q == "" ? (_range ?? (Month, Month.AddMonths(1).AddDays(-1))) : (new DateTime(2000, 1, 1), new DateTime(2100, 1, 1));
		var list = Store.Query(from, to, Owner)
			.Where(e => TypeFilter == "전체" || e.Type == TypeFilter)
			.Where(e => CategoryFilter == "" || e.Category == CategoryFilter)
			.Where(e => q == "" || e.Description.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(q) || e.Memo.Contains(q, StringComparison.OrdinalIgnoreCase)
						|| Store.EntryMethodLabel(e).Contains(q, StringComparison.OrdinalIgnoreCase) || e.Amount.ToString().Contains(q.Replace(",", "")))
			.ToList();
		var exp = list.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		var inc = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		Summary = $"{list.Count}건 · 수입 {inc:N0} · 지출 {exp:N0}";
		// 다시 그려도 아직 보이는 내역의 체크는 유지
		var keep = _items.Where(i => i.IsChecked).Select(i => i.Entry).ToHashSet();
		Groups = list.GroupBy(e => e.Date.Date).OrderByDescending(g => g.Key)
			.Select(g => new DayGroup(g.Key, g.OrderByDescending(e => e.CreatedAt).Select(e => new HistoryItem(e) { IsChecked = keep.Contains(e) }))).ToList();
		_items = Groups.SelectMany(g => g).OfType<HistoryItem>().ToList();
		UpdateChecked();
		OnPropertyChanged(nameof(IsEmpty));
	}
}

/// <summary>내역 탭 한 줄 + 체크 (체크는 화면에만, 저장 안 됨)</summary>
public class HistoryItem : EntryItem, System.ComponentModel.INotifyPropertyChanged
{
	public HistoryItem(LedgerEntry e) : base(e) { }
	public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
	private bool _isChecked;
	public bool IsChecked
	{
		get => _isChecked;
		set
		{
			if (_isChecked == value) return;
			_isChecked = value;
			PropertyChanged?.Invoke(this, new(nameof(IsChecked)));
			PropertyChanged?.Invoke(this, new(nameof(CheckBg)));
		}
	}
	public Color CheckBg => IsChecked ? Color.FromArgb("#EEF2FD") : Colors.White;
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
	public int Heat { get; init; }
	public int Day => Date.Day;
	public string ExpenseText => Expense > 0 ? Short(Expense) : "";
	public string IncomeText => Income > 0 ? "+" + Short(Income) : "";
	private static string Short(decimal v) => v >= 10000 ? $"{v / 10000m:0.#}만" : $"{v:N0}";
	public Color DayColor => Color.FromArgb(!InMonth ? "#C5CAD3" : Date.DayOfWeek == DayOfWeek.Sunday || Holiday != "" ? "#E5484D" : Date.DayOfWeek == DayOfWeek.Saturday ? "#3D63DD" : "#1F2A44");
	// 지출이 많은 날일수록 붉게 (이 달 가장 많이 쓴 날 기준, 고른 날은 파랑)
	public Color Bg => IsSelected ? Color.FromArgb("#E7EFFE") : InMonth ? Color.FromArgb(MonthInsights.HeatColors[Heat]) : Colors.Transparent;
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

	public string MonthLabel => Month.ToString("yyyy년 M월") + " ▾";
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
	/// <summary>제목 누르면 연도 → 월 → 일 고르기</summary>
	[RelayCommand] private async Task Jump() { if (await DateJumpPicker.PickAsync(Selected) is { } d) { Month = new(d.Year, d.Month, 1); Selected = d; } }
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
		var maxExp = byDay.Where(kv => kv.Key.Month == Month.Month).Select(kv => kv.Value.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount)).DefaultIfEmpty(0).Max();
		// 다음 달 날짜만 있는 마지막 줄은 빼고 필요한 주만 (보통 5줄)
		var weeks = ((int)first.DayOfWeek + DateTime.DaysInMonth(first.Year, first.Month) + 6) / 7;
		Cells = Enumerable.Range(0, weeks * 7).Select(i =>
		{
			var d = start.AddDays(i);
			byDay.TryGetValue(d, out var l);
			return new DayCell
			{
				Date = d, InMonth = d.Month == Month.Month, IsToday = d == DateTime.Today, IsSelected = d == Selected.Date,
				Expense = l?.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) ?? 0,
				Income = l?.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount) ?? 0,
				Holiday = KoreanHolidays.Name(d) ?? "",
				Heat = MonthInsights.HeatLevel(l?.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) ?? 0, maxExp)
			};
		}).ToList();
		var monthEntries = entries.Where(e => e.Date.Month == Month.Month && e.Date.Year == Month.Year).ToList();
		MonthSummary = $"수입 {monthEntries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount):N0} · 지출 {monthEntries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount):N0}";
		var noSpend = MonthInsights.NoSpendDays(Store, Month, Owner);
		if (noSpend > 0) MonthSummary += $" · 무지출 {noSpend}일";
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
	[RelayCommand] private Task AddRecurring() => HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(null));
	/// <summary>고정 목록 길게 눌러 끌어서 순서 바꾸기 (수입·지출 묶음은 유지)</summary>
	[RelayCommand] private void MoveRecurring(HomeManager.Mobile.Pages.ReorderPair p) { if (p.Dragged is RecurringLine a && p.Target is RecurringLine b) HomeManager.Mobile.Pages.ReorderUI.MoveAndSave(Data.Recurrings, a.R, b.R, "고정 항목"); }
	[RelayCommand] private Task OpenRecurring(RecurringLine? r) => r == null ? Task.CompletedTask : HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(r.R));

	public override void Refresh()
	{
		var up = Store.GetUpcoming(DateTime.Today.AddDays(60), Owner);
		Items = up.Select(u => (UpItem)new UpCheckItem(u)).ToList();   // 체크 가능한 줄 (UpcomingSelect.cs)
		var monthEnd = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1).AddDays(-1);
		Summary = $"이번 달 남은 고정지출 {up.Where(u => u.Date <= monthEnd && (u.Type == EntryTypes.Expense && !u.IsCardBill || u.IsLoan)).Sum(u => u.Amount):N0}원 · " +
				  $"카드대금 {up.Where(u => u.Date <= monthEnd && u.IsCardBill).Sum(u => u.Amount):N0}원";
		Recurrings = Data.Recurrings.Where(r => r.IsActive && LedgerStore.OwnerMatch(r.Owner, Owner))
			.OrderBy(r => r.Type).Select(r => (RecurringLine)new RecurringCheckLine(r)).ToList();
	}
}

public class RecurringLine
{
	public RecurringItem R { get; }
	public RecurringLine(RecurringItem r) => R = r;
	public string Name => R.Name;
	public string Sub => string.Join(" · ", new[] { R.CycleText, R.Category, AppState.Store.MethodLabel(R.Method, R.CardId, R.AccountId), R.AutoRecord ? "날짜 되면 확인" : "" }.Where(s => !string.IsNullOrWhiteSpace(s)));
	public string AmountText => $"{R.Amount:N0}원";
	public Color OwnerColor => AppState.OwnerColor(R.Owner);
	public string Owner => R.Owner;
}
