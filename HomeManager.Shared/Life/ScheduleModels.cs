using HomeManager.Core.Helpers;

namespace HomeManager.Schedule.ViewModels
{
    // ── 저장 형식 (예전 schedule.json 그대로 읽힘) ──
    public class ScheduleData { public List<ScheduleItem> Items { get; set; } = new(); }

    public class ScheduleItem
    {
        public string   Id         { get; set; } = "";
        public string   Title      { get; set; } = "";
        public string   Memo       { get; set; } = "";
        public string   Place      { get; set; } = "";
        public string   Owner      { get; set; } = "";       // 남편/아내/공동
        public string   Category   { get; set; } = "일반";
        public DateTime StartDate  { get; set; } = DateTime.Today;
        public DateTime EndDate    { get; set; } = DateTime.Today;
        public bool     IsAllDay   { get; set; } = true;
        public string   StartTime  { get; set; } = "";       // "14:30"
        public string   EndTime    { get; set; } = "";
        public string   Repeat     { get; set; } = "없음";   // 없음/매일/평일/매주/2주마다/매월/매월 같은 요일/매년
        public int      RemindDays { get; set; } = 1;        // 며칠 전부터 알림 (-1 = 안 함)
        public bool     IsDone     { get; set; }
        // ── 2026.12 추가 (예전 앱은 무시하고 읽음) ──
        public DateTime? RepeatUntil { get; set; }           // 반복 끝 (이 날까지)
        public List<DateTime> Skips { get; set; } = new();   // 반복 중 이 날만 빼기
        public bool     Lunar      { get; set; }             // 매년 반복을 음력 날짜로 (생신 등)
        public int      RemindMinutes { get; set; } = -1;    // 시간 일정: 몇 분 전 알림 (-1 = 안 함)
        public bool     Pinned     { get; set; }             // D-day로 고정 (홈·위젯에 늘 보임)
    }

    /// <summary>달력에 실제로 놓이는 한 회차</summary>
    public class Occurrence : System.ComponentModel.INotifyPropertyChanged
    {
        public ScheduleItem Item { get; init; } = null!;
        // 목록에서 한꺼번에 삭제할 체크 (화면용, 저장 안 함)
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { if (_isChecked == value) return; _isChecked = value; PropertyChanged?.Invoke(this, new(nameof(IsChecked))); CheckChanged?.Invoke(); }
        }
        public Action? CheckChanged;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public int Nth { get; init; }    // 매년 반복: 몇 번째 (기념일 N주년)
        public string Title => Item.Title + (Item.Repeat == "매년" && Nth > 0 && Item.Category is "기념일" && !Item.Title.Contains("주년") ? $" {Nth}주년" : "")
                                         + (Item.Repeat == "매년" && Nth > 0 && Item.Category is "생일" ? $" ({Nth}번째)" : "");
        public string PinTitle => (Item.Pinned ? "📌 " : "") + Title;
        public string TimeText => Item.IsAllDay ? "하루 종일" : $"{Item.StartTime}{(string.IsNullOrEmpty(Item.EndTime) ? "" : "~" + Item.EndTime)}";
        public string Color => ScheduleLogic.ColorOf(Item);
        public string Owner => string.IsNullOrEmpty(Item.Owner) ? "공동" : Item.Owner;
        public string DateText => Start == End ? Start.ToString("M월 d일 (ddd)") : $"{Start:M.d}~{End:M.d}";
        public string DDay
        {
            get
            {
                var d = (Start.Date - DateTime.Today).Days;
                return d == 0 ? "오늘" : d > 0 ? $"D-{d}" : End.Date >= DateTime.Today ? "진행 중" : $"{-d}일 전";
            }
        }
        public string Sub => string.Join(" · ", new[] { Item.Category, TimeText, Item.Place, ScheduleLogic.RepeatText(Item) }
                                         .Where(s => !string.IsNullOrWhiteSpace(s)));
        public bool IsDone => Item.IsDone && Item.Repeat == "없음";
    }

    /// <summary>일정 규칙 (PC·폰 공용): 분류 색, 반복 펼치기, 예전 형식 정리, 다가오는 알림</summary>
    public static class ScheduleLogic
    {
        public static readonly string[] Categories = { "일반", "기념일", "생일", "병원", "여행", "모임/약속", "업무", "집안일", "기타" };
        public const string RDaily = "매일", RWeekday = "평일", RWeekly = "매주", RBiweekly = "2주마다", RMonthly = "매월", RMonthlyDow = "매월 같은 요일", RYearly = "매년";
        public static readonly string[] Repeats = { "없음", RDaily, RWeekday, RWeekly, RBiweekly, RMonthly, RMonthlyDow, RYearly };
        public static readonly (int Days, string Text)[] Reminds = { (-1, "알림 안 함"), (0, "당일"), (1, "하루 전"), (3, "3일 전"), (7, "일주일 전") };
        /// <summary>시간 일정 알림 (분 전)</summary>
        public static readonly (int Minutes, string Text)[] RemindTimes = { (-1, "안 함"), (0, "정각"), (10, "10분 전"), (30, "30분 전"), (60, "1시간 전"), (120, "2시간 전") };
        /// <summary>날짜 알림이 울리는 시각 (며칠 전 알림 · 하루 종일 일정)</summary>
        public static readonly TimeSpan DayRemindAt = new(9, 0, 0);

        /// <summary>"매월 같은 요일"이면 "매월 셋째 화요일" 처럼, 음력이면 "음력 매년"</summary>
        public static string RepeatText(ScheduleItem i)
        {
            if (i.Repeat == "없음") return "";
            var s = i.Repeat switch
            {
                RMonthlyDow => $"매월 {NthText(i.StartDate)} {i.StartDate:dddd}",
                RYearly when i.Lunar => $"음력 {LunarText(i.StartDate, false)} 매년",
                RWeekly => $"매주 {i.StartDate:ddd}요일",
                _ => i.Repeat,
            } + " 반복";
            return i.RepeatUntil is { } u ? s + $" (~{u:yy.M.d})" : s;
        }
        private static int NthOf(DateTime d) => (d.Day - 1) / 7 + 1;
        private static string NthText(DateTime d) => NthOf(d) >= 5 ? "마지막" : new[] { "", "첫째", "둘째", "셋째", "넷째" }[NthOf(d)];

        // ── 음력 (생신·제사) ──
        private static readonly System.Globalization.KoreanLunisolarCalendar Luna = new();
        /// <summary>양력 → 음력 (년, 실제 월, 일, 윤달인지)</summary>
        public static (int Y, int M, int D, bool Leap)? ToLunar(DateTime d)
        {
            try
            {
                int y = Luna.GetYear(d), idx = Luna.GetMonth(d), day = Luna.GetDayOfMonth(d), lp = Luna.GetLeapMonth(y);
                if (lp > 0 && idx >= lp) return (y, idx - 1, day, idx == lp);
                return (y, idx, day, false);
            }
            catch { return null; }
        }
        /// <summary>음력 (년, 월, 일) → 양력. 그해에 30일이 없으면 그 달 마지막 날</summary>
        public static DateTime? FromLunar(int y, int m, int d)
        {
            try
            {
                int lp = Luna.GetLeapMonth(y);
                int idx = lp > 0 && m >= lp ? m + 1 : m;
                return Luna.ToDateTime(y, idx, Math.Min(d, Luna.GetDaysInMonth(y, idx)), 0, 0, 0, 0).Date;
            }
            catch { return null; }
        }
        /// <summary>"음 11.8" (윤달이면 "음 윤4.8")</summary>
        public static string LunarText(DateTime d, bool prefix = true)
            => ToLunar(d) is { } l ? (prefix ? "음 " : "") + (l.Leap ? "윤" : "") + $"{l.M}.{l.D}" : "";

        public static string ColorOf(ScheduleItem i) => i.Category switch
        {
            "기념일" or "생일" => "#E5484D",
            "병원" => "#12A26B",
            "여행" => "#F0A500",
            _ => (string.IsNullOrEmpty(i.Owner) ? "공동" : i.Owner) switch { "남편" => "#3D63DD", "아내" => "#DB5C8A", _ => "#8B6BD9" }
        };

        /// <summary>예전 형식 정리. 바뀐 게 있으면 true</summary>
        public static bool FixUp(ScheduleData data)
        {
            bool changed = false;
            foreach (var s in data.Items)
            {
                if (string.IsNullOrEmpty(s.Id)) { s.Id = Guid.NewGuid().ToString("N"); changed = true; }
                if (string.IsNullOrEmpty(s.Owner))
                {
                    // 예전 버전: 분류에 사람이 들어 있었음
                    if (s.Category is "남편" or "아내") { s.Owner = s.Category; s.Category = "일반"; }
                    else if (s.Category == "공통") { s.Owner = "공동"; s.Category = "일반"; }
                    else s.Owner = "공동";
                    if (s.Category == "기념일" && s.Repeat == "없음") s.Repeat = "매년";
                    changed = true;
                }
                if (s.EndDate < s.StartDate) { s.EndDate = s.StartDate; changed = true; }
            }
            return changed;
        }

        /// <summary>반복 일정을 기간 안의 회차들로 펼치기 (반복 끝·뺀 날·음력 반영)</summary>
        public static IEnumerable<Occurrence> Expand(IEnumerable<ScheduleItem> items, DateTime from, DateTime to)
        {
            from = from.Date; to = to.Date;
            foreach (var it in items)
            {
                var len = (it.EndDate.Date - it.StartDate.Date).Days;
                if (it.Repeat == "없음")
                {
                    if (it.EndDate.Date >= from && it.StartDate.Date <= to)
                        yield return new Occurrence { Item = it, Start = it.StartDate.Date, End = it.EndDate.Date };
                    continue;
                }
                var until = it.RepeatUntil?.Date ?? DateTime.MaxValue.Date;
                var skips = it.Skips.Count == 0 ? null : it.Skips.Select(x => x.Date).ToHashSet();
                var s0 = it.StartDate.Date;
                // 매일·평일·매주는 보는 기간 근처부터 시작 (오래된 반복도 빠르게)
                int k0 = 0;
                if (it.Repeat is RDaily or RWeekday && from > s0) k0 = Math.Max(0, (from - s0).Days - len - 1);
                if (it.Repeat is RWeekly or RBiweekly && from > s0) { var step = it.Repeat == RWeekly ? 7 : 14; k0 = Math.Max(0, ((from - s0).Days - len) / step - 1); }
                var lun = it.Repeat == RYearly && it.Lunar ? ToLunar(s0) : null;
                int nth = NthOf(s0); var dow = s0.DayOfWeek;
                for (int k = k0; k < k0 + 3000; k++)
                {
                    DateTime? sd = it.Repeat switch
                    {
                        RDaily => s0.AddDays(k),
                        RWeekday => s0.AddDays(k),
                        RWeekly => s0.AddDays(7 * k),
                        RBiweekly => s0.AddDays(14 * k),
                        RMonthly => s0.AddMonths(k),
                        RMonthlyDow => NthWeekday(s0.AddMonths(k), nth, dow),
                        _ => lun is { } l ? (k == 0 ? s0 : FromLunar(l.Y + k, l.M, l.D)) : s0.AddYears(k),
                    };
                    if (sd == null) { if (it.Repeat == RYearly && k > 200) break; continue; }
                    var s = sd.Value;
                    if (s > to || s > until) break;
                    if (it.Repeat == RWeekday && s.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                    if (skips != null && skips.Contains(s)) continue;
                    var e = s.AddDays(len);
                    if (e >= from) yield return new Occurrence { Item = it, Start = s, End = e, Nth = it.Repeat == RYearly ? k : 0 };
                }
            }
        }
        /// <summary>그 달의 N째 요일 (5 = 마지막)</summary>
        private static DateTime NthWeekday(DateTime anyDayInMonth, int nth, DayOfWeek dow)
        {
            var first = new DateTime(anyDayInMonth.Year, anyDayInMonth.Month, 1);
            var d = first.AddDays(((int)dow - (int)first.DayOfWeek + 7) % 7);
            if (nth >= 5) { while (d.AddDays(7).Month == first.Month) d = d.AddDays(7); return d; }
            return d.AddDays(7 * (nth - 1));
        }

        /// <summary>반복 일정에서 이 날만 빼기</summary>
        public static void Skip(ScheduleItem it, DateTime day) { if (!it.Skips.Contains(day.Date)) it.Skips.Add(day.Date); }

        // ── D-day 고정 ──
        public record DDayRow(ScheduleItem Item, string Title, string Text, DateTime Date, string Color);
        /// <summary>고정한 일정: 다가오는 회차까지 D-n, (반복 없는) 지난 기념일은 +n일째</summary>
        public static List<DDayRow> DDays(ScheduleData data, DateTime today)
        {
            var list = new List<DDayRow>();
            foreach (var it in data.Items.Where(i => i.Pinned))
            {
                var next = Expand(new[] { it }, today, today.AddYears(2)).FirstOrDefault();
                if (next != null)
                {
                    var n = (next.Start - today).Days;
                    list.Add(new(it, next.Title, n == 0 ? "D-DAY" : $"D-{n}", next.Start, next.Color));
                }
                else
                {
                    var n = (today - it.StartDate.Date).Days + 1;
                    list.Add(new(it, it.Title, $"{n:N0}일째", it.StartDate.Date, ColorOf(it)));
                }
            }
            return list.OrderBy(r => r.Text.EndsWith("일째") ? 1 : 0).ThenBy(r => r.Date).ToList();
        }

        // ── 알림 시각 (폰 알림 · PC 알림 공통) ──
        public record Notice(DateTime When, string Title, string Body, string Key);
        /// <summary>from ~ to 사이에 울려야 할 일정 알림</summary>
        public static List<Notice> Notices(ScheduleData data, DateTime from, DateTime to)
        {
            var res = new List<Notice>();
            foreach (var o in Expand(data.Items, from.Date, to.Date.AddDays(8)))
            {
                if (o.IsDone) continue;
                var it = o.Item;
                var when = it.IsAllDay || !TimeSpan.TryParse(it.StartTime, out var st) ? o.Start : o.Start + st;
                var timeText = it.IsAllDay ? "" : $" {it.StartTime}";
                var place = it.Place == "" ? "" : $" · {it.Place}";
                if (it.RemindDays >= 0)
                {
                    var at = o.Start.AddDays(-it.RemindDays) + DayRemindAt;
                    var dd = it.RemindDays == 0 ? "오늘" : it.RemindDays == 1 ? "내일" : $"{it.RemindDays}일 뒤 ({o.Start:M.d ddd})";
                    // 시간 일정이 9시 전이면 당일 알림은 그 전 시각에 겹치지 않게 7시
                    if (it.RemindDays == 0 && !it.IsAllDay && when <= at) at = o.Start + new TimeSpan(7, 0, 0);
                    if (at >= from && at < to && (it.IsAllDay || at < when)) res.Add(new(at, $"📅 {dd} {o.Title}", (dd + timeText + place).Trim(), $"{it.Id}:{o.Start:yyyyMMdd}:d"));
                }
                if (!it.IsAllDay && it.RemindMinutes >= 0)
                {
                    var at = when.AddMinutes(-it.RemindMinutes);
                    if (at >= from && at < to)
                        res.Add(new(at, $"⏰ {(it.RemindMinutes == 0 ? "지금" : it.RemindMinutes >= 60 ? $"{it.RemindMinutes / 60}시간 뒤" : $"{it.RemindMinutes}분 뒤")} {o.Title}",
                            $"{o.Start:M.d (ddd)}{timeText}{place}", $"{it.Id}:{o.Start:yyyyMMdd}:m"));
                }
            }
            return res.OrderBy(n => n.When).ToList();
        }

        /// <summary>오늘·알림 기간 안에 든 일정</summary>
        public static List<string> Alerts(ScheduleData data)
        {
            var today = DateTime.Today;
            return Expand(data.Items, today, today.AddDays(7))
                .Where(o => !o.IsDone && o.Item.RemindDays >= 0 && (o.Start - today).Days <= o.Item.RemindDays && o.Start >= today)
                .OrderBy(o => o.Start)
                .Select(o => $"{(o.Start == today ? "오늘" : o.DDay)} {o.Title}" + (o.Item.IsAllDay ? "" : $" {o.Item.StartTime}"))
                .ToList();
        }
    }
}
