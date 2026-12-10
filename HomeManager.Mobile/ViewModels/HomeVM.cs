using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.ViewModels;

/// <summary>다가오는 고정지출/카드대금/만기 한 줄</summary>
public class UpItem
{
	public UpcomingItem U { get; }
	public UpItem(UpcomingItem u) => U = u;
	public string Name => U.Name;
	public string DateText => U.Date.ToString("M.d (ddd)");
	public string DDay => U.DDay;
	public string AmountText => U.AmountText;
	public string Badge => U.Badge;
	public string Sub => string.Join(" · ", new[] { U.Owner, U.Method, U.Source }.Where(s => !string.IsNullOrWhiteSpace(s)));
	public bool CanRecord => U.CanRecord;
	public bool CanSkip => U.CanSkip;
	public string RecordText => U.RecordText;
	public Color DDayColor => Color.FromArgb(U.IsOverdue ? "#E5484D" : U.Date <= DateTime.Today.AddDays(3) ? "#F0A500" : "#6B7280");
	public Color OwnerColor => AppState.OwnerColor(U.Owner);
}

/// <summary>예정 항목 기록/건너뛰기 (PC의 RecordUpcoming/SkipUpcoming과 같은 규칙)</summary>
public static class UpcomingActions
{
	public static async Task RecordAsync(UpcomingItem u)
	{
		var store = AppState.Store;
		if (u.IsCardBill && u.Card != null)
		{
			// 결제일이 지났으면 결제일, 미리 내는 거면 오늘 날짜로
			var date = u.Date <= DateTime.Today ? u.Date : DateTime.Today;
			await EntryPage.OpenAsync(new EntryEditorVM(store.NewCardPayment(u.Card, date, u.Amount), null, u.Card.Owner, isCopy: true));
		}
		else if (u.IsLoan && u.Loan is { } loan)
		{
			// 예상 원금·이자로 바로 기록 (금액이 다르면 내역에서 고치면 됨)
			var (p, i) = store.LoanPaymentEstimate(loan, u.Date);
			var date = u.Date <= DateTime.Today ? u.Date : DateTime.Today;
			store.RecordLoanPayment(loan, date, p, i, loan.RepayAccountId, new DateTime(u.Date.Year, u.Date.Month, 1));
			Toast.Show($"✔ 납입 기록: {loan.Display} {p + i:N0}원", "되돌리기", () => store.Undo());
		}
		else if (u.Recurring is { } r)
		{
			if (u.Date <= DateTime.Today)
			{
				store.RecordOccurrence(r, u.Date);
				Toast.Show($"✔ 기록했어요: {r.Name}", "되돌리기", () => store.Undo());
				return;
			}
			// 아직 날짜가 안 된 회차: 날짜/금액을 보고 저장 (미리 낸 경우 오늘 날짜로 바꿔도 됨)
			var occ = u.Date;
			var vm = new EntryEditorVM(store.EntryFromRecurring(r, occ), null, r.Owner, isCopy: true)
			{
				TitleOverride = $"미리 기록: {r.Name} ({occ:M월 d일} 예정분)",
				BeforeSave = saved =>
				{
					if (saved.Date.Date != occ.Date && !r.SkippedDates.Contains(occ.Date)) r.SkippedDates.Add(occ.Date);
					store.Compact(r);
				}
			};
			await EntryPage.OpenAsync(vm);
		}
	}

	public static void Skip(UpcomingItem u)
	{
		if (u.Recurring == null) return;
		AppState.Store.SkipOccurrence(u.Recurring, u.Date);
		Toast.Show($"건너뛰었어요: {u.Name} {u.Date:M.d}", "되돌리기", () => AppState.Store.Undo());
	}
}

public partial class HomeVM : PageVM
{
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private decimal _income;
	[ObservableProperty] private decimal _expense;
	[ObservableProperty] private decimal _net;
	[ObservableProperty] private string _compareText = "";
	[ObservableProperty] private decimal _totalAssets;
	[ObservableProperty] private decimal _cardThisMonth;
	[ObservableProperty] private decimal _fixedRemaining;
	[ObservableProperty] private List<BudgetLine> _budgets = new();
	[ObservableProperty] private List<Bar> _categoryBars = new();
	[ObservableProperty] private List<UpItem> _upcoming = new();
	[ObservableProperty] private List<EntryItem> _recent = new();
	[ObservableProperty] private string _syncText = "";
	[ObservableProperty] private string _paceText = "";
	[ObservableProperty] private string _savingRateText = "";
	[ObservableProperty] private string _changeText = "";
	public bool HasPace => PaceText != "";
	public bool HasChange => ChangeText != "";

	public string MonthLabel => Month.ToString("yyyy년 M월");
	public bool IsThisMonth => Month.Year == DateTime.Today.Year && Month.Month == DateTime.Today.Month;
	public string NetText => $"{(Net >= 0 ? "+" : "")}{Net:N0}원";
	// 홈 요약: 큰 글씨는 지출 하나, 수입·남은 돈은 한 줄로
	public string IncomeLine => $"수입 {Income:N0}원 · 남은 돈 {NetText}";
	public Color NetColor => Color.FromArgb(Net >= 0 ? "#1E9E6A" : "#E2554F");
	public bool HasBudgets => Budgets.Count > 0;
	public bool HasCategory => CategoryBars.Count > 0;
	public bool HasUpcoming => Upcoming.Count > 0;

	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); OnPropertyChanged(nameof(IsThisMonth)); Refresh(); }
	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void ThisMonth() => Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);

	[RelayCommand] private Task Add() => EntryPage.OpenAsync(new EntryEditorVM(null, DateTime.Today, Owner));
	/// <summary>영수증 사진(찍기·앨범) → 칸 채운 내역 추가 화면</summary>
	public bool CanReadReceipt => HomeManager.Mobile.Services.ReceiptFlow.Available;
	[RelayCommand] private Task AddFromReceipt() => HomeManager.Mobile.Services.ReceiptFlow.StartAsync(Owner == Owners.All ? AppState.Me : Owner);
	[RelayCommand] private Task Edit(EntryItem? i) => i == null ? Task.CompletedTask : EntryPage.OpenAsync(new EntryEditorVM(i.Entry, null, i.Entry.Owner));
	[RelayCommand] private Task Record(UpItem? u) => u == null ? Task.CompletedTask : UpcomingActions.RecordAsync(u.U);
	[RelayCommand] private void Skip(UpItem? u) { if (u != null) UpcomingActions.Skip(u.U); }
	// 홈 바로가기 (더보기 타일과 같은 화면)
	[RelayCommand] private Task Go(string key) => HomeManager.Mobile.Services.Nav.Push(MoreVM.PageFor(key));
	[RelayCommand] private Task AllUpcoming() => HomeManager.Mobile.Services.Nav.Push(new UpcomingPage());
	[RelayCommand] private Task Sync() => AppState.SyncAsync(quiet: false);
	/// <summary>분류 막대를 누르면 그 달·그 분류 지출만 내역 탭에서 (PC 통계와 같음)</summary>
	[RelayCommand] private Task DrillCategory(Bar? b) => b == null ? Task.CompletedTask : HistoryVM.OpenFiltered(Month, b.Name);
	[RelayCommand] private Task AllHistory() => HistoryVM.OpenFiltered(Month, "");
	[ObservableProperty] private bool _isSyncing;
	/// <summary>화면을 아래로 당기면 동기화</summary>
	[RelayCommand]
	private async Task PullSync()
	{
		try { await AppState.SyncAsync(quiet: false); }
		finally { IsSyncing = false; }
	}

	public override void Refresh()
	{
		var from = Month; var to = Month.AddMonths(1).AddDays(-1);
		var entries = Store.Query(from, to, Owner).ToList();
		Income = entries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
		Expense = entries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		Net = Income - Expense;
		OnPropertyChanged(nameof(NetText)); OnPropertyChanged(nameof(NetColor)); OnPropertyChanged(nameof(IncomeLine));
		SavingRateText = Income > 0 ? $"저축률 {Net / Income:P0}" : "";
		PaceText = MonthInsights.Pace(Store, Month, Owner);
		ChangeText = MonthInsights.TopCategoryChange(Store, Month, Owner);
		OnPropertyChanged(nameof(HasPace)); OnPropertyChanged(nameof(HasChange));

		// 지난달 같은 기간 비교 (PC와 같은 계산)
		var today = DateTime.Today;
		var dayCut = IsThisMonth ? today.Day : DateTime.DaysInMonth(Month.Year, Month.Month);
		var pFrom = Month.AddMonths(-1);
		var pTo = pFrom.AddDays(Math.Min(dayCut, DateTime.DaysInMonth(pFrom.Year, pFrom.Month)) - 1);
		var prev = Store.Query(pFrom, pTo, Owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
		var cur = IsThisMonth ? Store.Query(from, today, Owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) : Expense;
		var diff = cur - prev;
		CompareText = prev == 0 && cur == 0 ? "" :
			(diff == 0 ? "지난달 같은 기간과 똑같이 썼어요" : $"지난달 같은 기간보다 {Math.Abs(diff):N0}원 {(diff > 0 ? "더 썼어요 ▲" : "덜 썼어요 ▼")}");

		Budgets = Data.Budgets
			.Where(b => b.Amount > 0 && (Owner == Owners.All || b.Owner == Owner))
			.Select(b => new BudgetLine(b, Month, Store.Query(from, to, b.Owner)
				.Where(e => e.Type == EntryTypes.Expense && (b.Category == "전체" || e.Category == b.Category)).Sum(e => e.Amount)))
			.OrderBy(b => b.B.Category == "전체" ? 0 : 1).ThenByDescending(b => b.Ratio).ToList();
		OnPropertyChanged(nameof(HasBudgets));

		CategoryBars = Bar.From(entries.Where(e => e.Type == EntryTypes.Expense).GroupBy(e => e.Category)
			.Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), "#E2554F").Take(6).ToList();
		OnPropertyChanged(nameof(HasCategory));
		CardThisMonth = entries.Where(e => e.Type == EntryTypes.Expense && e.Method == PayMethods.Credit).Sum(e => e.Amount);

		// 총 자산 (계좌 + 계좌에 연결 안 된 주식)
		var accounts = Data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && LedgerStore.OwnerMatch(a.Owner, Owner)).ToList();
		var stocks = Data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, Owner) && Store.IsUnlinkedStock(s)).ToList();
		TotalAssets = accounts.Sum(a => Store.AccountBalance(a) + Store.StockValueOf(a))
					+ Math.Round(stocks.Sum(s => StockQuoteService.ValueKrw(s, Data.UsdKrw)), 0);

		var up = Store.GetUpcoming(today.AddDays(30), Owner);
		Upcoming = up.Take(5).Select(u => new UpItem(u)).ToList();
		OnPropertyChanged(nameof(HasUpcoming));
		var monthEnd = new DateTime(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
		FixedRemaining = up.Where(u => u.Date <= monthEnd && (u.Type == EntryTypes.Expense && !u.IsCardBill || u.IsLoan)).Sum(u => u.Amount);

		Recent = Store.Query(new DateTime(2000, 1, 1), new DateTime(2100, 1, 1), Owner)
			.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).Take(6).Select(e => new EntryItem(e)).ToList();

		var s = HomeManager.Core.Sync.SyncSettings.Load();
		SyncText = !s.IsConfigured ? "동기화 연결 안 됨" : AppState.Syncing ? "동기화 중..." : s.LastSync is { } t ? $"동기화 {t:M.d HH:mm}" : "동기화 전";
	}
}

public class BudgetLine
{
	public BudgetItem B { get; }
	public decimal Spent { get; }
	public DateTime Month { get; }
	public BudgetLine(BudgetItem b, DateTime month, decimal spent) { B = b; Month = month; Spent = spent; }
	public string DailyText => MonthInsights.DailyAllowance(Month, B.Amount, Spent);
	public bool HasDaily => DailyText != "";
	public string Label => (B.Owner == Owners.All ? "" : $"[{B.Owner}] ") + (B.Category == "전체" ? "월 전체 예산" : B.Category);
	public double Ratio => B.Amount == 0 ? 0 : (double)(Spent / B.Amount);
	public double Progress => Math.Min(1, Ratio);
	public string Text => $"{Spent:N0} / {B.Amount:N0}원";
	public string RemainText => B.Amount - Spent >= 0 ? $"{B.Amount - Spent:N0}원 남음" : $"{Spent - B.Amount:N0}원 초과";
	public Color Color => Color.FromArgb(Ratio >= 1 ? "#E2554F" : Ratio >= 0.8 ? "#F39C12" : "#1E9E6A");
}
