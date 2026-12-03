using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Windows.Threading;

namespace HomeManager.Diary.ViewModels
{

    public partial class DiaryViewModel : ModuleViewModelBase
    {
        private readonly LifeStore<DiaryData> _store = new("diary.json");
        private readonly AppLogger _logger;
        internal LifeStore<DiaryData> Store => _store;

        public List<DiaryDayCell> Days { get; private set; } = new();
        public DiaryPage Husband { get; }
        public DiaryPage Wife { get; }
        public string[] MoodNames => Moods.List.Select(m => m.Name).ToArray();
        public string[] WeatherNames => Moods.Weathers;

        [ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private List<DiaryResult> _results = new();
        [ObservableProperty] private string _monthSummary = "";
        [ObservableProperty] private List<MoodBar> _moodBars = new();
        [ObservableProperty] private List<DiaryResult> _memories = new();
        [ObservableProperty] private string _streakText = "";
        public bool HasMemories => Memories.Count > 0;
        public string MemoriesTitle => $"{SelectedDate:M월 d일}의 지난 일기";
        partial void OnMemoriesChanged(List<DiaryResult> value) { OnPropertyChanged(nameof(HasMemories)); OnPropertyChanged(nameof(MemoriesTitle)); }

        public string MonthLabel => Month.ToString("yyyy년 M월");
        public string SelectedLabel => SelectedDate.ToString("yyyy년 M월 d일 dddd") + (KoreanHolidays.Name(SelectedDate) is { } h ? $" · {h}" : "");
        public bool IsSearching => !string.IsNullOrWhiteSpace(Search);

        public DiaryViewModel(AppLogger logger)
        {
            _logger = logger;
            FixUp();
            Husband = new DiaryPage(this, "남편");
            Wife = new DiaryPage(this, "아내");
            Refresh();
        }

        private void FixUp()
        {
            bool changed = false;
            foreach (var d in _store.Data.Items)
            {
                if (string.IsNullOrEmpty(d.Id)) { d.Id = Guid.NewGuid().ToString("N"); changed = true; }
                var m = Moods.Normalize(d.Mood);
                if (m != d.Mood) { d.Mood = m; changed = true; }
                if (d.Date.TimeOfDay != TimeSpan.Zero) { d.Date = d.Date.Date; changed = true; }
            }
            if (changed) _store.Save("일기 형식 정리");
        }

        protected override bool ReloadIfChanged()
        {
            if (!_store.ReloadIfChanged()) return false;
            FixUp();
            return true;
        }

        partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
        partial void OnSelectedDateChanged(DateTime value)
        {
            Husband.Flush(); Wife.Flush();
            OnPropertyChanged(nameof(SelectedLabel));
            if (value.Year != Month.Year || value.Month != Month.Month) Month = new DateTime(value.Year, value.Month, 1);
            else Refresh();
        }
        partial void OnSearchChanged(string value)
        {
            OnPropertyChanged(nameof(IsSearching));
            RunSearch();
        }

        private void RunSearch()
        {
            var s = Search.Trim();
            var checkedIds = Results.Where(r => r.IsChecked).Select(r => r.Item.Id).ToHashSet();
            Results = s == "" ? new() : _store.Data.Items
                .Where(d => d.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || d.Body.Contains(s, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.Date).Take(100).Select(d => new DiaryResult(d, s)).ToList();
            // 체크 상태는 다시 찾아도 유지
            foreach (var r in Results) { r.IsChecked = checkedIds.Contains(r.Item.Id); r.CheckChanged = NotifyChecks; }
            NotifyChecks();
        }

        // ── 검색 결과에서 체크해서 한꺼번에 삭제 ──
        public int CheckedCount => Results.Count(r => r.IsChecked);
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        /// <summary>보이는 검색 결과 전체 선택/해제</summary>
        public bool AllChecked
        {
            get => Results.Count > 0 && Results.All(r => r.IsChecked);
            set { foreach (var r in Results) r.IsChecked = value; NotifyChecks(); }
        }
        private void NotifyChecks()
        {
            foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteCheckedText), nameof(AllChecked) }) OnPropertyChanged(p);
        }

        [RelayCommand]
        private void DeleteChecked()
        {
            var del = Results.Where(r => r.IsChecked).Select(r => r.Item).ToList();
            if (del.Count == 0) return;
            if (System.Windows.MessageBox.Show($"{del.Count}개를 삭제할까요?", "삭제 확인",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            Husband.Flush(); Wife.Flush();
            foreach (var d in del) _store.Data.Items.Remove(d);
            foreach (var r in Results) r.IsChecked = false;
            _store.Save($"일기 삭제: {del.Count}개");
            Refresh(); RunSearch();
            ShowToast($"일기 {del.Count}개를 지웠어요", () =>
            {
                _store.Data.Items.AddRange(del);
                _store.Save($"일기 복구: {del.Count}개");
                Refresh(); RunSearch();
            });
        }

        [RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
        [RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
        [RelayCommand] private void Today() { SelectedDate = DateTime.Today; }
        [RelayCommand] private void PickDay(DiaryDayCell? c) { if (c != null) SelectedDate = c.Date; }
        [RelayCommand] private void OpenResult(DiaryResult? r) { if (r != null) { Search = ""; SelectedDate = r.Item.Date; } }
        [RelayCommand] private void PrevDay() => SelectedDate = SelectedDate.AddDays(-1);
        [RelayCommand] private void NextDay() => SelectedDate = SelectedDate.AddDays(1);

        public override void Refresh()
        {
            var first = Month;
            var start = first.AddDays(-(int)first.DayOfWeek);
            var items = _store.Data.Items;
            Days = Enumerable.Range(0, 42).Select(i =>
            {
                var d = start.AddDays(i);
                var h = items.FirstOrDefault(x => x.Date.Date == d && x.Author == "남편");
                var w = items.FirstOrDefault(x => x.Date.Date == d && x.Author == "아내");
                return new DiaryDayCell
                {
                    Date = d, InMonth = d.Month == first.Month, IsToday = d == DateTime.Today, IsSelected = d == SelectedDate.Date,
                    HusbandColor = h == null ? DiaryDayCell.NoColor : Moods.ColorOf(h.Mood), WifeColor = w == null ? DiaryDayCell.NoColor : Moods.ColorOf(w.Mood),
                    Holiday = KoreanHolidays.Name(d) ?? "", IsSunday = d.DayOfWeek == DayOfWeek.Sunday, IsSaturday = d.DayOfWeek == DayOfWeek.Saturday
                };
            }).ToList();
            OnPropertyChanged(nameof(Days));

            var inMonth = items.Where(x => x.Date.Year == first.Year && x.Date.Month == first.Month).ToList();
            MonthSummary = $"이번 달 남편 {inMonth.Count(x => x.Author == "남편")}편 · 아내 {inMonth.Count(x => x.Author == "아내")}편";
            var max = Math.Max(1, Moods.List.Max(m => inMonth.Count(x => x.Mood == m.Name)));
            MoodBars = Moods.List.Select(m => new MoodBar(m.Name, m.Color, inMonth.Count(x => x.Mood == m.Name), max)).ToList();

            // 지난 해 같은 날 일기 (N년 전 오늘)
            var sel = SelectedDate.Date;
            Memories = items.Where(x => x.Date.Year < sel.Year && x.Date.Month == sel.Month && x.Date.Day == sel.Day)
                            .OrderByDescending(x => x.Date).Select(x => new DiaryResult(x, "")).ToList();
            // 연속 작성 (오늘 또는 어제까지 끊기지 않은 날 수)
            var dates = items.Select(x => x.Date.Date).ToHashSet();
            var d0 = dates.Contains(DateTime.Today) ? DateTime.Today : DateTime.Today.AddDays(-1);
            int streak = 0;
            while (dates.Contains(d0.AddDays(-streak))) streak++;
            StreakText = streak >= 2 ? $"🔥 {streak}일 연속으로 쓰고 있어요" : dates.Contains(DateTime.Today) ? "오늘 일기 썼어요 ✔" : "오늘 일기를 아직 안 썼어요";

            Husband.Load(); Wife.Load();
            OnPropertyChanged(nameof(SelectedLabel));
        }

        internal void Saved(string label) { _store.Save(label); Refresh(); }

        internal void Deleted(DiaryItem d)
        {
            _store.Data.Items.Remove(d);
            _store.Save($"일기 삭제: {d.Author} {d.Date:yyyy.M.d}");
            Refresh();
            ShowToast($"{d.Author}의 {d.Date:M월 d일} 일기를 지웠어요", () =>
            {
                _store.Data.Items.Add(d);
                _store.Save($"일기 복구: {d.Author} {d.Date:yyyy.M.d}");
                Refresh();
            });
        }
    }

    /// <summary>선택한 날짜의 한 사람 일기 (자동 저장)</summary>
    public partial class DiaryPage : ObservableObject
    {
        private readonly DiaryViewModel _vm;
        public string Author { get; }
        private DiaryItem? _item;
        private bool _loading;
        private readonly DispatcherTimer _autoSave = new() { Interval = TimeSpan.FromMilliseconds(900) };

        [ObservableProperty] private bool _exists;
        [ObservableProperty] private string _title = "";
        [ObservableProperty] private string _body = "";
        [ObservableProperty] private string _mood = "보통";
        [ObservableProperty] private string _weather = "";
        [ObservableProperty] private string _savedText = "";

        public string MoodColor => Moods.ColorOf(Mood);
        public string WriteText => $"{Author}의 일기 쓰기";

        private static readonly string[] Prompts =
        {
            "오늘 있었던 일을 적어보세요", "오늘 가장 고마웠던 일은?", "오늘 웃었던 순간은?", "오늘 먹은 것 중 제일 맛있었던 건?",
            "요즘 가장 신경 쓰이는 일은?", "오늘 배우자에게 하고 싶은 말은?", "이번 주에 꼭 하고 싶은 것은?", "오늘 나를 칭찬한다면?",
            "오늘 하루를 한 단어로 표현하면?", "내일의 나에게 한마디", "최근에 새로 알게 된 것은?", "오늘 힘들었던 일과, 그래도 버틴 나에게",
        };
        /// <summary>날짜마다 바뀌는 오늘의 질문 (빈 일기에 흐리게 보임)</summary>
        public string Prompt => Prompts[Math.Abs(_vm.SelectedDate.DayOfYear * 7 + _vm.SelectedDate.Year + (Author == "아내" ? 5 : 0)) % Prompts.Length];
        public string CountText => Body.Length == 0 ? "" : $"{Body.Replace("\r", "").Replace("\n", "").Length:N0}자";

        public DiaryPage(DiaryViewModel vm, string author)
        {
            _vm = vm; Author = author;
            _autoSave.Tick += (_, _) => { _autoSave.Stop(); Save(); };
        }

        public void Load()
        {
            if (_autoSave.IsEnabled) return;   // 입력 중이면 덮어쓰지 않음
            _loading = true;
            _item = _vm.Store.Data.Items.FirstOrDefault(d => d.Date.Date == _vm.SelectedDate.Date && d.Author == Author);
            Exists = _item != null;
            Title = _item?.Title ?? ""; Body = _item?.Body ?? ""; Mood = _item?.Mood ?? "보통"; Weather = _item?.Weather ?? "";
            SavedText = _item == null ? "" : $"{_item.UpdatedAt:M.d HH:mm} 저장됨";
            _loading = false;
            OnPropertyChanged(nameof(MoodColor)); OnPropertyChanged(nameof(Prompt)); OnPropertyChanged(nameof(CountText));
        }

        public void Flush() { if (_autoSave.IsEnabled) { _autoSave.Stop(); Save(); } }

        partial void OnTitleChanged(string value) => Touch();
        partial void OnBodyChanged(string value) { OnPropertyChanged(nameof(CountText)); Touch(); }
        partial void OnMoodChanged(string value) { OnPropertyChanged(nameof(MoodColor)); Touch(true); }
        partial void OnWeatherChanged(string value) => Touch(true);

        private void Touch(bool now = false)
        {
            if (_loading || _item == null) return;
            SavedText = "입력 중...";
            _autoSave.Stop();
            if (now) Save(); else _autoSave.Start();
        }

        private void Save()
        {
            if (_item == null) return;
            if (_item.Title == Title && _item.Body == Body && _item.Mood == Mood && _item.Weather == Weather) { SavedText = $"{_item.UpdatedAt:HH:mm} 저장됨"; return; }
            _item.Title = Title; _item.Body = Body; _item.Mood = Mood; _item.Weather = Weather; _item.UpdatedAt = DateTime.Now;
            _vm.Saved($"일기 저장: {Author} {_item.Date:yyyy.M.d}");
            SavedText = $"{_item.UpdatedAt:HH:mm} 자동 저장됨";
        }

        [RelayCommand]
        private void Create()
        {
            _item = new DiaryItem { Id = Guid.NewGuid().ToString("N"), Date = _vm.SelectedDate.Date, Author = Author, Mood = "좋음" };
            _vm.Store.Data.Items.Add(_item);
            _vm.Saved($"일기 쓰기: {Author} {_item.Date:yyyy.M.d}");
            FocusRequested?.Invoke();
        }
        public event Action? FocusRequested;

        [RelayCommand] private void SetMood(string? m) { if (m != null) Mood = m; }

        [RelayCommand]
        private void Delete()
        {
            if (_item == null) return;
            _autoSave.Stop();
            var d = _item; _item = null;
            _vm.Deleted(d);
        }
    }

    public class DiaryDayCell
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
        public const string NoColor = "Transparent";   // 빈 날 (null이면 화면 색 변환에서 경고가 남)
        public string HusbandColor { get; set; } = NoColor;
        public string WifeColor { get; set; } = NoColor;
        public bool HasHusband => HusbandColor != NoColor;
        public bool HasWife => WifeColor != NoColor;
    }

    public partial class DiaryResult : ObservableObject
    {
        public DiaryItem Item { get; }
        public string Snippet { get; }
        /// <summary>한꺼번에 삭제할 체크 (저장 안 함)</summary>
        [ObservableProperty] private bool _isChecked;
        public Action? CheckChanged;
        partial void OnIsCheckedChanged(bool value) => CheckChanged?.Invoke();
        public DiaryResult(DiaryItem d, string q)
        {
            Item = d;
            var i = d.Body.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            var s = i < 0 ? d.Body : d.Body.Substring(Math.Max(0, i - 20));
            s = s.Replace("\n", " ");
            Snippet = s.Length > 80 ? s[..80] + "…" : s;
        }
        public string DateText => Item.Date.ToString("yyyy.M.d (ddd)");
        public string YearsAgoText => $"{Math.Max(1, DateTime.Today.Year - Item.Date.Year)}년 전 · {Item.Date:yyyy.M.d} · {Item.Author}";
        public string Title => string.IsNullOrWhiteSpace(Item.Title) ? "(제목 없음)" : Item.Title;
        public string MoodColor => Moods.ColorOf(Item.Mood);
    }

    public record MoodBar(string Name, string Color, int Count, int Max)
    {
        public double Ratio => (double)Count / Max;
    }
}
