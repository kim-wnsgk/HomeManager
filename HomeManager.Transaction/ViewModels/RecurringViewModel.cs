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
        [RelayCommand] private void ReorderItem(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Recurrings, (a?.Item as RecurringRow)?.Item, (a?.Target as RecurringRow)?.Item, "고정 항목");
        [RelayCommand] private void Record(UpcomingItem? u) => Root.RecordUpcoming(u);
        [RelayCommand] private void Skip(UpcomingItem? u) => Root.SkipUpcoming(u);
        [RelayCommand] private void OpenUpcoming(UpcomingItem? u) => Root.OpenUpcoming(u);

        public override void Refresh()
        {
            var today = DateTime.Today;
            Items = Data.Recurrings.Where(r => LedgerStore.OwnerMatch(r.Owner, Owner))
                        .Select(r => new RecurringRow(r, Store))
                        .OrderByDescending(r => r.Item.IsActive).ToList();   // 순서 = 저장된 목록 순서 (끌어서 바꿈), 중지한 건 뒤로

            MonthlyFixedExpense = Items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Expense).Sum(i => i.MonthlyEquivalent);
            MonthlyFixedIncome  = Items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Income).Sum(i => i.MonthlyEquivalent);

            Upcoming = Store.GetUpcoming(today.AddDays(RangeDays), Owner);
            UpcomingRows = Upcoming.Select(u => new UpcomingRow(u)).ToList();
            UpcomingExpense = Upcoming.Where(u => u.Type == EntryTypes.Expense).Sum(u => u.Amount);
            OverdueCount = Upcoming.Count(u => u.IsOverdue);

            foreach (var r in Items) r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(RecurringRow.IsChecked)) UpdateChecked(); };
            foreach (var r in UpcomingRows) r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(UpcomingRow.IsChecked)) UpdateChecked(); };
            UpdateChecked();
        }

        // ═════════════ 여러 개 선택 → 한 번에 삭제 ═════════════
        [ObservableProperty] private List<UpcomingRow> _upcomingRows = new();
        [ObservableProperty] private int _checkedCount;          // 고정
        [ObservableProperty] private int _upcomingCheckedCount;  // 예정 (건너뛰기)
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        public bool HasUpcomingChecked => UpcomingCheckedCount > 0;
        public string SkipCheckedText => $"선택 삭제 ({UpcomingCheckedCount})";

        public bool AllChecked
        {
            get => Items.Count > 0 && Items.All(r => r.IsChecked);
            set { foreach (var r in Items) r.IsChecked = value; }
        }
        /// <summary>예정은 건너뛸 수 있는(고정 항목) 줄만 체크 가능</summary>
        public bool AllUpcomingChecked
        {
            get { var rows = UpcomingRows.Where(r => r.CanCheck).ToList(); return rows.Count > 0 && rows.All(r => r.IsChecked); }
            set { foreach (var r in UpcomingRows.Where(r => r.CanCheck)) r.IsChecked = value; }
        }

        private void UpdateChecked()
        {
            CheckedCount = Items.Count(r => r.IsChecked);
            UpcomingCheckedCount = UpcomingRows.Count(r => r.IsChecked);
            OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllUpcomingChecked));
            OnPropertyChanged(nameof(HasChecked)); OnPropertyChanged(nameof(DeleteCheckedText));
            OnPropertyChanged(nameof(HasUpcomingChecked)); OnPropertyChanged(nameof(SkipCheckedText));
        }

        [RelayCommand] private void DeleteChecked()
        {
            var list = Items.Where(r => r.IsChecked).Select(r => r.Item).ToList();
            if (list.Count == 0) return;
            if (System.Windows.MessageBox.Show($"{list.Count}개를 삭제할까요?\n(이미 기록된 내역은 그대로 남습니다)", "삭제 확인",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes) return;
            // 수정 창의 [삭제]와 같은 규칙: 고정 항목만 지우고 기록된 내역은 남김
            foreach (var r in list) Data.Recurrings.Remove(r);
            Store.Save($"삭제: {list.Count}개");
            foreach (var r in Items) r.IsChecked = false;
        }

        /// <summary>예정의 "삭제" = 그 회차 건너뛰기 (예정 줄의 [건너뛰기]와 같은 규칙)</summary>
        [RelayCommand] private void SkipChecked()
        {
            var list = UpcomingRows.Where(r => r.IsChecked && r.Item.Recurring != null).Select(r => r.Item).ToList();
            if (list.Count == 0) return;
            if (System.Windows.MessageBox.Show($"{list.Count}개를 삭제할까요?\n(고정 항목은 남고, 고른 회차만 건너뜁니다)", "삭제 확인",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes) return;
            foreach (var u in list)
            {
                var r = u.Recurring!;
                if (!r.SkippedDates.Contains(u.Date.Date)) r.SkippedDates.Add(u.Date.Date);
            }
            foreach (var r in list.Select(u => u.Recurring!).Distinct()) Store.Compact(r);
            Store.Save($"삭제: {list.Count}개");
            foreach (var r in UpcomingRows) r.IsChecked = false;
        }
    }

    /// <summary>예정 한 줄 + 체크 상태 (화면에서만)</summary>
    public partial class UpcomingRow : ObservableObject
    {
        public UpcomingItem Item { get; }
        public UpcomingRow(UpcomingItem u) { Item = u; }
        [ObservableProperty] private bool _isChecked;
        public bool CanCheck => Item.CanSkip;
    }

    public partial class RecurringRow : ObservableObject
    {
        [ObservableProperty] private bool _isChecked;   // 화면에서만 (저장 안 됨)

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
