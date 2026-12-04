using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>통장 내역 한 줄 (화면용)</summary>
    public class AccountLineRow
    {
        public AccountLineRow(AccountLine l) => L = l;
        public AccountLine L { get; }
        public LedgerEntry Entry => L.Entry;
        public DateTime Date => L.Entry.Date;
        public string DateText => $"{L.Entry.Date:yyyy.MM.dd (ddd)}";
        public string Text => L.Text;
        public string Owner => L.Entry.Owner;
        public string Memo => L.Entry.Memo;
        public bool HasMemo => !string.IsNullOrWhiteSpace(L.Entry.Memo);
        public string InText => L.Delta > 0 ? $"+{L.Delta:N0}" : "";
        public string OutText => L.Delta < 0 ? $"-{-L.Delta:N0}" : "";
        public string BalanceText => $"{L.Balance:N0}";
    }

    /// <summary>
    /// 통장 내역 창 (자산 › 계좌 줄의 "내역"): 그동안 이 통장에 들어오고 나간 내역과 그때그때 잔액.
    /// 폰·맥 계좌 내역 화면과 같은 내용 (LedgerStore.AccountStatement)
    /// </summary>
    public partial class AccountStatementViewModel : EditorBase
    {
        public AccountInfo Account { get; }
        public string Title => $"{Account.Display} 내역";
        public string[] Periods { get; } = { "이번 달", "3개월", "올해", "전체" };

        [ObservableProperty] private string _period = "3개월";
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private List<AccountLineRow> _rows = new();
        [ObservableProperty] private string _summary = "";
        [ObservableProperty] private string _balanceText = "";
        [ObservableProperty] private string _openingText = "";

        partial void OnPeriodChanged(string value) => Load();
        partial void OnSearchChanged(string value) => Load();

        public AccountStatementViewModel(AccountInfo a)
        {
            Account = a;
            Store.Changed += OnStoreChanged;
            Load();
        }
        private void OnStoreChanged(object? s, EventArgs e) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(Load);
        public void Detach() => Store.Changed -= OnStoreChanged;

        private void Load()
        {
            var all = Store.AccountStatement(Account);
            var today = DateTime.Today;
            var from = Period switch
            {
                "이번 달" => new DateTime(today.Year, today.Month, 1),
                "3개월" => new DateTime(today.Year, today.Month, 1).AddMonths(-2),
                "올해" => new DateTime(today.Year, 1, 1),
                _ => DateTime.MinValue,
            };
            var s = Search?.Trim() ?? "";
            var shown = all.Where(l => l.Entry.Date.Date >= from)
                .Where(l => s == "" || $"{l.Text} {l.Entry.Memo} {l.Entry.Amount}".Contains(s, StringComparison.OrdinalIgnoreCase))
                .ToList();
            shown.Reverse();   // 최근 것이 위로
            Rows = shown.Select(l => new AccountLineRow(l)).ToList();
            var inSum = shown.Where(l => l.Delta > 0).Sum(l => l.Delta);
            var outSum = -shown.Where(l => l.Delta < 0).Sum(l => l.Delta);
            Summary = $"{shown.Count:N0}건   ·   들어온 돈 +{inSum:N0}원   ·   나간 돈 -{outSum:N0}원";
            BalanceText = $"{Store.AccountBalance(Account):N0}원";
            OpeningText = $"기준 잔액 {Account.OpeningBalance:N0}원 ({Account.OpeningDate:yyyy.MM.dd}부터 계산)";
        }

        [RelayCommand] private void Done() => Close(true);

        [RelayCommand]
        private void EditEntry(AccountLineRow? r)
        {
            if (r == null) return;
            HomeManager.Transaction.Views.Dialogs.EditEntry(r.Entry, null, r.Entry.Owner);
            Load();
        }
    }
}
