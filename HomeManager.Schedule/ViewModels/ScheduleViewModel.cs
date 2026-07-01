using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace HomeManager.Schedule.ViewModels
{
    public partial class ScheduleViewModel : ObservableObject
    {
        private readonly AppLogger _logger;
        private readonly List<ScheduleItem> _allItems = new();

        public ObservableCollection<ScheduleItem>    MonthItems       { get; } = new();
        public ObservableCollection<ScheduleItem>    SelectedDayItems { get; } = new();
        public ObservableCollection<ScheduleItem>    UpcomingItems    { get; } = new();
        public ObservableCollection<CalendarDayCell> CalendarDays     { get; } = new();

        public List<string> CategoryOptions { get; } =
            new() { "공통", "남편", "아내", "기념일", "병원", "여행", "기타" };

        [ObservableProperty] private DateTime _currentMonth  = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        [ObservableProperty] private DateTime _selectedDate  = DateTime.Today;
        [ObservableProperty] private string   _inputTitle    = "";
        [ObservableProperty] private string   _inputMemo     = "";
        [ObservableProperty] private string   _inputCategory = "공통";
        [ObservableProperty] private DateTime _inputStartDate = DateTime.Today;
        [ObservableProperty] private DateTime _inputEndDate   = DateTime.Today;
        [ObservableProperty] private bool     _inputIsAllDay  = true;

        public string CurrentMonthLabel => CurrentMonth.ToString("yyyy년 MM월");

        partial void OnCurrentMonthChanged(DateTime v) { OnPropertyChanged(nameof(CurrentMonthLabel)); BuildCalendar(); FilterMonth(); }
        partial void OnSelectedDateChanged(DateTime v) { FilterDay(); BuildCalendar(); }
        partial void OnInputTitleChanged(string v)     => AddCommand.NotifyCanExecuteChanged();

        public ScheduleViewModel(AppLogger logger)
        {
            _logger = logger;
            var data = DataService.Load<ScheduleData>(DataService.ScheduleFile);
            foreach (var dto in data.Items)
                _allItems.Add(new ScheduleItem
                {
                    Title = dto.Title, Memo = dto.Memo, Category = dto.Category,
                    StartDate = dto.StartDate, EndDate = dto.EndDate,
                    IsAllDay = dto.IsAllDay, IsDone = dto.IsDone
                });

            BuildCalendar(); FilterMonth(); FilterDay(); RefreshUpcoming();
        }

        [RelayCommand] private void PrevMonth() => CurrentMonth = CurrentMonth.AddMonths(-1);
        [RelayCommand] private void NextMonth() => CurrentMonth = CurrentMonth.AddMonths(1);
        [RelayCommand] private void Gotoday()
        {
            CurrentMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            SelectedDate = DateTime.Today;
        }

        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void Add()
        {
            var item = new ScheduleItem
            {
                Title     = InputTitle,
                Memo      = InputMemo,
                Category  = InputCategory,
                StartDate = InputStartDate,
                EndDate   = InputIsAllDay ? InputStartDate : InputEndDate,
                IsAllDay  = InputIsAllDay
            };
            _allItems.Add(item);
            SaveData();
            BuildCalendar(); FilterMonth(); FilterDay(); RefreshUpcoming();
            _logger.Info($"일정 추가: [{InputCategory}] {InputTitle} ({InputStartDate:MM/dd})");
            InputTitle = ""; InputMemo = "";
        }

        private bool CanAdd() => !string.IsNullOrWhiteSpace(InputTitle);

        [RelayCommand]
        private void ToggleDone(ScheduleItem? item)
        {
            if (item == null) return;
            item.IsDone = !item.IsDone;
            SaveData(); RefreshUpcoming();
        }

        [RelayCommand]
        private void Delete(ScheduleItem? item)
        {
            if (item == null) return;
            _allItems.Remove(item);
            SaveData();
            BuildCalendar(); FilterMonth(); FilterDay(); RefreshUpcoming();
        }

        private void BuildCalendar()
        {
            CalendarDays.Clear();
            var first   = CurrentMonth;
            var lastDay = DateTime.DaysInMonth(first.Year, first.Month);
            var startDow = (int)first.DayOfWeek;

            for (int i = 0; i < startDow; i++)
                CalendarDays.Add(new CalendarDayCell { IsEmpty = true });

            for (int d = 1; d <= lastDay; d++)
            {
                var date   = new DateTime(first.Year, first.Month, d);
                var events = _allItems.Where(s => s.StartDate.Date <= date && s.EndDate.Date >= date).ToList();
                CalendarDays.Add(new CalendarDayCell
                {
                    Date         = date,
                    IsToday      = date == DateTime.Today,
                    IsSelected   = date == SelectedDate.Date,
                    HasEvent     = events.Count > 0,
                    EventCount   = events.Count,
                    EventSummary = events.Count > 0
                        ? events[0].Title + (events.Count > 1 ? $" 외 {events.Count - 1}" : "")
                        : ""
                });
            }
        }

        private void FilterMonth()
        {
            MonthItems.Clear();
            var items = _allItems
                .Where(s => (s.StartDate.Year == CurrentMonth.Year && s.StartDate.Month == CurrentMonth.Month)
                         || (s.EndDate.Year   == CurrentMonth.Year && s.EndDate.Month   == CurrentMonth.Month))
                .OrderBy(s => s.StartDate);
            foreach (var i in items) MonthItems.Add(i);
        }

        private void FilterDay()
        {
            SelectedDayItems.Clear();
            var items = _allItems
                .Where(s => s.StartDate.Date <= SelectedDate.Date && s.EndDate.Date >= SelectedDate.Date)
                .OrderBy(s => s.StartDate);
            foreach (var i in items) SelectedDayItems.Add(i);
        }

        private void RefreshUpcoming()
        {
            UpcomingItems.Clear();
            var items = _allItems
                .Where(s => s.StartDate.Date >= DateTime.Today && !s.IsDone)
                .OrderBy(s => s.StartDate)
                .Take(5);
            foreach (var i in items) UpcomingItems.Add(i);
        }

        private void SaveData() => DataService.Save(DataService.ScheduleFile, new ScheduleData
        {
            Items = _allItems.Select(s => new ScheduleDto
            {
                Title = s.Title, Memo = s.Memo, Category = s.Category,
                StartDate = s.StartDate, EndDate = s.EndDate,
                IsAllDay = s.IsAllDay, IsDone = s.IsDone
            }).ToList()
        });

        public void SelectDay(CalendarDayCell cell)
        {
            if (cell.IsEmpty) return;
            SelectedDate = cell.Date;
        }
    }

    public partial class ScheduleItem : ObservableObject
    {
        [ObservableProperty] private bool _isDone;

        public string   Title     { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   Category  { get; set; } = "공통";
        public DateTime StartDate { get; set; }
        public DateTime EndDate   { get; set; }
        public bool     IsAllDay  { get; set; }

        public string DateRangeText => StartDate.Date == EndDate.Date
            ? StartDate.ToString("MM/dd (ddd)")
            : $"{StartDate:MM/dd} ~ {EndDate:MM/dd}";

        // XAML SolidColorBrush로 직접 바인딩 가능하도록 Brush 반환
        public Brush CategoryBrush => Category switch
        {
            "남편"  => new SolidColorBrush(Color.FromRgb(0x4F, 0x6F, 0xA0)),
            "아내"  => new SolidColorBrush(Color.FromRgb(0xE9, 0x1E, 0x8C)),
            "기념일" => new SolidColorBrush(Color.FromRgb(0xF0, 0xA5, 0x00)),
            "병원"  => new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C)),
            "여행"  => new SolidColorBrush(Color.FromRgb(0x27, 0xAE, 0x60)),
            _      => new SolidColorBrush(Color.FromRgb(0x7F, 0x8C, 0x8D))
        };
    }

    public class CalendarDayCell
    {
        public DateTime Date         { get; set; }
        public bool     IsEmpty      { get; set; }
        public bool     IsToday      { get; set; }
        public bool     IsSelected   { get; set; }
        public bool     HasEvent     { get; set; }
        public int      EventCount   { get; set; }
        public string   EventSummary { get; set; } = "";
        public string   DayNumber    => IsEmpty ? "" : Date.Day.ToString();
    }
}
