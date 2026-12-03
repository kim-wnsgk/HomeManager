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
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private List<Occurrence> _searchResults = new();
        [ObservableProperty] private string _summaryText = "";
        public bool IsSearching => !string.IsNullOrWhiteSpace(Search);
        partial void OnSearchChanged(string value) { OnPropertyChanged(nameof(IsSearching)); Refresh(); }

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
            // 체크 상태는 새로 읽어도 유지
            var dayIds = DayEvents.Where(o => o.IsChecked).Select(o => o.Item.Id).ToHashSet();
            var searchIds = SearchResults.Where(o => o.IsChecked).Select(o => o.Item.Id).ToHashSet();
            RefreshCore();
            foreach (var o in DayEvents) { o.IsChecked = dayIds.Contains(o.Item.Id); o.CheckChanged = NotifyChecks; }
            foreach (var o in SearchResults) { o.IsChecked = searchIds.Contains(o.Item.Id); o.CheckChanged = NotifyChecks; }
            NotifyChecks();
        }

        // ── 체크해서 한꺼번에 삭제 (그날 일정 / 검색 결과 중 보이는 쪽) ──
        private List<Occurrence> CheckRows => IsSearching ? SearchResults : DayEvents;
        public int CheckedCount => CheckRows.Count(o => o.IsChecked);
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        /// <summary>보이는 목록 전체 선택/해제</summary>
        public bool AllChecked
        {
            get => CheckRows.Count > 0 && CheckRows.All(o => o.IsChecked);
            set { foreach (var o in CheckRows) o.IsChecked = value; NotifyChecks(); }
        }
        private void NotifyChecks()
        {
            foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteCheckedText), nameof(AllChecked) }) OnPropertyChanged(p);
        }

        [RelayCommand]
        private void DeleteChecked()
        {
            var del = CheckRows.Where(o => o.IsChecked).Select(o => o.Item).Distinct().ToList();
            if (del.Count == 0) return;
            var msg = $"{del.Count}개를 삭제할까요?" + (del.Any(i => i.Repeat != "없음") ? "\n(반복 일정은 모든 회차가 지워져요)" : "");
            if (System.Windows.MessageBox.Show(msg, "삭제 확인",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            foreach (var it in del) _store.Data.Items.Remove(it);
            foreach (var o in DayEvents.Concat(SearchResults)) o.IsChecked = false;
            _store.Save($"일정 삭제: {del.Count}개");
            Refresh();
            ShowToast($"일정 {del.Count}개를 지웠어요", () => { _store.Data.Items.AddRange(del); _store.Save($"일정 복구: {del.Count}개"); Refresh(); });
        }

        private void RefreshCore()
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

            // 검색: 제목·장소·메모·분류 (반복 일정은 다가오는 회차, 없으면 마지막 회차)
            var q = Search.Trim();
            SearchResults = q == "" ? new() : Filtered
                .Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Place.Contains(q, StringComparison.OrdinalIgnoreCase)
                         || i.Memo.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(i => Expand(new[] { i }, DateTime.Today, DateTime.Today.AddYears(2)).FirstOrDefault()
                          ?? Expand(new[] { i }, i.StartDate.Date, DateTime.Today).LastOrDefault())
                .OfType<Occurrence>()
                .OrderBy(o => o.End < DateTime.Today ? 1 : 0).ThenBy(o => o.End < DateTime.Today ? -o.Start.Ticks : o.Start.Ticks)
                .Take(80).ToList();

            // 요약: 오늘 · 이번 주
            var t = DateTime.Today;
            var weekEnd = t.AddDays(6 - (int)t.DayOfWeek);
            var todayN = Expand(Filtered, t, t).Count(o => !o.IsDone);
            var weekN = Expand(Filtered, t, weekEnd).Count(o => !o.IsDone);
            SummaryText = (todayN > 0 ? $"오늘 일정 {todayN}개" : "오늘은 일정이 없어요") + (weekN > todayN ? $" · 이번 주 {weekN}개" : "");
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

        /// <summary>보고 있는 일정을 그대로 복사해 새 일정으로 (날짜만 바꿔 저장)</summary>
        [RelayCommand]
        private void CopyEdit()
        {
            if (EditItem == null) return;
            EditItem = null;
            EError = "복사본이에요. 날짜를 바꾸고 저장하세요.";
            FocusTitle?.Invoke();
        }

        [RelayCommand] private void ClearSearch() => Search = "";

        private static bool ValidTime(string t) => string.IsNullOrWhiteSpace(t) || SmartInput.ParseTime(t) != null;
        private static string NormTime(string t) => SmartInput.ParseTime(t) ?? "";

        [RelayCommand]
        private void SaveEdit()
        {
            if (string.IsNullOrWhiteSpace(ETitle)) { EError = "일정 이름을 넣어주세요."; return; }
            if (!EAllDay && (!ValidTime(EStartTime) || !ValidTime(EEndTime) || string.IsNullOrWhiteSpace(EStartTime))) { EError = "시간을 알아볼 수 없어요. 1430, 14:30, 오후 2시 처럼 넣어주세요."; return; }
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

        [RelayCommand] private void Jump(Occurrence? o) { if (o != null) { Search = ""; SelectedDate = o.Start; } }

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
