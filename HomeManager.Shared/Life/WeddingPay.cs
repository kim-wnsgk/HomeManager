using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Wedding
{
    /// <summary>
    /// 결혼 준비 항목의 결제 방식 + 어떤 카드·계좌로(누구 것인지) — PC·폰·맥 공통.
    /// 카드·계좌 목록은 가계부(ledger.json)에 등록된 것을 씀
    /// </summary>
    public static class WeddingPay
    {
        public const string None = "";
        /// <summary>고를 수 있는 결제 방식 (""는 안 정함)</summary>
        public static readonly string[] Methods = { None, PayMethods.Credit, PayMethods.Check, PayMethods.Bank, PayMethods.Cash, PayMethods.EasyPay, PayMethods.Etc };
        public static string MethodText(string m) => string.IsNullOrEmpty(m) ? "(안 정함)" : m;

        /// <summary>카드나 계좌를 고르는 결제 방식인지</summary>
        public static bool NeedsSource(string m) => PayMethods.IsCard(m) || m == PayMethods.Bank;
        public static string SourceLabel(string m) => PayMethods.IsCard(m) ? "어떤 카드? (누구 것)" : "어떤 계좌? (누구 것)";

        /// <summary>고를 카드·계좌 한 줄</summary>
        public record Choice(string Id, string Text, string Owner, BankIcons.Icon? Icon)
        {
            public string Display => Id == "" ? Text : $"{Owner} · {Text}";
            public override string ToString() => Display;
        }

        /// <summary>결제 방식에 맞는 카드(같은 종류) 또는 계좌(입출금 등, 대출 빼고) — 맨 앞은 "(선택 안 함)"</summary>
        public static List<Choice> Choices(LedgerStore store, string method)
        {
            var list = new List<Choice> { new("", "(선택 안 함)", "", null) };
            if (PayMethods.IsCard(method))
                list.AddRange(store.Data.Cards.Where(c => !c.IsClosed && c.Kind == method)
                    .OrderBy(c => Array.IndexOf(Owners.List, c.Owner)).Select(c => new Choice(c.Id, BankIcons.ShortName(c), c.Owner, BankIcons.ForCard(c))));
            else if (method == PayMethods.Bank)
                list.AddRange(store.Data.Accounts.Where(a => !a.IsClosed && !AccountKinds.IsLoan(a.Kind))
                    .OrderBy(a => Array.IndexOf(Owners.List, a.Owner)).Select(a => new Choice(a.Id, BankIcons.ShortName(a), a.Owner, BankIcons.ForAccount(a))));
            return list;
        }

        // ── 결제 칸 하나로: 우리 카드·계좌를 바로 고름 (방식은 고른 것에서 정해짐) ──
        // 가계부의 카드·계좌 목록을 읽기만 함 — 결혼 준비 항목은 가계부 내역에 들어가지 않음

        /// <summary>결제 칸 한 줄 (Key = "방식|카드·계좌Id")</summary>
        public record PayChoice(string Key, string Text, string Owner, string Group, int Order, BankIcons.Icon? Icon)
        {
            public override string ToString() => Owner == "" ? Text : $"{Owner} · {Text}";
        }

        public static string KeyOf(string method, string id) => $"{method}|{id}";
        public static string KeyOf(WeddingItem i) => KeyOf(i.PayMethod ?? "", i.PayWithId ?? "");
        public static (string Method, string Id) Parse(string? key)
        {
            var k = key ?? "";
            var bar = k.IndexOf('|');
            return bar < 0 ? (k, "") : (k[..bar], k[(bar + 1)..]);
        }

        /// <summary>우리 카드(신용·체크·간편결제)·계좌 전부 + 현금·기타 + "어떤 건지 모름"</summary>
        public static List<PayChoice> AllChoices(LedgerStore store)
        {
            int O(string owner) => Array.IndexOf(Owners.List, owner) is var x && x < 0 ? 9 : x;
            var list = new List<PayChoice>
            {
                new(KeyOf("", ""), "(안 정함)", "", "", 0, null),
                new(KeyOf(PayMethods.Cash, ""), "현금", "", "", 0, BankIcons.For("현금")),
            };
            var kinds = new[] { (PayMethods.Credit, 1), (PayMethods.Check, 2), (PayMethods.EasyPay, 3) };
            foreach (var (kind, order) in kinds)
                list.AddRange(store.Data.Cards.Where(c => !c.IsClosed && c.Kind == kind).OrderBy(c => O(c.Owner))
                    .Select(c => new PayChoice(KeyOf(kind, c.Id), BankIcons.ShortName(c), c.Owner, kind, order, BankIcons.ForCard(c))));
            list.AddRange(store.Data.Accounts.Where(a => !a.IsClosed && !AccountKinds.IsLoan(a.Kind)).OrderBy(a => O(a.Owner))
                .Select(a => new PayChoice(KeyOf(PayMethods.Bank, a.Id), BankIcons.ShortName(a), a.Owner, "계좌이체", 4, BankIcons.ForAccount(a))));
            foreach (var m in new[] { PayMethods.Credit, PayMethods.Check, PayMethods.Bank, PayMethods.EasyPay })
                list.Add(new(KeyOf(m, ""), $"{m} (어떤 건지 안 정함)", "", "기타", 5, null));
            list.Add(new(KeyOf(PayMethods.Etc, ""), PayMethods.Etc, "", "기타", 5, null));
            return list;
        }

        /// <summary>목록에서 항목에 맞는 줄 (없어진 카드면 그 방식의 "안 정함")</summary>
        public static PayChoice ChoiceOf(List<PayChoice> list, WeddingItem? i)
        {
            if (i == null) return list[0];
            return list.FirstOrDefault(c => c.Key == KeyOf(i))
                ?? list.FirstOrDefault(c => c.Key == KeyOf(i.PayMethod ?? "", "")) ?? list[0];
        }

        /// <summary>고른 줄을 항목에 넣기</summary>
        public static void Apply(WeddingItem i, string? key)
        {
            var (m, id) = Parse(key);
            i.PayMethod = m; i.PayWithId = id;
        }

        /// <summary>항목에 고른 카드·계좌 (없으면 null)</summary>
        public static Choice? SourceOf(LedgerStore store, WeddingItem i)
        {
            if (string.IsNullOrEmpty(i.PayWithId)) return null;
            if (store.FindCard(i.PayWithId) is { } c) return new(c.Id, BankIcons.ShortName(c), c.Owner, BankIcons.ForCard(c));
            if (store.FindAccount(i.PayWithId) is { } a) return new(a.Id, BankIcons.ShortName(a), a.Owner, BankIcons.ForAccount(a));
            return null;
        }

        /// <summary>목록 한 줄에 붙일 글자: "신용카드 · 남편 삼성카드 iD" (안 정했으면 "")</summary>
        public static string Label(LedgerStore store, WeddingItem i)
        {
            if (string.IsNullOrEmpty(i.PayMethod)) return "";
            return SourceOf(store, i) is { } s ? $"{i.PayMethod} · {s.Owner} {s.Text}" : i.PayMethod;
        }

        /// <summary>목록 줄 앞 작은 은행·카드사 아이콘 (현금은 ₩)</summary>
        public static BankIcons.Icon? IconOf(LedgerStore store, WeddingItem i) =>
            SourceOf(store, i)?.Icon ?? (i.PayMethod == PayMethods.Cash ? BankIcons.For("현금") : null);

        /// <summary>저장 전 정리: 카드·계좌가 필요 없는 방식이면 고른 것 지움</summary>
        public static void FixUp(WeddingItem i)
        {
            i.PayMethod ??= "";
            i.PayWithId ??= "";
            if (!NeedsSource(i.PayMethod)) i.PayWithId = "";
        }
    }
}
