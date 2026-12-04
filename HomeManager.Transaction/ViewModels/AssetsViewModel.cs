using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>자산 화면: 순자산 요약 + 종류별(통장·현금 / 예금·적금 / 투자·주식 / 연금·보험 / 대출 / 카드) 보기</summary>
    public partial class AssetsViewModel : LedgerPageBase
    {
        public AssetsViewModel(LedgerViewModel root) : base(root) { }

        public const string All = "전체";
        public const string CatCash = "통장·현금", CatSaving = "예금·적금", CatInvest = "투자·주식", CatPension = "연금·보험", CatLoan = "대출", CatCard = "카드";

        // ── 요약 ──
        [ObservableProperty] private decimal _netWorth;
        [ObservableProperty] private decimal _assetTotal;
        [ObservableProperty] private decimal _debtTotal;
        [ObservableProperty] private decimal _husbandTotal;
        [ObservableProperty] private decimal _wifeTotal;
        [ObservableProperty] private decimal _jointTotal;
        [ObservableProperty] private string _netWorthChangeText = "";
        [ObservableProperty] private bool _netWorthUp = true;
        [ObservableProperty] private decimal _cardUnpaid;
        [ObservableProperty] private decimal _nextBillTotal;
        [ObservableProperty] private bool _showClosed;
        [ObservableProperty] private List<AssetCategory> _categories = new();
        [ObservableProperty] private List<AssetCategory> _composition = new();
        [ObservableProperty] private List<NetWorthPoint> _trend = new();

        // ── 종류별 목록 ──
        [ObservableProperty] private List<AccountRow> _cashRows = new();
        [ObservableProperty] private List<AccountRow> _savingRows = new();
        [ObservableProperty] private List<AccountRow> _investRows = new();
        [ObservableProperty] private List<AccountRow> _pensionRows = new();
        [ObservableProperty] private List<LoanRow> _loanRows = new();
        [ObservableProperty] private List<CardRow> _cards = new();
        [ObservableProperty] private List<CardRow> _creditCards = new();
        [ObservableProperty] private List<CardRow> _checkCards = new();
        [ObservableProperty] private decimal _cashSum;
        [ObservableProperty] private decimal _savingSum;
        [ObservableProperty] private decimal _investSum;
        [ObservableProperty] private decimal _pensionSum;
        [ObservableProperty] private decimal _savingInterest;
        [ObservableProperty] private decimal _loanMonthly;
        [ObservableProperty] private string _loanSummary = "";

        /// <summary>보고 있는 종류 (전체면 모든 묶음)</summary>
        [ObservableProperty] private string _filter = All;
        partial void OnFilterChanged(string value) => Refresh();
        partial void OnShowClosedChanged(bool value) => Refresh();

        public bool IsAll => Filter == All;
        private bool Show(string cat, int count) => Filter == cat || (Filter == All && count > 0);
        public bool ShowCash    => Show(CatCash, CashRows.Count);
        public bool ShowSaving  => Show(CatSaving, SavingRows.Count);
        public bool ShowInvest  => Show(CatInvest, InvestRows.Count + Stocks.Count);
        public bool ShowPension => Show(CatPension, PensionRows.Count);
        public bool ShowLoans   => Show(CatLoan, LoanRows.Count);
        public bool ShowCards   => Show(CatCard, Cards.Count);
        public bool ShowTrend => IsAll && Trend.Count > 0;
        public bool IsEmpty => Data.Accounts.Count == 0 && Data.Stocks.Count == 0 && Data.Cards.Count == 0;

        [RelayCommand] private void SetFilter(string? cat) => Filter = cat ?? All;
        [RelayCommand] private void AddAccount() => Dialogs.EditAccount(null, Root.DefaultOwner);
        [RelayCommand] private void EditAccount(AccountRow? r) { if (r != null) Dialogs.EditAccount(r.Account, r.Account.Owner); }
        /// <summary>통장 내역 보기 (그동안 들어오고 나간 돈)</summary>
        [RelayCommand] private void ShowAccountHistory(AccountRow? r) { if (r != null) Dialogs.ShowAccountStatement(r.Account); }
        [RelayCommand] private void AddCard() => Dialogs.EditCard(null, Root.DefaultOwner);
        [RelayCommand] private void EditCard(CardRow? r) { if (r != null) Dialogs.EditCard(r.Card, r.Card.Owner); }
        // 끌어서 순서 바꾸기 (계좌·대출·카드)
        [RelayCommand] private void ReorderAccount(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Accounts, AccountOf(a?.Item), AccountOf(a?.Target), "계좌");
        [RelayCommand] private void ReorderCard(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Cards, (a?.Item as CardRow)?.Card, (a?.Target as CardRow)?.Card, "카드");
        private static AccountInfo? AccountOf(object? o) => o switch { AccountRow r => r.Account, LoanRow l => l.Account, _ => null };
        [RelayCommand] private void ShowStatement(CardRow? r) { if (r != null) Dialogs.ShowCardStatement(r.Card); }
        [RelayCommand] private void AddStock() => Dialogs.EditStock(null, Root.DefaultOwner);
        [RelayCommand] private void EditStock(StockRow? r) { if (r != null) Dialogs.EditStock(r.Holding, r.Holding.Owner); }
        [RelayCommand] private Task RefreshQuotes() => Root.RefreshQuotesAsync(true);
        [RelayCommand] private void AddLoan() => Dialogs.EditLoan(null, Root.DefaultOwner);
        [RelayCommand] private void EditLoan(LoanRow? r) { if (r != null) Dialogs.EditLoan(r.Account, r.Account.Owner); }
        [RelayCommand] private void PayLoan(LoanRow? r) { if (r != null) Dialogs.RecordLoanPayment(r.Account, r.Next?.date); }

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
            var accounts = Data.Accounts.Where(a => (ShowClosed || !a.IsClosed) && LedgerStore.OwnerMatch(a.Owner, Owner) && !LedgerStore.IsLoan(a))
                                        .Select(a => new AccountRow(a, Store)).ToList();
            static bool Counted(AccountRow r) => !r.Account.IsClosed && !r.Account.ExcludeFromTotal;
            List<AccountRow> Of(params string[] kinds) => accounts.Where(a => kinds.Contains(a.Account.Kind))
                .OrderBy(a => a.Account.IsClosed).ToList();   // 순서 = 저장된 목록 순서 (끌어서 바꿈), 해지는 뒤로

            CashRows    = Of(AccountKinds.Checking, AccountKinds.Cash, AccountKinds.Etc);
            SavingRows  = accounts.Where(a => AccountKinds.HasMaturity(a.Account.Kind))
                                  .OrderBy(a => a.Account.IsClosed).ToList();
            InvestRows  = Of(AccountKinds.Invest);
            PensionRows = Of(AccountKinds.Pension);
            LoanRows    = Data.Accounts.Where(a => LedgerStore.IsLoan(a) && (ShowClosed || !a.IsClosed) && LedgerStore.OwnerMatch(a.Owner, Owner))
                                       .Select(a => new LoanRow(a, Store)).OrderBy(r => r.Account.IsClosed).ToList();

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
            var unlinked = Stocks.Where(r => Store.IsUnlinkedStock(r.Holding)).ToList();

            // 합계 (계좌에 연결된 주식은 이미 그 계좌 잔액에 들어 있으니 연결 안 된 주식만 더함)
            CashSum    = CashRows.Where(Counted).Sum(a => a.Balance);
            SavingSum  = SavingRows.Where(Counted).Sum(a => a.Balance);
            InvestSum  = InvestRows.Where(Counted).Sum(a => a.Balance) + unlinked.Sum(r => r.ValueKrw);
            PensionSum = PensionRows.Where(Counted).Sum(a => a.Balance);
            SavingInterest = SavingRows.Where(Counted).Sum(a => a.InterestAfter);
            var liveLoans = LoanRows.Where(l => !l.Account.IsClosed && !l.Account.ExcludeFromTotal).ToList();
            DebtTotal  = liveLoans.Sum(l => l.Remaining);
            LoanMonthly = liveLoans.Sum(l => l.NextTotal);
            var debtForRate = liveLoans.Where(l => l.Account.InterestRate > 0).Sum(l => l.Remaining);
            LoanSummary = liveLoans.Count == 0 ? "" :
                $"{liveLoans.Count}건 · 매달 약 {LoanMonthly:N0}원 납입" + (debtForRate > 0
                    ? $" · 평균 금리 {liveLoans.Where(l => l.Account.InterestRate > 0).Sum(l => l.Account.InterestRate * l.Remaining) / debtForRate:0.##}%" : "");
            AssetTotal = CashSum + SavingSum + InvestSum + PensionSum;
            NetWorth   = AssetTotal - DebtTotal;

            decimal OwnerNet(string o) =>
                accounts.Where(a => Counted(a) && a.Account.Owner == o).Sum(a => a.Balance)
                + unlinked.Where(r => r.Holding.Owner == o).Sum(r => r.ValueKrw)
                - liveLoans.Where(l => l.Account.Owner == o).Sum(l => l.Remaining);
            HusbandTotal = OwnerNet(Owners.Husband);
            WifeTotal    = OwnerNet(Owners.Wife);
            JointTotal   = OwnerNet(Owners.Joint);

            // 카드
            var today = DateTime.Today;
            var mStart = new DateTime(today.Year, today.Month, 1);
            Cards = Data.Cards.Where(c => (ShowClosed || !c.IsClosed) && LedgerStore.OwnerMatch(c.Owner, Owner))
                              .OrderBy(c => c.Kind != PayMethods.Credit)   // 신용 → 체크, 그 안은 저장된 순서
                              .Select(c => new CardRow(c, Store,
                                    Store.CardUsage(c.Id, mStart, mStart.AddMonths(1).AddDays(-1)),
                                    Store.CardUsage(c.Id, mStart.AddMonths(-1), mStart.AddDays(-1))))
                              .ToList();
            CardUnpaid = Cards.Where(c => c.Card.Kind == PayMethods.Credit).Sum(c => c.ThisMonth);
            CreditCards = Cards.Where(c => c.Card.Kind == PayMethods.Credit).ToList();
            CheckCards = Cards.Where(c => c.Card.Kind != PayMethods.Credit).ToList();
            NextBillTotal = CreditCards.Where(c => !c.Card.IsClosed).Sum(c => c.NextBill?.Remaining ?? 0);

            // 종류 버튼 + 구성 막대
            var cats = new List<AssetCategory>
            {
                new(All,        "", "#3D63DD", "#EEF2FD", NetWorth, 0, "순자산"),
                new(CatCash,    "", "#3D63DD", "#EEF2FD", CashSum, CashRows.Count),
                new(CatSaving,  "", "#12A26B", "#E7F6EF", SavingSum, SavingRows.Count),
                new(CatInvest,  "", "#F08C00", "#FFF1E0", InvestSum, InvestRows.Count + unlinked.Count, Stocks.Count > 0 ? $"{InvestRows.Count}계좌 · {Stocks.Count}종목" : null),
                new(CatPension, "", "#7C5CD6", "#F1ECFC", PensionSum, PensionRows.Count),
                new(CatLoan,    "", "#D9434A", "#FDECEC", -DebtTotal, LoanRows.Count, LoanRows.Count > 0 ? $"{LoanRows.Count}건" : "없음"),
                new(CatCard,    "", "#0E8FB8", "#E0F4FA", NextBillTotal, Cards.Count, "다음 결제"),
            };
            foreach (var c in cats)
            {
                c.IsSelected = c.Name == Filter;
                c.Share = AssetTotal <= 0 || c.Name is All or CatLoan or CatCard ? 0 : (double)(Math.Max(0, c.Amount) / AssetTotal);
            }
            Categories = cats;
            Composition = cats.Where(c => c.Share > 0).ToList();

            // 순자산 추이 (최근 12개월 말 기준. 지난 시세는 모르니 과거 달은 계좌 잔액 기준)
            var points = new List<NetWorthPoint>();
            var firstOpen = Data.Accounts.Where(a => !a.IsClosed).Select(a => a.OpeningDate.Date).DefaultIfEmpty(today).Min();
            for (int k = 11; k >= 0; k--)
            {
                var m = mStart.AddMonths(-k);
                var asOf = k == 0 ? today : m.AddMonths(1).AddDays(-1);
                if (k > 0 && asOf < firstOpen) continue;   // 처음 등록하기 전 달은 모름
                var (assets, debt) = Store.NetWorth(Owner, asOf, includeStocks: k == 0);
                points.Add(new NetWorthPoint { Month = m, Value = assets - debt, Assets = assets, Debt = debt, IsNow = k == 0 });
            }
            var max = points.Max(p => Math.Abs(p.Value));
            foreach (var p in points) p.Ratio = max == 0 ? 0 : (double)(Math.Abs(p.Value) / max);
            Trend = points.Count >= 2 && points.Any(p => p.Value != 0) ? points : new();
            var (pa, pd) = Store.NetWorth(Owner, mStart.AddDays(-1), includeStocks: false);
            var (na, nd) = Store.NetWorth(Owner, today, includeStocks: false);
            var diff = (na - nd) - (pa - pd);
            NetWorthUp = diff >= 0;
            NetWorthChangeText = pa == 0 && pd == 0 ? "" : $"이번 달 {(diff >= 0 ? "+" : "-")}{Math.Abs(diff):N0}원 (계좌 기준)";

            foreach (var p in new[] { nameof(IsAll), nameof(ShowCash), nameof(ShowSaving), nameof(ShowInvest), nameof(ShowPension), nameof(ShowLoans), nameof(ShowCards), nameof(IsEmpty), nameof(ShowTrend) })
                OnPropertyChanged(p);
        }
    }

    /// <summary>자산 종류 버튼 / 구성 막대 한 칸</summary>
    public class AssetCategory
    {
        public AssetCategory(string name, string glyph, string color, string light, decimal amount, int count, string? caption = null)
        { Name = name; Glyph = glyph; Color = color; Light = light; Amount = amount; Count = count; Caption = caption ?? $"{count}개"; }
        public string Name { get; }
        public string Glyph { get; }
        public string Color { get; }
        public string Light { get; }
        public decimal Amount { get; }
        public int Count { get; }
        public string Caption { get; }
        public bool IsSelected { get; set; }
        public double Share { get; set; }
        public string AmountText => Amount < 0 ? $"-{Math.Abs(Amount):N0}원" : $"{Amount:N0}원";
        public string ShareText => Share > 0 ? $"{Share:P0}" : "";
        public string Tip => $"{Name} {AmountText}" + (Share > 0 ? $" ({Share:P1})" : "");
    }

    public class NetWorthPoint
    {
        public DateTime Month { get; set; }
        public decimal Value { get; set; }
        public decimal Assets { get; set; }
        public decimal Debt { get; set; }
        public double Ratio { get; set; }
        public bool IsNow { get; set; }
        public bool IsNegative => Value < 0;
        public string Label => IsNow ? "지금" : Month.Month == 1 ? Month.ToString("yy.M월") : Month.ToString("M월");
        public string Short => Math.Abs(Value) >= 100_000_000 ? $"{Value / 100_000_000m:0.#}억" : Math.Abs(Value) >= 10_000 ? $"{Value / 10_000m:N0}만" : $"{Value:N0}";
        public string Tip => $"{(IsNow ? "지금" : Month.ToString("yyyy년 M월 말"))}\n순자산 {Value:N0}원\n자산 {Assets:N0}원 · 대출 {Debt:N0}원" + (IsNow ? "" : "\n(계좌 잔액 기준, 주식 제외)");
    }

    /// <summary>대출 한 줄</summary>
    public class LoanRow
    {
        public AccountInfo Account { get; }
        public decimal Remaining { get; }
        public (DateTime date, decimal principal, decimal interest)? Next { get; }
        public decimal FutureInterest { get; }
        public decimal MonthlyInterest { get; }
        public string RepayAccount { get; }
        public LoanRow(AccountInfo a, LedgerStore store)
        {
            Account = a;
            Remaining = store.LoanRemaining(a);
            Next = a.IsClosed ? null : store.LoanNextPayment(a);
            FutureInterest = a.IsClosed ? 0 : store.LoanFutureInterest(a);
            RepayAccount = store.AccountName(a.RepayAccountId);
            if (Next == null && !a.IsClosed && Remaining > 0 && a.InterestRate > 0)
                MonthlyInterest = Math.Round(Remaining * a.InterestRate / 1200m, 0);
        }
        public decimal NextTotal => Next is { } n ? n.principal + n.interest : MonthlyInterest;
        public string Title => string.IsNullOrWhiteSpace(Account.Name) ? $"{Account.Bank} {Account.LoanType}".Trim() : $"{Account.Bank} · {Account.Name}";
        public string TypeText => string.IsNullOrEmpty(Account.LoanType) ? "대출" : Account.LoanType;
        public string Sub => string.Join(" · ", new[]
        {
            Account.InterestRate > 0 ? $"연 {Account.InterestRate:0.###}%" : "",
            Account.RepayMethod,
            Account.MaturityDate is { } m ? $"만기 {m:yyyy.MM.dd}" : "",
            string.IsNullOrEmpty(RepayAccount) ? "" : $"{RepayAccount}에서 출금",
        }.Where(s => s != ""));
        public string RemainingText => $"{Remaining:N0}원";
        public bool IsCreditLine => Account.LoanType == "마이너스통장";
        public double Progress => Account.LoanAmount <= 0 ? 0 : IsCreditLine
            ? (double)Math.Clamp(Remaining / Account.LoanAmount, 0, 1)
            : (double)Math.Clamp(1 - Remaining / Account.LoanAmount, 0, 1);
        public string ProgressColor => IsCreditLine ? "#F08C00" : "#12A26B";
        public bool HasProgress => Account.LoanAmount > 0;
        public string ProgressText => Account.LoanAmount <= 0 ? "" : IsCreditLine
            ? $"한도 {Account.LoanAmount:N0}원 중 {Progress:P0} 사용 · 남은 한도 {Math.Max(0, Account.LoanAmount - Remaining):N0}원"
            : $"{Progress:P0} 갚음 · 빌린 돈 {Account.LoanAmount:N0}원";
        public string NextText => Next is { } n
            ? $"{n.date:M.d}({n.date:ddd}) 납입 {n.principal + n.interest:N0}원"
            : MonthlyInterest > 0 ? $"매달 이자 약 {MonthlyInterest:N0}원" : Account.IsClosed ? "상환 완료" : "";
        public string NextSub => Next is { } n
            ? (n.principal > 0 ? $"원금 {n.principal:N0} + 이자 {n.interest:N0}" : $"이자 {n.interest:N0}") + DDayText(n.date)
            : "";
        private static string DDayText(DateTime d) { var x = (d.Date - DateTime.Today).Days; return x == 0 ? " · 오늘" : x > 0 ? $" · D-{x}" : $" · {-x}일 지남"; }
        public string FutureInterestText => FutureInterest > 0 ? $"만기까지 낼 이자 약 {FutureInterest:N0}원" : "";
        public string MaturityLeft
        {
            get
            {
                if (Account.MaturityDate is not { } m) return "";
                var months = (m.Year - DateTime.Today.Year) * 12 + m.Month - DateTime.Today.Month;
                return months <= 0 ? "만기" : months >= 12 ? $"{months / 12}년 {months % 12}개월 남음" : $"{months}개월 남음";
            }
        }
        public bool CanPay => !Account.IsClosed && Remaining > 0;
        public string StatusText => Account.IsClosed ? "상환 완료" : Account.ExcludeFromTotal ? "합계 제외" : "";
    }
}
