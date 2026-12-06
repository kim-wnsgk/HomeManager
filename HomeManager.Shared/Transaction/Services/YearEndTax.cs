using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>
    /// 연말정산 도우미 (PC·폰·맥 공통) — 가계부 내역으로 사람별 카드 소득공제·의료비를 대략 계산.
    /// 실제 세금 계산이 아니라 "얼마나 남았나·어느 카드로 쓰면 유리한가"를 보는 참고용.
    /// 규칙(근로소득 신용카드 등 소득공제 기본):
    ///  · 총급여의 25%를 넘게 쓴 금액부터 공제. 문턱은 공제율 낮은 신용카드 사용액부터 채움
    ///  · 공제율 신용카드 15%, 체크카드·간편결제(계좌 출금) 30%
    ///  · 기본 한도 총급여 7천만 원 이하 300만 원, 넘으면 250만 원 (전통시장·대중교통 추가 한도는 계산 안 함)
    ///  · 관리비·공과금·통신비·보험료·세금·대출이자·상품권은 카드로 내도 공제 대상 아님
    ///  · 의료비: 총급여 3%를 넘는 금액의 15% 세액공제
    /// </summary>
    public static class YearEndTax
    {
        public const decimal ThresholdRate = 0.25m;
        public const decimal CreditRate = 0.15m;
        public const decimal CheckRate = 0.30m;
        public const decimal MedicalThresholdRate = 0.03m;
        public const decimal MedicalRate = 0.15m;
        public static decimal LimitFor(decimal salary) => salary > 70_000_000m ? 2_500_000m : 3_000_000m;

        /// <summary>카드로 내도 공제 안 되는 분류</summary>
        public static readonly string[] ExcludedCategories =
            { "주거/관리비", "공과금", "통신비", "보험", "자동차보험/세금", "세금", "대출이자" };
        public const string MedicalCategory = "의료/건강";
        public const string EducationCategory = "교육";
        public static readonly string[] SalaryCategories = { "급여", "상여" };

        public static bool IsExcluded(LedgerEntry e) =>
            ExcludedCategories.Contains(e.Category) || (e.Description ?? "").Contains("상품권");

        /// <summary>사람 하나의 연말정산 계산</summary>
        public sealed class Person
        {
            public string Owner { get; init; } = "";
            public int Year { get; init; }
            /// <summary>총급여 (입력값, 없으면 급여 내역으로 추정)</summary>
            public decimal Salary { get; init; }
            public bool SalaryEntered { get; init; }
            /// <summary>급여 내역 합계 (세후)</summary>
            public decimal SalaryFromLedger { get; init; }
            public decimal Credit { get; init; }
            public decimal Check { get; init; }
            public decimal Excluded { get; init; }
            public decimal Medical { get; init; }
            public decimal Education { get; init; }
            /// <summary>올해라면 이 속도로 12월까지 쓸 금액 (작년 이전이면 실제 금액)</summary>
            public decimal ProjectedUsed { get; init; }

            public decimal Used => Credit + Check;
            public decimal Threshold => Math.Round(Salary * ThresholdRate, 0);
            public decimal ToThreshold => Math.Max(0, Threshold - Used);
            public bool OverThreshold => Salary > 0 && Used > Threshold;
            public decimal Limit => LimitFor(Salary);

            /// <summary>공제액 (한도 적용 전) — 문턱은 신용카드부터 채움</summary>
            public decimal RawDeduction
            {
                get
                {
                    if (Salary <= 0) return 0;
                    var thr = Threshold;
                    if (thr <= Credit) return (Credit - thr) * CreditRate + Check * CheckRate;
                    return Math.Max(0, Credit + Check - thr) * CheckRate;
                }
            }
            public decimal Deduction => Math.Round(Math.Min(RawDeduction, Limit), 0);
            public bool LimitReached => Salary > 0 && RawDeduction >= Limit;
            /// <summary>한도까지 더 쓸 수 있는 체크카드 금액 (문턱을 넘은 경우)</summary>
            public decimal CheckRoomToLimit => !OverThreshold || LimitReached ? 0 : Math.Round((Limit - RawDeduction) / CheckRate, 0);
            public double ThresholdRatio => Threshold <= 0 ? 0 : Math.Min(1, (double)(Used / Threshold));

            public decimal MedicalThreshold => Math.Round(Salary * MedicalThresholdRate, 0);
            public decimal MedicalCredit => Salary <= 0 ? 0 : Math.Round(Math.Max(0, Medical - MedicalThreshold) * MedicalRate, 0);

            public string SalaryText => Salary <= 0 ? "총급여를 넣어 주세요"
                : SalaryEntered ? $"총급여 {Salary:N0}원" : $"총급여(추정) {Salary:N0}원";
            public string ThresholdText => Salary <= 0 ? "" : OverThreshold
                ? $"문턱 {Threshold:N0}원을 {Used - Threshold:N0}원 넘었어요"
                : $"문턱 {Threshold:N0}원까지 {ToThreshold:N0}원 남았어요";
            public string DeductionText => Salary <= 0 ? "-" : $"{Deduction:N0}원" + (LimitReached ? " (한도 꽉 참)" : "");
            public string MedicalText => Medical <= 0 ? "의료비 내역 없음"
                : Salary <= 0 ? $"의료비 {Medical:N0}원"
                : Medical > MedicalThreshold ? $"의료비 {Medical:N0}원 · 문턱({MedicalThreshold:N0}원) 넘음 → 세액공제 약 {MedicalCredit:N0}원"
                : $"의료비 {Medical:N0}원 · 문턱 {MedicalThreshold:N0}원까지 {MedicalThreshold - Medical:N0}원";
            /// <summary>이 사람에게 맞는 한 줄 조언</summary>
            public string Advice => Salary <= 0 ? "총급여를 넣으면 공제액을 계산해요."
                : LimitReached ? "공제 한도가 찼어요. 이제는 혜택(할인·적립) 좋은 카드로 쓰세요."
                : OverThreshold ? $"문턱을 넘었어요. 지금부터는 체크카드·간편결제(30%)가 신용카드(15%)보다 유리해요. 한도까지 체크카드로 약 {CheckRoomToLimit:N0}원 더 쓸 수 있어요."
                : ProjectedUsed > Threshold ? "이 속도면 올해 안에 문턱을 넘어요. 넘기 전까지는 혜택 좋은 신용카드로 쓰세요."
                : "문턱 전에는 어떤 카드든 공제가 없어요. 혜택 좋은 신용카드로 쓰세요.";
        }

        public sealed class Result
        {
            public int Year { get; init; }
            public List<Person> People { get; init; } = new();
            /// <summary>공동 명의 카드 사용액 (누구 공제인지 모름)</summary>
            public decimal JointCard { get; init; }
            /// <summary>현금·계좌이체 지출 (현금영수증 여부를 몰라 계산에서 뺌)</summary>
            public decimal CashLike { get; init; }
            public List<string> Tips { get; init; } = new();
            public decimal TotalDeduction => People.Sum(p => p.Deduction);
            public bool IsThisYear => Year == DateTime.Today.Year;
        }

        // ── 총급여 저장 ──
        public static TaxSalary? FindSalary(LedgerData d, int year, string owner) =>
            d.TaxSalaries.FirstOrDefault(s => s.Year == year && s.Owner == owner);

        /// <summary>총급여 넣기 (0이면 지움). 저장은 부르는 쪽에서 Store.Save</summary>
        public static void SetSalary(LedgerData d, int year, string owner, decimal amount)
        {
            var s = FindSalary(d, year, owner);
            if (amount <= 0) { if (s != null) d.TaxSalaries.Remove(s); return; }
            if (s == null) d.TaxSalaries.Add(new TaxSalary { Year = year, Owner = owner, Amount = amount, Id = TaxSalary.IdOf(year, owner) });
            else s.Amount = amount;
        }

        /// <summary>이 내역이 누구 공제에 들어가는지 (카드 명의자 우선)</summary>
        public static string PayerOf(LedgerStore store, LedgerEntry e)
        {
            var card = store.FindCard(e.CardId);
            // 간편결제가 신용카드에 연결돼 있으면 그 카드 명의자
            if (card != null && card.Kind == PayMethods.EasyPay && store.FindCard(card.LinkedCardId) is { } lc) card = lc;
            var who = card?.Owner ?? e.Owner;
            if (who == Owners.Joint && card == null) who = e.Owner;
            return who;
        }

        /// <summary>카드 공제 종류: "신용" / "체크" / "" (카드 아님)</summary>
        public static string CardKindOf(LedgerStore store, LedgerEntry e)
        {
            var card = store.FindCard(e.CardId);
            var kind = card?.Kind ?? e.Method;
            if (kind == PayMethods.EasyPay)
                return card != null && !string.IsNullOrEmpty(card.LinkedCardId) && store.FindCard(card.LinkedCardId)?.Kind == PayMethods.Credit ? "신용" : "체크";
            return kind == PayMethods.Credit ? "신용" : kind == PayMethods.Check ? "체크" : "";
        }

        public static Result Compute(LedgerStore store, int year, DateTime? today = null)
        {
            var now = (today ?? DateTime.Today).Date;
            var d = store.Data;
            var from = new DateTime(year, 1, 1); var to = new DateTime(year, 12, 31);
            var entries = d.Entries.Where(e => e.Date >= from && e.Date <= to).ToList();
            var exp = entries.Where(e => e.Type == EntryTypes.Expense).ToList();

            // 올해면 지난 날 비율로 12월까지 예상
            var passed = year < now.Year ? 1.0 : year > now.Year ? 0 : (now.DayOfYear) / (double)(DateTime.IsLeapYear(year) ? 366 : 365);

            var people = new List<Person>();
            decimal joint = 0, cashLike = 0;
            var byPayer = exp.GroupBy(e => PayerOf(store, e)).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var g in byPayer)
                if (g.Key == Owners.Joint)
                    joint += g.Value.Where(e => CardKindOf(store, e) != "" && !IsExcluded(e)).Sum(e => e.Amount);
            cashLike = exp.Where(e => CardKindOf(store, e) == "" && !IsExcluded(e) && e.Method is PayMethods.Cash or PayMethods.Bank).Sum(e => e.Amount);

            foreach (var owner in new[] { Owners.Husband, Owners.Wife })
            {
                var mine = byPayer.TryGetValue(owner, out var l) ? l : new List<LedgerEntry>();
                var ok = mine.Where(e => !IsExcluded(e)).ToList();
                var credit = ok.Where(e => CardKindOf(store, e) == "신용").Sum(e => e.Amount);
                var check = ok.Where(e => CardKindOf(store, e) == "체크").Sum(e => e.Amount);
                var excluded = mine.Where(e => IsExcluded(e) && CardKindOf(store, e) != "").Sum(e => e.Amount);
                var fromLedger = entries.Where(e => e.Type == EntryTypes.Income && e.Owner == owner && SalaryCategories.Contains(e.Category)).Sum(e => e.Amount);
                var entered = FindSalary(d, year, owner)?.Amount ?? 0;
                // 입력이 없으면 급여 내역(세후)을 1년치로 늘려서 추정
                var salary = entered > 0 ? entered
                    : fromLedger <= 0 ? 0
                    : passed >= 1 || passed <= 0 ? fromLedger
                    : RoundK(fromLedger / (decimal)Math.Max(1.0 / 12, MonthsPassed(year, now) / 12.0));
                people.Add(new Person
                {
                    Owner = owner, Year = year, Salary = salary, SalaryEntered = entered > 0, SalaryFromLedger = fromLedger,
                    Credit = credit, Check = check, Excluded = excluded,
                    Medical = mine.Where(e => e.Category == MedicalCategory).Sum(e => e.Amount),
                    Education = mine.Where(e => e.Category == EducationCategory).Sum(e => e.Amount),
                    ProjectedUsed = passed is > 0 and < 1 ? RoundK((credit + check) / (decimal)passed) : credit + check,
                });
            }

            return new Result { Year = year, People = people, JointCard = joint, CashLike = cashLike, Tips = Tips(people, joint, cashLike, year, now) };
        }

        private static decimal RoundK(decimal v) => Math.Round(v / 1000m, 0) * 1000m;
        private static int MonthsPassed(int year, DateTime now) => year < now.Year ? 12 : Math.Max(1, now.Month);

        /// <summary>부부 둘을 같이 보고 주는 조언</summary>
        public static List<string> Tips(List<Person> people, decimal joint, decimal cashLike, int year, DateTime now)
        {
            var tips = new List<string>();
            var known = people.Where(p => p.Salary > 0).ToList();
            if (people.Any(p => p.Salary > 0 && !p.SalaryEntered))
                tips.Add("총급여(추정)는 가계부 급여 내역(세후)으로 계산해서 실제보다 적어요. 원천징수영수증의 '총급여'를 넣으면 더 정확해요.");
            if (known.Count == 2)
            {
                // 문턱을 넘었고 한도가 남은 사람 → 그 사람 카드로 몰기 / 둘 다 못 넘었으면 문턱까지 덜 남은 사람
                var over = known.Where(p => p.OverThreshold && !p.LimitReached).OrderBy(p => p.Salary).FirstOrDefault();
                var near = known.Where(p => !p.OverThreshold).OrderBy(p => p.ToThreshold).FirstOrDefault();
                if (over != null)
                    tips.Add($"함께 쓰는 돈은 문턱을 넘은 {over.Owner} 체크카드로 내면 공제가 늘어요 (30%).");
                else if (near != null && known.All(p => !p.OverThreshold))
                    tips.Add($"둘 다 문턱 전이에요. 함께 쓰는 돈을 {near.Owner} 카드로 모으면 문턱을 먼저 넘어요 ({near.ToThreshold:N0}원 남음).");
                var lowPay = known.OrderBy(p => p.Salary).First();
                if (people.Sum(p => p.Medical) > 0)
                    tips.Add($"의료비는 총급여의 3%를 넘어야 공제돼요. 급여가 적은 {lowPay.Owner} 쪽으로 몰면 문턱이 낮아 유리해요.");
            }
            if (joint > 0)
                tips.Add($"명의가 '공동'인 카드로 {joint:N0}원 썼어요. 카드 관리에서 명의자(남편·아내)를 정하면 계산에 들어가요.");
            if (cashLike > 0)
                tips.Add($"현금·계좌이체 {cashLike:N0}원은 현금영수증을 받았는지 몰라서 뺐어요. 받았다면 체크카드처럼 30% 공제돼요.");
            tips.Add("관리비·공과금·통신비·보험료·세금·상품권은 카드로 내도 공제가 안 돼서 뺐어요. 전통시장·대중교통(40%)은 따로 구분하지 않아 실제 공제는 조금 더 많을 수 있어요.");
            if (year == now.Year && now.Month >= 10)
                tips.Add("12월 31일까지 쓴 금액만 들어가요. 큰 지출이 남았다면 위 조언에 맞는 카드로 올해 안에 쓰세요.");
            return tips;
        }
    }
}
