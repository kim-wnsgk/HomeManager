using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace HomeManager.Diary.ViewModels
{
    public partial class DiaryViewModel : ObservableObject
    {
        private readonly AppLogger _logger;

        // 전체 목록 (필터링 소스)
        private readonly List<DiaryItem> _allEntries = new();

        // 화면에 표시되는 필터링된 목록
        public ObservableCollection<DiaryItem> FilteredEntries { get; } = new();

        public List<string> MoodOptions   { get; } = new() { "😊", "😄", "😐", "😢", "😡", "🥰", "😴" };
        public List<string> AuthorOptions { get; } = new() { "전체", "남편", "아내" };
        public List<string> WriterOptions { get; } = new() { "남편", "아내" };   // 작성 시 선택

        [ObservableProperty] private string _filterAuthor = "전체";   // 필터
        [ObservableProperty] private string _selectedWriter = "남편";  // 작성자 선택

        [ObservableProperty] private DiaryItem? _selectedEntry;
        [ObservableProperty] private string     _editTitle   = "";
        [ObservableProperty] private string     _editBody    = "";
        [ObservableProperty] private string     _selectedMood = "😊";

        public string TodayLabel => DateTime.Today.ToString("yyyy년 MM월 dd일 (ddd)");

        // 필터 변경 시 목록 갱신
        partial void OnFilterAuthorChanged(string v)  => ApplyFilter();
        partial void OnEditBodyChanged(string v)      => SaveCommand.NotifyCanExecuteChanged();

        partial void OnSelectedEntryChanged(DiaryItem? value)
        {
            if (value == null) return;
            EditTitle      = value.Title;
            EditBody       = value.Body;
            SelectedMood   = value.Mood;
            SelectedWriter = value.Author;
        }

        public DiaryViewModel(AppLogger logger)
        {
            _logger = logger;
            var data = DataService.Load<DiaryData>(DataService.DiaryFile);
            foreach (var dto in data.Items)
                _allEntries.Add(new DiaryItem
                {
                    Title = dto.Title, Body = dto.Body,
                    Mood = dto.Mood, Author = dto.Author, Date = dto.Date
                });
            ApplyFilter();
        }

        [RelayCommand]
        private void New()
        {
            SelectedEntry = null;
            EditTitle = ""; EditBody = ""; SelectedMood = "😊";
        }

        [RelayCommand(CanExecute = nameof(CanSave))]
        private void Save()
        {
            if (SelectedEntry != null)
            {
                SelectedEntry.Title  = EditTitle;
                SelectedEntry.Body   = EditBody;
                SelectedEntry.Mood   = SelectedMood;
                SelectedEntry.Author = SelectedWriter;
            }
            else
            {
                var item = new DiaryItem
                {
                    Title  = string.IsNullOrWhiteSpace(EditTitle) ? "(제목 없음)" : EditTitle,
                    Body   = EditBody,
                    Mood   = SelectedMood,
                    Author = SelectedWriter,
                    Date   = DateTime.Today
                };
                _allEntries.Insert(0, item);
                SelectedEntry = item;
            }

            // JSON 저장
            DataService.Save(DataService.DiaryFile, new DiaryData
            {
                Items = _allEntries.Select(d => new DiaryDto
                {
                    Title = d.Title, Body = d.Body, Mood = d.Mood, Author = d.Author, Date = d.Date
                }).ToList()
            });

            ApplyFilter();
            _logger.Info($"[{SelectedWriter}] 일기 저장: {EditTitle}");
        }

        private bool CanSave() => !string.IsNullOrWhiteSpace(EditBody);

        // 남편/아내/전체 필터 적용
        private void ApplyFilter()
        {
            FilteredEntries.Clear();
            var filtered = FilterAuthor == "전체"
                ? _allEntries
                : _allEntries.Where(e => e.Author == FilterAuthor);
            foreach (var e in filtered) FilteredEntries.Add(e);
        }
    }

    public partial class DiaryItem : ObservableObject
    {
        [ObservableProperty] private string _title  = "";
        [ObservableProperty] private string _body   = "";
        [ObservableProperty] private string _mood   = "😊";
        [ObservableProperty] private string _author = "남편";

        public DateTime Date { get; set; }

        public string DateLabel    => Date.ToString("MM.dd (ddd)");
        // 남편 = 파란색 계열, 아내 = 분홍색 계열 태그
        public string AuthorTag    => Author == "남편" ? "💙 남편" : "🩷 아내";
        public Brush  AuthorColor  => Author == "남편"
            ? new SolidColorBrush(Color.FromRgb(0x4F, 0x6F, 0xA0))
            : new SolidColorBrush(Color.FromRgb(0xE9, 0x1E, 0x8C));
    }
}
