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
        public string   Repeat     { get; set; } = "없음";   // 없음/매주/매월/매년
        public int      RemindDays { get; set; } = 1;        // 며칠 전부터 알림 (-1 = 안 함)
        public bool     IsDone     { get; set; }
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
        public string Sub => string.Join(" · ", new[] { Item.Category, TimeText, Item.Place, Item.Repeat == "없음" ? "" : Item.Repeat + " 반복" }
                                         .Where(s => !string.IsNullOrWhiteSpace(s)));
        public bool IsDone => Item.IsDone && Item.Repeat == "없음";
    }

    /// <summary>일정 규칙 (PC·폰 공용): 분류 색, 반복 펼치기, 예전 형식 정리, 다가오는 알림</summary>
    public static class ScheduleLogic
    {
        public static readonly string[] Categories = { "일반", "기념일", "생일", "병원", "여행", "모임/약속", "업무", "집안일", "기타" };
        public static readonly string[] Repeats = { "없음", "매주", "매월", "매년" };
        public static readonly (int Days, string Text)[] Reminds = { (-1, "알림 안 함"), (0, "당일"), (1, "하루 전"), (3, "3일 전"), (7, "일주일 전") };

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

        /// <summary>반복 일정을 기간 안의 회차들로 펼치기</summary>
        public static IEnumerable<Occurrence> Expand(IEnumerable<ScheduleItem> items, DateTime from, DateTime to)
        {
            foreach (var it in items)
            {
                var len = (it.EndDate.Date - it.StartDate.Date).Days;
                if (it.Repeat == "없음")
                {
                    if (it.EndDate.Date >= from && it.StartDate.Date <= to)
                        yield return new Occurrence { Item = it, Start = it.StartDate.Date, End = it.EndDate.Date };
                    continue;
                }
                for (int k = 0; k < 600; k++)
                {
                    DateTime s = it.Repeat switch
                    {
                        "매주" => it.StartDate.Date.AddDays(7 * k),
                        "매월" => it.StartDate.Date.AddMonths(k),
                        _      => it.StartDate.Date.AddYears(k),
                    };
                    if (s > to) break;
                    var e = s.AddDays(len);
                    if (e >= from) yield return new Occurrence { Item = it, Start = s, End = e, Nth = k };
                }
            }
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
