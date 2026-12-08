using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Together
{
    // ═════════════════════════════════════════════════════════════════
    //  '우리 둘' — 서로에게 부탁 · 사고 싶은 것과 상의 · 큰 지출 확인 · 데이트·추억
    //  파일 하나(together.json)를 PC·폰·맥이 같이 씀. 목록마다 Id로 합쳐짐(동기화)
    // ═════════════════════════════════════════════════════════════════
    public class TogetherData
    {
        public List<TogetherRequest> Requests { get; set; } = new();
        public List<TogetherWish> Wishes { get; set; } = new();
        public List<TogetherMemory> Memories { get; set; } = new();
        /// <summary>큰 지출을 상대가 확인함 (Id = 가계부 내역 Id → 둘이 동시에 눌러도 하나로 합쳐짐)</summary>
        public List<SpendCheck> SpendChecks { get; set; } = new();
        /// <summary>이 금액 이상 지출은 상대에게 '확인해 주세요' (0이면 끔)</summary>
        public decimal BigSpend { get; set; } = 300000;
        /// <summary>이 날부터의 지출만 확인 요청 (켠 날 — 예전 내역까지 다 묻지 않게)</summary>
        public DateTime? BigSpendSince { get; set; }
    }

    /// <summary>서로에게 부탁</summary>
    public class TogetherRequest
    {
        public string    Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string    From      { get; set; } = "남편";
        public string    To        { get; set; } = "아내";
        public string    Text      { get; set; } = "";
        public DateTime? Due       { get; set; }
        public bool      Done      { get; set; }
        public DateTime? DoneAt    { get; set; }
        /// <summary>했다고 하면서 남긴 한마디 (선택)</summary>
        public string    Reply     { get; set; } = "";
        public DateTime  CreatedAt { get; set; } = DateTime.Now;
    }

    /// <summary>사고 싶은 것 (혼자 적어두기 → 상의 요청 → 상대가 좋아요/보류 → 샀어요)</summary>
    public class TogetherWish
    {
        public string    Id         { get; set; } = Guid.NewGuid().ToString("N");
        public string    Owner      { get; set; } = "남편";   // 갖고 싶은 사람
        public string    Name       { get; set; } = "";
        public decimal   Price      { get; set; }
        public string    Link       { get; set; } = "";
        public string    Memo       { get; set; } = "";
        public string    Status     { get; set; } = WishStatus.Noted;
        /// <summary>상대의 한마디 ("이번 달은 참자" 등)</summary>
        public string    Answer     { get; set; } = "";
        public DateTime? AskedAt    { get; set; }
        public DateTime? AnsweredAt { get; set; }
        public DateTime? BoughtAt   { get; set; }
        /// <summary>샀을 때 가계부에 적은 내역 (선택)</summary>
        public string    EntryId    { get; set; } = "";
        public DateTime  CreatedAt  { get; set; } = DateTime.Now;
    }

    public static class WishStatus
    {
        public const string Noted = "적어둠", Asked = "상의 중", Ok = "좋아요", Hold = "보류", Bought = "샀어요";
        public static readonly string[] List = { Noted, Asked, Ok, Hold, Bought };
        public static string Color(string s) => s switch
        {
            Asked => "#F08C00", Ok => "#12A26B", Hold => "#8A93A0", Bought => "#3D63DD", _ => "#6B7280",
        };
        public static string Bg(string s) => s switch
        {
            Asked => "#FFF3E0", Ok => "#E6F6EF", Hold => "#F1F3F6", Bought => "#EDF2FE", _ => "#F1F3F6",
        };
    }

    /// <summary>데이트·추억 (IsPlan이면 '가고 싶은 곳')</summary>
    public class TogetherMemory
    {
        public string    Id        { get; set; } = Guid.NewGuid().ToString("N");
        public bool      IsPlan    { get; set; }
        public DateTime? Date      { get; set; }
        public string    Title     { get; set; } = "";
        public string    Place     { get; set; } = "";
        public string    Kind      { get; set; } = "데이트";
        public int       Hearts    { get; set; }          // 0~5
        public string    Note      { get; set; } = "";
        /// <summary>그날 쓴 돈: 가계부 내역 Id들</summary>
        public List<string> EntryIds { get; set; } = new();
        /// <summary>누가 적었나 (가고 싶은 곳은 누가 가고 싶은지)</summary>
        public string    By        { get; set; } = "공동";
        public DateTime  CreatedAt { get; set; } = DateTime.Now;
    }

    public static class MemoryKinds
    {
        public static readonly string[] List = { "데이트", "맛집", "여행", "기념일", "공연·전시", "운동·산책", "가족", "기타" };
        public static string Icon(string k) => k switch
        {
            "데이트" => "💑", "맛집" => "🍽️", "여행" => "✈️", "기념일" => "🎉", "공연·전시" => "🎭", "운동·산책" => "🚶", "가족" => "👨‍👩‍👧", _ => "📍",
        };
    }

    public class SpendCheck
    {
        public string   Id        { get; set; } = "";     // 가계부 내역 Id
        public string   CheckedBy { get; set; } = "";
        public DateTime CheckedAt { get; set; } = DateTime.Now;
        public string   Note      { get; set; } = "";
    }

    /// <summary>'우리 둘' 규칙 (PC·폰·맥 공용)</summary>
    public static class TogetherLogic
    {
        public const string FileName = "together.json";
        public static string Other(string me) => me == "아내" ? "남편" : "아내";
        /// <summary>받침에 맞는 조사: 남편이 / 아내가</summary>
        public static string Ga(string name) => name + (HasBatchim(name) ? "이" : "가");
        private static bool HasBatchim(string s) => s.Length > 0 && s[^1] is var c && c >= 0xAC00 && c <= 0xD7A3 && (c - 0xAC00) % 28 != 0;

        // ── 부탁 ──
        public static IEnumerable<TogetherRequest> ForMe(TogetherData d, string me) =>
            d.Requests.Where(r => !r.Done && r.To == me).OrderBy(r => r.Due ?? DateTime.MaxValue).ThenBy(r => r.CreatedAt);
        public static IEnumerable<TogetherRequest> FromMe(TogetherData d, string me) =>
            d.Requests.Where(r => !r.Done && r.From == me).OrderBy(r => r.Due ?? DateTime.MaxValue).ThenBy(r => r.CreatedAt);
        public static IEnumerable<TogetherRequest> DoneRecent(TogetherData d, int take = 30) =>
            d.Requests.Where(r => r.Done).OrderByDescending(r => r.DoneAt ?? r.CreatedAt).Take(take);
        public static string DueText(DateTime? due)
        {
            if (due is not { } d) return "";
            var n = (d.Date - DateTime.Today).Days;
            return n switch { 0 => "오늘까지", 1 => "내일까지", < 0 => $"{-n}일 지남", _ => $"{d:M'/'d (ddd)}까지" };
        }
        public static bool IsLate(TogetherRequest r) => !r.Done && r.Due is { } d && d.Date < DateTime.Today;
        public static void MarkDone(TogetherRequest r, bool done, string reply = "")
        {
            r.Done = done; r.DoneAt = done ? DateTime.Now : null;
            if (done && reply != "") r.Reply = reply;
            if (!done) r.Reply = "";
        }

        // ── 사고 싶은 것 ──
        /// <summary>상대가 나에게 상의를 요청한 것 (내가 답해야 함)</summary>
        public static IEnumerable<TogetherWish> AskedToMe(TogetherData d, string me) =>
            d.Wishes.Where(w => w.Status == WishStatus.Asked && w.Owner != me).OrderBy(w => w.AskedAt ?? w.CreatedAt);
        public static IEnumerable<TogetherWish> Mine(TogetherData d, string me) => Sorted(d.Wishes.Where(w => w.Owner == me));
        public static IEnumerable<TogetherWish> Theirs(TogetherData d, string me) => Sorted(d.Wishes.Where(w => w.Owner != me && !(w.Status == WishStatus.Asked)));
        private static IEnumerable<TogetherWish> Sorted(IEnumerable<TogetherWish> q) =>
            q.OrderBy(w => w.Status == WishStatus.Bought ? 1 : 0).ThenByDescending(w => w.BoughtAt ?? w.AnsweredAt ?? w.AskedAt ?? w.CreatedAt);
        public static void Ask(TogetherWish w) { w.Status = WishStatus.Asked; w.AskedAt = DateTime.Now; w.Answer = ""; w.AnsweredAt = null; }
        public static void AnswerWish(TogetherWish w, bool ok, string answer)
        { w.Status = ok ? WishStatus.Ok : WishStatus.Hold; w.Answer = answer.Trim(); w.AnsweredAt = DateTime.Now; }
        public static void Bought(TogetherWish w, string entryId = "")
        { w.Status = WishStatus.Bought; w.BoughtAt = DateTime.Now; if (entryId != "") w.EntryId = entryId; }

        // ── 큰 지출 확인 ──
        /// <summary>내가 확인해야 할 큰 지출: 상대(또는 공동) 지출 중 기준 금액 이상, 켠 날 이후, 최근 45일, 아직 확인 안 한 것 (고정·대출 납입 제외)</summary>
        public static List<LedgerEntry> SpendsToCheck(TogetherData d, LedgerData ledger, string me)
        {
            if (d.BigSpend <= 0) return new();
            var since = (d.BigSpendSince ?? DateTime.Today).Date;
            var from = DateTime.Today.AddDays(-45);
            if (since < from) since = from;
            var checkedIds = d.SpendChecks.Select(c => c.Id).ToHashSet();
            return ledger.Entries
                .Where(e => e.Type == EntryTypes.Expense && e.Amount >= d.BigSpend && e.Date.Date >= since && e.Owner != me && !checkedIds.Contains(e.Id)
                            && string.IsNullOrEmpty(e.RecurringId) && string.IsNullOrEmpty(e.LoanId))   // 고정 항목·대출 납입처럼 정해진 지출은 묻지 않음
                .OrderByDescending(e => e.Date).ToList();
        }
        public static void CheckSpend(TogetherData d, string entryId, string me, string note = "")
        {
            if (d.SpendChecks.Any(c => c.Id == entryId)) return;
            d.SpendChecks.Add(new SpendCheck { Id = entryId, CheckedBy = me, Note = note.Trim() });
        }
        /// <summary>오래된 확인 기록 정리 (내역이 지워졌거나 1년 지난 것)</summary>
        public static int Prune(TogetherData d, LedgerData ledger)
        {
            var ids = ledger.Entries.Select(e => e.Id).ToHashSet();
            return d.SpendChecks.RemoveAll(c => !ids.Contains(c.Id) && c.CheckedAt < DateTime.Now.AddDays(-30) || c.CheckedAt < DateTime.Now.AddYears(-1));
        }

        // ── 추억 ──
        public static IEnumerable<TogetherMemory> Plans(TogetherData d) => d.Memories.Where(m => m.IsPlan).OrderBy(m => m.Date ?? DateTime.MaxValue).ThenBy(m => m.CreatedAt);
        public static IEnumerable<TogetherMemory> Past(TogetherData d) => d.Memories.Where(m => !m.IsPlan).OrderByDescending(m => m.Date ?? m.CreatedAt);
        public static decimal Cost(TogetherMemory m, LedgerData ledger) =>
            m.EntryIds.Count == 0 ? 0 : ledger.Entries.Where(e => m.EntryIds.Contains(e.Id) && e.Type == EntryTypes.Expense).Sum(e => e.Amount);
        /// <summary>그날(±1일) 지출 — 추억에 연결할 후보</summary>
        public static List<LedgerEntry> CandidateEntries(LedgerData ledger, DateTime date) =>
            ledger.Entries.Where(e => e.Type == EntryTypes.Expense && Math.Abs((e.Date.Date - date.Date).Days) <= 1)
                .OrderBy(e => e.Date).ThenByDescending(e => e.Amount).ToList();
        public static string HeartText(int n) => n <= 0 ? "" : new string('♥', Math.Min(5, n));
        public static void MarkVisited(TogetherMemory m, DateTime date) { m.IsPlan = false; m.Date = date.Date; }

        // ── 할 일 숫자 (메뉴 배지) ──
        public static int PendingCount(TogetherData d, LedgerData ledger, string me) =>
            ForMe(d, me).Count() + AskedToMe(d, me).Count() + SpendsToCheck(d, ledger, me).Count;
        public static string PendingSummary(TogetherData d, LedgerData ledger, string me)
        {
            var parts = new List<string>();
            var r = ForMe(d, me).Count(); if (r > 0) parts.Add($"받은 부탁 {r}");
            var w = AskedToMe(d, me).Count(); if (w > 0) parts.Add($"상의 요청 {w}");
            var s = SpendsToCheck(d, ledger, me).Count; if (s > 0) parts.Add($"큰 지출 확인 {s}");
            return string.Join(" · ", parts);
        }

        /// <summary>처음 열 때: 큰 지출 확인 시작일을 오늘로 (예전 내역까지 묻지 않게). 바뀌었으면 true</summary>
        public static bool FixUp(TogetherData d)
        {
            bool changed = false;
            if (d.BigSpendSince == null) { d.BigSpendSince = DateTime.Today; changed = true; }
            foreach (var m in d.Memories.Where(m => m.EntryIds == null)) { m.EntryIds = new(); changed = true; }
            return changed;
        }
    }
}
