using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    public partial class AssetsViewModel : LedgerPageBase
    {
        public AssetsViewModel(LedgerViewModel root) : base(root) { }

        [ObservableProperty] private decimal _total;
        [ObservableProperty] private decimal _husbandTotal;
        [ObservableProperty] private decimal _wifeTotal;
        [ObservableProperty] private decimal _jointTotal;
        [ObservableProperty] private decimal _cardUnpaid;
        [ObservableProperty] private List<AccountGroup> _groups = new();
        [ObservableProperty] private List<AccountRow> _maturityRows = new();
        [ObservableProperty] private List<CardRow> _cards = new();
        [ObservableProperty] private List<CardRow> _creditCards = new();
        [ObservableProperty] private List<CardRow> _checkCards = new();
        [ObservableProperty] private decimal _nextBillTotal;
        [ObservableProperty] private bool _showClosed;

        partial void OnShowClosedChanged(bool value) => Refresh();

        [RelayCommand] private void AddAccount() => Dialogs.EditAccount(null, Root.DefaultOwner);
        [RelayCommand] private void EditAccount(AccountRow? r) { if (r != null) Dialogs.EditAccount(r.Account, r.Account.Owner); }
        [RelayCommand] private void AddCard() => Dialogs.EditCard(null, Root.DefaultOwner);
        [RelayCommand] private void EditCard(CardRow? r) { if (r != null) Dialogs.EditCard(r.Card, r.Card.Owner); }
        [RelayCommand] private void ShowStatement(CardRow? r) { if (r != null) Dialogs.ShowCardStatement(r.Card); }
        [RelayCommand] private void AddStock() => Dialogs.EditStock(null, Root.DefaultOwner);
        [RelayCommand] private void EditStock(StockRow? r) { if (r != null) Dialogs.EditStock(r.Holding, r.Holding.Owner); }
        [RelayCommand] private Task RefreshQuotes() => Root.RefreshQuotesAsync(true);

        [ObservableProperty] private List<StockRow> _stocks = new();
        [ObservableProperty] private List<StockGroup> _stockGroups = new();
        [ObservableProperty] private decimal _stockTotal;
        [ObservableProperty] private decimal _stockCost;
        [ObservableProperty] private decimal _stockProfit;
        [ObservableProperty] private string _stockProfitText = "";
        [ObservableProperty] private string _quoteTimeText = "";
        public bool StockProfitUp => StockProfit >= 0;
        partial void OnStockProfitChanged(decimal value) => OnPropertyChanged(nameof(StockProfitUp));

        public override void Refresh()
        {
            var accounts = Data.Accounts.Where(a => (ShowClosed || !a.IsClosed) && LedgerStore.OwnerMatch(a.Owner, Owner))
                                        .Select(a => new AccountRow(a, Store)).ToList();
            var counted = accounts.Where(a => !a.Account.IsClosed && !a.Account.ExcludeFromTotal).ToList();
            Total        = counted.Sum(a => a.Balance);
            HusbandTotal = counted.Where(a => a.Account.Owner == Owners.Husband).Sum(a => a.Balance);
            WifeTotal    = counted.Where(a => a.Account.Owner == Owners.Wife).Sum(a => a.Balance);
            JointTotal   = counted.Where(a => a.Account.Owner == Owners.Joint).Sum(a => a.Balance);

            // 주식 (변동자산)
            var fx = Data.UsdKrw;
            Stocks = Data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, Owner))
                .Select(s => new StockRow(s, fx, Store)).OrderByDescending(r => r.ValueKrw).ToList();
            StockTotal = Stocks.Sum(r => r.ValueKrw);
            StockCost  = Stocks.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.CostKrw);
            StockProfit = Stocks.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.ValueKrw - r.CostKrw);
            StockProfitText = StockCost > 0 ? $"{(StockProfit >= 0 ? "+" : "")}{StockProfit:N0}원 ({StockProfit / StockCost * 100:+0.00;-0.00}%)" : "";
            var latest = Data.Stocks.Where(s => s.PriceTime.HasValue).Select(s => s.PriceTime!.Value).DefaultIfEmpty().Max();
            QuoteTimeText = Data.Stocks.Count == 0 ? "" : latest == default ? "시세를 아직 못 받았어요" : $"{Root.LastQuoteRefresh:HH:mm} 기준 시세" + (Data.Stocks.Any(s => s.Currency == "USD") && fx > 0 ? $" · 환율 {fx:N1}원/$" : "");
            // 증권사(계좌)별로 묶기: 평가금액 큰 계좌 먼저, 계좌 미지정은 맨 끝
            StockGroups = Stocks.GroupBy(r => Store.IsUnlinkedStock(r.Holding) ? "" : r.Holding.AccountId!)
                .Select(g => new StockGroup(g.Key == "" ? null : Store.FindAccount(g.Key), g.ToList(), Store))
                .OrderBy(g => g.Account == null).ThenByDescending(g => g.Total).ToList();

            // 계좌에 연결된 주식은 이미 그 계좌 잔액에 들어 있으니, 연결 안 된 주식만 더함
            var unlinked = Stocks.Where(r => Store.IsUnlinkedStock(r.Holding)).ToList();
            Total        += unlinked.Sum(r => r.ValueKrw);
            HusbandTotal += unlinked.Where(r => r.Holding.Owner == Owners.Husband).Sum(r => r.ValueKrw);
            WifeTotal    += unlinked.Where(r => r.Holding.Owner == Owners.Wife).Sum(r => r.ValueKrw);
            JointTotal   += unlinked.Where(r => r.Holding.Owner == Owners.Joint).Sum(r => r.ValueKrw);

            Groups = accounts.GroupBy(a => a.Account.Kind)
                             .OrderBy(g => Array.IndexOf(AccountKinds.List, g.Key))
                             .Select(g => new AccountGroup(g.Key, g.OrderBy(a => a.Account.Owner).ThenBy(a => a.Account.Bank).ToList()))
                             .ToList();
            MaturityRows = accounts.Where(a => a.Account.MaturityDate.HasValue && !a.Account.IsClosed)
                                   .OrderBy(a => a.Account.MaturityDate).ToList();

            var today = DateTime.Today;
            var mStart = new DateTime(today.Year, today.Month, 1);
            Cards = Data.Cards.Where(c => (ShowClosed || !c.IsClosed) && LedgerStore.OwnerMatch(c.Owner, Owner))
                              .OrderBy(c => c.Kind).ThenBy(c => c.Owner)
                              .Select(c => new CardRow(c, Store,
                                    Store.CardUsage(c.Id, mStart, mStart.AddMonths(1).AddDays(-1)),
                                    Store.CardUsage(c.Id, mStart.AddMonths(-1), mStart.AddDays(-1))))
                              .ToList();
            CardUnpaid = Cards.Where(c => c.Card.Kind == PayMethods.Credit).Sum(c => c.ThisMonth);
            CreditCards = Cards.Where(c => c.Card.Kind == PayMethods.Credit).ToList();
            CheckCards = Cards.Where(c => c.Card.Kind != PayMethods.Credit).ToList();
            NextBillTotal = CreditCards.Where(c => !c.Card.IsClosed).Sum(c => c.NextBill?.Remaining ?? 0);
        }
    }

    public class AccountGroup
    {
        public string Kind { get; }
        public List<AccountRow> Items { get; }
        public decimal Sum => Items.Where(i => !i.Account.IsClosed && !i.Account.ExcludeFromTotal).Sum(i => i.Balance);
        public AccountGroup(string kind, List<AccountRow> items) { Kind = kind; Items = items; }
        public string Icon => Kind switch
        {
            AccountKinds.Checking => "🏦", AccountKinds.Deposit => "💰", AccountKinds.Savings => "🐷",
            AccountKinds.Invest => "📈", AccountKinds.Cash => "💵", AccountKinds.Pension => "🛡", _ => "📁"
        };
    }

    public class AccountRow
    {
        public AccountInfo Account { get; }
        public decimal Balance { get; }
        public decimal InterestBefore { get; }
        public decimal InterestAfter { get; }
        /// <summary>현금(예수금) 잔액</summary>
        public decimal Cash { get; }
        /// <summary>이 계좌에 연결된 보유 주식 평가금액</summary>
        public decimal StockValue { get; }
        public AccountRow(AccountInfo a, LedgerStore store)
        {
            Account = a;
            Cash = store.AccountBalance(a);
            StockValue = store.StockValueOf(a);
            Balance = Cash + StockValue;
            (InterestBefore, InterestAfter) = store.ExpectedInterest(a);
        }
        public string Title => string.IsNullOrWhiteSpace(Account.Name) ? Account.Bank : $"{Account.Bank} · {Account.Name}";
        public string NumberText => string.IsNullOrWhiteSpace(Account.Number) ? "" : Account.Number;
        public string BalanceText => $"{Balance:N0}원";
        public bool HasStocks => StockValue != 0;
        public string BreakdownText => HasStocks ? $"예수금 {Cash:N0} · 주식 {StockValue:N0}" : "";
        public bool HasMaturity => Account.MaturityDate.HasValue;
        public string RateText => Account.InterestRate > 0 ? $"연 {Account.InterestRate:0.###}%" : "";
        public string PeriodText => Account.MaturityDate.HasValue
            ? $"{(Account.StartDate ?? Account.OpeningDate):yyyy.MM.dd} ~ {Account.MaturityDate:yyyy.MM.dd}" : "";
        public string DDay
        {
            get
            {
                if (!Account.MaturityDate.HasValue) return "";
                var d = (Account.MaturityDate.Value.Date - DateTime.Today).Days;
                return d > 0 ? $"D-{d}" : d == 0 ? "오늘 만기" : "만기 지남";
            }
        }
        public bool IsNearMaturity => Account.MaturityDate.HasValue && (Account.MaturityDate.Value.Date - DateTime.Today).Days is >= 0 and <= 30;
        public double Progress
        {
            get
            {
                if (!Account.MaturityDate.HasValue) return 0;
                var s = Account.StartDate ?? Account.OpeningDate;
                var total = (Account.MaturityDate.Value - s).TotalDays;
                return total <= 0 ? 1 : Math.Clamp((DateTime.Today - s).TotalDays / total, 0, 1);
            }
        }
        public string InterestText => InterestBefore > 0 ? $"예상 이자 {InterestBefore:N0}원 (세후 {InterestAfter:N0}원)" : "";
        public string MaturityAmountText => Account.Kind == AccountKinds.Savings && Account.MonthlyDeposit > 0
            ? $"월 {Account.MonthlyDeposit:N0}원 납입" : "";
        public string ExpectedTotalText
        {
            get
            {
                if (!HasMaturity) return "";
                decimal principal = Balance;
                if (Account.Kind == AccountKinds.Savings && Account.MonthlyDeposit > 0)
                {
                    var s = Account.StartDate ?? Account.OpeningDate;
                    var m = Account.MaturityDate!.Value;
                    int n = Math.Max(1, (m.Year - s.Year) * 12 + m.Month - s.Month);
                    principal = Account.MonthlyDeposit * n;
                }
                return $"만기 예상 수령 {principal + InterestAfter:N0}원";
            }
        }
        public string StatusText => Account.IsClosed ? "해지" : Account.ExcludeFromTotal ? "합계 제외" : "";
    }

    public class CardRow
    {
        public CardInfo Card { get; }
        public decimal ThisMonth { get; }
        public decimal LastMonth { get; }
        public string LinkedAccount { get; }
        public CardRow(CardInfo c, LedgerStore store, decimal thisMonth, decimal lastMonth)
        {
            Card = c; ThisMonth = thisMonth; LastMonth = lastMonth;
            LinkedAccount = store.AccountName(c.LinkedAccountId);
            if (c.Kind == PayMethods.Credit) NextBill = store.NextBill(c);
        }
        public LedgerStore.CardBill? NextBill { get; }
        public bool IsSelected { get; set; }
        public bool IsCredit => Card.Kind == PayMethods.Credit;
        public string NextBillText => NextBill == null ? "" : NextBill.Remaining > 0
            ? $"{NextBill.PayDate:M.d} 결제 예정 {NextBill.Remaining:N0}원"
            : $"{NextBill.PayDate:M.d} 결제분 없음";
        public string NextBillSub => NextBill == null ? "" : $"{NextBill.From:M.d}~{NextBill.To:M.d} 이용분";
        public string Title => Card.Display;
        public string Sub => string.Join(" · ", new[]
        {
            Card.Kind,
            string.IsNullOrWhiteSpace(Card.Last4) ? "" : $"끝자리 {Card.Last4}",
            Card.Kind == PayMethods.Credit ? $"매월 {Card.PaymentDay}일 결제" : "",
            string.IsNullOrEmpty(LinkedAccount) ? "" : $"{LinkedAccount}"
        }.Where(s => s != ""));
        public string ThisMonthText => $"{ThisMonth:N0}원";
        public string LastMonthText => $"지난달 {LastMonth:N0}원";
        public double TargetRatio => Card.MonthlyTarget > 0 ? (double)(ThisMonth / Card.MonthlyTarget) : 0;
        public string TargetText => Card.MonthlyTarget > 0
            ? (ThisMonth >= Card.MonthlyTarget ? "실적 달성 ✔" : $"실적까지 {Card.MonthlyTarget - ThisMonth:N0}원")
            : "";
        public bool HasTarget => Card.MonthlyTarget > 0;
    }
}

namespace HomeManager.Transaction.ViewModels
{
    public class StockRow
    {
        public StockHolding Holding { get; }
        public decimal ValueKrw { get; }
        public decimal CostKrw { get; }
        public string AccountName { get; }
        public StockRow(StockHolding s, decimal fx, LedgerStore store)
        {
            Holding = s;
            ValueKrw = Math.Round(StockQuoteService.ValueKrw(s, fx), 0);
            CostKrw = Math.Round(StockQuoteService.CostKrw(s, fx), 0);
            AccountName = store.AccountName(s.AccountId);
        }
        private string Money(decimal v) => Holding.Currency == "KRW" ? $"{v:N0}원" : Holding.Currency == "USD" ? $"${v:N2}" : $"{v:N2} {Holding.Currency}";
        public string Title => Holding.Name;
        public string Sub => string.Join(" · ", new[] { Holding.Code, Holding.Market, $"{Holding.Quantity:0.####}주",
            Holding.AvgPrice > 0 ? $"평단 {Money(Holding.AvgPrice)}" : "" }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public string PriceText => Holding.LastPrice > 0 ? Money(Holding.LastPrice) : "시세 없음";
        public string ChangeText => Holding.LastPrice > 0 ? $"{Holding.ChangePct:+0.00;-0.00;0.00}%" : "";
        public string ChangeColor => Holding.ChangePct > 0 ? "#E5484D" : Holding.ChangePct < 0 ? "#3D63DD" : "#6B7280";   // 한국식: 상승 빨강, 하락 파랑
        public string ValueText => $"{ValueKrw:N0}원";
        public decimal Profit => ValueKrw - CostKrw;
        public string ProfitText => Holding.AvgPrice > 0 && Holding.LastPrice > 0
            ? $"{(Profit >= 0 ? "+" : "")}{Profit:N0}원 ({(CostKrw == 0 ? 0 : Profit / CostKrw * 100):+0.00;-0.00;0.00}%)" : "";
        public string ProfitColor => Profit > 0 ? "#E5484D" : Profit < 0 ? "#3D63DD" : "#6B7280";
        public string StatusText => Holding.MarketStatus;
    }

    /// <summary>증권사(계좌)별 주식 묶음</summary>
    public class StockGroup
    {
        public AccountInfo? Account { get; }
        public List<StockRow> Rows { get; }
        public decimal Total { get; }
        public decimal Cost { get; }
        public decimal Cash { get; }
        public StockGroup(AccountInfo? account, List<StockRow> rows, LedgerStore store)
        {
            Account = account;
            Rows = rows.OrderByDescending(r => r.ValueKrw).ToList();
            Total = Rows.Sum(r => r.ValueKrw);
            Cost = Rows.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.CostKrw);
            Profit = Rows.Where(r => r.Holding.AvgPrice > 0).Sum(r => r.ValueKrw - r.CostKrw);
            if (account != null) Cash = store.AccountBalance(account);
        }
        public decimal Profit { get; }
        public string Title => Account == null ? "계좌 미지정" : string.IsNullOrWhiteSpace(Account.Bank) ? Account.Name : Account.Bank;
        public string Sub => Account == null
            ? "증권 계좌를 고르면 그 계좌 잔액에 합쳐져요"
            : string.Join(" · ", new[] { Account.Bank == "" ? "" : Account.Name, Account.Number, $"{Rows.Count}종목", $"예수금 {Cash:N0}원" }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public string Owner => Account?.Owner ?? "";
        public bool HasOwner => Account != null;
        public string TotalText => $"{Total:N0}원";
        public string ProfitText => Cost > 0 ? $"{(Profit >= 0 ? "+" : "")}{Profit:N0}원 ({Profit / Cost * 100:+0.00;-0.00;0.00}%)" : "";
        public string ProfitColor => Profit > 0 ? "#E5484D" : Profit < 0 ? "#3D63DD" : "#6B7280";
    }
}
