using HomeManager.Helpers;
using HomeManager.Services;
using System.Collections.ObjectModel;

namespace HomeManager.ViewModels
{
    public class MemoViewModel : BaseViewModel
    {
        private readonly MainViewModel _main;
        public ObservableCollection<MemoItem> Memos { get; } = new();

        private MemoItem? _selectedMemo;
        public MemoItem? SelectedMemo
        {
            get => _selectedMemo;
            set
            {
                Set(ref _selectedMemo, value);
                if (value != null) { EditTitle = value.Title; EditContent = value.Content; }
            }
        }

        private string _editTitle = "";
        public string EditTitle { get => _editTitle; set => Set(ref _editTitle, value); }

        private string _editContent = "";
        public string EditContent { get => _editContent; set => Set(ref _editContent, value); }

        public RelayCommand NewMemoCommand { get; }
        public RelayCommand SaveCommand    { get; }

        public MemoViewModel(MainViewModel main)
        {
            _main = main;

            // ★ JSON에서 불러오기
            foreach (var dto in DataService.LoadMemos())
                Memos.Add(new MemoItem
                {
                    Title     = dto.Title,
                    Content   = dto.Content,
                    CreatedAt = dto.CreatedAt,
                    UpdatedAt = dto.UpdatedAt
                });

            NewMemoCommand = new RelayCommand(() =>
            {
                SelectedMemo = null;
                EditTitle   = "";
                EditContent = "";
            });

            SaveCommand = new RelayCommand(() =>
            {
                if (SelectedMemo != null)
                {
                    SelectedMemo.Title     = EditTitle;
                    SelectedMemo.Content   = EditContent;
                    SelectedMemo.UpdatedAt = DateTime.Now;
                    // 목록 갱신 (INotifyPropertyChanged 트리거)
                    var idx = Memos.IndexOf(SelectedMemo);
                    Memos.RemoveAt(idx);
                    Memos.Insert(idx, SelectedMemo);
                }
                else
                {
                    var item = new MemoItem
                    {
                        Title     = string.IsNullOrWhiteSpace(EditTitle) ? "(제목 없음)" : EditTitle,
                        Content   = EditContent,
                        CreatedAt = DateTime.Now,
                        UpdatedAt = DateTime.Now
                    };
                    Memos.Insert(0, item);
                    SelectedMemo = item;
                }

                DataService.SaveMemos(Memos); // ★ 저장
                _main.Logger.Info($"메모 저장: {EditTitle}");

            }, () => !string.IsNullOrWhiteSpace(EditContent));
        }
    }

    public class MemoItem : BaseViewModel
    {
        private string _title = "";
        public string Title { get => _title; set => Set(ref _title, value); }

        private string _content = "";
        public string Content { get => _content; set => Set(ref _content, value); }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public string DateText => UpdatedAt.ToString("yyyy.MM.dd HH:mm");
    }
}
