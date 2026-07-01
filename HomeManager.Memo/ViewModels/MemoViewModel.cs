using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Collections.ObjectModel;

namespace HomeManager.Memo.ViewModels
{
    public partial class MemoViewModel : ObservableObject
    {
        private readonly AppLogger _logger;
        public ObservableCollection<MemoItem> Memos { get; } = new();

        [ObservableProperty] private MemoItem? _selectedMemo;
        [ObservableProperty] private string    _editTitle   = "";
        [ObservableProperty] private string    _editContent = "";

        partial void OnSelectedMemoChanged(MemoItem? value)
        {
            if (value == null) return;
            EditTitle   = value.Title;
            EditContent = value.Content;
        }

        partial void OnEditContentChanged(string v) => SaveCommand.NotifyCanExecuteChanged();

        public MemoViewModel(AppLogger logger)
        {
            _logger = logger;
            var data = DataService.Load<MemoData>(DataService.MemoFile);
            foreach (var dto in data.Items)
                Memos.Add(new MemoItem { Title = dto.Title, Content = dto.Content, CreatedAt = dto.CreatedAt, UpdatedAt = dto.UpdatedAt });
        }

        [RelayCommand]
        private void New() { SelectedMemo = null; EditTitle = ""; EditContent = ""; }

        [RelayCommand(CanExecute = nameof(CanSave))]
        private void Save()
        {
            if (SelectedMemo != null)
            {
                SelectedMemo.Title = EditTitle; SelectedMemo.Content = EditContent; SelectedMemo.UpdatedAt = DateTime.Now;
                var idx = Memos.IndexOf(SelectedMemo); Memos.RemoveAt(idx); Memos.Insert(idx, SelectedMemo);
            }
            else
            {
                var item = new MemoItem
                {
                    Title = string.IsNullOrWhiteSpace(EditTitle) ? "(제목 없음)" : EditTitle,
                    Content = EditContent, CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now
                };
                Memos.Insert(0, item); SelectedMemo = item;
            }
            DataService.Save(DataService.MemoFile, new MemoData
            {
                Items = Memos.Select(m => new MemoDto { Title = m.Title, Content = m.Content, CreatedAt = m.CreatedAt, UpdatedAt = m.UpdatedAt }).ToList()
            });
            _logger.Info($"메모 저장: {EditTitle}");
        }

        private bool CanSave() => !string.IsNullOrWhiteSpace(EditContent);
    }

    public partial class MemoItem : ObservableObject
    {
        [ObservableProperty] private string _title   = "";
        [ObservableProperty] private string _content = "";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string   DateText  => UpdatedAt.ToString("yyyy.MM.dd HH:mm");
    }
}
