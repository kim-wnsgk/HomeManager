using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Collections.ObjectModel;
using System.Windows;

namespace HomeManager.Shopping.ViewModels
{
    public partial class ShoppingViewModel : ObservableObject
    {
        private readonly AppLogger _logger;
        private readonly List<ShoppingItem> _allItems = new();

        public ObservableCollection<ShoppingItem> PendingItems { get; } = new();
        public ObservableCollection<ShoppingItem> DoneItems    { get; } = new();

        public List<string> ShopCategories { get; } = new() { "식품", "생활용품", "의류", "가전", "뷰티", "기타" };

        [ObservableProperty] private string _itemName             = "";
        [ObservableProperty] private string _itemMemo             = "";
        [ObservableProperty] private string _selectedShopCategory = "식품";

        partial void OnItemNameChanged(string v) => AddItemCommand.NotifyCanExecuteChanged();

        public ShoppingViewModel(AppLogger logger)
        {
            _logger = logger;
            var data = DataService.Load<ShoppingData>(DataService.ShoppingFile);
            foreach (var dto in data.Items)
                RegisterItem(new ShoppingItem
                {
                    Name = dto.Name, Memo = dto.Memo, Category = dto.Category,
                    IsDone = dto.IsDone, AddedDate = dto.AddedDate
                });
        }

        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void AddItem()
        {
            var item = new ShoppingItem
            {
                Name = ItemName, Memo = ItemMemo,
                Category = SelectedShopCategory, AddedDate = DateTime.Now
            };
            RegisterItem(item);
            SaveData();
            _logger.Info($"쇼핑 추가: [{SelectedShopCategory}] {ItemName}");
            ItemName = ""; ItemMemo = "";
        }

        private bool CanAdd() => !string.IsNullOrWhiteSpace(ItemName);

        [RelayCommand]
        private void ClearDone()
        {
            var done = _allItems.Where(i => i.IsDone).ToList();
            foreach (var d in done) { _allItems.Remove(d); DoneItems.Remove(d); }
            SaveData();
            _logger.Info($"완료 항목 {done.Count}개 삭제");
        }

        private void RegisterItem(ShoppingItem item)
        {
            _allItems.Add(item);
            if (item.IsDone) DoneItems.Add(item); else PendingItems.Add(item);
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(ShoppingItem.IsDone)) return;
                Application.Current.Dispatcher.BeginInvoke(() => { RefreshLists(); SaveData(); });
            };
        }

        private void RefreshLists()
        {
            PendingItems.Clear(); DoneItems.Clear();
            foreach (var i in _allItems)
            { if (i.IsDone) DoneItems.Add(i); else PendingItems.Add(i); }
        }

        private void SaveData() => DataService.Save(DataService.ShoppingFile, new ShoppingData
        {
            Items = _allItems.Select(s => new ShoppingDto
            {
                Name = s.Name, Memo = s.Memo, Category = s.Category,
                IsDone = s.IsDone, AddedDate = s.AddedDate
            }).ToList()
        });
    }

    public partial class ShoppingItem : ObservableObject
    {
        public string   Name      { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   Category  { get; set; } = "";
        public DateTime AddedDate { get; set; }

        [ObservableProperty] private bool _isDone;

        public string     AddedDateText => AddedDate.ToString("MM/dd");
        public Visibility MemoVisible   => string.IsNullOrWhiteSpace(Memo) ? Visibility.Collapsed : Visibility.Visible;
    }
}
