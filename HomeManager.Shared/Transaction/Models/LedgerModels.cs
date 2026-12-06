namespace HomeManager.Transaction.Models
{
    /// <summary>가계부 전체 저장 단위 (ledger.json)</summary>
    public class LedgerData
    {
        public int Version { get; set; } = 1;
        public List<AccountInfo>   Accounts   { get; set; } = new();
        public List<CardInfo>      Cards      { get; set; } = new();
        public List<LedgerEntry>   Entries    { get; set; } = new();
        public List<RecurringItem> Recurrings { get; set; } = new();
        public List<BudgetItem>    Budgets    { get; set; } = new();
        public List<string> ExpenseCategories { get; set; } = new(Defaults.ExpenseCategories);
        public List<string> IncomeCategories  { get; set; } = new(Defaults.IncomeCategories);
        public bool MigratedOld { get; set; }

        // 자동차
        public List<VehicleInfo>    Vehicles     { get; set; } = new();
        public List<FuelLog>        FuelLogs     { get; set; } = new();
        public List<TripLog>        Trips        { get; set; } = new();
        public List<MaintenanceLog> Maintenances { get; set; } = new();
        public List<string> TripPurposes { get; set; } = new(Defaults.TripPurposes);

        // 주식 (변동자산)
        public List<StockHolding> Stocks { get; set; } = new();
        public decimal UsdKrw { get; set; }          // 마지막으로 받은 원/달러 환율

        // 연말정산 도우미: 해마다 사람별 총급여 (입력한 것만)
        public List<TaxSalary> TaxSalaries { get; set; } = new();
    }

    /// <summary>연말정산 도우미용 총급여 (Id = "연도-사람"이라 두 기기에서 넣어도 하나로 합쳐짐)</summary>
    public class TaxSalary
    {
        public string  Id     { get; set; } = "";
        public int     Year   { get; set; }
        public string  Owner  { get; set; } = "";
        public decimal Amount { get; set; }
        public string  Name => $"{Year}년 {Owner} 총급여";
        public static string IdOf(int year, string owner) => $"{year}-{owner}";
    }

    public static class Owners
    {
        public const string Husband = "남편";
        public const string Wife    = "아내";
        public const string Joint   = "공동";
        public const string All     = "전체";
        public static readonly string[] List = { Husband, Wife, Joint };
    }

    public static class EntryTypes
    {
        public const string Expense  = "지출";
        public const string Income   = "수입";
        public const string Transfer = "이체";
        public const string CardPayment = "카드대금";   // 신용카드 대금 납부 (지출 아님, 통장 → 카드)
        public static readonly string[] List = { Expense, Income, Transfer, CardPayment };
    }

    public static class PayMethods
    {
        public const string Credit   = "신용카드";
        public const string Check    = "체크카드";
        public const string Bank     = "계좌이체";
        public const string Auto     = "자동이체";
        public const string Cash     = "현금";
        public const string EasyPay  = "간편결제";
        public const string Point    = "포인트";     // 네이버포인트 등 포인트로 결제 (포인트 계좌에서 빠짐)
        public const string Etc      = "기타";
        public static readonly string[] List = { Credit, Check, Bank, Auto, Cash, EasyPay, Point, Etc };
        /// <summary>카드처럼 '어떤 것으로' 고르는 결제수단 (신용·체크카드, 간편결제) — 카드 관리에서 등록</summary>
        public static bool IsCard(string m) => m == Credit || m == Check || m == EasyPay;
        /// <summary>카드 관리에서 고르는 종류</summary>
        public static readonly string[] CardKinds = { Credit, Check, EasyPay };
        /// <summary>결제일·이용기간(청구서)이 있는 종류 = 신용카드만</summary>
        public static bool HasBill(string kind) => kind == Credit;
    }

    public static class AccountKinds
    {
        public const string Checking = "입출금";
        public const string Deposit  = "예금";
        public const string Savings  = "적금";
        public const string Invest   = "투자/증권";
        public const string Cash     = "현금";
        public const string Pension  = "연금/보험";
        public const string Point    = "포인트";      // 네이버포인트·OK캐쉬백 등 (잔액 = 포인트)
        public const string Etc      = "기타";
        public const string Loan     = "대출";        // 잔액이 마이너스(갚아야 할 돈)인 계좌
        public static readonly string[] List = { Checking, Deposit, Savings, Invest, Cash, Pension, Point, Etc, Loan };
        /// <summary>일반 계좌·자산 종류 (대출 제외) — 계좌 추가 창에서 고르는 목록</summary>
        public static readonly string[] AssetList = { Checking, Deposit, Savings, Invest, Cash, Pension, Point, Etc };
        public static bool HasMaturity(string k) => k == Deposit || k == Savings;
        public static bool IsLoan(string k) => k == Loan;

        /// <summary>자산 화면 묶음: 통장·현금 / 예금·적금 / 투자 / 연금·보험 / 대출</summary>
        public static string GroupOf(string k) => k switch
        {
            Deposit or Savings => "예금·적금",
            Invest => "투자·주식",
            Pension => "연금·보험",
            Loan => "대출",
            _ => "통장·현금",
        };
    }

    public static class LoanTypes
    {
        public static readonly string[] List = { "주택담보", "전세자금", "신용대출", "마이너스통장", "자동차", "학자금", "보험약관", "기타" };
    }

    public static class RepayMethods
    {
        public const string Annuity   = "원리금균등";   // 매달 같은 금액 (원금+이자)
        public const string Principal = "원금균등";     // 매달 같은 원금 + 남은 잔액 이자
        public const string Bullet    = "만기일시";     // 매달 이자만, 만기에 원금
        public const string Free      = "자유상환";     // 마이너스통장 등: 이자만, 원금은 아무 때나
        public static readonly string[] List = { Annuity, Principal, Bullet, Free };
        public static string Hint(string m) => m switch
        {
            Annuity   => "매달 같은 금액(원금+이자)을 내요. 처음엔 이자 비중이 크고 갈수록 원금 비중이 커져요.",
            Principal => "매달 같은 원금 + 남은 잔액에 대한 이자. 처음에 많이 내고 갈수록 줄어요.",
            Bullet    => "매달 이자만 내고 만기에 원금을 한 번에 갚아요.",
            _         => "매달 이자만 나가고 원금은 여유 있을 때 갚아요 (마이너스통장 등).",
        };
    }

    public static class Defaults
    {
        public static readonly string[] ExpenseCategories =
        {
            "식비", "외식/배달", "카페/간식", "생활용품", "주거/관리비", "공과금", "통신비",
            "교통", "주유비", "차량정비", "주차/통행료", "자동차보험/세금", "쇼핑/의류", "미용", "의료/건강", "보험", "교육", "문화/여가",
            "여행", "경조사/선물", "용돈", "반려동물", "구독", "대출이자", "세금", "기타"
        };
        public static readonly string[] IncomeCategories =
        {
            "급여", "상여", "부수입", "이자/배당", "용돈", "환급", "중고판매", "기타"
        };
        public static readonly string[] TripPurposes =
        {
            "출퇴근", "업무", "장보기", "병원", "아이 등하원", "가족/친척 방문", "여행/나들이", "외식/약속", "기타"
        };
        public static readonly string[] MaintenanceItems =
        {
            "엔진오일", "타이어", "브레이크", "에어컨필터", "에어필터", "와이퍼", "배터리", "냉각수/부동액", "미션오일",
            "세차", "정기검사", "자동차보험", "자동차세", "사고수리", "기타"
        };
        public static readonly string[] FuelTypes = { "휘발유", "경유", "LPG", "전기", "고급휘발유" };
        public static readonly string[] Banks =
        {
            "KB국민", "신한", "우리", "하나", "NH농협", "IBK기업", "카카오뱅크", "토스뱅크", "케이뱅크",
            "SC제일", "씨티", "새마을금고", "신협", "우체국", "수협", "부산", "대구", "광주", "전북", "경남", "제주",
            "미래에셋", "삼성증권", "키움", "한국투자", "기타"
        };
        /// <summary>간편결제 서비스 (카드 관리 › 간편결제에서 고르는 이름)</summary>
        public static readonly string[] EasyPays = { "네이버페이", "카카오페이", "토스페이", "삼성페이", "애플페이", "페이코", "SSG페이", "스마일페이" };
        /// <summary>포인트 (계좌 › 포인트에서 고르는 이름)</summary>
        public static readonly string[] Points = { "네이버포인트", "OK캐쉬백", "L.POINT", "CJ ONE", "해피포인트", "신세계포인트", "토스포인트", "카카오페이포인트" };
        public static readonly string[] CardIssuers =
        {
            "신한카드", "삼성카드", "현대카드", "KB국민카드", "롯데카드", "하나카드", "우리카드",
            "BC카드", "NH농협카드", "IBK기업", "카카오뱅크", "토스뱅크", "케이뱅크", "기타"
        };
    }

    public class AccountInfo
    {
        public string   Id             { get; set; } = Guid.NewGuid().ToString("N");
        public string   Owner          { get; set; } = Owners.Joint;
        public string   Bank           { get; set; } = "";
        public string   Name           { get; set; } = "";   // 별칭 (예: 월급통장)
        public string   Number         { get; set; } = "";   // 계좌번호
        public string   Kind           { get; set; } = AccountKinds.Checking;
        public decimal  OpeningBalance { get; set; }          // 기준일 잔액
        public DateTime OpeningDate    { get; set; } = DateTime.Today;
        public decimal  InterestRate   { get; set; }          // 연이율 %
        public DateTime? StartDate     { get; set; }          // 가입일
        public DateTime? MaturityDate  { get; set; }          // 만기일
        public decimal  MonthlyDeposit { get; set; }          // 적금 월 납입액
        public string   Memo           { get; set; } = "";
        public bool     IsClosed       { get; set; }
        public bool     ExcludeFromTotal { get; set; }

        // ── 대출 (Kind == 대출) : 잔액은 마이너스로 저장 (갚을 때 '이체'로 이 계좌에 넣으면 줄어듦) ──
        public string   LoanType       { get; set; } = "";   // 주택담보, 신용대출 ...
        public decimal  LoanAmount     { get; set; }          // 처음 빌린 금액 (상환률 계산)
        public string   RepayMethod    { get; set; } = "";   // 원리금균등/원금균등/만기일시/자유상환
        public int      PaymentDay     { get; set; }          // 매달 납입일 (0 = 없음)
        public string   RepayAccountId { get; set; } = "";   // 납입금이 빠져나가는 통장

        public string Display => string.IsNullOrWhiteSpace(Name) ? $"{Bank} {Kind}" : $"{Bank} {Name}";
    }

    public class CardInfo
    {
        public string Id              { get; set; } = Guid.NewGuid().ToString("N");
        public string Owner           { get; set; } = Owners.Joint;
        public string Issuer          { get; set; } = "";     // 카드사
        public string Name            { get; set; } = "";     // 카드 이름 (예: 딥드림)
        public string Kind            { get; set; } = PayMethods.Credit; // 신용카드/체크카드
        public string Last4           { get; set; } = "";
        public string LinkedAccountId { get; set; } = "";     // 결제/출금 계좌 (체크카드·간편결제는 여기서 바로 빠짐)
        public string LinkedCardId    { get; set; } = "";     // 간편결제: 연결한 신용카드 (있으면 그 카드 청구서에 들어감)
        public int    PaymentDay      { get; set; } = 14;     // 결제일
        public int    CycleStartDay   { get; set; } = 1;      // 이용기간 시작일 (1 = 전월 1일~말일)
        public decimal MonthlyTarget  { get; set; }           // 실적 목표(선택)
        public string Memo            { get; set; } = "";
        public bool   IsClosed        { get; set; }

        public string Display => $"{Issuer} {Name}".Trim();
    }

    public class LedgerEntry
    {
        public string   Id          { get; set; } = Guid.NewGuid().ToString("N");
        public DateTime Date        { get; set; } = DateTime.Today;
        public string   Owner       { get; set; } = Owners.Joint;
        public string   Type        { get; set; } = EntryTypes.Expense;
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public string   Description { get; set; } = "";
        public string   Method      { get; set; } = PayMethods.Credit;
        public string   CardId      { get; set; } = "";
        public string   AccountId   { get; set; } = "";   // 출금(지출/이체) 또는 입금(수입) 계좌
        public string   ToAccountId { get; set; } = "";   // 이체 받는 계좌
        public string   ToCardId    { get; set; } = "";   // 카드대금 납부
        public int      Installment { get; set; }          // 0/1=일시불
        public string   Memo        { get; set; } = "";
        public string   RecurringId { get; set; } = "";
        public string   PaidForEntryId { get; set; } = "";  // 카드대금: 즉시결제한 카드 사용 내역
        public string   ForBill     { get; set; } = "";   // 카드대금/대출: 어느 달 청구(납입)분인지 (yyyy-MM)
        public string   LoanId      { get; set; } = "";   // 대출 납입 (원금 이체 + 이자 지출)이 어느 대출 것인지
        public DateTime CreatedAt   { get; set; } = DateTime.Now;
    }

    public static class Cycles
    {
        public const string Monthly = "매월";
        public const string Weekly  = "매주";
        public const string Yearly  = "매년";
        public static readonly string[] List = { Monthly, Weekly, Yearly };
    }

    public class RecurringItem
    {
        public string   Id          { get; set; } = Guid.NewGuid().ToString("N");
        public string   Name        { get; set; } = "";
        public string   Owner       { get; set; } = Owners.Joint;
        public string   Type        { get; set; } = EntryTypes.Expense;
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public string   Method      { get; set; } = PayMethods.Auto;
        public string   CardId      { get; set; } = "";
        public string   AccountId   { get; set; } = "";
        public string   ToAccountId { get; set; } = "";
        public string   Cycle       { get; set; } = Cycles.Monthly;
        public int      Interval    { get; set; } = 1;
        public DateTime StartDate   { get; set; } = DateTime.Today;
        public DateTime? EndDate    { get; set; }
        public bool     AutoRecord  { get; set; } = true;   // 날짜가 되면 "빠져나갔나요?" 물어봄 (예전: 자동 기록)
        public bool     IsActive    { get; set; } = true;
        public DateTime? LastRecorded { get; set; }        // 이 날짜까지의 회차는 처리 완료
        public List<DateTime> SkippedDates { get; set; } = new();   // 건너뛴(또는 날짜를 바꿔 기록한) 회차
        public string   Memo        { get; set; } = "";

        public IEnumerable<DateTime> Occurrences(DateTime from, DateTime to)
        {
            var interval = Math.Max(1, Interval);
            for (int k = 0; k < 2000; k++)
            {
                DateTime d = Cycle switch
                {
                    Cycles.Weekly => StartDate.Date.AddDays(7 * interval * k),
                    Cycles.Yearly => StartDate.Date.AddYears(interval * k),
                    _             => StartDate.Date.AddMonths(interval * k),
                };
                if (EndDate.HasValue && d > EndDate.Value.Date) yield break;
                if (d > to) yield break;
                if (d >= from) yield return d;
            }
        }

        public string CycleText
        {
            get
            {
                var n = Math.Max(1, Interval);
                return Cycle switch
                {
                    Cycles.Weekly => (n == 1 ? "매주 " : $"{n}주마다 ") + StartDate.ToString("dddd"),
                    Cycles.Yearly => (n == 1 ? "매년 " : $"{n}년마다 ") + StartDate.ToString("M월 d일"),
                    _             => (n == 1 ? "매월 " : $"{n}개월마다 ") + $"{StartDate.Day}일",
                };
            }
        }
    }

    public class BudgetItem
    {
        public string  Owner    { get; set; } = Owners.All;  // 전체/남편/아내/공동
        public string  Category { get; set; } = "전체";      // 전체 또는 분류명
        public decimal Amount   { get; set; }
    }

    // ── 자동차 ─────────────────────────────────────────────────────────
    public class VehicleInfo
    {
        public string  Id              { get; set; } = Guid.NewGuid().ToString("N");
        public string  Name            { get; set; } = "";      // 예: 우리 아반떼
        public string  Owner           { get; set; } = Owners.Joint;
        public string  Plate           { get; set; } = "";      // 차량번호
        public string  FuelType        { get; set; } = "휘발유";
        public int     InitialOdometer { get; set; }            // 등록 시 계기판 km
        public decimal OfficialEfficiency { get; set; }         // 공인연비 km/L
        public decimal DefaultFuelPrice { get; set; }           // 주유 기록이 없을 때 쓸 리터당 가격
        // 평일 출퇴근 자동 기록
        public bool     CommuteEnabled   { get; set; }
        public decimal  CommuteOneWayKm  { get; set; }         // 집 → 회사 편도 km
        public string   CommuteOwner     { get; set; } = "";  // 출퇴근하는 사람 (비우면 차량 주인)
        public DateTime? CommuteLastDate { get; set; }         // 이 날짜까지 자동 기록 처리됨 (지운 날은 다시 안 생김)
        public string  Memo            { get; set; } = "";
        public bool    IsSold          { get; set; }
    }

    public class FuelLog
    {
        public string   Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string   VehicleId { get; set; } = "";
        public DateTime Date      { get; set; } = DateTime.Today;
        public string   Owner     { get; set; } = Owners.Joint;
        public int      Odometer  { get; set; }       // 주유 시 계기판 km
        public decimal  Liters    { get; set; }       // 주유량 (전기는 kWh)
        public decimal  UnitPrice { get; set; }       // 리터당 가격
        public decimal  Amount    { get; set; }       // 결제 금액
        public bool     IsFull    { get; set; } = true;  // 가득 주유 (연비 계산용)
        public string   FuelType  { get; set; } = "휘발유";
        public string   Station   { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   EntryId   { get; set; } = "";  // 연결된 가계부 지출
    }

    public class TripLog
    {
        public string   Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string   VehicleId { get; set; } = "";
        public DateTime Date      { get; set; } = DateTime.Today;
        public string   Owner     { get; set; } = Owners.Joint;   // 운전자
        public string   Purpose   { get; set; } = "기타";
        public string   From      { get; set; } = "";
        public string   To        { get; set; } = "";
        public int      StartOdometer { get; set; }
        public int      EndOdometer   { get; set; }
        public decimal  Distance  { get; set; }       // km
        public decimal  Toll      { get; set; }       // 통행료
        public decimal  Parking   { get; set; }       // 주차비
        public string   Memo      { get; set; } = "";
        public bool     IsAuto    { get; set; }       // 출퇴근 자동 기록
        public string   EntryId   { get; set; } = "";
    }

    public class MaintenanceLog
    {
        public string   Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string   VehicleId { get; set; } = "";
        public DateTime Date      { get; set; } = DateTime.Today;
        public string   Owner     { get; set; } = Owners.Joint;
        public int      Odometer  { get; set; }
        public string   Item      { get; set; } = "엔진오일";
        public string   Shop      { get; set; } = "";
        public decimal  Amount    { get; set; }
        public int      NextOdometer { get; set; }    // 다음 교체 km
        public DateTime? NextDate { get; set; }       // 다음 교체 날짜
        public string   Memo      { get; set; } = "";
        public string   EntryId   { get; set; } = "";
    }
}

namespace HomeManager.Transaction.Models
{
    /// <summary>보유 주식 (수량 × 실시간 시세 = 평가금액)</summary>
    public class StockHolding
    {
        public string  Id          { get; set; } = Guid.NewGuid().ToString("N");
        public string  Owner       { get; set; } = Owners.Joint;
        public string  Name        { get; set; } = "";       // 종목명 (예: 삼성전자, 애플)
        public string  Code        { get; set; } = "";       // 종목코드 (005930, AAPL)
        public string  ReutersCode { get; set; } = "";       // 시세 조회용 (005930, AAPL.O)
        public string  Nation      { get; set; } = "KOR";    // KOR / USA ...
        public string  Market      { get; set; } = "";       // 코스피, 나스닥 ...
        public string  Currency    { get; set; } = "KRW";
        public decimal Quantity    { get; set; }
        public decimal AvgPrice    { get; set; }             // 평균 매수가 (해당 통화)
        public string  AccountId   { get; set; } = "";       // 증권 계좌 (선택)
        public string  Memo        { get; set; } = "";
        // 마지막 시세 (앱 켜면 다시 받아옴)
        public decimal LastPrice   { get; set; }
        public decimal ChangePct   { get; set; }
        public DateTime? PriceTime { get; set; }
        public string  MarketStatus { get; set; } = "";
    }
}
