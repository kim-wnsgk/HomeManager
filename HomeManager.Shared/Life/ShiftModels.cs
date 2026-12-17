using HomeManager.Schedule.ViewModels;

namespace HomeManager.Shift
{
    // ═══════════════ 교대 근무표 (간호사 3교대 등) — shifts.json ═══════════════
    // 근무 종류(데이·이브닝·나이트·오프)의 시간을 한 번 정해 두고, 날짜마다 어떤 근무인지만 적음.
    // 날짜 한 칸 = ShiftDay (Id = "yyyy-MM-dd" → 두 사람이 다른 날을 고쳐도 합쳐짐)

    public class ShiftData
    {
        public string Owner { get; set; } = "아내";              // 누구 근무표인지
        public List<ShiftType> Types { get; set; } = new();
        public List<ShiftDay> Days { get; set; } = new();
    }

    public class ShiftType
    {
        public string Id    { get; set; } = Guid.NewGuid().ToString("N");
        public string Code  { get; set; } = "";     // 달력 칸에 크게: D, E, N, OFF
        public string Name  { get; set; } = "";     // 데이, 이브닝, 나이트, 오프
        public string Start { get; set; } = "";     // "07:00" (비우면 쉬는 날)
        public string End   { get; set; } = "";     // "15:30" (Start보다 이르면 다음 날 끝남)
        public string Color { get; set; } = "";
        public int    RemindMinutes { get; set; } = -1;   // 출근 몇 분 전 알림 (-1 = 안 함)
        public int    Order { get; set; }
    }

    public class ShiftDay
    {
        public string   Id     { get; set; } = "";   // yyyy-MM-dd
        public DateTime Date   { get; set; }
        public string   TypeId { get; set; } = "";
        public string   Memo   { get; set; } = "";
    }

    /// <summary>하루의 근무 (화면용)</summary>
    public record ShiftInfo(DateTime Date, ShiftType Type, string Memo)
    {
        public bool IsWork => ShiftLogic.IsWork(Type);
        public bool Overnight => ShiftLogic.Overnight(Type);
        public string Icon => ShiftLogic.Icon(Type);
        public string TimeText => ShiftLogic.TimeText(Type);
        public DateTime? StartAt => ShiftLogic.StartAt(Type, Date);
        public DateTime? EndAt => ShiftLogic.EndAt(Type, Date);
    }

    public static class ShiftLogic
    {
        public const string FileName = "shifts.json";

        /// <summary>처음 쓸 때 기본 근무 종류 (병원마다 다르니 시간은 고칠 수 있음)</summary>
        public static List<ShiftType> Defaults() => new()
        {
            new() { Id = "day",   Code = "D",   Name = "데이",    Start = "07:00", End = "15:30", Color = "#F2A900", Order = 0 },
            new() { Id = "eve",   Code = "E",   Name = "이브닝",  Start = "15:00", End = "23:30", Color = "#E8590C", Order = 1 },
            new() { Id = "night", Code = "N",   Name = "나이트",  Start = "23:00", End = "07:30", Color = "#3B3F8F", Order = 2 },
            new() { Id = "off",   Code = "OFF", Name = "오프",    Start = "",      End = "",      Color = "#12A26B", Order = 3 },
        };

        /// <summary>근무 종류가 없으면 기본값을 넣음. 바뀌었으면 true</summary>
        public static bool Ensure(ShiftData d)
        {
            if (d.Types.Count > 0) return false;
            d.Types = Defaults();
            return true;
        }

        public static string Key(DateTime d) => d.ToString("yyyy-MM-dd");
        public static IEnumerable<ShiftType> Ordered(ShiftData d) => d.Types.OrderBy(t => t.Order);

        public static bool IsWork(ShiftType t) => TimeSpan.TryParse(t.Start, out _);
        public static bool Overnight(ShiftType t) =>
            TimeSpan.TryParse(t.Start, out var s) && TimeSpan.TryParse(t.End, out var e) && e <= s;
        public static DateTime? StartAt(ShiftType t, DateTime day) => TimeSpan.TryParse(t.Start, out var s) ? day.Date + s : null;
        public static DateTime? EndAt(ShiftType t, DateTime day)
        {
            if (StartAt(t, day) is not { } st || !TimeSpan.TryParse(t.End, out var e)) return null;
            var x = day.Date + e;
            return x <= st ? x.AddDays(1) : x;
        }
        public static double Hours(ShiftType t) => StartAt(t, DateTime.Today) is { } s && EndAt(t, DateTime.Today) is { } e ? (e - s).TotalHours : 0;

        /// <summary>시간대 그림: 아침 ☀️ · 낮 🌤 · 저녁 🌆 · 밤 🌙 · 쉼 💤</summary>
        public static string Icon(ShiftType t)
        {
            if (!TimeSpan.TryParse(t.Start, out var s)) return "💤";
            if (Overnight(t) || s.Hours >= 20 || s.Hours < 4) return "🌙";
            if (s.Hours < 10) return "☀️";
            if (s.Hours < 13) return "🌤";
            return "🌆";
        }
        /// <summary>"07:00~15:30" / "23:00~다음날 07:30" / "쉬는 날"</summary>
        public static string TimeText(ShiftType t) =>
            !IsWork(t) ? "쉬는 날" : Overnight(t) ? $"{t.Start}~다음날 {t.End}" : $"{t.Start}~{t.End}";

        public static ShiftInfo? On(ShiftData d, DateTime day)
        {
            var key = Key(day);
            var sd = d.Days.FirstOrDefault(x => x.Id == key);
            var ty = sd == null ? null : d.Types.FirstOrDefault(t => t.Id == sd.TypeId);
            return ty == null ? null : new ShiftInfo(day.Date, ty, sd!.Memo);
        }

        /// <summary>전날 나이트가 이 날 아침까지 이어지면 그 근무 (달력에 "07:30 퇴근" 표시)</summary>
        public static ShiftInfo? CarryIn(ShiftData d, DateTime day) =>
            On(d, day.AddDays(-1)) is { Overnight: true } prev ? prev : null;

        /// <summary>날짜에 근무 칠하기 (typeId 비우면 지우기). 바뀌었으면 true</summary>
        public static bool Set(ShiftData d, DateTime day, string typeId)
        {
            var key = Key(day);
            var sd = d.Days.FirstOrDefault(x => x.Id == key);
            if (string.IsNullOrEmpty(typeId))
            {
                if (sd == null) return false;
                d.Days.Remove(sd); return true;
            }
            if (sd == null) { d.Days.Add(new ShiftDay { Id = key, Date = day.Date, TypeId = typeId }); return true; }
            if (sd.TypeId == typeId) return false;
            sd.TypeId = typeId; return true;
        }

        /// <summary>
        /// 하루 24시간 막대에서 일하는 구간 (0~1 비율). 전날 나이트의 아침 부분 + 오늘 근무.
        /// 예) 나이트 날: [0.958~1.0], 다음 날: [0~0.3125]
        /// </summary>
        public static List<(double From, double To, string Color)> Bars(ShiftData d, DateTime day)
        {
            var res = new List<(double, double, string)>();
            if (CarryIn(d, day) is { } c && TimeSpan.TryParse(c.Type.End, out var ce)) res.Add((0, ce.TotalHours / 24, c.Type.Color));
            if (On(d, day) is { IsWork: true } s && TimeSpan.TryParse(s.Type.Start, out var ss))
            {
                var end = s.Overnight ? 1.0 : TimeSpan.TryParse(s.Type.End, out var se) ? se.TotalHours / 24 : 1.0;
                res.Add((ss.TotalHours / 24, end, s.Type.Color));
            }
            return res;
        }

        public record MonthStat(string Code, string Name, string Color, int Count);
        /// <summary>그 달 근무 횟수와 총 근무 시간</summary>
        public static (List<MonthStat> Counts, double Hours, int Nights) Month(ShiftData d, DateTime month)
        {
            var from = new DateTime(month.Year, month.Month, 1); var to = from.AddMonths(1);
            var days = d.Days.Where(x => x.Date >= from && x.Date < to).ToList();
            var counts = Ordered(d).Select(t => new MonthStat(t.Code, t.Name, t.Color, days.Count(x => x.TypeId == t.Id))).Where(m => m.Count > 0).ToList();
            var hours = days.Sum(x => d.Types.FirstOrDefault(t => t.Id == x.TypeId) is { } t ? Hours(t) : 0);
            var nights = days.Count(x => d.Types.FirstOrDefault(t => t.Id == x.TypeId) is { } t && Overnight(t));
            return (counts, hours, nights);
        }

        /// <summary>"오늘 이브닝 15:00~23:30" · "지금 나이트 근무 중 (07:30 퇴근)" 같은 한 줄</summary>
        public static string NowText(ShiftData d, DateTime now, string who = "")
        {
            var today = now.Date;
            var p = who == "" ? "" : who + " ";
            if (CarryIn(d, today) is { } c && c.EndAt is { } ce && now < ce) return $"{p}🌙 나이트 근무 중 · {ce:HH:mm} 퇴근";
            if (On(d, today) is { } s)
            {
                if (!s.IsWork) return $"{p}💤 오늘 {s.Type.Name}";
                if (s.StartAt is { } st && s.EndAt is { } en)
                {
                    if (now >= st && now < en) return $"{p}{s.Icon} {s.Type.Name} 근무 중 · {(s.Overnight ? "내일 " : "")}{en:HH:mm} 퇴근";
                    if (now < st) return $"{p}{s.Icon} 오늘 {s.Type.Name} {s.TimeText}";
                }
            }
            if (On(d, today.AddDays(1)) is { } t) return $"{p}{t.Icon} 내일 {t.Type.Name} {(t.IsWork ? t.TimeText : "")}".TrimEnd();
            return "";
        }

        /// <summary>출근 알림 (근무 종류에 '몇 분 전'을 정한 경우)</summary>
        public static List<ScheduleLogic.Notice> Notices(ShiftData d, DateTime from, DateTime to, string who)
        {
            var res = new List<ScheduleLogic.Notice>();
            foreach (var x in d.Days.Where(x => x.Date >= from.Date.AddDays(-1) && x.Date <= to.Date))
            {
                var t = d.Types.FirstOrDefault(y => y.Id == x.TypeId);
                if (t == null || t.RemindMinutes < 0 || StartAt(t, x.Date) is not { } st) continue;
                var at = st.AddMinutes(-t.RemindMinutes);
                if (at >= from && at < to)
                    res.Add(new(at, $"{Icon(t)} {(t.RemindMinutes == 0 ? "지금" : t.RemindMinutes >= 60 ? $"{t.RemindMinutes / 60}시간 뒤" : $"{t.RemindMinutes}분 뒤")} {t.Name} 출근",
                        $"{who} {x.Date:M.d (ddd)} {TimeText(t)}".Trim(), $"shift:{x.Id}"));
            }
            return res;
        }
    }
}
