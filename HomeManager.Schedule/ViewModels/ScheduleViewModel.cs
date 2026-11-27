using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;

namespace HomeManager.Schedule.ViewModels
{

    public partial class ScheduleViewModel : ModuleViewModelBase
    {
        public static readonly string[] Categories = ScheduleLogic.Categories;
        public static readonly string[] Repeats = ScheduleLogic.Repeats;
        public static readonly (int Days, string Text)[] Reminds = ScheduleLogic.Reminds;
        public string[] CategoryList => Categories;
        public string[] RepeatList => Repeats;
        public List<string> RemindList => Reminds.Select(r => r.Text).ToList();

        public static string ColorOf(ScheduleItem i) => ScheduleLogic.ColorOf(i);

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

        private static void FixUp(LifeStore<ScheduleData> store) { if (ScheduleLogic.FixUp(store.Data)) store.Save("일정 형식 정리"); }

        protected override bool ReloadIfChanged()
        {
            if (!_store.ReloadIfChanged()) return false;
            FixUp(_store); return true;
        }

        // ── 반복 일정 펼치기 ──
        public static IEnumerable<Occurrence> Expand(IEnumerable<ScheduleItem> items, DateTime from, DateTime to) => ScheduleLogic.Expand(items, from, to);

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
        public static List<string> Alerts() => ScheduleLogic.Alerts(new LifeStore<ScheduleData>("schedule.json").Data);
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
