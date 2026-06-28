using HomeManager.Helpers;
using HomeManager.Services;
using System.Collections.ObjectModel;

namespace HomeManager.ViewModels
{
    public class DiaryViewModel : BaseViewModel
    {
        private readonly MainViewModel _main;
        public ObservableCollection<DiaryItem> Entries { get; } = new();

        public List<string> MoodOptions { get; } = new() { "😊", "😄", "😐", "😢", "😡", "🥰", "😴" };

        private string _selectedMood = "😊";
        public string SelectedMood { get => _selectedMood; set => Set(ref _selectedMood, value); }

        private DiaryItem? _selectedEntry;
        public DiaryItem? SelectedEntry
        {
            get => _selectedEntry;
            set
            {
                Set(ref _selectedEntry, value);
                if (value != null)
                {
                    EditTitle    = value.Title;
                    EditBody     = value.Body;
                    SelectedMood = value.Mood;
                }
            }
        }

        private string _editTitle = "";
        public string EditTitle { get => _editTitle; set => Set(ref _editTitle, value); }

        private string _editBody = "";
        public string EditBody { get => _editBody; set => Set(ref _editBody, value); }

        public string TodayLabel => DateTime.Today.ToString("yyyy년 MM월 dd일 (ddd)");

        public RelayCommand NewEntryCommand { get; }
        public RelayCommand SaveCommand     { get; }

        public DiaryViewModel(MainViewModel main)
        {
            _main = main;

            // ★ JSON에서 불러오기
            foreach (var dto in DataService.LoadDiary())
                Entries.Add(new DiaryItem
                {
                    Title = dto.Title,
                    Body  = dto.Body,
                    Mood  = dto.Mood,
                    Date  = dto.Date
                });

            NewEntryCommand = new RelayCommand(() =>
            {
                SelectedEntry = null;
                EditTitle    = "";
                EditBody     = "";
                SelectedMood = "😊";
            });

            SaveCommand = new RelayCommand(() =>
            {
                if (SelectedEntry != null)
                {
                    SelectedEntry.Title = EditTitle;
                    SelectedEntry.Body  = EditBody;
                    SelectedEntry.Mood  = SelectedMood;
                    var idx = Entries.IndexOf(SelectedEntry);
                    Entries.RemoveAt(idx);
                    Entries.Insert(idx, SelectedEntry);
                }
                else
                {
                    var item = new DiaryItem
                    {
                        Title = string.IsNullOrWhiteSpace(EditTitle) ? "(제목 없음)" : EditTitle,
                        Body  = EditBody,
                        Mood  = SelectedMood,
                        Date  = DateTime.Today
                    };
                    Entries.Insert(0, item);
                    SelectedEntry = item;
                }

                DataService.SaveDiary(Entries); // ★ 저장
                _main.Logger.Info($"일기 저장: {EditTitle}");

            }, () => !string.IsNullOrWhiteSpace(EditBody));
        }
    }

    public class DiaryItem : BaseViewModel
    {
        private string _title = "";
        public string Title { get => _title; set => Set(ref _title, value); }

        private string _body = "";
        public string Body { get => _body; set => Set(ref _body, value); }

        private string _mood = "😊";
        public string Mood { get => _mood; set => Set(ref _mood, value); }

        public DateTime Date { get; set; }

        public string DateLabel => Date.ToString("MM.dd (ddd)");
    }
}
