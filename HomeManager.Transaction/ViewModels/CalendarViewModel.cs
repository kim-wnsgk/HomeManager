using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;
using System.Collections.ObjectModel;

namespace HomeManager.Transaction.ViewModels
{
    public partial class CalendarViewModel : LedgerPageBase
    {
        public CalendarViewModel(LedgerViewModel root) : base(root) { }

        public ObservableCollection<DayCell> Days { get; } = new();

        [ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
        [ObservableProperty] private List<EntryRow> _selectedEntries = new();
        [ObservableProperty] private List<UpcomingItem> _selectedUpcoming = new();
        [ObservableProperty] private decimal _monthIncome;
        [ObservableProperty] private decimal _monthExpense;
        [ObservableProperty] private decimal _dayIncome;
        [ObservableProperty] private decimal _dayExpense;
        [ObservableProperty] private string _noSpendText = "";

        public string MonthLabel => Month.ToString("yyyy년 M월");
        public string SelectedLabel => SelectedDate.ToString("M월 d일 dddd");
        public decimal MonthNet => MonthIncome - MonthExpense;

        partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
        partial void OnSelectedDateChanged(DateTime value)
        {
            OnPropertyChanged(nameof(SelectedLabel));
            // 날짜 고르기 창에서 다른 달을 고르면 그 달로 이동
            if (value.Year != Month.Year || value.Month != Month.Month) Month = new DateTime(value.Year, value.Month, 1);
            foreach (var d in Days) d.IsSelected = d.Date == value.Date;
            LoadSelected();
        }

        [RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
        [RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
        [RelayCommand] private void GoToday()
        {
            Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
            SelectedDate = DateTime.Today;
        }
        [RelayCommand] private void AddOnSelected() => Dialogs.EditEntry(null, SelectedDate, Root.DefaultOwner);
        [RelayCommand] private void Edit(EntryRow? row) { if (row != null) Dialogs.EditEntry(row.Entry, null, row.Owner); }
        [RelayCommand] private void Record(UpcomingItem? u) => Root.RecordUpcoming(u);

        [RelayCommand] private void Skip(UpcomingItem? u) => Root.SkipUpcoming(u);
        [RelayCommand] private void OpenUpcoming(UpcomingItem? u) => Root.OpenUpcoming(u);

        public void Select(DayCell cell)
        {
            if (!cell.IsCurrentMonth) { Month = new DateTime(cell.Date.Year, cell.Date.Month, 1); }
            SelectedDate = cell.Date;
        }

        public void AddOn(DayCell cell)
        {
            Select(cell);
            Dialogs.EditEntry(null, cell.Date, Root.DefaultOwner);
        }

        public override void Refresh()
        {
            var first = Month;
            var start = first.AddDays(-(int)first.DayOfWeek);
            var end = start.AddDays(41);
            var entries = Store.Query(start, end, Owner).ToList();
            var upcoming = Store.GetUpcoming(end, Owner).Where(u => u.Date >= start).ToList();
            var maxExp = entries.Where(e => e.Type == EntryTypes.Expense && e.Date.Month == first.Month && e.Date.Year == first.Year)
                .GroupBy(e => e.Date.Date).Select(g => g.Sum(e => e.Amount)).DefaultIfEmpty(0).Max();

            Days.Clear();
            for (int i = 0; i < 42; i++)
            {
                var d = start.AddDays(i);
                var de = entries.Where(e => e.Date.Date == d).ToList();
                var up = upcoming.Where(u => u.Date == d).ToList();
                Days.Add(new DayCell
                {
                    Date = d,
                    IsCurrentMonth = d.Month == first.Month,
                    IsToday = d == DateTime.Today,
                    IsSelected = d == SelectedDate.Date,
                    Income = de.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount),
                    Expense = de.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount),
                    Count = de.Count,
                    Heat = MonthInsights.HeatLevel(de.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount), maxExp),
                    Planned = up.Where(u => u.Type == EntryTypes.Expense).Sum(u => u.Amount),
                    PlannedNames = string.Join(", ", up.Select(u => u.Name)),
                });
            }
            var mEnd = first.AddMonths(1).AddDays(-1);
            MonthIncome = entries.Where(e => e.Date >= first && e.Date <= mEnd && e.Type == EntryTypes.Income).Sum(e => e.Amount);
            MonthExpense = entries.Where(e => e.Date >= first && e.Date <= mEnd && e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            var noSpend = MonthInsights.NoSpendDays(Store, Month, Owner);
            NoSpendText = noSpend > 0 ? $"무지출 {noSpend}일" : "";
            OnPropertyChanged(nameof(MonthNet));
            LoadSelected();
        }

        private void LoadSelected()
        {
            var list = Store.Query(SelectedDate, SelectedDate, Owner).OrderBy(e => e.CreatedAt).ToList();
            SelectedEntries = list.Select(e => new EntryRow(e, Store)).ToList();
            DayIncome = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            DayExpense = list.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            SelectedUpcoming = SelectedDate >= DateTime.Today.AddDays(-60)
                ? Store.GetUpcoming(SelectedDate, Owner).Where(u => u.Date == SelectedDate.Date).ToList()
                : new();
        }
    }

    public partial class DayCell : ObservableObject
    {
        public DateTime Date { get; set; }
        public int  Day => Date.Day;
        public bool IsCurrentMonth { get; set; }
        public bool IsToday { get; set; }
        [ObservableProperty] private bool _isSelected;
        public decimal Income  { get; set; }
        public decimal Expense { get; set; }
        public decimal Planned { get; set; }
        public int Count { get; set; }
        public int Heat { get; set; }
        /// <summary>지출이 많은 날일수록 붉게 (이 달 가장 많이 쓴 날 기준, 폰·맥과 같음)</summary>
        public string HeatBg => IsCurrentMonth && Heat > 0 ? MonthInsights.HeatColors[Heat] : "#FAFBFC";
        public string PlannedNames { get; set; } = "";
        public string? PlannedTip => PlannedNames.Length == 0 ? null : "예정: " + PlannedNames;
        public bool IsSunday   => Date.DayOfWeek == DayOfWeek.Sunday;
        public bool IsSaturday => Date.DayOfWeek == DayOfWeek.Saturday;
        public string IncomeText  => Income  == 0 ? "" : $"+{Income:N0}";
        public string ExpenseText => Expense == 0 ? "" : $"-{Expense:N0}";
        public string PlannedText => Planned == 0 ? (PlannedNames.Length > 0 ? "● 예정" : "") : $"● {Planned:N0}";
    }
}
