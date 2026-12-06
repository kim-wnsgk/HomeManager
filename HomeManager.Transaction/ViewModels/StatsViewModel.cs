using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    public partial class StatsViewModel : PeriodPageBase
    {
        public StatsViewModel(LedgerViewModel root) : base(root)
        { }


        [ObservableProperty] private decimal _income;
        [ObservableProperty] private decimal _expense;
        [ObservableProperty] private decimal _dailyAverage;
        [ObservableProperty] private decimal _savingRate;
        [ObservableProperty] private List<BarItem> _categoryBars = new();
        [ObservableProperty] private List<BarItem> _incomeBars = new();
        [ObservableProperty] private List<BarItem> _methodBars = new();
        [ObservableProperty] private List<BarItem> _cardBars = new();
        [ObservableProperty] private List<BarItem> _ownerBars = new();
        [ObservableProperty] private List<MonthBar> _trend = new();
        [ObservableProperty] private List<EntryRow> _topExpenses = new();
        [ObservableProperty] private List<BarItem> _weekdayBars = new();

        public string SavingRateText => Income > 0 ? $"{SavingRate:P0}" : "-";
        public decimal Net => Income - Expense;


        [RelayCommand] private void Edit(EntryRow? row) { if (row != null) Dialogs.EditEntry(row.Entry, null, row.Owner); }
        [RelayCommand] private void DrillCategory(BarItem? bar)
        {
            if (bar == null) return;
            var h = Root.History;
            h.CopyPeriodFrom(this);
            h.TypeFilter = EntryTypes.Expense; h.CategoryFilter = bar.Label;
            Root.Tab = "History";
        }

        public override void Refresh()
        {
            if (!IsSpend) { RefreshExtras(); return; }
            var list = Store.Query(From, To, Owner).ToList();
            var exp = list.Where(e => e.Type == EntryTypes.Expense).ToList();
            Income = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            Expense = exp.Sum(e => e.Amount);
            var lastDay = To > DateTime.Today ? DateTime.Today : To;
            var firstDay = exp.Count > 0 && Period == "전체" ? exp.Min(e => e.Date) : From;
            var days = Math.Max(1, (lastDay.Date - firstDay.Date).Days + 1);
            DailyAverage = Math.Round(Expense / days, 0);
            SavingRate = Income > 0 ? (Income - Expense) / Income : 0;
            OnPropertyChanged(nameof(SavingRateText)); OnPropertyChanged(nameof(Net));

            CategoryBars = BarItem.From(exp.GroupBy(e => e.Category).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Expense, "#E2554F");
            IncomeBars = BarItem.From(list.Where(e => e.Type == EntryTypes.Income).GroupBy(e => e.Category)
                                          .Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Income, "#1E9E6A");
            MethodBars = BarItem.From(exp.GroupBy(e => e.Method).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Expense);
            CardBars = BarItem.From(exp.Where(e => !string.IsNullOrEmpty(e.CardId))
                                       .GroupBy(e => e.CardId)
                                       .Select(g => (Store.CardName(g.Key) is var n && n != "" ? n : "(삭제된 카드)", g.Sum(e => e.Amount), $"{g.Count()}건")), null, "#8E7CC3");
            OwnerBars = BarItem.From(exp.GroupBy(e => e.Owner).Select(g => (g.Key, g.Sum(e => e.Amount), $"{g.Count()}건")), Expense, "#F0A500");

            var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
            var wd = exp.GroupBy(e => (int)e.Date.DayOfWeek).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
            var wmax = wd.Count == 0 ? 0 : wd.Values.Max();
            WeekdayBars = Enumerable.Range(0, 7).Select(i => new BarItem
            {
                Label = names[i], Amount = wd.GetValueOrDefault(i),
                Ratio = wmax == 0 ? 0 : (double)(wd.GetValueOrDefault(i) / wmax), Color = "#4F6FA0"
            }).ToList();

            // 최근 12개월 추이 (기간 끝 기준)
            var endMonth = new DateTime(Math.Min(To.Year, 2100), To.Month, 1);
            if (endMonth > DateTime.Today) endMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var months = Enumerable.Range(0, 12).Select(i => endMonth.AddMonths(i - 11)).ToList();
            var all = Store.Query(months[0], endMonth.AddMonths(1).AddDays(-1), Owner).ToList();
            var bars = months.Select(m =>
            {
                var me = all.Where(e => e.Date.Year == m.Year && e.Date.Month == m.Month).ToList();
                return new MonthBar
                {
                    Month = m,
                    Income = me.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount),
                    Expense = me.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount)
                };
            }).ToList();
            var max = bars.Count == 0 ? 0 : bars.Max(b => Math.Max(b.Income, b.Expense));
            foreach (var b in bars)
            {
                b.IncomeRatio = max == 0 ? 0 : (double)(b.Income / max);
                b.ExpenseRatio = max == 0 ? 0 : (double)(b.Expense / max);
            }
            Trend = bars;

            TopExpenses = exp.OrderByDescending(e => e.Amount).Take(10).Select(e => new EntryRow(e, Store)).ToList();
        }
    }

    public class MonthBar
    {
        public DateTime Month { get; set; }
        public decimal Income { get; set; }
        public decimal Expense { get; set; }
        public double IncomeRatio { get; set; }
        public double ExpenseRatio { get; set; }
        public string Label => Month.Month == 1 ? Month.ToString("yy.M월") : Month.ToString("M월");
        public string Tip => $"{Month:yyyy년 M월}\n수입 {Income:N0}원\n지출 {Expense:N0}원\n차액 {Income - Expense:N0}원";
        public string ExpenseShort => Expense == 0 ? "" : Expense >= 10000 ? $"{Expense / 10000m:0}만" : $"{Expense:N0}";
    }
}
