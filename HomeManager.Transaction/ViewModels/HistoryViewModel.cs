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
        public List<Option> CardList =>
            new[] { new Option("", "전체 카드") }.Concat(Data.Cards.Select(Option.Of)).ToList();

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
            Data.Entries.Remove(row.Entry);
            Store.Save($"삭제: {row.Description} {row.AmountText}");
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
            var q = Store.Query(From, To, Owner);
            if (TypeFilter != "전체") q = q.Where(e => e.Type == TypeFilter);
            if (CategoryFilter != "전체") q = q.Where(e => e.Category == CategoryFilter);
            if (MethodFilter != "전체") q = q.Where(e => e.Type == EntryTypes.Expense && e.Method == MethodFilter);
            if (!string.IsNullOrEmpty(CardFilter)) q = q.Where(e => e.CardId == CardFilter || e.ToCardId == CardFilter);
            if (!string.IsNullOrWhiteSpace(Search))
            {
                var s = Search.Trim();
                q = q.Where(e => e.Description.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Memo.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Category.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || e.Amount.ToString().Contains(s.Replace(",", "")));
            }
            var list = q.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList();
            Rows = list.Select(e => new EntryRow(e, Store)).ToList();
            SumIncome   = list.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            SumExpense  = list.Where(e => e.Type == EntryTypes.Expense).Sum(e => e.Amount);
            SumTransfer = list.Where(e => e.Type == EntryTypes.Transfer).Sum(e => e.Amount);
            SumCardPayment = list.Where(e => e.Type == EntryTypes.CardPayment).Sum(e => e.Amount);
            Count = list.Count;
        }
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
