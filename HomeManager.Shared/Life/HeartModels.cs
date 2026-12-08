namespace HomeManager.Together
{
    // ═════════════════════════════════════════════════════════════════
    //  '우리 둘'의 마음 나누기 — 오늘의 질문 · 마음 쪽지(타임캡슐 포함) · 데이트 뽑기
    //  hearts.json (변경 기록에는 안 남김: 답·편지 내용이 미리 보이지 않게, 일기와 같음)
    // ═════════════════════════════════════════════════════════════════
    public class HeartData
    {
        public List<HeartAnswer> Answers { get; set; } = new();
        public List<HeartNote> Notes { get; set; } = new();
    }

    /// <summary>오늘의 질문에 한 사람이 쓴 답 (Day = "yyyy-MM-dd")</summary>
    public class HeartAnswer
    {
        public string   Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string   Day       { get; set; } = "";
        public string   Author    { get; set; } = "남편";
        public string   Body      { get; set; } = "";
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    /// <summary>마음 쪽지. OpenOn이 있으면 타임캡슐 (그날이 되어야 열 수 있음)</summary>
    public class HeartNote
    {
        public string    Id        { get; set; } = Guid.NewGuid().ToString("N");
        public string    From      { get; set; } = "남편";
        public string    To        { get; set; } = "아내";
        public string    Kind      { get; set; } = "사랑해";
        public string    Body      { get; set; } = "";
        public DateTime? OpenOn    { get; set; }
        public DateTime? OpenedAt  { get; set; }
        public bool      Liked     { get; set; }
        public DateTime  CreatedAt { get; set; } = DateTime.Now;
    }

    public static class HeartLogic
    {
        public const string FileName = "hearts.json";
        public static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd");

        // ── 오늘의 질문 ──
        public static readonly string[] Questions =
        {
            "우리가 처음 만난 날, 나의 첫인상은 어땠어?", "요즘 나한테 제일 고마웠던 순간은?", "나랑 꼭 다시 가고 싶은 곳은?",
            "내가 해 준 음식 중에 제일 맛있었던 건?", "10년 뒤 우리는 어떤 모습일 것 같아?", "나의 어떤 점이 제일 좋아?",
            "요즘 혼자 몰래 걱정하는 게 있다면?", "우리 둘만 아는 웃긴 기억 하나만!", "오늘 하루 중 가장 좋았던 순간은?",
            "내가 어떤 말을 해 줄 때 제일 힘이 나?", "같이 배워 보고 싶은 게 있다면?", "우리 집에 꼭 있었으면 하는 물건은?",
            "나랑 연애하면서 처음 설렜던 순간은?", "이번 주말에 둘이 뭐 하고 싶어?", "내가 아플 때 해 줬으면 하는 것은?",
            "어릴 때 꿈은 뭐였어?", "우리 노래를 하나 고른다면?", "나에게 하고 싶었는데 못 한 말이 있다면?",
            "제일 기억에 남는 우리 여행은?", "결혼하고 꼭 지키고 싶은 약속 하나는?", "요즘 나한테 서운했던 거 있어? (솔직하게!)",
            "내가 가장 멋있어(예뻐) 보였던 순간은?", "돈 걱정 없다면 같이 하고 싶은 것은?", "우리 아이가 생긴다면 닮았으면 하는 내 모습은?",
            "나랑 싸우고 나서 화해하고 싶을 때는 어떻게 해 줬으면 좋겠어?", "올해 꼭 이루고 싶은 것 하나는?", "가장 좋아하는 우리 사진은?",
            "나를 동물에 비유한다면?", "우리 기념일에 하고 싶은 이벤트는?", "요즘 빠져 있는 것은?",
            "내가 몰랐을 것 같은 너의 비밀 하나!", "둘이 같이 늙어 가면 제일 기대되는 건?", "오늘 나한테 칭찬 하나 해 줘!",
            "스트레스 받을 때 내가 해 줬으면 하는 건?", "우리 집 가훈을 정한다면?", "가장 행복했던 하루를 고른다면?",
            "나에게 배우고 싶은 점은?", "하루 동안 서로 바뀐다면 뭘 해 보고 싶어?", "우리 둘의 공통점 하나와 다른 점 하나는?",
            "내 잠버릇이나 습관 중에 귀여운 건?", "같이 보고 싶은 영화나 드라마는?", "다시 태어나도 나랑 결혼할 거야? 이유는?",
            "가장 받고 싶은 선물은?", "요즘 나 때문에 웃었던 일은?", "우리가 더 잘하고 싶은 것 하나는?",
            "부모님께 배운 것 중 우리 집에서도 하고 싶은 건?", "비 오는 날 같이 하고 싶은 것은?", "나랑 가장 해 보고 싶은 데이트는?",
            "요즘 회사(일)에서 제일 힘든 건?", "1년 전의 우리에게 한마디 한다면?", "우리만의 애칭을 새로 짓는다면?",
            "내 요리 중에 다시 먹고 싶은 건?", "같이 키우고 싶은 반려동물은?", "주말 아침에 제일 좋은 순간은?",
            "내가 꼭 고쳤으면 하는 습관 하나만 (부드럽게!)", "오늘 나한테 하고 싶은 말 한 줄!", "가장 기억에 남는 내 편지나 메시지는?",
            "우리가 처음 손잡았던 날 기억나?", "내가 해 줘서 감동받았던 일은?", "앞으로 1년 동안 같이 모으고 싶은 추억은?",
        };
        public static string QuestionFor(DateTime day)
        {
            var n = (int)(day.Date - new DateTime(2024, 1, 1)).TotalDays;
            return Questions[((n % Questions.Length) + Questions.Length) % Questions.Length];
        }
        public static HeartAnswer? AnswerOf(HeartData d, DateTime day, string who) =>
            d.Answers.FirstOrDefault(a => a.Day == DayKey(day) && a.Author == who && a.Body.Trim() != "");
        public static bool BothAnswered(HeartData d, DateTime day) =>
            AnswerOf(d, day, "남편") != null && AnswerOf(d, day, "아내") != null;
        /// <summary>오늘(또는 어제)까지 둘 다 답한 날이 이어진 수</summary>
        public static int Streak(HeartData d)
        {
            var t = DateTime.Today;
            var start = BothAnswered(d, t) ? t : t.AddDays(-1);
            int n = 0;
            while (n < 3650 && BothAnswered(d, start.AddDays(-n))) n++;
            return n;
        }
        /// <summary>지난 질문들 (둘 다 답한 날만, 최근 먼저)</summary>
        public static List<DateTime> PastDays(HeartData d, int take = 30) =>
            d.Answers.Select(a => a.Day).Distinct()
                .Select(k => DateTime.TryParse(k, out var x) ? x.Date : (DateTime?)null).Where(x => x != null).Select(x => x!.Value)
                .Where(x => x < DateTime.Today && BothAnswered(d, x)).OrderByDescending(x => x).Take(take).ToList();
        public static void SetAnswer(HeartData d, DateTime day, string who, string body)
        {
            var key = DayKey(day);
            var a = d.Answers.FirstOrDefault(x => x.Day == key && x.Author == who);
            if (a == null) { a = new HeartAnswer { Day = key, Author = who }; d.Answers.Add(a); }
            a.Body = body.Trim(); a.UpdatedAt = DateTime.Now;
        }

        // ── 마음 쪽지 · 타임캡슐 ──
        public static readonly (string Name, string Emoji, string Color)[] NoteKinds =
        {
            ("사랑해", "💗", "#DB5C8A"), ("고마워", "🙏", "#12A26B"), ("칭찬해", "👏", "#F0A500"),
            ("응원해", "💪", "#3D63DD"), ("미안해", "🥺", "#8A63D2"),
        };
        public static string EmojiOf(string kind) => NoteKinds.FirstOrDefault(k => k.Name == kind).Emoji ?? "💌";
        public static string ColorOf(string kind) => NoteKinds.FirstOrDefault(k => k.Name == kind).Color ?? "#DB5C8A";
        public static bool IsCapsule(HeartNote n) => n.OpenOn != null;
        public static bool CanOpen(HeartNote n) => n.OpenOn is not { } d || d.Date <= DateTime.Today;
        /// <summary>나한테 와서 지금 열 수 있는데 아직 안 연 쪽지</summary>
        public static List<HeartNote> Unread(HeartData d, string me) =>
            d.Notes.Where(n => n.To == me && n.OpenedAt == null && CanOpen(n)).OrderBy(n => n.OpenOn ?? n.CreatedAt).ToList();
        /// <summary>나한테 와 있지만 아직 열 날이 안 된 타임캡슐</summary>
        public static List<HeartNote> Sealed(HeartData d, string me) =>
            d.Notes.Where(n => n.To == me && !CanOpen(n)).OrderBy(n => n.OpenOn).ToList();
        public static List<HeartNote> Opened(HeartData d, string me) =>
            d.Notes.Where(n => n.To == me && n.OpenedAt != null).OrderByDescending(n => n.OpenedAt).ToList();
        public static List<HeartNote> Sent(HeartData d, string me) =>
            d.Notes.Where(n => n.From == me).OrderByDescending(n => n.CreatedAt).ToList();
        public static string OpenOnText(DateTime d)
        {
            var n = (d.Date - DateTime.Today).Days;
            return n <= 0 ? "열 수 있어요" : n == 1 ? "내일 열려요" : $"{d:yyyy.M.d}에 열려요 (D-{n})";
        }

        /// <summary>메뉴 숫자에 더할 것: 안 읽은 쪽지 + 상대는 답했는데 나는 아직인 오늘의 질문</summary>
        public static int Pending(HeartData d, string me)
        {
            var other = me == "아내" ? "남편" : "아내";
            var q = AnswerOf(d, DateTime.Today, other) != null && AnswerOf(d, DateTime.Today, me) == null ? 1 : 0;
            return Unread(d, me).Count + q;
        }
        public static string PendingText(HeartData d, string me)
        {
            var parts = new List<string>();
            var u = Unread(d, me).Count; if (u > 0) parts.Add($"마음 쪽지 {u}");
            var other = me == "아내" ? "남편" : "아내";
            if (AnswerOf(d, DateTime.Today, other) != null && AnswerOf(d, DateTime.Today, me) == null) parts.Add("오늘의 질문 답 기다림");
            return string.Join(" · ", parts);
        }

        // ── 데이트 뽑기 ──
        public static readonly string[] DateCategories = { "집에서", "동네", "맛집·카페", "나들이", "특별한 날", "비 오는 날" };
        public static readonly (string Cat, string Text, string Kind)[] DateIdeas =
        {
            ("집에서", "같이 요리 한 판: 처음 만들어 보는 요리 도전", "데이트"), ("집에서", "불 끄고 이불 덮고 영화 두 편 몰아 보기", "데이트"),
            ("집에서", "서로 손편지 써서 바꿔 읽기", "데이트"), ("집에서", "보드게임·카드게임 토너먼트 (진 사람 설거지)", "데이트"),
            ("집에서", "우리 사진으로 앨범·포토북 만들기", "데이트"), ("집에서", "홈카페 열기: 라떼아트 연습하기", "데이트"),
            ("집에서", "서로 머리 감겨 주고 마사지 해 주기", "데이트"), ("집에서", "퍼즐 1000피스 같이 맞추기", "데이트"),
            ("집에서", "어릴 적 사진 보여 주며 이야기하기", "데이트"), ("집에서", "같이 집 대청소 하고 배달 음식 파티", "데이트"),
            ("동네", "저녁 먹고 동네 한 바퀴 산책 (손잡고!)", "운동·산책"), ("동네", "동네 안 가 본 골목 탐험하기", "운동·산책"),
            ("동네", "편의점 신상 털기 + 공원 벤치 피크닉", "데이트"), ("동네", "아침 일찍 같이 조깅하고 해장국", "운동·산책"),
            ("동네", "도서관 가서 서로 책 한 권씩 골라 주기", "데이트"), ("동네", "동네 목욕탕·찜질방 가기", "데이트"),
            ("맛집·카페", "서로 가 보고 싶던 맛집 하나씩 고르기", "맛집"), ("맛집·카페", "분위기 좋은 바에서 칵테일 한 잔", "맛집"),
            ("맛집·카페", "디저트 카페 투어 (세 곳!)", "맛집"), ("맛집·카페", "처음 만났던 동네 단골집 다시 가기", "맛집"),
            ("맛집·카페", "시장 먹거리 투어", "맛집"), ("맛집·카페", "오마카세나 코스 요리로 작은 사치", "맛집"),
            ("나들이", "한강(강변) 돗자리 피크닉", "데이트"), ("나들이", "가까운 바다 당일치기", "여행"),
            ("나들이", "수목원·식물원 산책", "운동·산책"), ("나들이", "놀이공원에서 교복(커플룩) 데이트", "데이트"),
            ("나들이", "전시회나 박물관 가기", "공연·전시"), ("나들이", "자전거 빌려서 강변 달리기", "운동·산책"),
            ("나들이", "근교 캠핑장에서 불멍", "여행"), ("나들이", "케이블카·전망대에서 야경 보기", "데이트"),
            ("나들이", "가을이면 단풍길, 봄이면 벚꽃길 걷기", "운동·산책"), ("나들이", "공방에서 반지·향수·도자기 만들기", "데이트"),
            ("특별한 날", "호텔 호캉스 하루", "여행"), ("특별한 날", "처음 데이트 코스 그대로 다시 하기", "기념일"),
            ("특별한 날", "사진관에서 커플 사진 찍기", "기념일"), ("특별한 날", "서로 몰래 선물 사서 교환하기 (예산 3만 원)", "기념일"),
            ("특별한 날", "공연·뮤지컬 보고 늦은 저녁", "공연·전시"), ("특별한 날", "1박 2일 즉흥 여행 (가는 곳은 뽑기로)", "여행"),
            ("비 오는 날", "빗소리 들으며 부침개·막걸리", "데이트"), ("비 오는 날", "만화카페에서 하루 종일 뒹굴기", "데이트"),
            ("비 오는 날", "영화관에서 아무거나 바로 볼 수 있는 영화 보기", "공연·전시"), ("비 오는 날", "실내 클라이밍·볼링 같이 배우기", "운동·산책"),
            ("비 오는 날", "창가 자리 카페에서 각자 책 읽기", "데이트"), ("비 오는 날", "우리집 게임에서 같이 빗소리 힐링하기", "데이트"),
        };
        public static (string Cat, string Text, string Kind) Pick(string? cat, Random rnd, IEnumerable<string>? avoid = null)
        {
            var skip = avoid?.ToHashSet() ?? new HashSet<string>();
            var list = DateIdeas.Where(i => (string.IsNullOrEmpty(cat) || cat == "아무거나" || i.Cat == cat) && !skip.Contains(i.Text)).ToList();
            if (list.Count == 0) list = DateIdeas.Where(i => string.IsNullOrEmpty(cat) || cat == "아무거나" || i.Cat == cat).ToList();
            return list[rnd.Next(list.Count)];
        }
    }
}
