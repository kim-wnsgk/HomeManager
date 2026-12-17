using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Shift;
using System.Collections.ObjectModel;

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
        public List<string> RemindTimeList => ScheduleLogic.RemindTimes.Select(r => r.Text).ToList();

        public static string ColorOf(ScheduleItem i) => ScheduleLogic.ColorOf(i);

        private readonly LifeStore<ScheduleData> _store;
        private readonly AppLogger _logger;
        private readonly LifeStore<ShiftData> _shifts = new(ShiftLogic.FileName);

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
        [ObservableProperty] private string _eRemindTime = "30분 전";
        [ObservableProperty] private bool _eHasUntil;
        [ObservableProperty] private DateTime _eUntil = DateTime.Today.AddMonths(3);
        [ObservableProperty] private bool _eLunar;
        [ObservableProperty] private bool _ePinned;
        public bool EIsRepeat => ERepeat != "없음";
        public bool EIsYearly => ERepeat == ScheduleLogic.RYearly;
        public string ERepeatHint => ERepeat == "없음" ? "" : ScheduleLogic.RepeatText(new ScheduleItem { Repeat = ERepeat, StartDate = EStart, Lunar = ELunar });
        public string ELunarHint => $"이 날은 음력 {ScheduleLogic.LunarText(EStart, false)}";
        partial void OnERepeatChanged(string value)
        {
            foreach (var n in new[] { nameof(EIsRepeat), nameof(EIsYearly), nameof(ERepeatHint) }) OnPropertyChanged(n);
            if (value != ScheduleLogic.RYearly) ELunar = false;
        }
        partial void OnELunarChanged(bool value) => OnPropertyChanged(nameof(ERepeatHint));
        partial void OnECategoryChanged(string value) { if (value is "기념일" or "생일" && ERepeat == "없음" && IsNew) ERepeat = ScheduleLogic.RYearly; }

        // ── 한 줄로 추가 ──
        [ObservableProperty] private string _quickText = "";
        [ObservableProperty] private string _quickPreview = "";
        partial void OnQuickTextChanged(string value)
        {
            var it = string.IsNullOrWhiteSpace(value) ? null : ScheduleQuick.Parse(value, DateTime.Today);
            QuickPreview = it == null ? "" : $"→ {it.Title} · {ScheduleQuick.Preview(it, DateTime.Today)}  (Enter로 추가)";
        }
        [RelayCommand]
        private void QuickAdd()
        {
            var it = ScheduleQuick.Parse(QuickText, DateTime.Today);
            if (it == null) return;
            it.Owner = OwnerFilter == "전체" ? "공동" : OwnerFilter;
            _store.Data.Items.Add(it);
            _store.Save($"일정 추가: {it.Title} ({it.StartDate:yyyy.M.d})");
            QuickText = "";
            SelectedDate = it.StartDate;
            Refresh();
            ShowToast($"'{it.Title}' {ScheduleQuick.Preview(it, DateTime.Today)} 추가", () => { _store.Data.Items.Remove(it); _store.Save($"일정 추가 취소: {it.Title}"); Refresh(); });
        }

        // ── D-day ──
        [ObservableProperty] private List<ScheduleLogic.DDayRow> _dDays = new();
        [RelayCommand] private void GoDDay(ScheduleLogic.DDayRow? r) { if (r != null) { Search = ""; SelectedDate = r.Date; } }

        // ── 근무표 ──
        [ObservableProperty] private bool _shiftMode;
        [ObservableProperty] private string _brush = "";
        [ObservableProperty] private List<BrushChip> _brushes = new();
        [ObservableProperty] private string _shiftNow = "";
        [ObservableProperty] private string _shiftStat = "";
        [ObservableProperty] private string _dayShiftTitle = "";
        [ObservableProperty] private string _dayShiftSub = "";
        [ObservableProperty] private string _dayShiftColor = "#3B3F8F";
        [ObservableProperty] private List<ShiftBarSeg> _dayBar = new();
        public string ShiftOwner => _shifts.Data.Owner;
        public string ShiftButtonText => ShiftMode ? "✔ 근무 입력 끝" : $"🩺 {ShiftOwner} 근무표 입력";
        public string LunarLabel => "음력 " + ScheduleLogic.LunarText(SelectedDate, false);
        private int _painted;
        partial void OnShiftModeChanged(bool value)
        {
            OnPropertyChanged(nameof(ShiftButtonText));
            if (value && Brush == "") Brush = ShiftLogic.Ordered(_shifts.Data).FirstOrDefault()?.Id ?? "";
            if (!value && _painted > 0) { _shifts.Save($"근무표 입력: {_painted}칸"); _painted = 0; }
            RefreshBrushes();
        }
        partial void OnBrushChanged(string value) => RefreshBrushes();
        private void RefreshBrushes() => Brushes = ShiftLogic.Ordered(_shifts.Data)
            .Select(t => new BrushChip(t.Id, $"{ShiftLogic.Icon(t)} {t.Code}  {t.Name}", ShiftLogic.IsWork(t) ? ShiftLogic.TimeText(t) : "쉬는 날", t.Color, t.Id == Brush))
            .Append(new BrushChip("-", "⌫ 지우기", "칸 비우기", "#6B7280", Brush == "-")).ToList();
        [RelayCommand]
        private void ToggleShift()
        {
            if (ShiftLogic.Ensure(_shifts.Data)) _shifts.Save("근무 종류 기본값");
            ShiftSettingsOpen = false;
            ShiftMode = !ShiftMode;
        }
        [RelayCommand] private void SetBrush(string? id) { if (id != null) Brush = id; }
        /// <summary>근무 입력 중 날짜 누르기: 고른 근무를 칠함 (같은 근무면 지움). 드래그하면 여러 날 연속</summary>
        public void Paint(DateTime day, bool dragging = false)
        {
            var cur = ShiftLogic.On(_shifts.Data, day);
            var id = Brush == "-" ? "" : !dragging && cur?.Type.Id == Brush ? "" : Brush;
            if (dragging && cur?.Type.Id == id) return;
            if (!ShiftLogic.Set(_shifts.Data, day, id)) return;
            _painted++;
            if (_painted >= 20) { _shifts.Save($"근무표 입력: {_painted}칸"); _painted = 0; }
            SelectedDate = day;
            RefreshCore();
        }

        // ── 근무 시간 설정 ──
        [ObservableProperty] private bool _shiftSettingsOpen;
        [ObservableProperty] private string _sOwner = "아내";
        public ObservableCollection<ShiftTypeRow> ShiftTypes { get; } = new();
        [RelayCommand]
        private void OpenShiftSettings()
        {
            ShiftLogic.Ensure(_shifts.Data);
            ShiftTypes.Clear();
            foreach (var t in ShiftLogic.Ordered(_shifts.Data)) ShiftTypes.Add(new ShiftTypeRow(t));
            SOwner = _shifts.Data.Owner;
            IsEditing = false; Search = "";
            ShiftSettingsOpen = true;
        }
        [RelayCommand] private void CloseShiftSettings() => ShiftSettingsOpen = false;
        [RelayCommand] private void AddShiftType() => ShiftTypes.Add(new ShiftTypeRow(new ShiftType { Code = "S", Name = "새 근무", Start = "09:00", End = "18:00", Color = "#1098AD" }));
        [RelayCommand] private void RemoveShiftType(ShiftTypeRow? r) { if (r != null) ShiftTypes.Remove(r); }
        [RelayCommand]
        private void ResetShiftTypes()
        {
            ShiftTypes.Clear();
            var tmp = new ShiftData(); ShiftLogic.Ensure(tmp);
            // 이미 적힌 근무가 사라지지 않게 같은 Id는 유지
            foreach (var t in ShiftLogic.Ordered(tmp)) ShiftTypes.Add(new ShiftTypeRow(_shifts.Data.Types.FirstOrDefault(x => x.Id == t.Id) is { } old ? Copy(t, old) : t));
            static ShiftType Copy(ShiftType from, ShiftType to) { to.Name = from.Name; to.Code = from.Code; to.Start = from.Start; to.End = from.End; to.Color = from.Color; to.RemindMinutes = from.RemindMinutes; return to; }
        }
        [RelayCommand]
        private void SaveShiftSettings()
        {
            if (ShiftTypes.Any(r => string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.Code))) { ShowToast("이름과 짧은 글자(D·E·N)를 모두 적어주세요"); return; }
            if (ShiftTypes.FirstOrDefault(r => r.IsWork && (SmartInput.ParseTime(r.Start) == null || SmartInput.ParseTime(r.End) == null)) is { } bad) { ShowToast($"'{bad.Name}' 시간을 알아볼 수 없어요 (예: 0700, 23:00)"); return; }
            var d = _shifts.Data;
            var keep = ShiftTypes.Select(r => r.T).ToHashSet();
            d.Days.RemoveAll(x => d.Types.Any(t => t.Id == x.TypeId && !keep.Contains(t)));
            for (int i = 0; i < ShiftTypes.Count; i++) { ShiftTypes[i].Apply(); ShiftTypes[i].T.Order = i; }
            d.Types = ShiftTypes.Select(r => r.T).ToList();
            d.Owner = SOwner;
            _shifts.Save("근무 시간 설정");
            ShiftSettingsOpen = false;
            OnPropertyChanged(nameof(ShiftButtonText));
            RefreshBrushes();
            Refresh();
            ShowToast("근무 시간을 저장했어요");
        }

        // ── 반복 일정 하루만 빼기 / D-day 고정 ──
        [RelayCommand]
        private void SkipDay(Occurrence? o)
        {
            if (o == null || o.Item.Repeat == "없음") return;
            var it = o.Item; var day = o.Start;
            ScheduleLogic.Skip(it, day);
            _store.Save($"반복 일정 {day:M.d} 빼기: {it.Title}");
            IsEditing = false; EditItem = null;
            Refresh();
            ShowToast($"'{it.Title}' {day:M.d}만 뺐어요", () => { it.Skips.Remove(day); _store.Save($"빼기 취소: {it.Title}"); Refresh(); });
        }
        [RelayCommand]
        private void TogglePin(Occurrence? o)
        {
            if (o == null) return;
            o.Item.Pinned = !o.Item.Pinned;
            _store.Save($"D-day {(o.Item.Pinned ? "고정" : "풀기")}: {o.Item.Title}");
            Refresh();
        }
        /// <summary>편집 중인 회차 날짜 (반복 일정 '이 날만 빼기'용)</summary>
        [ObservableProperty] private Occurrence? _editOcc;
        public bool CanSkip => EditOcc != null && EditItem?.Repeat != "없음";
        partial void OnEditOccChanged(Occurrence? value) => OnPropertyChanged(nameof(CanSkip));
        [RelayCommand] private void SkipEdit() => SkipDay(EditOcc);

        public string MonthLabel => Month.ToString("yyyy년 M월");
        public string SelectedLabel => SelectedDate.ToString("M월 d일 dddd") + (KoreanHolidays.Name(SelectedDate) is { } h ? $" · {h}" : "");
        public bool IsNew => EditItem == null;
        public string EditTitleText => IsNew ? "새 일정" : "일정 수정";

        public ScheduleViewModel(AppLogger logger)
        {
            _logger = logger;
            _store = new LifeStore<ScheduleData>("schedule.json");
            FixUp(_store);
            RefreshBrushes();
            Refresh();
        }

        private static void FixUp(LifeStore<ScheduleData> store) { if (ScheduleLogic.FixUp(store.Data)) store.Save("일정 형식 정리"); }

        protected override bool ReloadIfChanged()
        {
            var a = _store.ReloadIfChanged();
            var b = !ShiftMode && _shifts.ReloadIfChanged();
            if (!a && !b) return false;
            if (a) FixUp(_store);
            return true;
        }

        // ── 반복 일정 펼치기 ──
        public static IEnumerable<Occurrence> Expand(IEnumerable<ScheduleItem> items, DateTime from, DateTime to) => ScheduleLogic.Expand(items, from, to);

        partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
        partial void OnSelectedDateChanged(DateTime value)
        {
            OnPropertyChanged(nameof(SelectedLabel)); OnPropertyChanged(nameof(LunarLabel));
            if (value.Year != Month.Year || value.Month != Month.Month) Month = new DateTime(value.Year, value.Month, 1); else Refresh();
        }
        partial void OnOwnerFilterChanged(string value) => Refresh();
        partial void OnEditItemChanged(ScheduleItem? value) { OnPropertyChanged(nameof(IsNew)); OnPropertyChanged(nameof(EditTitleText)); }
        partial void OnEStartChanged(DateTime value) { if (EEnd < value) EEnd = value; OnPropertyChanged(nameof(ERepeatHint)); OnPropertyChanged(nameof(ELunarHint)); }

        [RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
        [RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
        [RelayCommand] private void Today() { Month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); SelectedDate = DateTime.Today; }
        [RelayCommand] private void PickDay(ScheduleDayCell? c) { if (c == null) return; if (ShiftMode) Paint(c.Date); else SelectedDate = c.Date; }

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
            var sd = _shifts.Data;
            Days = Enumerable.Range(0, 42).Select(i =>
            {
                var d = start.AddDays(i);
                var sh = ShiftLogic.On(sd, d);
                var carry = ShiftLogic.CarryIn(sd, d);
                var lunar = ScheduleLogic.ToLunar(d);
                var evs = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
                return new ScheduleDayCell
                {
                    Date = d, InMonth = d.Month == Month.Month, IsToday = d == DateTime.Today, IsSelected = d == SelectedDate.Date,
                    Holiday = KoreanHolidays.Name(d) ?? "", IsSunday = d.DayOfWeek == DayOfWeek.Sunday, IsSaturday = d.DayOfWeek == DayOfWeek.Saturday,
                    Chips = evs.Take(carry != null ? 2 : 3).ToList(), More = evs.Count > (carry != null ? 2 : 3) ? $"+{evs.Count - (carry != null ? 2 : 3)}" : "",
                    Lunar = KoreanHolidays.Name(d) == null && lunar is { D: 1 or 15, Leap: false } l ? $"음{l.M}.{l.D}" : "",
                    ShiftCode = sh?.Type.Code ?? "", ShiftColor = sh?.Type.Color ?? "#00000000", ShiftIcon = sh?.Icon ?? "",
                    ShiftTip = sh == null ? "" : $"{sh.Type.Name} {sh.TimeText}",
                    Carry = carry == null ? "" : $"🌙 ~{carry.Type.End} 퇴근", CarryColor = carry?.Type.Color ?? "#00000000"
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
            DDays = ScheduleLogic.DDays(_store.Data, DateTime.Today);
            RefreshShift();
        }

        private void RefreshShift()
        {
            var sd = _shifts.Data;
            ShiftNow = sd.Days.Count == 0 ? "" : ShiftLogic.NowText(sd, DateTime.Now, sd.Owner);
            var st = ShiftLogic.Month(sd, Month);
            ShiftStat = st.Counts.Count == 0 ? "위에서 근무를 고르고 달력 날짜를 누르세요 (끌면 여러 날 한 번에). 같은 근무를 다시 누르면 지워져요."
                : $"{Month:M월}: " + string.Join(" · ", st.Counts.Select(c => $"{c.Code} {c.Count}")) + $" · 근무 {st.Hours:0.#}시간" + (st.Nights > 0 ? $" · 나이트 {st.Nights}번" : "");
            var on = ShiftLogic.On(sd, SelectedDate);
            var carry = ShiftLogic.CarryIn(sd, SelectedDate);
            if (on == null && carry == null) { DayShiftTitle = ""; DayBar = new(); return; }
            var main = on ?? carry!;
            DayShiftTitle = on == null ? $"🌙 전날 {carry!.Type.Name} · 아침 {carry.Type.End} 퇴근"
                : $"{on.Icon} {sd.Owner} {on.Type.Name}" + (on.IsWork ? $"  {on.TimeText}" : "");
            DayShiftSub = (carry != null && on != null ? $"아침 {carry.Type.End}까지 전날 {carry.Type.Name} · " : "")
                + (on is { Overnight: true } ? "밤새 일하고 다음 날 아침 퇴근" : on is { IsWork: false } ? "쉬는 날" : on != null ? $"{ShiftLogic.Hours(on.Type):0.#}시간 근무" : "");
            DayShiftColor = main.Type.Color;
            DayBar = ShiftLogic.Bars(sd, SelectedDate).Select(b => new ShiftBarSeg(b.From, b.To, b.Color)).ToList();
        }

        // ── 추가/수정 ──
        [RelayCommand]
        private void New()
        {
            EditItem = null;
            ETitle = ""; EMemo = ""; EPlace = ""; EOwner = OwnerFilter == "전체" ? "공동" : OwnerFilter; ECategory = "일반";
            EStart = SelectedDate.Date; EEnd = SelectedDate.Date; EAllDay = true; EStartTime = ""; EEndTime = ""; ERepeat = "없음"; ERemind = "하루 전"; EError = "";
            ERemindTime = "30분 전"; EHasUntil = false; EUntil = SelectedDate.Date.AddMonths(3); ELunar = false; EPinned = false; EditOcc = null;
            ShiftSettingsOpen = false;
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
            ERemindTime = ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Minutes == i.RemindMinutes).Text ?? "안 함";
            EHasUntil = i.RepeatUntil != null; EUntil = i.RepeatUntil ?? i.StartDate.AddMonths(3); ELunar = i.Lunar; EPinned = i.Pinned;
            EditOcc = o; ShiftSettingsOpen = false;
            IsEditing = true;
        }

        [RelayCommand] private void CancelEdit() { IsEditing = false; EditItem = null; }

        /// <summary>보고 있는 일정을 그대로 복사해 새 일정으로 (날짜만 바꿔 저장)</summary>
        [RelayCommand]
        private void CopyEdit()
        {
            if (EditItem == null) return;
            EditItem = null; EditOcc = null;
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
            it.RemindMinutes = EAllDay ? -1 : ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Text == ERemindTime).Minutes;
            it.RepeatUntil = ERepeat != "없음" && EHasUntil ? EUntil.Date : null;
            it.Lunar = ERepeat == ScheduleLogic.RYearly && ELunar;
            it.Pinned = EPinned;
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

        /// <summary>PC 켜 둔 동안 울릴 알림 (일정 시간 알림 · 출근 알림)</summary>
        public static List<ScheduleLogic.Notice> Notices(DateTime from, DateTime to)
        {
            var s = new LifeStore<ScheduleData>("schedule.json").Data;
            var w = new LifeStore<ShiftData>(ShiftLogic.FileName).Data;
            return ScheduleLogic.Notices(s, from, to).Concat(ShiftLogic.Notices(w, from, to, w.Owner)).OrderBy(n => n.When).ToList();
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
        public string Lunar { get; set; } = "";
        public string ShiftCode { get; set; } = "";
        public string ShiftColor { get; set; } = "#00000000";
        public string ShiftIcon { get; set; } = "";
        public string ShiftTip { get; set; } = "";
        public bool HasShift => ShiftCode != "";
        public string Carry { get; set; } = "";
        public string CarryColor { get; set; } = "#00000000";
    }

    public record BrushChip(string Id, string Text, string Sub, string Color, bool IsOn);
    /// <summary>24시간 막대 한 구간 (0~1 비율)</summary>
    public record ShiftBarSeg(double From, double To, string Color)
    {
        public System.Windows.GridLength Before => new(Math.Max(0.0001, From), System.Windows.GridUnitType.Star);
        public System.Windows.GridLength Width => new(Math.Max(0.004, To - From), System.Windows.GridUnitType.Star);
        public System.Windows.GridLength After => new(Math.Max(0.0001, 1 - To), System.Windows.GridUnitType.Star);
    }

    /// <summary>근무 시간 설정 한 줄</summary>
    public partial class ShiftTypeRow : ObservableObject
    {
        public ShiftType T { get; }
        public static readonly string[] Palette = { "#F2A900", "#E8590C", "#3B3F8F", "#12A26B", "#DB5C8A", "#1098AD", "#7048E8", "#6B7280" };
        public ShiftTypeRow(ShiftType t)
        {
            T = t; _name = t.Name; _code = t.Code; _color = t.Color; _isWork = ShiftLogic.IsWork(t); _start = t.Start; _end = t.End;
            _remind = ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Minutes == t.RemindMinutes).Text ?? "안 함";
            if (!_isWork) { _start = "09:00"; _end = "18:00"; }
        }
        [ObservableProperty] private string _name;
        [ObservableProperty] private string _code;
        [ObservableProperty] private string _color;
        [ObservableProperty] private bool _isWork;
        [ObservableProperty] private string _start;
        [ObservableProperty] private string _end;
        [ObservableProperty] private string _remind;
        public List<string> RemindList => ScheduleLogic.RemindTimes.Select(r => r.Text).ToList();
        public string Preview
        {
            get
            {
                if (!IsWork) return "💤 쉬는 날";
                var t = new ShiftType { Start = SmartInput.ParseTime(Start) ?? "", End = SmartInput.ParseTime(End) ?? "" };
                return t.Start == "" || t.End == "" ? "시간을 알아볼 수 없어요" : $"{ShiftLogic.Icon(t)} {ShiftLogic.TimeText(t)} · {ShiftLogic.Hours(t):0.#}시간";
            }
        }
        partial void OnStartChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnEndChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnIsWorkChanged(bool value) => OnPropertyChanged(nameof(Preview));
        [RelayCommand] private void NextColor() => Color = Palette[(Array.IndexOf(Palette, Color) + 1) % Palette.Length];
        public void Apply()
        {
            T.Name = Name.Trim(); T.Code = Code.Trim().ToUpperInvariant(); T.Color = Color;
            T.Start = IsWork ? SmartInput.ParseTime(Start) ?? "" : ""; T.End = IsWork ? SmartInput.ParseTime(End) ?? "" : "";
            T.RemindMinutes = IsWork ? ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Text == Remind).Minutes : -1;
        }
    }
}
