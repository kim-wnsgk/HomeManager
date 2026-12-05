using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>
    /// 카드가 많을 때 한눈에 보기 — 사람별로 묶은 카드 표 + 결제일별 카드대금 (PC·폰·맥 공통)
    /// </summary>
    public static class CardOverview
    {
        /// <summary>카드 한 줄</summary>
        public record Line(CardInfo Card, BankIcons.Icon Icon, decimal ThisMonth, decimal LastMonth, LedgerStore.CardBill? Bill, string Linked)
        {
            public bool IsCredit => Card.Kind == PayMethods.Credit;
            public string Title => BankIcons.ShortName(Card);
            public string Kind => string.IsNullOrWhiteSpace(Card.Last4) ? Card.Kind : $"{Card.Kind} · {Card.Last4}";
            public string PayDayText => IsCredit ? $"{Card.PaymentDay}일" : "바로 출금";
            public decimal BillAmount => Bill?.Remaining ?? 0;
            public string BillText => Bill == null ? "-" : Bill.Remaining > 0 ? $"{Bill.Remaining:N0}원" : "없음";
            public string BillDate => Bill == null ? "" : $"{Bill.PayDate:M.d} ({Bill.PayDate:ddd})";
            public string ThisMonthText => $"{ThisMonth:N0}원";
            public string LastMonthText => $"{LastMonth:N0}원";
            public bool HasTarget => Card.MonthlyTarget > 0;
            public bool TargetDone => HasTarget && ThisMonth >= Card.MonthlyTarget;
            public string TargetText => !HasTarget ? "" : TargetDone ? "달성 ✔" : $"{Card.MonthlyTarget - ThisMonth:N0}원 남음";
            public double TargetRatio => HasTarget ? Math.Min(1, (double)(ThisMonth / Card.MonthlyTarget)) : 0;
            /// <summary>사용액 변화 (지난달 대비)</summary>
            public string ChangeText => LastMonth == 0 && ThisMonth == 0 ? "" : $"{(ThisMonth >= LastMonth ? "▲" : "▼")} {Math.Abs(ThisMonth - LastMonth):N0}";
        }

        /// <summary>사람 하나의 카드 묶음</summary>
        public record OwnerGroup(string Owner, List<Line> Lines)
        {
            public decimal Bill => Lines.Sum(l => l.BillAmount);
            public decimal ThisMonth => Lines.Sum(l => l.ThisMonth);
            public string SumText => $"카드 {Lines.Count}장 · 이번 달 {ThisMonth:N0}원" + (Bill > 0 ? $" · 다음 결제 {Bill:N0}원" : "");
        }

        /// <summary>같은 날 빠져나가는 카드대금</summary>
        public record PayDay(DateTime Date, List<Line> Lines)
        {
            public decimal Total => Lines.Sum(l => l.BillAmount);
            public string DateText => $"{Date:M.d} ({Date:ddd})";
            public string DDay
            {
                get
                {
                    var d = (Date.Date - DateTime.Today).Days;
                    return d == 0 ? "오늘" : d > 0 ? $"D-{d}" : "지남";
                }
            }
            public string TotalText => $"{Total:N0}원";
            public string CardsText => Lines.Count == 1 ? Lines[0].Title : $"{Lines[0].Title} 외 {Lines.Count - 1}장";
        }

        /// <summary>보이는 카드(해지 제외, 사람 필터) — 저장된 순서</summary>
        public static List<Line> Lines(LedgerStore store, string owner)
        {
            var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            return store.Data.Cards.Where(c => !c.IsClosed && LedgerStore.OwnerMatch(c.Owner, owner))
                .Select(c => new Line(c, BankIcons.ForCard(c),
                    store.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)),
                    store.CardUsage(c.Id, m.AddMonths(-1), m.AddDays(-1)),
                    c.Kind == PayMethods.Credit ? store.NextBill(c) : null,
                    c.Kind == PayMethods.EasyPay && store.CardName(c.LinkedCardId) is { Length: > 0 } via ? $"→ {via}"
                        : string.IsNullOrEmpty(c.LinkedAccountId) ? "-" : store.AccountName(c.LinkedAccountId)))
                .ToList();
        }

        /// <summary>사람별(남편·아내·공동 순) → 안에서는 신용카드 먼저, 저장된 순서</summary>
        public static List<OwnerGroup> ByOwner(List<Line> lines) =>
            lines.GroupBy(l => l.Card.Owner)
                .OrderBy(g => { var i = Array.IndexOf(Owners.List, g.Key); return i < 0 ? 99 : i; })
                .Select(g => new OwnerGroup(g.Key, g.OrderBy(l => l.IsCredit ? 0 : 1).ToList()))
                .ToList();

        /// <summary>낼 돈이 있는 다가오는 결제일 (가까운 순)</summary>
        public static List<PayDay> PayDays(List<Line> lines) =>
            lines.Where(l => l.Bill is { Remaining: > 0 })
                .GroupBy(l => l.Bill!.PayDate.Date)
                .OrderBy(g => g.Key)
                .Select(g => new PayDay(g.Key, g.OrderByDescending(l => l.BillAmount).ToList()))
                .ToList();
    }
}
