using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    public partial class RecurringViewModel : LedgerPageBase
    {
        public RecurringViewModel(LedgerViewModel root) : base(root) { }

        public int[] RangeList { get; } = { 30, 60, 90, 180, 365 };

        [ObservableProperty] private List<RecurringRow> _items = new();
        [ObservableProperty] private List<UpcomingItem> _upcoming = new();
        [ObservableProperty] private int _rangeDays = 60;
        [ObservableProperty] private decimal _monthlyFixedExpense;
        [ObservableProperty] private decimal _monthlyFixedIncome;
        [ObservableProperty] private decimal _upcomingExpense;
        [ObservableProperty] private int _overdueCount;

        partial void OnRangeDaysChanged(int value) => Refresh();

        [RelayCommand] private void Add() => Dialogs.EditRecurring(null, Root.DefaultOwner);
        [RelayCommand] private void Edit(RecurringRow? r) { if (r != null) Dialogs.EditRecurring(r.Item, r.Item.Owner); }
        [RelayCommand] private void EditUpcoming(UpcomingItem? u)
        {
            if (u?.Loan != null) Dialogs.EditLoan(u.Loan, u.Loan.Owner);
            else if (u?.Recurring != null) Dialogs.EditRecurring(u.Recurring, u.Recurring.Owner);
            else if (u != null && (u.IsCardBill || u.IsMaturity)) Root.Tab = "Assets";
        }
        [RelayCommand] private void Toggle(RecurringRow? r)
        {
            if (r == null) return;
            r.Item.IsActive = !r.Item.IsActive;
            if (r.Item.IsActive && r.Item.AutoRecord && r.Item.LastRecorded == null)
                r.Item.LastRecorded = DateTime.Today.AddDays(-1);  // 재개 시 과거 회차 일괄 생성 방지
            Store.Save($"{(r.Item.IsActive ? "재개" : "중지")}: {r.Name}");
        }
        [RelayCommand] private void Record(UpcomingItem? u) => Root.RecordUpcoming(u);
        [RelayCommand] private void Skip(UpcomingItem? u) => Root.SkipUpcoming(u);
        [RelayCommand] private void OpenUpcoming(UpcomingItem? u) => Root.OpenUpcoming(u);

        public override void Refresh()
        {
            var today = DateTime.Today;
            Items = Data.Recurrings.Where(r => LedgerStore.OwnerMatch(r.Owner, Owner))
                        .Select(r => new RecurringRow(r, Store))
                        .OrderByDescending(r => r.Item.IsActive).ThenBy(r => r.NextDate ?? DateTime.MaxValue).ToList();

            MonthlyFixedExpense = Items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Expense).Sum(i => i.MonthlyEquivalent);
            MonthlyFixedIncome  = Items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Income).Sum(i => i.MonthlyEquivalent);

            Upcoming = Store.GetUpcoming(today.AddDays(RangeDays), Owner);
            UpcomingExpense = Upcoming.Where(u => u.Type == EntryTypes.Expense).Sum(u => u.Amount);
            OverdueCount = Upcoming.Count(u => u.IsOverdue);
        }
    }

    public class RecurringRow
    {
        public RecurringItem Item { get; }
        public string MethodText { get; }
        public DateTime? NextDate { get; }
        public RecurringRow(RecurringItem r, LedgerStore store)
        {
            Item = r;
            MethodText = r.Type == EntryTypes.Transfer
                ? $"{store.AccountName(r.AccountId)} → {store.AccountName(r.ToAccountId)}"
                : r.Type == EntryTypes.Income ? store.AccountName(r.AccountId)
                : store.MethodLabel(r.Method, r.CardId, r.AccountId);
            // 아직 처리 안 된 첫 회차
            NextDate = store.PendingOccurrences(r, DateTime.Today.AddYears(5)).Cast<DateTime?>().FirstOrDefault();
        }
        public string Name => Item.Name;
        public string CycleText => Item.CycleText;
        public string AmountText => (Item.Type == EntryTypes.Income ? "+" : Item.Type == EntryTypes.Expense ? "-" : "") + $"{Item.Amount:N0}원";
        public string NextText => !Item.IsActive ? "중지됨" : NextDate.HasValue ? $"다음 {NextDate:yyyy.MM.dd (ddd)}" : "종료";
        public string ToggleText => Item.IsActive ? "중지" : "재개";
        public string PeriodText => Item.EndDate.HasValue ? $"~{Item.EndDate:yyyy.MM.dd}까지" : "";
        public decimal MonthlyEquivalent
        {
            get
            {
                var n = Math.Max(1, Item.Interval);
                return Item.Cycle switch
                {
                    Cycles.Weekly => Math.Round(Item.Amount * 52m / 12m / n, 0),
                    Cycles.Yearly => Math.Round(Item.Amount / 12m / n, 0),
                    _             => Math.Round(Item.Amount / n, 0),
                };
            }
        }
    }
}
