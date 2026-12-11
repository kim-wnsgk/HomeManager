using HomeManager.Transaction.Models;

namespace HomeManager.Travel
{
    // ═════════════════════════════════════════════════════════════════
    //  우리 여행 기록 — 여행마다 날짜별 일정 · 준비물 · 예약 · 비용(가계부 연결) · 후기
    //  파일 하나(travel.json). 목록마다 Id로 합쳐짐(동기화). PC 전용 화면
    // ═════════════════════════════════════════════════════════════════
    public class TravelData
    {
        public List<Trip> Trips { get; set; } = new();
    }

    public class Trip
    {
        public string    Id          { get; set; } = Guid.NewGuid().ToString("N");
        public string    Title       { get; set; } = "";
        public string    Emoji       { get; set; } = "✈️";
        /// <summary>국내 / 해외</summary>
        public string    Region      { get; set; } = TravelLogic.Domestic;
        /// <summary>해외일 때 나라 (예: 일본)</summary>
        public string    Country     { get; set; } = "";
        /// <summary>대표 여행지 (예: 제주, 오사카)</summary>
        public string    Destination { get; set; } = "";
        /// <summary>들른 도시·지역 (쉼표로)</summary>
        public string    Cities      { get; set; } = "";
        /// <summary>날짜가 없으면 '가고 싶은 곳'</summary>
        public DateTime? Start       { get; set; }
        public DateTime? End         { get; set; }
        public string    Companions  { get; set; } = "둘이서";
        public string    Theme       { get; set; } = "";
        public decimal   Budget      { get; set; }
        public List<TripStop>    Stops    { get; set; } = new();
        public List<TripDayNote> DayNotes { get; set; } = new();
        public List<TripCheck>   Checks   { get; set; } = new();
        public List<TripBooking> Bookings { get; set; } = new();
        public List<TripCost>    Costs    { get; set; } = new();
        /// <summary>이 여행에 쓴 가계부 지출 (내역 Id)</summary>
        public List<string> EntryIds { get; set; } = new();
        // ── 후기 ──
        public int       Hearts      { get; set; }
        public string    BestHusband { get; set; } = "";
        public string    BestWife    { get; set; } = "";
        public string    Review      { get; set; } = "";
        public bool      Again       { get; set; }
        /// <summary>사진 폴더 (이 PC의 경로 — 다른 PC에는 없을 수 있음)</summary>
        public string    PhotoFolder { get; set; } = "";
        /// <summary>일정에 넣었으면 그 일정 Id</summary>
        public string    ScheduleId  { get; set; } = "";
        public string    By          { get; set; } = "공동";
        public DateTime  CreatedAt   { get; set; } = DateTime.Now;
    }

    /// <summary>일정 한 칸 (몇 일차 · 몇 시 · 어디서 · 무엇을)</summary>
    public class TripStop
    {
        public string  Id     { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>1부터. 0 = 날짜 안 정함</summary>
        public int     Day    { get; set; } = 1;
        public string  Time   { get; set; } = "";
        public string  Place  { get; set; } = "";
        public string  Kind   { get; set; } = "관광";
        public string  Memo   { get; set; } = "";
        public decimal Cost   { get; set; }
        public int     Hearts { get; set; }
        public bool    Done   { get; set; }
    }

    /// <summary>그날의 한 줄 기록</summary>
    public class TripDayNote
    {
        public string Id   { get; set; } = Guid.NewGuid().ToString("N");
        public int    Day  { get; set; }
        public string Text { get; set; } = "";
    }

    public class TripCheck
    {
        public string Id    { get; set; } = Guid.NewGuid().ToString("N");
        public string Text  { get; set; } = "";
        public string Group { get; set; } = "기타";
        public string Who   { get; set; } = "공동";
        public bool   Done  { get; set; }
    }

    public class TripBooking
    {
        public string    Id       { get; set; } = Guid.NewGuid().ToString("N");
        public string    Kind     { get; set; } = "숙소";
        public string    Name     { get; set; } = "";
        public DateTime? Date     { get; set; }
        public string    Time     { get; set; } = "";
        /// <summary>예약 번호·확인 코드</summary>
        public string    Code     { get; set; } = "";
        public decimal   Price    { get; set; }
        /// <summary>무료 취소 마감</summary>
        public DateTime? CancelBy { get; set; }
        public string    Memo     { get; set; } = "";
        /// <summary>'비용에 넣기'로 만든 비용 Id (두 번 안 들어가게)</summary>
        public string    CostId   { get; set; } = "";
    }

    /// <summary>가계부에 안 적은 돈 (현금·현지 결제 등)</summary>
    public class TripCost
    {
        public string    Id     { get; set; } = Guid.NewGuid().ToString("N");
        public string    Kind   { get; set; } = "식비";
        public string    Name   { get; set; } = "";
        public decimal   Amount { get; set; }
        public string    Who    { get; set; } = "공동";
        public DateTime? Date   { get; set; }
    }

    public record TripCostLine(string Kind, string Name, decimal Amount, DateTime? Date, string Source, string Id);
    public record KindSum(string Kind, decimal Amount, double Ratio);
    public record PlaceCount(string Name, int Trips, int Nights, bool Overseas);

    public class TravelStats
    {
        public int Done { get; set; }
        public int Nights { get; set; }
        public int Days { get; set; }
        public int Overseas { get; set; }
        public int Countries { get; set; }
        public decimal Spent { get; set; }
        public decimal PerNight { get; set; }
        public Trip? Longest { get; set; }
        public Trip? Loved { get; set; }
        public Trip? Next { get; set; }
        public List<PlaceCount> Places { get; set; } = new();
        public List<(int Year, int Count, int Nights)> Years { get; set; } = new();
    }

    public static class TravelLogic
    {
        public const string FileName = "travel.json";
        public const string Domestic = "국내", Abroad = "해외";
        public const string StWish = "가고 싶은 곳", StSoon = "다가오는 여행", StNow = "여행 중", StDone = "다녀온 여행";

        public static readonly string[] Emojis = { "✈️", "🏝️", "🏔️", "🏙️", "🌸", "🍁", "⛄", "🏕️", "🚗", "🚄", "🛳️", "♨️", "🎡", "🍜", "💍" };
        public static readonly string[] Themes = { "휴양", "관광", "맛집", "자연·트레킹", "캠핑", "액티비티", "호캉스", "가족 방문", "신혼여행", "기념일" };
        public static readonly string[] CompanionList = { "둘이서", "가족과", "친구들과", "양가 부모님과", "혼자" };
        public static readonly string[] StopKinds = { "관광", "식사", "카페", "숙소", "이동", "쇼핑", "체험", "휴식", "기타" };
        public static readonly string[] BookingKinds = { "항공", "숙소", "렌터카", "기차·버스", "투어·입장권", "식당", "보험", "기타" };
        public static readonly string[] CostKinds = { "항공", "숙소", "교통", "식비", "관광·체험", "쇼핑·기념품", "기타" };
        public static readonly string[] CheckGroups = { "서류", "옷", "전자기기", "세면·건강", "기타" };

        public static string StopIcon(string k) => k switch
        {
            "관광" => "📸", "식사" => "🍽️", "카페" => "☕", "숙소" => "🛏️", "이동" => "🚗", "쇼핑" => "🛍️", "체험" => "🎟️", "휴식" => "🌿", _ => "📍",
        };
        public static string BookingIcon(string k) => k switch
        {
            "항공" => "✈️", "숙소" => "🏨", "렌터카" => "🚙", "기차·버스" => "🚄", "투어·입장권" => "🎫", "식당" => "🍽️", "보험" => "🛡️", _ => "📌",
        };
        public static string KindColor(string k) => k switch
        {
            "항공" => "#3D63DD", "숙소" => "#7C4DDB", "교통" => "#0C8599", "식비" => "#E8590C", "관광·체험" => "#12A26B", "쇼핑·기념품" => "#D6336C", _ => "#868E96",
        };

        // ── 상태 ──
        public static string Status(Trip t, DateTime today)
        {
            if (t.Start is not { } s) return StWish;
            var e = (t.End ?? s).Date;
            if (s.Date > today.Date) return StSoon;
            return e >= today.Date ? StNow : StDone;
        }
        public static int DayCount(Trip t) => t.Start is { } s ? Math.Max(1, ((t.End ?? s).Date - s.Date).Days + 1) : 0;
        public static int Nights(Trip t) => Math.Max(0, DayCount(t) - 1);
        public static string LengthText(Trip t) => t.Start == null ? "" : DayCount(t) == 1 ? "당일" : $"{Nights(t)}박 {DayCount(t)}일";
        public static DateTime? DayDate(Trip t, int day) => t.Start is { } s && day >= 1 ? s.Date.AddDays(day - 1) : null;
        public static string DateRange(Trip t)
        {
            if (t.Start is not { } s) return "날짜 미정";
            var e = (t.End ?? s).Date;
            var f = s.Year == DateTime.Today.Year ? "M.d (ddd)" : "yyyy.M.d (ddd)";
            return e == s.Date ? s.ToString(f) : $"{s.ToString(f)} ~ {e.ToString(e.Year == s.Year ? "M.d (ddd)" : "yyyy.M.d (ddd)")}";
        }
        public static string DDay(Trip t, DateTime today)
        {
            var st = Status(t, today);
            if (st == StSoon) { var n = (t.Start!.Value.Date - today.Date).Days; return n == 1 ? "내일 출발" : $"D-{n}"; }
            if (st == StNow) return $"여행 {(today.Date - t.Start!.Value.Date).Days + 1}일째";
            if (st == StDone) { var d = (today.Date - (t.End ?? t.Start!.Value).Date).Days; return d < 30 ? $"{d}일 전" : d < 365 ? $"{d / 30}달 전" : $"{d / 365}년 전"; }
            return "";
        }
        public static string PlaceText(Trip t) =>
            string.Join(" · ", new[] { t.Region == Abroad ? t.Country : "", t.Destination }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());

        // ── 일정 ──
        public static IEnumerable<TripStop> StopsOf(Trip t, int day) =>
            t.Stops.Where(s => s.Day == day).OrderBy(s => string.IsNullOrWhiteSpace(s.Time) ? "99" : s.Time).ThenBy(s => t.Stops.IndexOf(s));
        public static string NoteOf(Trip t, int day) => t.DayNotes.FirstOrDefault(n => n.Day == day)?.Text ?? "";
        public static void SetNote(Trip t, int day, string text)
        {
            var n = t.DayNotes.FirstOrDefault(x => x.Day == day);
            if (string.IsNullOrWhiteSpace(text)) { if (n != null) t.DayNotes.Remove(n); return; }
            if (n == null) t.DayNotes.Add(new TripDayNote { Day = day, Text = text.Trim() }); else n.Text = text.Trim();
        }
        /// <summary>"930", "9:30", "21시" → "09:30" (못 읽으면 그대로)</summary>
        public static string NormalizeTime(string s)
        {
            s = (s ?? "").Trim().Replace("시", ":").Replace("분", "").Replace(" ", "");
            if (s == "") return "";
            var parts = s.Split(':', StringSplitOptions.RemoveEmptyEntries);
            int h, m = 0;
            if (parts.Length == 1 && parts[0].All(char.IsDigit))
            {
                var d = parts[0];
                if (d.Length <= 2) h = int.Parse(d); else { h = int.Parse(d[..^2]); m = int.Parse(d[^2..]); }
            }
            else if (parts.Length == 2 && int.TryParse(parts[0], out h) && int.TryParse(parts[1], out m)) { }
            else return s;
            return h is >= 0 and < 24 && m is >= 0 and < 60 ? $"{h:00}:{m:00}" : s;
        }

        // ── 준비물 ──
        public static readonly (string Group, string Text)[] PackDomestic =
        {
            ("서류", "신분증"), ("서류", "예약 확인 (숙소·렌터카)"), ("서류", "운전면허증"),
            ("옷", "갈아입을 옷"), ("옷", "잠옷"), ("옷", "속옷·양말"), ("옷", "겉옷"), ("옷", "편한 신발"),
            ("전자기기", "휴대폰 충전기"), ("전자기기", "보조배터리"),
            ("세면·건강", "세면도구"), ("세면·건강", "화장품·선크림"), ("세면·건강", "상비약"),
            ("기타", "우산"), ("기타", "선글라스"),
        };
        public static readonly (string Group, string Text)[] PackAbroad =
        {
            ("서류", "여권 (유효기간 6개월 이상)"), ("서류", "항공권 (전자 티켓)"), ("서류", "숙소 예약 확인"), ("서류", "여행자 보험"),
            ("서류", "환전 · 해외 결제 카드"), ("서류", "국제운전면허증 (운전할 때)"),
            ("옷", "갈아입을 옷"), ("옷", "잠옷"), ("옷", "속옷·양말"), ("옷", "겉옷"), ("옷", "편한 신발"),
            ("전자기기", "휴대폰 충전기"), ("전자기기", "보조배터리 (기내 반입)"), ("전자기기", "멀티 어댑터"), ("전자기기", "유심·eSIM·포켓와이파이"),
            ("세면·건강", "세면도구"), ("세면·건강", "화장품·선크림"), ("세면·건강", "상비약"),
            ("기타", "목베개"), ("기타", "볼펜 (입국 신고서)"), ("기타", "우산"),
        };
        /// <summary>기본 준비물 넣기 (이미 있는 건 빼고). 넣은 수</summary>
        public static int AddPacking(Trip t)
        {
            var have = t.Checks.Select(c => c.Text).ToHashSet();
            var add = (t.Region == Abroad ? PackAbroad : PackDomestic).Where(p => !have.Contains(p.Text)).ToList();
            foreach (var (g, x) in add) t.Checks.Add(new TripCheck { Group = g, Text = x });
            return add.Count;
        }

        // ── 비용 ──
        /// <summary>가계부 분류 → 여행 비용 종류</summary>
        public static string KindOfCategory(string cat, string desc = "") => cat switch
        {
            _ when desc.Contains("항공") || desc.Contains("에어") => "항공",
            _ when desc.Contains("호텔") || desc.Contains("숙소") || desc.Contains("펜션") || desc.Contains("리조트") || desc.Contains("에어비앤비") => "숙소",
            "교통" or "자동차/주유" or "주유" => "교통",
            "식비" or "외식/배달" or "카페/간식" => "식비",
            "문화/여가" => "관광·체험",
            "쇼핑/의류" or "생활용품" or "경조사/선물" => "쇼핑·기념품",
            _ => "기타",
        };
        public static List<TripCostLine> CostLines(Trip t, LedgerData ledger)
        {
            var list = ledger.Entries.Where(e => t.EntryIds.Contains(e.Id) && e.Type == EntryTypes.Expense)
                .Select(e => new TripCostLine(KindOfCategory(e.Category, e.Description), string.IsNullOrWhiteSpace(e.Description) ? e.Category : e.Description, e.Amount, e.Date, "가계부", e.Id))
                .Concat(t.Costs.Select(c => new TripCostLine(c.Kind, c.Name == "" ? c.Kind : c.Name, c.Amount, c.Date, "직접", c.Id)))
                .ToList();
            return list.OrderBy(l => l.Date ?? DateTime.MaxValue).ToList();
        }
        public static decimal Spent(Trip t, LedgerData ledger) => CostLines(t, ledger).Sum(l => l.Amount);
        public static List<KindSum> ByKind(Trip t, LedgerData ledger)
        {
            var lines = CostLines(t, ledger);
            var max = lines.GroupBy(l => l.Kind).Select(g => g.Sum(l => l.Amount)).DefaultIfEmpty(0).Max();
            return lines.GroupBy(l => l.Kind).Select(g => new KindSum(g.Key, g.Sum(l => l.Amount), max == 0 ? 0 : (double)(g.Sum(l => l.Amount) / max)))
                .OrderByDescending(k => k.Amount).ToList();
        }
        /// <summary>연결할 만한 가계부 지출: 여행 기간(±1일) + 그 전 90일 안의 '여행' 분류·항공·숙소</summary>
        public static List<LedgerEntry> Candidates(Trip t, LedgerData ledger)
        {
            if (t.Start is not { } s) return new();
            var e = (t.End ?? s).Date;
            return ledger.Entries.Where(x => x.Type == EntryTypes.Expense && !t.EntryIds.Contains(x.Id) &&
                    (x.Date.Date >= s.Date.AddDays(-1) && x.Date.Date <= e.AddDays(1) ||
                     x.Date.Date >= s.Date.AddDays(-90) && x.Date.Date < s.Date && (x.Category == "여행" || KindOfCategory(x.Category, x.Description) is "항공" or "숙소")))
                .OrderBy(x => x.Date).ThenByDescending(x => x.Amount).ToList();
        }
        /// <summary>예약 금액을 비용으로 (한 번만)</summary>
        public static TripCost? CostFromBooking(Trip t, TripBooking b)
        {
            if (b.Price <= 0 || (b.CostId != "" && t.Costs.Any(c => c.Id == b.CostId))) return null;
            var kind = b.Kind switch { "항공" => "항공", "숙소" => "숙소", "렌터카" or "기차·버스" => "교통", "투어·입장권" => "관광·체험", "식당" => "식비", _ => "기타" };
            var c = new TripCost { Kind = kind, Name = b.Name == "" ? b.Kind : b.Name, Amount = b.Price, Date = b.Date };
            t.Costs.Add(c); b.CostId = c.Id;
            return c;
        }

        // ── 통계 ──
        public static TravelStats Stats(TravelData d, LedgerData ledger, DateTime today)
        {
            var done = d.Trips.Where(t => Status(t, today) == StDone).ToList();
            var st = new TravelStats
            {
                Done = done.Count,
                Nights = done.Sum(Nights),
                Days = done.Sum(DayCount),
                Overseas = done.Count(t => t.Region == Abroad),
                Countries = done.Where(t => t.Region == Abroad && t.Country != "").Select(t => t.Country.Trim()).Distinct().Count(),
                Spent = done.Sum(t => Spent(t, ledger)),
                Longest = done.OrderByDescending(DayCount).ThenByDescending(t => t.Start).FirstOrDefault(),
                Loved = done.Where(t => t.Hearts > 0).OrderByDescending(t => t.Hearts).ThenByDescending(t => t.Start).FirstOrDefault(),
                Next = d.Trips.Where(t => Status(t, today) is StSoon or StNow).OrderBy(t => t.Start).FirstOrDefault(),
            };
            var paidNights = done.Where(t => Nights(t) > 0 && Spent(t, ledger) > 0).ToList();
            st.PerNight = paidNights.Sum(Nights) == 0 ? 0 : Math.Round(paidNights.Sum(t => Spent(t, ledger)) / paidNights.Sum(Nights) / 1000) * 1000;
            st.Places = done.Where(t => t.Destination.Trim() != "")
                .GroupBy(t => t.Destination.Trim())
                .Select(g => new PlaceCount(g.Key, g.Count(), g.Sum(Nights), g.Any(t => t.Region == Abroad)))
                .OrderByDescending(p => p.Trips).ThenByDescending(p => p.Nights).ToList();
            st.Years = done.GroupBy(t => t.Start!.Value.Year).OrderByDescending(g => g.Key)
                .Select(g => (g.Key, g.Count(), g.Sum(Nights))).ToList();
            return st;
        }

        /// <summary>일정(schedule)의 '여행' 중 아직 여행 기록이 없는 것</summary>
        public static List<HomeManager.Schedule.ViewModels.ScheduleItem> Importable(TravelData d, HomeManager.Schedule.ViewModels.ScheduleData s) =>
            s.Items.Where(i => i.Category == "여행" && i.Id != "" && !d.Trips.Any(t => t.ScheduleId == i.Id))
                .OrderByDescending(i => i.StartDate).ToList();
        public static Trip FromSchedule(HomeManager.Schedule.ViewModels.ScheduleItem i) => new()
        {
            Title = i.Title, Destination = i.Place, Start = i.StartDate.Date, End = (i.EndDate < i.StartDate ? i.StartDate : i.EndDate).Date,
            ScheduleId = i.Id, By = i.Owner == "" ? "공동" : i.Owner,
        };
    }
}
