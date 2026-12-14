using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;
using Microsoft.Win32;
using System.IO;
using System.Text;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    public partial class HistoryViewModel : PeriodPageBase
    {
        public HistoryViewModel(LedgerViewModel root) : base(root)
        { }

        public string[] TypeList { get; } = { "전체", EntryTypes.Expense, EntryTypes.Income, EntryTypes.Transfer, EntryTypes.CardPayment };
        public List<string> CategoryList => new[] { "전체" }.Concat(Data.ExpenseCategories).Concat(Data.IncomeCategories).Distinct().ToList();
        public List<string> MethodList => new[] { "전체" }.Concat(PayMethods.List).ToList();
        /// <summary>카드·통장 거르기: 통장(종류별)과 카드를 한 목록에 (닫은 것은 뺌, 지금 고른 것은 남김)</summary>
        public List<Option> CardList =>
            new[] { new Option("", "전체 카드·통장") }
                .Concat(Data.Accounts.Where(a => !a.IsClosed || a.Id == CardFilter).Select(Option.Of))
                .Concat(Data.Cards.Where(c => !c.IsClosed || c.Id == CardFilter).Select(Option.Of)).ToList();

        /// <summary>한 번에 누르는 통장 칩 (대출·닫은 통장 빼고)</summary>
        public List<AccountChip> AccountChips =>
            Data.Accounts.Where(a => !a.IsClosed && !LedgerStore.IsLoan(a))
                .Select(a => new AccountChip(a.Id, BankIcons.ShortName(a), a.Owner, BankIcons.ForAccount(a), a.Id == CardFilter)).ToList();
        public bool HasAccountChips => Data.Accounts.Any(a => !a.IsClosed && !LedgerStore.IsLoan(a));
        [RelayCommand] private void PickAccount(string? id) => CardFilter = CardFilter == id ? "" : id ?? "";

        // ── 통장을 골랐을 때 위에 보여주는 요약 ──
        private AccountInfo? SelAccount => Data.Accounts.FirstOrDefault(a => a.Id == CardFilter);
        public bool IsAccountView => SelAccount != null;
        [ObservableProperty] private string _accName = "";
        [ObservableProperty] private string _accBalance = "";
        [ObservableProperty] private string _accIn = "";
        [ObservableProperty] private string _accOut = "";
        [ObservableProperty] private string _accNote = "";
        [RelayCommand] private void OpenStatement() { if (SelAccount is { } a) Dialogs.ShowAccountStatement(a); }

        [ObservableProperty] private string _typeFilter = "전체";
        [ObservableProperty] private string _categoryFilter = "전체";
        [ObservableProperty] private string _methodFilter = "전체";
        [ObservableProperty] private string _cardFilter = "";
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private List<EntryRow> _rows = new();
        [ObservableProperty] private EntryRow? _selected;
        [ObservableProperty] private decimal _sumIncome;
        [ObservableProperty] private decimal _sumExpense;
        [ObservableProperty] private decimal _sumTransfer;
        [ObservableProperty] private decimal _sumCardPayment;
        [ObservableProperty] private int _count;

        // ── 보기: 날짜별(기본, 폰과 같은 모양) / 표 ──
        public const string DayMode = "날짜별", TableMode = "표";
        private static string _lastMode = DayMode;   // 프로그램이 켜져 있는 동안 마지막 보기 기억
        [ObservableProperty] private string _viewMode = _lastMode;
        public bool IsDayView => ViewMode == DayMode;
        partial void OnViewModeChanged(string value) { _lastMode = value; OnPropertyChanged(nameof(IsDayView)); }
        /// <summary>날짜별 보기: 날짜 머리줄(HistoryDayHeader)과 내역 줄(EntryRow)을 차례로</summary>
        [ObservableProperty] private List<object> _dayItems = new();
        [RelayCommand] private void EditRow(EntryRow? row) { if (row != null) { Selected = row; Dialogs.EditEntry(row.Entry, null, row.Owner); } }
        [RelayCommand] private void DuplicateRow(EntryRow? row) { if (row != null) { Selected = row; Duplicate(row); } }
        [RelayCommand] private void DeleteRow(EntryRow? row)
        {
            if (row == null) return;
            if (MessageBox.Show($"'{row.Description} {row.AmountText}'을(를) 삭제할까요?", "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Delete(row);
        }

        partial void OnTypeFilterChanged(string value) => Refresh();
        partial void OnCategoryFilterChanged(string value) => Refresh();
        partial void OnMethodFilterChanged(string value) => Refresh();
        partial void OnCardFilterChanged(string value) => Refresh();
        partial void OnSearchChanged(string value) => Refresh();

        [RelayCommand] private void Add() => Dialogs.EditEntry(null, DateTime.Today, Root.DefaultOwner);
        [RelayCommand] private void Edit(EntryRow? row) { row ??= Selected; if (row != null) Dialogs.EditEntry(row.Entry, null, row.Owner); }
        [RelayCommand] private void Duplicate(EntryRow? row)
        {
            row ??= Selected; if (row == null) return;
            var e = row.Entry;
            var copy = new LedgerEntry
            {
                Date = DateTime.Today, Owner = e.Owner, Type = e.Type, Amount = e.Amount, Category = e.Category,
                Description = e.Description, Method = e.Method, CardId = e.CardId, AccountId = e.AccountId,
                ToAccountId = e.ToAccountId, ToCardId = e.ToCardId, Memo = e.Memo
            };
            Dialogs.EditEntry(copy, null, e.Owner, isCopy: true);
        }
        [RelayCommand] private void Delete(EntryRow? row)
        {
            row ??= Selected; if (row == null) return;
            EntryWriter.Delete(Store, row.Entry);
            Store.Save($"삭제: {row.Description} {row.AmountText}");
        }

        // ── 체크해서 여러 개 지우기 ──
        [ObservableProperty] private int _checkedCount;
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        partial void OnCheckedCountChanged(int value) { OnPropertyChanged(nameof(HasChecked)); OnPropertyChanged(nameof(DeleteCheckedText)); }
        private bool _allChecked, _syncing;
        /// <summary>머리줄 "전체 선택": 지금 보이는(필터된) 줄 모두</summary>
        public bool AllChecked
        {
            get => _allChecked;
            set
            {
                if (_allChecked == value) return;
                _allChecked = value; OnPropertyChanged();
                if (_syncing) return;
                _syncing = true;
                foreach (var r in Rows) r.IsChecked = value;
                _syncing = false;
                UpdateChecked();
            }
        }
        private void UpdateChecked()
        {
            CheckedCount = Rows.Count(r => r.IsChecked);
            _syncing = true;
            AllChecked = Rows.Count > 0 && CheckedCount == Rows.Count;
            _syncing = false;
        }
        private void OnRowChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(EntryRow.IsChecked) && !_syncing) UpdateChecked();
        }
        [RelayCommand] private void DeleteChecked()
        {
            var list = Rows.Where(r => r.IsChecked).ToList();
            if (list.Count == 0) return;
            if (MessageBox.Show($"{list.Count}개를 삭제할까요?", "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            // 한 개 삭제와 같은 방법으로 지우고 한 번만 저장 (되돌리기 한 번에)
            foreach (var r in list) EntryWriter.Delete(Store, r.Entry);
            foreach (var r in list) r.IsChecked = false;
            Store.Save($"삭제: {list.Count}개");
        }
        private bool _quiet;
        [RelayCommand] private void ClearFilters()
        {
            _quiet = true;
            TypeFilter = "전체"; CategoryFilter = "전체"; MethodFilter = "전체"; CardFilter = ""; Search = "";
            _quiet = false;
            Refresh();
        }

        [RelayCommand]
        private void ExportCsv()
        {
            var dlg = new SaveFileDialog
            {
                Filter = "CSV (엑셀에서 열기)|*.csv",
                FileName = $"가계부_{From:yyyyMMdd}-{To:yyyyMMdd}.csv"
            };
            if (dlg.ShowDialog() != true) return;
            CsvExport.Write(dlg.FileName, Rows.Select(r => r.Entry), Store);
            MessageBox.Show($"{Rows.Count}건을 저장했습니다.\n{dlg.FileName}", "내보내기");
        }

        public override void Refresh()
        {
            OnPropertyChanged(nameof(CategoryList));
            OnPropertyChanged(nameof(CardList));
            OnPropertyChanged(nameof(AccountChips)); OnPropertyChanged(nameof(HasAccountChips)); OnPropertyChanged(nameof(IsAccountView));
            var q = Store.Query(From, To, Owner);
            var acc = SelAccount;
            List<StatementLine>? accLines = null;
            if (acc != null)
            {
                // 통장: 통장 내역 창과 같은 규칙 (이체·카드대금·연결된 체크카드 결제까지)
                accLines = Store.AccountStatement(acc).Where(l => l.Entry.Date.Date >= From.Date && l.Entry.Date.Date <= To.Date).ToList();
                var set = accLines.Select(l => l.Entry).ToHashSet();
                q = Store.Query(From, To, Owners.All).Where(e => set.Contains(e));
            }
            if (TypeFilter != "전체") q = q.Where(e => e.Type == TypeFilter);
            if (CategoryFilter != "전체") q = q.Where(e => e.Category == CategoryFilter);
            if (MethodFilter != "전체") q = q.Where(e => e.Type == EntryTypes.Expense && e.Method == MethodFilter);
            if (acc == null && !string.IsNullOrEmpty(CardFilter)) q = q.Where(e => e.CardId == CardFilter || e.ToCardId == CardFilter);
            if (!string.IsNullOrWhiteSpace(Search))
            {
                var s = Search.Trim();
                q = q.Where(e => e.Description.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Memo.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Category.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || Store.EntryMethodLabel(e).Contains(s, StringComparison.OrdinalIgnoreCase)
                              || Store.AccountName(e.AccountId).Contains(s, StringComparison.OrdinalIgnoreCase)
                              || Store.AccountName(e.ToAccountId).Contains(s, StringComparison.OrdinalIgnoreCase)
                              || Store.CardName(e.ToCardId).Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Amount.ToString().Contains(s.Replace(",", "")));
            }
            var list = q.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList();
            // 다시 그려도 아직 보이는 내역의 체크는 유지
            var keep = Rows.Where(r => r.IsChecked).Select(r => r.Entry).ToHashSet();
            foreach (var r in Rows) r.PropertyChanged -= OnRowChanged;
            Rows = list.Select(e => new EntryRow(e, Store) { IsChecked = keep.Contains(e) }).ToList();
            foreach (var r in Rows) r.PropertyChanged += OnRowChanged;
            UpdateChecked();

            // 날짜별 보기: 날짜마다 머리줄(그날 수입·지출) + 그날 내역
            var items = new List<object>(Rows.Count + 40);
            foreach (var g in Rows.GroupBy(r => r.Date.Date))
            {
                var day = g.ToList();
                items.Add(new HistoryDayHeader
                {
                    Date = g.Key, Count = day.Count,
                    Income = day.Where(r => r.Type == EntryTypes.Income).Sum(r => r.Amount),
                    Expense = day.Where(r => r.Type == EntryTypes.Expense).Sum(r => r.Amount),
                });
                for (int i = 0; i < day.Count; i++) { day[i].IsLastInDay = i == day.Count - 1; items.Add(day[i]); }
            }
            DayItems = items;
            SumIncome   = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            SumExpense  = list.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            SumTransfer = list.Where(e => e.Type == EntryTypes.Transfer).Sum(e => e.Amount);
            SumCardPayment = list.Where(e => e.Type == EntryTypes.CardPayment).Sum(e => e.Amount);
            Count = list.Count;

            if (acc != null && accLines != null)
            {
                var shown = list.ToHashSet();
                var lines = accLines.Where(l => shown.Contains(l.Entry)).ToList();
                AccName = acc.Display;
                AccBalance = $"{Store.AccountBalance(acc):N0}원";
                AccIn = $"+{lines.Where(l => l.Delta > 0).Sum(l => l.Delta):N0}원";
                AccOut = $"-{-lines.Where(l => l.Delta < 0).Sum(l => l.Delta):N0}원";
                AccNote = $"{From:yyyy.MM.dd} ~ {To:yyyy.MM.dd} · 이 통장으로 들어오고 나간 {lines.Count}건 (이체·카드대금·연결된 체크카드 포함)";
            }
        }
    }

    /// <summary>내역 화면 위 통장 칩</summary>
    public record AccountChip(string Id, string Name, string Owner, BankIcons.Icon? Icon, bool IsOn)
    {
        public bool HasIcon => Icon != null;
    }

    public static class CsvExport
    {
        public static void Write(string path, IEnumerable<LedgerEntry> entries, LedgerStore store)
        {
            static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
            var sb = new StringBuilder();
            sb.AppendLine("날짜,사용자,구분,분류,내용,금액,결제수단,카드,계좌,받는계좌/카드,할부,메모");
            foreach (var e in entries.OrderBy(e => e.Date))
            {
                sb.AppendLine(string.Join(",",
                    e.Date.ToString("yyyy-MM-dd"), Q(e.Owner), Q(e.Type), Q(e.Category), Q(e.Description),
                    e.Amount.ToString("0"), Q(e.Type == EntryTypes.Expense ? e.Method : ""), Q(store.CardName(e.CardId)),
                    Q(store.AccountName(e.AccountId)),
                    Q(!string.IsNullOrEmpty(e.ToCardId) ? store.CardName(e.ToCardId) : store.AccountName(e.ToAccountId)),
                    e.Installment > 1 ? e.Installment.ToString() : "", Q(e.Memo)));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
