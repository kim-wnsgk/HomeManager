namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 한국 공휴일 (양력 고정 + 설날/추석/부처님오신날 + 대체공휴일, 2024~2030).
    /// 목록에 없는 휴일(연차, 임시공휴일 등)은 자동 생성된 출퇴근 기록을 지우면 됩니다.
    /// </summary>
    public static class KoreanHolidays
    {
        private static readonly Dictionary<DateTime, string> Extra = Build();

        private static Dictionary<DateTime, string> Build()
        {
            var d = new Dictionary<DateTime, string>();
            void Add(string name, params string[] days) { foreach (var s in days) d[DateTime.Parse(s)] = name; }

            // 설날 (전날·당일·다음날)
            Add("설날", "2024-02-09", "2024-02-10", "2024-02-11", "2024-02-12");   // 02-12 대체
            Add("설날", "2025-01-28", "2025-01-29", "2025-01-30");
            Add("설날", "2026-02-16", "2026-02-17", "2026-02-18");
            Add("설날", "2027-02-06", "2027-02-07", "2027-02-08", "2027-02-09");   // 02-09 대체
            Add("설날", "2028-01-26", "2028-01-27", "2028-01-28");
            Add("설날", "2029-02-12", "2029-02-13", "2029-02-14");
            Add("설날", "2030-02-02", "2030-02-03", "2030-02-04", "2030-02-05");   // 02-05 대체

            // 추석
            Add("추석", "2024-09-16", "2024-09-17", "2024-09-18");
            Add("추석", "2025-10-05", "2025-10-06", "2025-10-07", "2025-10-08");   // 10-08 대체
            Add("추석", "2026-09-24", "2026-09-25", "2026-09-26", "2026-09-28");   // 09-28 대체
            Add("추석", "2027-09-14", "2027-09-15", "2027-09-16");
            Add("추석", "2028-10-02", "2028-10-03", "2028-10-04", "2028-10-05");   // 10-05 대체
            Add("추석", "2029-09-21", "2029-09-22", "2029-09-23", "2029-09-24");   // 09-24 대체
            Add("추석", "2030-09-11", "2030-09-12", "2030-09-13");

            // 부처님오신날 (+대체)
            Add("부처님오신날", "2024-05-15", "2025-05-05", "2025-05-06", "2026-05-24", "2026-05-25",
                "2027-05-13", "2028-05-02", "2029-05-20", "2029-05-21", "2030-05-09");

            // 그 밖의 대체공휴일 · 선거일
            Add("대체공휴일", "2024-05-06", "2025-03-03", "2026-03-02", "2026-08-17", "2026-10-05",
                "2027-08-16", "2027-10-04", "2027-10-11", "2027-12-27");
            Add("선거일", "2024-04-10", "2025-06-03", "2026-06-03", "2028-04-12", "2030-06-12");
            Add("임시공휴일", "2024-10-01", "2025-01-27");
            return d;
        }

        private static readonly (int m, int d, string name)[] Fixed =
        {
            (1, 1, "신정"), (3, 1, "삼일절"), (5, 5, "어린이날"), (6, 6, "현충일"),
            (8, 15, "광복절"), (10, 3, "개천절"), (10, 9, "한글날"), (12, 25, "성탄절")
        };

        public static string? Name(DateTime date)
        {
            var d = date.Date;
            if (Extra.TryGetValue(d, out var n)) return n;
            foreach (var f in Fixed) if (f.m == d.Month && f.d == d.Day) return f.name;
            return null;
        }

        public static bool IsHoliday(DateTime date) => Name(date) != null;

        public static bool IsWorkday(DateTime date) =>
            date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday && !IsHoliday(date);
    }
}
