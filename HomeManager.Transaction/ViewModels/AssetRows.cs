using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Transaction.ViewModels
{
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
            Flow = LedgerStore.IsLoan(a) ? "" : MonthInsights.AccountMonthFlow(store, a);
        }
        public string Title => BankIcons.ShortName(Account);   // 아이콘에 은행이 보이면 은행은 빼고 이름만
        public BankIcons.Icon Icon => BankIcons.ForAccount(Account);
        public string NumberText => string.IsNullOrWhiteSpace(Account.Number) ? "" : Account.Number;
        public string BalanceText => $"{Balance:N0}원";
        /// <summary>이번 달 들어온·나간 돈 (폰·맥과 같음)</summary>
        public string Flow { get; }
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
        public BankIcons.Icon Icon => BankIcons.ForCard(Card);
        public decimal ThisMonth { get; }
        public decimal LastMonth { get; }
        public string LinkedAccount { get; }
        public CardRow(CardInfo c, LedgerStore store, decimal thisMonth, decimal lastMonth)
        {
            Card = c; ThisMonth = thisMonth; LastMonth = lastMonth;
            LinkedAccount = c.Kind == PayMethods.EasyPay && store.CardName(c.LinkedCardId) is { Length: > 0 } via ? $"→ {via}" : store.AccountName(c.LinkedAccountId);
            if (c.Kind == PayMethods.Credit) NextBill = store.NextBill(c);
            FlowText = store.CardFlowText(c);
        }
        public LedgerStore.CardBill? NextBill { get; }
        public bool IsSelected { get; set; }
        public bool IsCredit => Card.Kind == PayMethods.Credit;
        /// <summary>결제일 (체크카드·간편결제는 없음)</summary>
        public string PayDayText => IsCredit ? $"{Card.PaymentDay}일" : "-";
        /// <summary>돈이 나가는 곳 (체크카드: ○○ 통장에서 바로 출금)</summary>
        public string FlowText { get; private set; } = "";
        public string NextBillText => NextBill == null ? "" : NextBill.Remaining > 0
            ? $"{NextBill.PayDate:M.d} 결제 예정 {NextBill.Remaining:N0}원"
            : $"{NextBill.PayDate:M.d} 결제분 없음";
        public string NextBillSub => NextBill == null ? "" : $"{NextBill.From:M.d}~{NextBill.To:M.d} 이용분";
        public string Title => BankIcons.ShortName(Card);   // 아이콘에 카드사가 보이면 이름만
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
