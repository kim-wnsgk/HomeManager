using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    public partial class DashboardViewModel : LedgerPageBase
    {
        public DashboardViewModel(LedgerViewModel root) : base(root) { }

        [ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [ObservableProperty] private decimal _income;
        [ObservableProperty] private decimal _expense;
        [ObservableProperty] private decimal _net;
        [ObservableProperty] private string  _compareText = "";
        [ObservableProperty] private decimal _totalAssets;
        [ObservableProperty] private decimal _assetsOnly;
        [ObservableProperty] private decimal _debt;
        [ObservableProperty] private string _paceText = "";
        [ObservableProperty] private string _changeText = "";
        [ObservableProperty] private string _savingRateText = "";
        [ObservableProperty] private string _assetSubText = "";
        [ObservableProperty] private decimal _cardThisMonth;
        [ObservableProperty] private decimal _checkThisMonth;
        [ObservableProperty] private decimal _cardPaidThisMonth;
        [ObservableProperty] private decimal _fixedRemaining;
        [ObservableProperty] private List<BudgetRow> _budgets = new();
        [ObservableProperty] private List<BarItem> _categoryBars = new();
        [ObservableProperty] private List<BarItem> _methodBars = new();
        [ObservableProperty] private List<UpcomingItem> _upcoming = new();
        [ObservableProperty] private List<EntryRow> _recent = new();
        [ObservableProperty] private List<BarItem> _assetBars = new();

        public string MonthLabel => Month.ToString("yyyy년 M월");
        public bool IsThisMonth => Month.Year == DateTime.Today.Year && Month.Month == DateTime.Today.Month;
        partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); OnPropertyChanged(nameof(IsThisMonth)); Refresh(); }

        [RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
        [RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
        [RelayCommand] private void ThisMonth() => Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [RelayCommand] private void Edit(EntryRow? row) { if (row != null) Dialogs.EditEntry(row.Entry, null, row.Owner); }
        [RelayCommand] private void GoTab(string tab) => Root.Tab = tab;
        /// <summary>분류 막대를 누르면 이 달·그 분류 지출만 내역 탭에서 (폰·맥과 같음)</summary>
        [RelayCommand] private void DrillCategory(BarItem? bar)
        {
            if (bar == null) return;
            var h = Root.History;
            h.ShowMonth(Month);
            h.TypeFilter = EntryTypes.Expense; h.CategoryFilter = bar.Label;
            Root.Tab = "History";
        }
        [RelayCommand] private void Record(UpcomingItem? u) => Root.RecordUpcoming(u);
        [RelayCommand] private void Skip(UpcomingItem? u) => Root.SkipUpcoming(u);
        [RelayCommand] private void OpenUpcoming(UpcomingItem? u) => Root.OpenUpcoming(u);

        public override void Refresh()
        {
            var from = Month; var to = Month.AddMonths(1).AddDays(-1);
            var entries = Store.Query(from, to, Owner).ToList();
            Income  = entries.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            Expense = entries.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            Net     = Income - Expense;
            SavingRateText = Income > 0 ? $"저축률 {Net / Income:P0}" : "";
            // 이번 달 지출 속도·가장 많이 늘어난 분류 (폰·맥과 같은 MonthInsights)
            PaceText = MonthInsights.Pace(Store, Month, Owner);
            ChangeText = MonthInsights.TopCategoryChange(Store, Month, Owner);

            // 지난달 같은 기간 비교
            var today = DateTime.Today;
            var dayCut = IsThisMonth ? today.Day : DateTime.DaysInMonth(Month.Year, Month.Month);
            var pFrom = Month.AddMonths(-1);
            var pTo = pFrom.AddDays(Math.Min(dayCut, DateTime.DaysInMonth(pFrom.Year, pFrom.Month)) - 1);
            var prev = Store.Query(pFrom, pTo, Owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            var cur = IsThisMonth ? Store.Query(from, today, Owner).Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount) : Expense;
            var diff = cur - prev;
            CompareText = prev == 0 && cur == 0 ? "" :
                (diff == 0 ? "지난달 같은 기간과 똑같이 썼어요" : $"지난달 같은 기간보다 {Math.Abs(diff):N0}원 {(diff > 0 ? "더 썼어요 ▲" : "덜 썼어요 ▼")}");

            // 예산
            Budgets = Data.Budgets
                .Where(b => b.Amount > 0 && (Owner == Owners.All || b.Owner == Owner))
                .Select(b =>
                {
                    var spent = Store.Query(from, to, b.Owner)
                                     .Where(e => e.Type == EntryTypes.Expense && (b.Category == "전체" || e.Category == b.Category))
                                     .Sum(e => e.Amount);
                    return new BudgetRow(b, spent, IsThisMonth ? DateTime.DaysInMonth(Month.Year, Month.Month) - DateTime.Today.Day + 1 : 0);
                })
                .OrderBy(b => b.Budget.Category == "전체" ? 0 : 1).ThenByDescending(b => b.Ratio).ToList();

            CategoryBars = BarItem.From(entries.Where(e => e.Type == EntryTypes.Expense)
                .GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Expense, "#E2554F").Take(8).ToList();
            MethodBars = BarItem.From(entries.Where(e => e.Type == EntryTypes.Expense)
                .GroupBy(e => PayMethods.IsCard(e.Method) && Store.FindCard(e.CardId) != null ? Store.CardName(e.CardId) : e.Method)
                .Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Expense, "#4F6FA0").Take(6).ToList();

            CardThisMonth = entries.Where(e => e.Type == EntryTypes.Expense && e.Method == PayMethods.Credit).Sum(e => e.Amount);
            CheckThisMonth = entries.Where(e => e.Type == EntryTypes.Expense && e.Method == PayMethods.Check).Sum(e => e.Amount);
            CardPaidThisMonth = entries.Where(e => e.Type == EntryTypes.CardPayment).Sum(e => e.Amount);

            // 자산
            var accounts = Data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && !LedgerStore.IsLoan(a) && LedgerStore.OwnerMatch(a.Owner, Owner)).ToList();
            // 계좌에 연결된 주식은 계좌 잔액에 포함, 연결 안 된 주식은 '주식'으로 따로
            var stocks = Data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, Owner) && Store.IsUnlinkedStock(s)).ToList();
            var stockValue = Math.Round(stocks.Sum(s => StockQuoteService.ValueKrw(s, Data.UsdKrw)), 0);
            decimal Bal(AccountInfo a) => Store.AccountBalance(a) + Store.StockValueOf(a);
            AssetsOnly = accounts.Sum(Bal) + stockValue;
            Debt = Data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && LedgerStore.IsLoan(a) && LedgerStore.OwnerMatch(a.Owner, Owner)).Sum(a => Store.LoanRemaining(a));
            TotalAssets = AssetsOnly - Debt;
            AssetSubText = Debt > 0 ? $"자산 {AssetsOnly:N0} · 대출 {Debt:N0}" : "자세히 보기 ›";
            AssetBars = BarItem.From(accounts.GroupBy(a => AccountKinds.GroupOf(a.Kind)).Select(g => (g.Key, g.Sum(Bal), $"{g.Count()}개"))
                                     .Concat(stocks.Count > 0 ? new[] { ("주식", stockValue, $"{stocks.Count}종목") } : Array.Empty<(string, decimal, string)>()),
                                     AssetsOnly, "#1E9E6A");

            // 예정
            var up = Store.GetUpcoming(today.AddDays(30), Owner);
            Upcoming = up.Take(8).ToList();
            var monthEnd = new DateTime(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
            FixedRemaining = up.Where(u => u.Date <= monthEnd && (u.Type == EntryTypes.Expense && !u.IsCardBill || u.IsLoan)).Sum(u => u.Amount);

            Recent = Store.Query(new DateTime(2000, 1, 1), new DateTime(2100, 1, 1), Owner)
                          .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).Take(8)
                          .Select(e => new EntryRow(e, Store)).ToList();
        }
    }

    public class BudgetRow
    {
        public BudgetItem Budget { get; }
        public decimal Spent { get; }
        public int DaysLeft { get; }
        public BudgetRow(BudgetItem b, decimal spent, int daysLeft = 0) { Budget = b; Spent = spent; DaysLeft = daysLeft; }
        /// <summary>이번 달: 남은 예산 ÷ 남은 날 (오늘 포함)</summary>
        public string  DailyText => DaysLeft > 0 && Budget.Amount > Spent ? $"남은 {DaysLeft}일 동안 하루 {(Budget.Amount - Spent) / DaysLeft:N0}원씩 쓸 수 있어요" : "";
        public string  Label => (Budget.Owner == Owners.All ? "" : $"[{Budget.Owner}] ") + (Budget.Category == "전체" ? "월 전체 예산" : Budget.Category);
        public double  Ratio => Budget.Amount == 0 ? 0 : (double)(Spent / Budget.Amount);
        public string  Text  => $"{Spent:N0} / {Budget.Amount:N0}원" + (DailyText == "" ? "" : $"  ·  {DailyText}");
        public string  RemainText => Budget.Amount - Spent >= 0 ? $"{Budget.Amount - Spent:N0}원 남음" : $"{Spent - Budget.Amount:N0}원 초과";
        public string  Color => Ratio >= 1 ? "#E2554F" : Ratio >= 0.8 ? "#F39C12" : "#1E9E6A";
        public string  Pct => $"{Ratio:P0}";
    }
}
