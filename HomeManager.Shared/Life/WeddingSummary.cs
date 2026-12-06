using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Wedding
{
    /// <summary>
    /// 결혼 준비 '한눈에 보기' — 누가 얼마나 냈는지, 어떤 카드·계좌로 냈는지 (PC·폰·맥 공통).
    /// 지출만 셈 (축의금 같은 수입 빼고). 금액은 '이미 낸 돈' 기준, 남은 돈은 따로
    /// </summary>
    public static class WeddingSummary
    {
        /// <summary>사람별 한 줄</summary>
        public record Person(string Who, decimal Paid, decimal Remaining, int Count, double Ratio)
        {
            public decimal Total => Paid + Remaining;
            public string PaidText => $"{Paid:N0}원";
            public string RemainText => Remaining > 0 ? $"남은 {Remaining:N0}원" : "";
            public string CountText => $"{Count}개";
        }

        /// <summary>결제수단별 한 줄 (카드·계좌, 또는 방식만)</summary>
        public record Pay(string Key, string Text, string Method, string Owner, BankIcons.Icon? Icon, decimal Paid, int Count, double Ratio)
        {
            public bool HasOwner => Owner != "";
            public bool HasIcon => Icon != null;
            public string PaidText => $"{Paid:N0}원";
            public string CountText => $"{Count}개";
            public string Sub => Method == "" ? "" : Method;
        }

        /// <summary>장부 하나 또는 세 장부 전체의 지출 항목</summary>
        public static List<WeddingItem> Items(WeddingData d, string? book) =>
            d.Items.Where(i => !i.IsIncome && (book == null || i.Book == book)).ToList();

        /// <summary>누가 (남편·아내·공동·양가…) — 낸 돈 많은 순</summary>
        public static List<Person> ByPerson(IEnumerable<WeddingItem> items)
        {
            var g = items.GroupBy(i => string.IsNullOrWhiteSpace(i.PaidBy) ? "공동" : i.PaidBy)
                .Select(x => (Who: x.Key, Paid: x.Sum(i => i.Paid), Rem: x.Sum(i => i.Remaining), Count: x.Count())).ToList();
            var max = g.Count == 0 ? 0 : g.Max(x => x.Paid + x.Rem);
            int Ord(string w) => Array.IndexOf(WeddingBooks.Payers, w) is var k && k < 0 ? 99 : k;
            return g.OrderByDescending(x => x.Paid).ThenBy(x => Ord(x.Who))
                .Select(x => new Person(x.Who, x.Paid, x.Rem, x.Count, max == 0 ? 0 : (double)((x.Paid + x.Rem) / max))).ToList();
        }

        /// <summary>어떤 카드·계좌로 (낸 돈이 있는 것만) — 낸 돈 많은 순, 결제 안 정함은 맨 뒤</summary>
        public static List<Pay> ByPay(LedgerStore store, IEnumerable<WeddingItem> items)
        {
            var paid = items.Where(i => i.Paid > 0).ToList();
            var rows = paid.GroupBy(i => WeddingPay.KeyOf(i)).Select(x =>
            {
                var first = x.First();
                var src = WeddingPay.SourceOf(store, first);
                var m = first.PayMethod ?? "";
                var text = src != null ? src.Text : m == "" ? "결제 방식 안 정함" : m == PayMethods.Cash ? "현금" : $"{m} (어떤 건지 안 정함)";
                var icon = src?.Icon ?? (m == PayMethods.Cash ? BankIcons.For("현금") : null);
                return (Key: x.Key, Text: text, Method: src != null ? m : "", Owner: src?.Owner ?? "", Icon: icon, Paid: x.Sum(i => i.Paid), Count: x.Count(), None: m == "");
            }).ToList();
            var max = rows.Count == 0 ? 0 : rows.Max(r => r.Paid);
            return rows.OrderBy(r => r.None).ThenByDescending(r => r.Paid)
                .Select(r => new Pay(r.Key, r.Text, r.Method, r.Owner, r.Icon, r.Paid, r.Count, max == 0 ? 0 : (double)(r.Paid / max))).ToList();
        }

        /// <summary>카드·계좌 주인별 낸 돈 ("남편 카드·계좌 3,200,000원 · 아내 …") — 고른 카드·계좌가 있는 것만</summary>
        public static string OwnerLine(LedgerStore store, IEnumerable<WeddingItem> items)
        {
            var g = items.Where(i => i.Paid > 0).Select(i => (Src: WeddingPay.SourceOf(store, i), i.Paid)).Where(x => x.Src != null)
                .GroupBy(x => x.Src!.Owner).Select(x => $"{x.Key} 카드·계좌 {x.Sum(y => y.Paid):N0}원").ToList();
            return g.Count == 0 ? "" : string.Join(" · ", g);
        }
    }
}
