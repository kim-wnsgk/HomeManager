using HomeManager.Transaction.Models;
using System.Globalization;

namespace HomeManager.Transaction.Services
{
    /// <summary>금액 입력 해석 ("12,000", "3만", "1.5만원")</summary>
    public static class MoneyText
    {
        public static decimal? Parse(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Replace(",", "").Replace("원", "").Replace(" ", "").Trim();
            if (t.EndsWith("만") && decimal.TryParse(t[..^1], NumberStyles.Any, CultureInfo.InvariantCulture, out var man)) return man * 10000m;
            return decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        }
    }

    /// <summary>내역 입력 화면에서 넘어오는 값</summary>
    public class EntryInput
    {
        public string Type { get; set; } = EntryTypes.Expense;
        public DateTime Date { get; set; } = DateTime.Today;
        public string Owner { get; set; } = Owners.Husband;
        public decimal Amount { get; set; }
        public string Category { get; set; } = "";
        public string Description { get; set; } = "";
        public string Memo { get; set; } = "";
        public string Method { get; set; } = PayMethods.Credit;
        public string CardId { get; set; } = "";
        public string AccountId { get; set; } = "";
        public string ToAccountId { get; set; } = "";
        public string ToCardId { get; set; } = "";
        public int Installment { get; set; }
        public bool PayImmediately { get; set; }
        public string RecurringId { get; set; } = "";
    }

    /// <summary>
    /// 내역 저장 규칙 (PC·폰 공용). 신용카드는 결제일에 카드대금으로, 체크카드는 연결 통장에서 바로,
    /// 카드대금은 어느 달 청구서인지 기록, 즉시결제는 같은 날 통장에서 바로 갚는 카드대금을 함께 만듦.
    /// </summary>
    public static class EntryWriter
    {
        public static bool IsExpense(EntryInput i) => i.Type == EntryTypes.Expense;
        public static bool ShowCard(EntryInput i) => IsExpense(i) && PayMethods.IsCard(i.Method);
        public static bool ShowInstallment(EntryInput i) => IsExpense(i) && i.Method == PayMethods.Credit;
        public static bool ShowPayNow(EntryInput i) => ShowCard(i) && i.Method == PayMethods.Credit;

        public static List<string> CategoriesFor(LedgerData d, string type) => type switch
        {
            EntryTypes.Income => d.IncomeCategories,
            EntryTypes.Transfer => new() { "저축", "생활비 이체", "용돈", "대출상환", "투자", "기타" },
            EntryTypes.CardPayment => new() { "카드대금", "선결제", "할부 선결제", "기타" },
            _ => d.ExpenseCategories
        };

        /// <summary>카드대금 날짜에 가장 가까운 결제일의 청구서</summary>
        public static LedgerStore.CardBill? BillNear(LedgerStore store, string cardId, DateTime date)
        {
            var c = store.FindCard(cardId);
            if (c == null) return null;
            var m = new DateTime(date.Year, date.Month, 1);
            return new[] { m.AddMonths(-1), m, m.AddMonths(1) }.Select(x => store.BillFor(c, x))
                .OrderBy(b => Math.Abs((b.PayDate - date.Date).TotalDays)).First();
        }

        /// <summary>입력값 검사. 문제가 없으면 null</summary>
        public static string? Validate(EntryInput i)
        {
            if (i.Amount <= 0) return "금액을 입력해 주세요.";
            if (i.Type == EntryTypes.Transfer)
            {
                if (string.IsNullOrEmpty(i.AccountId)) return "보내는 계좌를 선택해 주세요.";
                if (string.IsNullOrEmpty(i.ToAccountId)) return "받는 계좌를 선택해 주세요.";
                if (i.ToAccountId == i.AccountId) return "보내는 계좌와 받는 계좌가 같아요.";
            }
            if (i.Type == EntryTypes.CardPayment && string.IsNullOrEmpty(i.ToCardId)) return "대금을 낸 신용카드를 선택해 주세요.";
            return null;
        }

        /// <summary>
        /// 입력값을 내역에 반영 (original이 null이면 새로 추가). 저장(Save)은 하지 않음.
        /// beforeSave는 같은 되돌리기 단위로 묶일 추가 작업.
        /// </summary>
        public static LedgerEntry Apply(LedgerStore store, LedgerEntry? original, EntryInput i, Action<LedgerEntry>? beforeSave = null)
        {
            var data = store.Data;
            bool isCardPayment = i.Type == EntryTypes.CardPayment;
            var e = original ?? new LedgerEntry();
            e.Type = i.Type; e.Date = i.Date.Date; e.Owner = i.Owner; e.Amount = i.Amount;
            e.Category = i.Category ?? ""; e.Memo = i.Memo?.Trim() ?? "";
            e.Description = isCardPayment ? $"{store.CardName(i.ToCardId)} 대금" : i.Description?.Trim() ?? "";
            e.Method = IsExpense(i) ? i.Method : ""; e.Installment = ShowInstallment(i) ? i.Installment : 0;
            e.CardId = ShowCard(i) ? i.CardId : "";
            e.AccountId = i.AccountId;
            if (ShowCard(i))
            {
                // 체크카드는 연결 계좌에서 바로 빠져나감, 신용카드는 결제일에 카드대금으로 처리
                var card = store.FindCard(i.CardId);
                e.AccountId = i.Method == PayMethods.Check ? card?.LinkedAccountId ?? "" : "";
            }
            e.ToAccountId = i.Type == EntryTypes.Transfer ? i.ToAccountId : "";
            e.ToCardId = isCardPayment ? i.ToCardId : "";
            if (original == null) e.RecurringId = i.RecurringId;
            if (isCardPayment && string.IsNullOrEmpty(e.ForBill) && BillNear(store, i.ToCardId, i.Date) is { } cb) e.ForBill = cb.PayDate.ToString("yyyy-MM");
            if (original == null) data.Entries.Add(e);
            beforeSave?.Invoke(e);
            // 즉시결제: 이 카드 사용을 같은 날 통장에서 바로 갚음
            var linkedPay = store.ImmediatePaymentOf(e.Id);
            if (ShowPayNow(i) && i.PayImmediately)
            {
                if (linkedPay == null) store.PayNow(e);
                else { linkedPay.Amount = e.Amount; linkedPay.Date = e.Date; linkedPay.Owner = e.Owner; linkedPay.ToCardId = e.CardId; }
            }
            else if (linkedPay != null) data.Entries.Remove(linkedPay);
            return e;
        }

        /// <summary>내역 삭제 (즉시결제로 함께 만든 카드대금도 같이). 저장은 하지 않음</summary>
        public static void Delete(LedgerStore store, LedgerEntry e)
        {
            store.Data.Entries.Remove(e);
            if (store.ImmediatePaymentOf(e.Id) is { } lp) store.Data.Entries.Remove(lp);
        }

        public static string Label(LedgerEntry e) => $"{(e.Description == "" ? e.Category : e.Description)} {e.Amount:N0}원";
    }
}
