using System.Text.RegularExpressions;
using HomeManager.Core.Helpers;

namespace HomeManager.Schedule.ViewModels
{
    /// <summary>
    /// 한 줄로 일정 넣기: "내일 저녁 7시 엄마랑 저녁", "다음주 금 치과 3시", "12/25 크리스마스", "매주 화 필라테스 8시".
    /// 날짜·시간·반복·분류를 알아보고 나머지를 제목으로. PC·폰 같이 씀
    /// </summary>
    public static class ScheduleQuick
    {
        private static readonly string[] DowNames = { "일", "월", "화", "수", "목", "금", "토" };
        private const string Dow = "(일|월|화|수|목|금|토)(?:요일)?";

        public static ScheduleItem? Parse(string? text, DateTime today)
        {
            var s = " " + (text ?? "").Trim() + " ";
            if (s.Trim() == "") return null;
            today = today.Date;
            DateTime? date = null; string repeat = "없음"; string? time = null;

            string Cut(Match m) { s = s.Remove(m.Index, m.Length).Insert(m.Index, " "); return m.Value; }
            Match M(string p) => Regex.Match(s, p);

            // ── 반복 ──
            Match m;
            if ((m = M(@"\s매일\s")).Success) { Cut(m); repeat = ScheduleLogic.RDaily; date ??= today; }
            else if ((m = M(@"\s평일(마다)?\s")).Success) { Cut(m); repeat = ScheduleLogic.RWeekday; date ??= NextWeekday(today); }
            else if ((m = M(@"\s(매주|격주|2주마다)\s*" + Dow + @"\s")).Success)
            {
                Cut(m); repeat = m.Groups[1].Value == "매주" ? ScheduleLogic.RWeekly : ScheduleLogic.RBiweekly;
                date = NextDow(today, Array.IndexOf(DowNames, m.Groups[2].Value), true);
            }
            else if ((m = M(@"\s매월\s*(\d{1,2})일\s")).Success)
            {
                Cut(m); repeat = ScheduleLogic.RMonthly;
                var d = int.Parse(m.Groups[1].Value);
                var c = SafeDate(today.Year, today.Month, d);
                date = c < today ? SafeDate(today.AddMonths(1).Year, today.AddMonths(1).Month, d) : c;
            }
            else if ((m = M(@"\s(매년|해마다)\s")).Success) { Cut(m); repeat = ScheduleLogic.RYearly; }

            // ── 날짜 ──
            if ((m = M(@"\s(오늘|내일|낼|모레|글피)\s")).Success)
            {
                Cut(m);
                date = today.AddDays(m.Groups[1].Value switch { "내일" or "낼" => 1, "모레" => 2, "글피" => 3, _ => 0 });
            }
            else if ((m = M(@"\s(\d{1,3})\s*(일|주|달|개월)\s*(뒤|후)\s")).Success)
            {
                Cut(m);
                var n = int.Parse(m.Groups[1].Value);
                date = m.Groups[2].Value switch { "주" => today.AddDays(7 * n), "달" or "개월" => today.AddMonths(n), _ => today.AddDays(n) };
            }
            else if ((m = M(@"\s(이번\s*주|다음\s*주|담주|다다음\s*주)\s*" + Dow + @"\s")).Success)
            {
                Cut(m);
                var w = m.Groups[1].Value.Replace(" ", "") switch { "다음주" or "담주" => 1, "다다음주" => 2, _ => 0 };
                var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
                var dow = Array.IndexOf(DowNames, m.Groups[2].Value);
                date = monday.AddDays(7 * w + (dow + 6) % 7);
            }
            else if ((m = M(@"\s(\d{4})[.\-/년]\s*(\d{1,2})[.\-/월]\s*(\d{1,2})일?\s")).Success)
            { Cut(m); date = SafeDate(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); }
            else if ((m = M(@"\s(\d{1,2})\s*(?:월\s*|/|\.)(\d{1,2})\s*일?\s")).Success)
            {
                Cut(m);
                var c = SafeDate(today.Year, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
                date = c < today && repeat == "없음" ? SafeDate(today.Year + 1, c.Month, c.Day) : c;
            }
            else if ((m = M(@"\s" + Dow + @"\s")).Success && repeat == "없음")
            { Cut(m); date = NextDow(today, Array.IndexOf(DowNames, m.Groups[1].Value), true); }
            else if ((m = M(@"\s(\d{1,2})일\s")).Success && repeat == "없음")
            {
                Cut(m);
                var c = SafeDate(today.Year, today.Month, int.Parse(m.Groups[1].Value));
                date = c < today ? SafeDate(today.AddMonths(1).Year, today.AddMonths(1).Month, c.Day) : c;
            }

            // ── 시간 ──
            if ((m = M(@"\s((?:오전|오후|아침|저녁|밤|새벽|낮|점심)\s*)?(\d{1,2})\s*시\s*(반|(\d{1,2})\s*분)?\s*(?:에|부터)?\s")).Success
             || (m = M(@"\s((?:오전|오후|아침|저녁|밤|새벽|낮|점심)\s*)?(\d{1,2}):(\d{2})\s*(?:에|부터)?\s")).Success)
            {
                Cut(m);
                var raw = m.Value.Trim().Replace("낮", "오후").Replace("점심", "오후");
                time = SmartInput.ParseTime(raw);
                // "3시"처럼 오전/오후가 없고 1~6시면 보통 오후
                if (time != null && m.Groups[1].Value == "" && int.Parse(time[..2]) is >= 1 and <= 6) time = $"{int.Parse(time[..2]) + 12:00}{time[2..]}";
            }

            var title = Regex.Replace(s, @"\s+", " ").Trim().Trim(',', '.', '·');
            title = Regex.Replace(title, @"^(에|에는|부터)\s+", "");
            if (title == "") return null;
            var start = date ?? today;
            return new ScheduleItem
            {
                Id = Guid.NewGuid().ToString("N"), Title = title, StartDate = start, EndDate = start,
                IsAllDay = time == null, StartTime = time ?? "",
                EndTime = time != null && TimeSpan.TryParse(time, out var ts) ? $"{(ts.Hours + 1) % 24:00}:{ts.Minutes:00}" : "",
                Repeat = repeat, Category = GuessCategory(title), RemindDays = time == null ? 1 : 0, RemindMinutes = time == null ? -1 : 30,
            };
        }

        /// <summary>제목으로 분류 짐작</summary>
        public static string GuessCategory(string t) =>
            Has(t, "생일", "생신") ? "생일" :
            Has(t, "기념일", "주년", "결혼기념") ? "기념일" :
            Has(t, "병원", "치과", "검진", "진료", "한의원", "약국", "접종") ? "병원" :
            Has(t, "여행", "비행기", "출국", "호텔") ? "여행" :
            Has(t, "약속", "모임", "저녁", "점심", "만나", "회식", "결혼식", "돌잔치") ? "모임/약속" :
            Has(t, "회의", "출장", "미팅", "업무") ? "업무" :
            Has(t, "청소", "빨래", "분리수거", "관리비", "택배") ? "집안일" : "일반";
        private static bool Has(string t, params string[] w) => w.Any(t.Contains);

        /// <summary>"내일 · 오후 7:00 · 모임/약속" 같은 미리보기</summary>
        public static string Preview(ScheduleItem i, DateTime today)
        {
            var d = (i.StartDate.Date - today.Date).Days;
            var day = d == 0 ? "오늘" : d == 1 ? "내일" : d == 2 ? "모레" : i.StartDate.ToString("M월 d일 (ddd)");
            return string.Join(" · ", new[] { day, i.IsAllDay ? "하루 종일" : i.StartTime, i.Category, ScheduleLogic.RepeatText(i) }.Where(x => x != ""));
        }

        private static DateTime SafeDate(int y, int mo, int d)
        {
            mo = Math.Clamp(mo, 1, 12);
            return new DateTime(y, mo, Math.Clamp(d, 1, DateTime.DaysInMonth(y, mo)));
        }
        private static DateTime NextWeekday(DateTime d) { while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1); return d; }
        private static DateTime NextDow(DateTime today, int dow, bool includeToday)
        {
            var add = (dow - (int)today.DayOfWeek + 7) % 7;
            if (add == 0 && !includeToday) add = 7;
            return today.AddDays(add);
        }
    }
}
