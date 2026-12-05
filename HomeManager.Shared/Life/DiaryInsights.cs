namespace HomeManager.Diary.ViewModels
{
    /// <summary>일기 화면 공통 계산 (PC·폰·맥): N년 전 오늘, 연속 작성, 오늘의 질문, 검색, 이번 달 기분</summary>
    public static class DiaryInsights
    {
        /// <summary>지난 해 같은 날 쓴 일기 (최근 해 먼저)</summary>
        public static List<DiaryItem> Memories(IEnumerable<DiaryItem> items, DateTime day) =>
            items.Where(x => x.Date.Year < day.Year && x.Date.Month == day.Month && x.Date.Day == day.Day)
                 .OrderByDescending(x => x.Date).ToList();

        public static string YearsAgo(DiaryItem d) => $"{Math.Max(1, DateTime.Today.Year - d.Date.Year)}년 전 · {d.Date:yyyy.M.d} · {d.Author}";

        /// <summary>오늘(또는 어제)까지 끊기지 않고 쓴 날 수</summary>
        public static int Streak(IEnumerable<DiaryItem> items)
        {
            var dates = items.Select(x => x.Date.Date).ToHashSet();
            var d0 = dates.Contains(DateTime.Today) ? DateTime.Today : DateTime.Today.AddDays(-1);
            int n = 0;
            while (dates.Contains(d0.AddDays(-n))) n++;
            return n;
        }

        public static string StreakText(IEnumerable<DiaryItem> items)
        {
            var list = items as ICollection<DiaryItem> ?? items.ToList();
            var s = Streak(list);
            return s >= 2 ? $"🔥 {s}일 연속으로 쓰고 있어요"
                 : list.Any(x => x.Date.Date == DateTime.Today) ? "오늘 일기 썼어요 ✔" : "오늘 일기를 아직 안 썼어요";
        }

        private static readonly string[] Prompts =
        {
            "오늘 있었던 일을 적어보세요", "오늘 가장 고마웠던 일은?", "오늘 웃었던 순간은?", "오늘 먹은 것 중 제일 맛있었던 건?",
            "요즘 가장 신경 쓰이는 일은?", "오늘 배우자에게 하고 싶은 말은?", "이번 주에 꼭 하고 싶은 것은?", "오늘 나를 칭찬한다면?",
            "오늘 하루를 한 단어로 표현하면?", "내일의 나에게 한마디", "최근에 새로 알게 된 것은?", "오늘 힘들었던 일과, 그래도 버틴 나에게",
        };
        /// <summary>날짜마다 바뀌는 오늘의 질문 (빈 일기에 흐리게)</summary>
        public static string Prompt(DateTime day, string author) =>
            Prompts[Math.Abs(day.DayOfYear * 7 + day.Year + (author == "아내" ? 5 : 0)) % Prompts.Length];

        /// <summary>제목·내용에 들어 있는 일기 (최근 먼저, 최대 100개)</summary>
        public static List<DiaryItem> Search(IEnumerable<DiaryItem> items, string q)
        {
            q = (q ?? "").Trim();
            if (q == "") return new();
            return items.Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || d.Body.Contains(q, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(d => d.Date).Take(100).ToList();
        }

        /// <summary>찾은 말 앞뒤 한 줄 (없으면 처음부터)</summary>
        public static string Snippet(DiaryItem d, string q, int len = 80)
        {
            var i = string.IsNullOrEmpty(q) ? -1 : d.Body.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            var s = (i < 0 ? d.Body : d.Body.Substring(Math.Max(0, i - 20))).Replace("\r", "").Replace("\n", " ");
            return s.Length > len ? s[..len] + "…" : s;
        }

        /// <summary>그 달 기분별 편수 (Moods.List 순서)</summary>
        public static List<(string Name, string Color, int Count)> MoodCounts(IEnumerable<DiaryItem> items, DateTime month)
        {
            var inMonth = items.Where(x => x.Date.Year == month.Year && x.Date.Month == month.Month).ToList();
            return Moods.List.Select(m => (m.Name, m.Color, inMonth.Count(x => Moods.Normalize(x.Mood) == m.Name))).ToList();
        }

        public static string MonthSummary(IEnumerable<DiaryItem> items, DateTime month)
        {
            var inMonth = items.Where(x => x.Date.Year == month.Year && x.Date.Month == month.Month).ToList();
            return $"이번 달 남편 {inMonth.Count(x => x.Author == "남편")}편 · 아내 {inMonth.Count(x => x.Author == "아내")}편";
        }
    }
}
