namespace HomeManager.Wedding
{
    /// <summary>
    /// 결혼 준비 장부 3개: 결혼가계부(예식 비용·축의금) / 혼수준비부(살 것) / 신행부(신혼여행 예약·준비).
    /// 하나의 wedding.json에 모두 저장하고 동기화함 (PC·폰·맥 공통).
    /// </summary>
    public static class WeddingBooks
    {
        public const string Wedding   = "결혼";
        public const string Dowry     = "혼수";
        public const string Honeymoon = "신행";
        public static readonly string[] List = { Wedding, Dowry, Honeymoon };

        public const string FileName = "wedding.json";

        public static string Title(string book) => book switch
        {
            Wedding => "결혼가계부", Dowry => "혼수준비부", Honeymoon => "신행부", _ => book,
        };

        public static string Help(string book) => book switch
        {
            Wedding   => "예식장·스드메·예물 등 결혼 비용과 축의금을 정리해요. 계약금·잔금을 나눠 적으면 남은 지불액이 보여요.",
            Dowry     => "가전·가구 등 혼수로 살 것을 적고, 산 가격과 받은 날을 정리해요.",
            Honeymoon => "항공·숙소·투어 예약과 여행 준비(여권·환전 등)를 정리해요.",
            _ => "",
        };

        /// <summary>장부별 기본 분류</summary>
        public static string[] Categories(string book) => book switch
        {
            Wedding   => new[] { "예식장", "스드메", "예물·예단", "한복·예복", "청첩장", "본식 스냅·영상", "사회·축가", "부케·답례품", "상견례·식사", "축의금", "부모님 지원", "기타" },
            Dowry     => new[] { "가전", "가구", "침구", "주방", "욕실·생활", "인테리어", "기타" },
            Honeymoon => new[] { "항공", "숙소", "투어·액티비티", "교통", "식비", "쇼핑·선물", "보험·환전", "준비물", "기타" },
            _ => new[] { "기타" },
        };

        /// <summary>장부별 진행 상태 (앞 → 뒤로 진행)</summary>
        public static string[] Statuses(string book) => book switch
        {
            Wedding   => new[] { "알아보는 중", "계약함", "완료" },
            Dowry     => new[] { "살 것", "주문함", "받음" },
            Honeymoon => new[] { "할 일", "예약함", "완료" },
            _ => new[] { "할 일", "완료" },
        };

        public static string FirstStatus(string book) => Statuses(book)[0];
        public static string DoneStatus(string book) => Statuses(book)[^1];

        /// <summary>돈을 받은 쪽 (결혼가계부의 축의금·부모님 지원)</summary>
        public const string Income  = "수입";
        public const string Expense = "지출";
        /// <summary>기본 수입 분류 (사용자가 바꾸면 WeddingData.IncomeCategories)</summary>
        public static readonly string[] DefaultIncomeCategories = { "축의금", "부모님 지원" };
        public static bool IsIncomeCategory(string cat) => DefaultIncomeCategories.Contains(cat);

        /// <summary>누가 냈는지</summary>
        public static readonly string[] Payers = { "남편", "아내", "공동", "양가", "신랑측", "신부측" };
    }

    public class WeddingData
    {
        public List<WeddingItem> Items { get; set; } = new();
        /// <summary>장부별 전체 예산 (키: 결혼/혼수/신행)</summary>
        public Dictionary<string, decimal> Budgets { get; set; } = new();
        public DateTime? WeddingDate { get; set; }
        public string    HoneymoonPlace { get; set; } = "";
        public DateTime? HoneymoonStart { get; set; }
        public DateTime? HoneymoonEnd   { get; set; }
        /// <summary>장부별 분류 목록 (사용자가 편집한 것, 키: 결혼/혼수/신행). 없으면 기본 분류 — WeddingCategories</summary>
        public Dictionary<string, List<string>> Categories { get; set; } = new();
        /// <summary>수입으로 칠 분류 (결혼 장부). null이면 기본(축의금·부모님 지원)</summary>
        public List<string>? IncomeCategories { get; set; }
    }

    public class WeddingItem
    {
        public string    Id       { get; set; } = Guid.NewGuid().ToString("N");
        public string    Book     { get; set; } = WeddingBooks.Wedding;
        public string    Kind     { get; set; } = WeddingBooks.Expense;   // 지출 / 수입(축의금 등)
        public string    Category { get; set; } = "기타";
        public string    Name     { get; set; } = "";
        public string    Vendor   { get; set; } = "";     // 업체·판매처·항공사 등
        public decimal   Budget   { get; set; }           // 예산 (계획)
        public decimal   Price    { get; set; }           // 실제 금액 (계약·구매 가격)
        public decimal   Paid     { get; set; }           // 지금까지 낸 돈 (계약금 등)
        public string    PaidBy   { get; set; } = "공동";
        /// <summary>결제 방식 (신용카드·체크카드·계좌이체·현금…, ""는 안 정함) — WeddingPay</summary>
        public string    PayMethod { get; set; } = "";
        /// <summary>어떤 카드·계좌로 냈는지 (가계부의 카드·계좌 Id, 누구 것인지 보임)</summary>
        public string    PayWithId { get; set; } = "";
        public string    Status   { get; set; } = "";
        public DateTime? Date     { get; set; }           // 잔금일(결혼)·받는 날(혼수)·날짜(신행) — D-day 기준
        /// <summary>계약일 (결혼 장부만, 없으면 null)</summary>
        public DateTime? ContractDate { get; set; }
        public string    Memo     { get; set; } = "";
        public DateTime  CreatedAt { get; set; } = DateTime.Now;

        /// <summary>계산에 쓸 금액: 실제 금액이 있으면 그것, 없으면 예산</summary>
        public decimal Amount => Price > 0 ? Price : Budget;
        public bool IsIncome => Kind == WeddingBooks.Income;
        /// <summary>아직 낼 돈 (지출만)</summary>
        public decimal Remaining => IsIncome ? 0 : Math.Max(0, Amount - Paid);
    }

    /// <summary>장부 하나의 합계</summary>
    public record WeddingTotals(decimal BookBudget, decimal PlannedSum, decimal Expected, decimal Paid, decimal Remaining, decimal Income,
                                int Count, int Done)
    {
        /// <summary>전체 예산 대비 남은 돈 (예산을 정했을 때만 의미 있음)</summary>
        public decimal BudgetLeft => BookBudget - Expected;
        public double Progress => Count == 0 ? 0 : (double)Done / Count;
    }

    public static class WeddingLogic
    {
        public static WeddingTotals Totals(WeddingData d, string book)
        {
            var items = d.Items.Where(i => i.Book == book).ToList();
            var exp = items.Where(i => !i.IsIncome).ToList();
            var done = WeddingBooks.DoneStatus(book);
            return new WeddingTotals(
                d.Budgets.TryGetValue(book, out var b) ? b : 0,
                exp.Sum(i => i.Budget), exp.Sum(i => i.Amount), exp.Sum(i => i.Paid), exp.Sum(i => i.Remaining),
                items.Where(i => i.IsIncome).Sum(i => i.Amount),
                items.Count, items.Count(i => i.Status == done));
        }

        /// <summary>저장 전 정리: 빈 상태·분류 채우기, 수입 분류면 수입으로</summary>
        public static void FixUp(WeddingItem i) => FixUp(i, null);

        /// <summary>저장 전 정리 (d가 있으면 사용자가 정한 수입 분류 기준)</summary>
        public static void FixUp(WeddingItem i, WeddingData? d)
        {
            if (!WeddingBooks.List.Contains(i.Book)) i.Book = WeddingBooks.Wedding;
            if (string.IsNullOrWhiteSpace(i.Category)) i.Category = "기타";
            if (string.IsNullOrWhiteSpace(i.Status) || !WeddingBooks.Statuses(i.Book).Contains(i.Status)) i.Status = WeddingBooks.FirstStatus(i.Book);
            var income = d != null ? WeddingCategories.IsIncome(d, i.Book, i.Category) : i.Book == WeddingBooks.Wedding && WeddingBooks.IsIncomeCategory(i.Category);
            i.Kind = income ? WeddingBooks.Income : WeddingBooks.Expense;
            if (i.Budget < 0) i.Budget = 0;
            if (i.Price < 0) i.Price = 0;
            if (i.Paid < 0) i.Paid = 0;
            i.Name = i.Name.Trim(); i.Vendor = i.Vendor.Trim();
            WeddingPay.FixUp(i);
            if (!HasContract(i.Book)) i.ContractDate = null;
        }

        // ── 금액: 편집 칸은 '이미 낸 돈' + '앞으로 낼 돈' 두 칸만 (예산·계약 금액·낸 돈이 헷갈려서) ──
        /// <summary>앞으로 낼 돈 칸 이름 (수입이면 받는 돈)</summary>
        public static string RemainLabel(bool income) => income ? "받는 돈" : "앞으로 낼 돈 (잔금)";
        public const string PaidLabel = "이미 낸 돈 (계약금 등)";

        /// <summary>편집 칸에 넣을 값: (이미 낸 돈, 앞으로 낼 돈). 수입은 받는 돈이 '앞으로 낼 돈' 칸</summary>
        public static (string Paid, string Remain) MoneyInputs(WeddingItem i)
        {
            static string M(decimal v) => v > 0 ? $"{v:N0}" : "";
            return i.IsIncome ? ("", M(i.Amount)) : (M(i.Paid), M(i.Remaining));
        }

        /// <summary>두 칸 값으로 저장: 총 금액 = 낸 돈 + 낼 돈 (예전 예산 값은 금액이 0일 때만 지움)</summary>
        public static void ApplyMoney(WeddingItem i, bool income, decimal paid, decimal remain)
        {
            if (income) { i.Price = remain; i.Paid = 0; }
            else { i.Paid = paid; i.Price = paid + remain; }
            if (i.Price == 0) i.Budget = 0;
        }

        /// <summary>두 칸 아래 안내 ("총 1,500만 원 중 300만 원 냈어요")</summary>
        public static string MoneyHint(bool income, decimal? paid, decimal? remain)
        {
            if (paid == null || remain == null) return "금액은 숫자로 적어 주세요 (예: 150만)";
            if (income) return "";
            var total = paid.Value + remain.Value;
            if (total == 0) return "모르면 비워 둬도 돼요";
            return remain.Value == 0 ? $"총 {total:N0}원 · 다 냈어요 ✔" : $"총 {total:N0}원 = 낸 돈 {paid.Value:N0} + 낼 돈 {remain.Value:N0}";
        }

        // ── 혼수 '살 것': 따로 보이고, 금액은 예산 한 칸만 (산 뒤 주문함·받음이 되면 낸 돈·낼 돈) ──
        /// <summary>예산 칸만 쓰는 상태인지 (혼수준비부의 첫 상태 '살 것')</summary>
        public static bool BudgetOnly(string book, string status) =>
            book == WeddingBooks.Dowry && (string.IsNullOrEmpty(status) || status == WeddingBooks.FirstStatus(book));
        public static bool IsToBuy(WeddingItem i) => BudgetOnly(i.Book, i.Status);
        public const string BudgetLabel = "예산";

        /// <summary>살 것 저장: 예산만 남기고 실제 금액·낸 돈은 0</summary>
        public static void ApplyBudget(WeddingItem i, decimal budget) { i.Budget = Math.Max(0, budget); i.Price = 0; i.Paid = 0; }

        /// <summary>편집 칸에 넣을 예산 값 (예산 없으면 예전 금액)</summary>
        public static string BudgetInput(WeddingItem i) { var v = i.Budget > 0 ? i.Budget : i.Amount; return v > 0 ? $"{v:N0}" : ""; }

        /// <summary>혼수준비부 두 칸: 살 것 / 산 것(주문함·받음)</summary>
        public const string ToBuyTab = "살 것", BoughtTab = "산 것";
        public static bool InTab(WeddingItem i, string tab) => tab == ToBuyTab ? IsToBuy(i) : !IsToBuy(i);

        /// <summary>탭 글자: "살 것 5 · 예산 320만" / "산 것 3"</summary>
        public static string TabText(WeddingData d, string tab)
        {
            var items = d.Items.Where(i => i.Book == WeddingBooks.Dowry && InTab(i, tab)).ToList();
            if (tab != ToBuyTab) return $"{BoughtTab} {items.Count}";
            var sum = items.Sum(i => i.Budget);
            return sum > 0 ? $"{ToBuyTab} {items.Count} · 예산 {sum:N0}" : $"{ToBuyTab} {items.Count}";
        }

        /// <summary>목록 오른쪽 아래 줄 ("낸 300만 · 남은 1,200만" / "다 냄 ✔")</summary>
        public static string MoneyLine(WeddingItem i)
        {
            if (IsToBuy(i)) return i.Budget > 0 ? $"예산 {i.Budget:N0}" : "";
            if (i.IsIncome || i.Amount == 0) return "";
            if (i.Remaining == 0) return i.Paid > 0 ? "다 냄 ✔" : "";
            return i.Paid > 0 ? $"낸 {i.Paid:N0} · 남은 {i.Remaining:N0}" : $"남은 {i.Remaining:N0}";
        }

        /// <summary>계약일·잔금일을 따로 받는 장부 (결혼)</summary>
        public static bool HasContract(string book) => book == WeddingBooks.Wedding;

        /// <summary>날짜 칸 이름 (결혼: 잔금일 / 혼수: 받는 날 / 신행: 날짜)</summary>
        public static string DateLabel(string book) => book switch
        {
            WeddingBooks.Dowry => "받는 날", WeddingBooks.Honeymoon => "날짜", _ => "잔금일",
        };

        /// <summary>목록 정렬용 날짜 (잔금일, 없으면 계약일)</summary>
        public static DateTime SortDate(WeddingItem i) => i.Date ?? i.ContractDate ?? DateTime.MaxValue;

        /// <summary>날짜 글자: 결혼은 "계약 2026.12.01 · 잔금 2027.03.05 (금)", 그 외는 "2027.03.05 (금)"</summary>
        public static string DatesText(WeddingItem i) =>
            string.Join(" · ", new[] { ContractLine(i), DueLine(i) }.Where(x => x != ""));

        // ── 목록 날짜 칸 (PC·맥은 오른쪽 날짜 칸, 폰은 한 줄) ──
        /// <summary>"계약 2026.05.16" (결혼 장부, 계약일 있을 때)</summary>
        public static string ContractLine(WeddingItem i) =>
            HasContract(i.Book) && i.ContractDate is { } c ? $"계약 {c:yyyy.MM.dd}" : "";

        /// <summary>"잔금 2027.02.20 (토)" / 남은 돈 있는데 날짜 없으면 "잔금일 안 정함" / 혼수 "받는 날 …" / 신행 "날짜 …"</summary>
        public static string DueLine(WeddingItem i)
        {
            var label = HasContract(i.Book) ? "잔금" : DateLabel(i.Book);
            if (i.Date is { } d) return $"{label} {d:yyyy.MM.dd (ddd)}";
            return HasContract(i.Book) && !i.IsIncome && i.Remaining > 0 ? "잔금일 안 정함" : "";
        }

        /// <summary>잔금일(날짜)까지 남은 날 — 끝난 항목·남은 돈 없는 결혼 항목은 ""</summary>
        public static string DueDDay(WeddingItem i)
        {
            if (i.Date == null || i.Status == WeddingBooks.DoneStatus(i.Book)) return "";
            if (HasContract(i.Book) && !i.IsIncome && i.Remaining == 0 && i.Paid > 0) return "";
            return DDay(i.Date);
        }

        /// <summary>상태를 다음 단계로 (마지막이면 처음으로). 완료로 바꾸면 낸 돈이 비어 있을 때 금액만큼 채움. PC·폰·맥 공통</summary>
        public static void Advance(WeddingItem i)
        {
            var s = WeddingBooks.Statuses(i.Book);
            var k = Array.IndexOf(s, i.Status);
            i.Status = s[(k + 1) % s.Length];
            if (i.Status == s[^1] && !i.IsIncome && i.Paid == 0 && i.Price > 0) i.Paid = i.Price;
        }

        /// <summary>이름 칸 예시</summary>
        public static string Example(string book) => book switch
        {
            WeddingBooks.Dowry => "냉장고", WeddingBooks.Honeymoon => "왕복 항공권", _ => "예식장 계약",
        };

        /// <summary>항목 한 줄 설명: 업체 · 누가 · 날짜</summary>
        public static string SubLine(WeddingItem i) =>
            string.Join(" · ", new[] { i.Vendor, i.PaidBy, WeddingPay.Label(HomeManager.Transaction.Services.LedgerStore.Instance, i), DatesText(i) }.Where(x => !string.IsNullOrWhiteSpace(x)));

        /// <summary>D-day 글자 ("D-30", "D-day", "D+3")</summary>
        public static string DDay(DateTime? date, DateTime? today = null)
        {
            if (date is not { } d) return "";
            var n = (d.Date - (today ?? DateTime.Today)).Days;
            return n == 0 ? "D-day" : n > 0 ? $"D-{n}" : $"D+{-n}";
        }
    }
}
