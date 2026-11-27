using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;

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
    public class Occurrence
    {
        public ScheduleItem Item { get; init; } = null!;
        public DateTime Start { get; init; }
        public DateTime End { get; init; }
        public int Nth { get; init; }    // 매년 반복: 몇 번째 (기념일 N주년)
        public string Title => Item.Title + (Item.Repeat == "매년" && Nth > 0 && Item.Category is "기념일" && !Item.Title.Contains("주년") ? $" {Nth}주년" : "")
                                         + (Item.Repeat == "매년" && Nth > 0 && Item.Category is "생일" ? $" ({Nth}번째)" : "");
        public string TimeText => Item.IsAllDay ? "하루 종일" : $"{Item.StartTime}{(string.IsNullOrEmpty(Item.EndTime) ? "" : "~" + Item.EndTime)}";
        public string Color => ScheduleViewModel.ColorOf(Item);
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

    public partial class ScheduleViewModel : ModuleViewModelBase
    {
        public static readonly string[] Categories = { "일반", "기념일", "생일", "병원", "여행", "모임/약속", "업무", "집안일", "기타" };
        public static readonly string[] Repeats = { "없음", "매주", "매월", "매년" };
        public static readonly (int Days, string Text)[] Reminds = { (-1, "알림 안 함"), (0, "당일"), (1, "하루 전"), (3, "3일 전"), (7, "일주일 전") };
        public string[] CategoryList => Categories;
        public string[] RepeatList => Repeats;
        public List<string> RemindList => Reminds.Select(r => r.Text).ToList();

        public static string ColorOf(ScheduleItem i) => i.Category switch
        {
            "기념일" or "생일" => "#E5484D",
            "병원" => "#12A26B",
            "여행" => "#F0A500",
            _ => (string.IsNullOrEmpty(i.Owner) ? "공동" : i.Owner) switch { "남편" => "#3D63DD", "아내" => "#DB5C8A", _ => "#8B6BD9" }
        };

        private readonly LifeStore<ScheduleData> _store;
        private readonly AppLogger _logger;

        [ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
        [ObservableProperty] private List<ScheduleDayCell> _days = new();
        [ObservableProperty] private List<Occurrence> _dayEvents = new();
        [ObservableProperty] private List<Occurrence> _upcoming = new();
        [ObservableProperty] private string _ownerFilter = "전체";

        // 편집
        [ObservableProperty] private bool _isEditing;
        [ObservableProperty] private ScheduleItem? _editItem;
        [ObservableProperty] private string _eTitle = "";
        [ObservableProperty] private string _eMemo = "";
        [ObservableProperty] private string _ePlace = "";
        [ObservableProperty] private string _eOwner = "공동";
        [ObservableProperty] private string _eCategory = "일반";
        [ObservableProperty] private DateTime _eStart = DateTime.Today;
        [ObservableProperty] private DateTime _eEnd = DateTime.Today;
        [ObservableProperty] private bool _eAllDay = true;
        [ObservableProperty] private string _eStartTime = "";
        [ObservableProperty] private string _eEndTime = "";
        [ObservableProperty] private string _eRepeat = "없음";
        [ObservableProperty] private string _eRemind = "하루 전";
        [ObservableProperty] private string _eError = "";

        public string MonthLabel => Month.ToString("yyyy년 M월");
        public string SelectedLabel => SelectedDate.ToString("M월 d일 dddd") + (KoreanHolidays.Name(SelectedDate) is { } h ? $" · {h}" : "");
        public bool IsNew => EditItem == null;
        public string EditTitleText => IsNew ? "새 일정" : "일정 수정";

        public ScheduleViewModel(AppLogger logger)
        {
            _logger = logger;
            _store = new LifeStore<ScheduleData>("schedule.json");
            FixUp(_store);
            Refresh();
        }

        private static void FixUp(LifeStore<ScheduleData> store)
        {
            bool changed = false;
            foreach (var s in store.Data.Items)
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
            if (changed) store.Save("일정 형식 정리");
        }

        protected override bool ReloadIfChanged()
        {
            if (!_store.ReloadIfChanged()) return false;
            FixUp(_store); return true;
        }

        // ── 반복 일정 펼치기 ──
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

        partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
        partial void OnSelectedDateChanged(DateTime value)
        {
            OnPropertyChanged(nameof(SelectedLabel));
            if (value.Year != Month.Year || value.Month != Month.Month) Month = new DateTime(value.Year, value.Month, 1); else Refresh();
        }
        partial void OnOwnerFilterChanged(string value) => Refresh();
        partial void OnEditItemChanged(ScheduleItem? value) { OnPropertyChanged(nameof(IsNew)); OnPropertyChanged(nameof(EditTitleText)); }
        partial void OnEStartChanged(DateTime value) { if (EEnd < value) EEnd = value; }

        [RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
        [RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
        [RelayCommand] private void Today() { Month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); SelectedDate = DateTime.Today; }
        [RelayCommand] private void PickDay(ScheduleDayCell? c) { if (c != null) SelectedDate = c.Date; }

        private IEnumerable<ScheduleItem> Filtered => _store.Data.Items.Where(i => OwnerFilter == "전체" || i.Owner == OwnerFilter || i.Owner == "공동");

        public override void Refresh()
        {
            var start = Month.AddDays(-(int)Month.DayOfWeek);
            var end = start.AddDays(41);
            var occ = Expand(Filtered, start, end).ToList();
            Days = Enumerable.Range(0, 42).Select(i =>
            {
                var d = start.AddDays(i);
                var evs = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
                return new ScheduleDayCell
                {
                    Date = d, InMonth = d.Month == Month.Month, IsToday = d == DateTime.Today, IsSelected = d == SelectedDate.Date,
                    Holiday = KoreanHolidays.Name(d) ?? "", IsSunday = d.DayOfWeek == DayOfWeek.Sunday, IsSaturday = d.DayOfWeek == DayOfWeek.Saturday,
                    Chips = evs.Take(3).ToList(), More = evs.Count > 3 ? $"+{evs.Count - 3}" : ""
                };
            }).ToList();

            DayEvents = Expand(Filtered, SelectedDate.Date, SelectedDate.Date)
                .OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
            Upcoming = Expand(Filtered, DateTime.Today, DateTime.Today.AddDays(60))
                .Where(o => !o.IsDone).OrderBy(o => o.Start).ThenBy(o => o.Item.StartTime).Take(15).ToList();
            OnPropertyChanged(nameof(SelectedLabel));
        }

        // ── 추가/수정 ──
        [RelayCommand]
        private void New()
        {
            EditItem = null;
            ETitle = ""; EMemo = ""; EPlace = ""; EOwner = OwnerFilter == "전체" ? "공동" : OwnerFilter; ECategory = "일반";
            EStart = SelectedDate.Date; EEnd = SelectedDate.Date; EAllDay = true; EStartTime = ""; EEndTime = ""; ERepeat = "없음"; ERemind = "하루 전"; EError = "";
            IsEditing = true;
            FocusTitle?.Invoke();
        }
        public event Action? FocusTitle;

        [RelayCommand]
        private void Edit(Occurrence? o)
        {
            if (o == null) return;
            var i = o.Item;
            EditItem = i;
            ETitle = i.Title; EMemo = i.Memo; EPlace = i.Place; EOwner = string.IsNullOrEmpty(i.Owner) ? "공동" : i.Owner; ECategory = i.Category;
            EStart = i.StartDate.Date; EEnd = i.EndDate.Date; EAllDay = i.IsAllDay; EStartTime = i.StartTime; EEndTime = i.EndTime;
            ERepeat = i.Repeat; ERemind = Reminds.FirstOrDefault(r => r.Days == i.RemindDays).Text ?? "하루 전"; EError = "";
            IsEditing = true;
        }

        [RelayCommand] private void CancelEdit() { IsEditing = false; EditItem = null; }

        private static bool ValidTime(string t) => string.IsNullOrWhiteSpace(t) || TimeSpan.TryParse(t, out var ts) && ts < TimeSpan.FromDays(1);
        private static string NormTime(string t) => TimeSpan.TryParse(t, out var ts) ? $"{ts.Hours:00}:{ts.Minutes:00}" : "";

        [RelayCommand]
        private void SaveEdit()
        {
            if (string.IsNullOrWhiteSpace(ETitle)) { EError = "일정 이름을 넣어주세요."; return; }
            if (!EAllDay && (!ValidTime(EStartTime) || !ValidTime(EEndTime) || string.IsNullOrWhiteSpace(EStartTime))) { EError = "시간은 14:30 처럼 넣어주세요."; return; }
            var it = EditItem ?? new ScheduleItem { Id = Guid.NewGuid().ToString("N") };
            it.Title = ETitle.Trim(); it.Memo = EMemo.Trim(); it.Place = EPlace.Trim(); it.Owner = EOwner; it.Category = ECategory;
            it.StartDate = EStart.Date; it.EndDate = EEnd.Date < EStart.Date ? EStart.Date : EEnd.Date; it.IsAllDay = EAllDay;
            it.StartTime = EAllDay ? "" : NormTime(EStartTime); it.EndTime = EAllDay ? "" : NormTime(EEndTime);
            it.Repeat = ERepeat; it.RemindDays = Reminds.FirstOrDefault(r => r.Text == ERemind).Days;
            if (EditItem == null) _store.Data.Items.Add(it);
            _store.Save($"일정 {(EditItem == null ? "추가" : "수정")}: {it.Title} ({it.StartDate:yyyy.M.d})");
            IsEditing = false; EditItem = null;
            SelectedDate = it.StartDate;
            Refresh();
            ShowToast($"'{it.Title}' 저장했어요");
        }

        [RelayCommand]
        private void DeleteEdit()
        {
            var it = EditItem;
            if (it == null) return;
            _store.Data.Items.Remove(it);
            _store.Save($"일정 삭제: {it.Title}");
            IsEditing = false; EditItem = null;
            Refresh();
            ShowToast($"'{it.Title}' 일정을 지웠어요", () => { _store.Data.Items.Add(it); _store.Save($"일정 복구: {it.Title}"); Refresh(); });
        }

        [RelayCommand]
        private void ToggleDone(Occurrence? o)
        {
            if (o == null || o.Item.Repeat != "없음") return;
            o.Item.IsDone = !o.Item.IsDone;
            _store.Save($"일정 {(o.Item.IsDone ? "완료" : "완료 취소")}: {o.Item.Title}");
            Refresh();
        }

        [RelayCommand] private void Jump(Occurrence? o) { if (o != null) SelectedDate = o.Start; }

        /// <summary>앱 시작 때 알림: 오늘·알림 기간 안에 든 일정</summary>
        public static List<string> Alerts()
        {
            var store = new LifeStore<ScheduleData>("schedule.json");
            var today = DateTime.Today;
            return Expand(store.Data.Items, today, today.AddDays(7))
                .Where(o => !o.IsDone && o.Item.RemindDays >= 0 && (o.Start - today).Days <= o.Item.RemindDays && o.Start >= today)
                .OrderBy(o => o.Start)
                .Select(o => $"{(o.Start == today ? "오늘" : o.DDay)} {o.Title}" + (o.Item.IsAllDay ? "" : $" {o.Item.StartTime}"))
                .ToList();
        }
    }

    public class ScheduleDayCell
    {
        public DateTime Date { get; set; }
        public int Day => Date.Day;
        public bool InMonth { get; set; }
        public bool IsToday { get; set; }
        public bool IsSelected { get; set; }
        public bool IsSunday { get; set; }
        public bool IsSaturday { get; set; }
        public string Holiday { get; set; } = "";
        public bool IsRedDay => IsSunday || Holiday != "";
        public List<Occurrence> Chips { get; set; } = new();
        public string More { get; set; } = "";
    }
}
