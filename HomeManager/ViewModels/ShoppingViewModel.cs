using HomeManager.Helpers;
using HomeManager.Services;
using System.Collections.ObjectModel;
using System.Windows;

namespace HomeManager.ViewModels
{
    public class ShoppingViewModel : BaseViewModel
    {
        private readonly MainViewModel _main;
        private readonly ObservableCollection<ShoppingItem> _allItems = new();

        public ObservableCollection<ShoppingItem> PendingItems { get; } = new();
        public ObservableCollection<ShoppingItem> DoneItems    { get; } = new();

        public List<string> ShopCategories { get; } =
            new() { "식품", "생활용품", "의류", "가전", "뷰티", "기타" };

        private string _selectedShopCategory = "식품";
        public string SelectedShopCategory
        {
            get => _selectedShopCategory;
            set => Set(ref _selectedShopCategory, value);
        }

        private string _itemName = "";
        public string ItemName { get => _itemName; set => Set(ref _itemName, value); }

        private string _itemMemo = "";
        public string ItemMemo { get => _itemMemo; set => Set(ref _itemMemo, value); }

        public RelayCommand AddItemCommand   { get; }
        public RelayCommand ClearDoneCommand { get; }

        public ShoppingViewModel(MainViewModel main)
        {
            _main = main;

            // ★ JSON에서 불러오기
            foreach (var dto in DataService.LoadShopping())
                AddToList(new ShoppingItem
                {
                    Name      = dto.Name,
                    Memo      = dto.Memo,
                    Category  = dto.Category,
                    IsDone    = dto.IsDone,
                    AddedDate = dto.AddedDate
                });

            AddItemCommand = new RelayCommand(() =>
            {
                var item = new ShoppingItem
                {
                    Name      = ItemName,
                    Memo      = ItemMemo,
                    Category  = SelectedShopCategory,
                    AddedDate = DateTime.Now
                };
                AddToList(item);
                DataService.SaveShopping(_allItems); // ★ 저장
                _main.Logger.Info($"쇼핑 추가: [{SelectedShopCategory}] {ItemName}");
                ItemName = "";
                ItemMemo = "";
            }, () => !string.IsNullOrWhiteSpace(ItemName));

            ClearDoneCommand = new RelayCommand(() =>
            {
                var done = _allItems.Where(i => i.IsDone).ToList();
                foreach (var d in done) { _allItems.Remove(d); DoneItems.Remove(d); }
                DataService.SaveShopping(_allItems); // ★ 저장
                _main.Logger.Info($"완료 항목 {done.Count}개 삭제");
            });
        }

        private void AddToList(ShoppingItem item)
        {
            _allItems.Add(item);
            if (item.IsDone) DoneItems.Add(item);
            else             PendingItems.Add(item);

            // 체크박스 변경 시 목록 이동 + 저장
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(ShoppingItem.IsDone)) return;
                Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    RefreshLists();
                    DataService.SaveShopping(_allItems); // ★ 상태 변경 시 저장
                });
            };
        }

        private void RefreshLists()
        {
            PendingItems.Clear();
            DoneItems.Clear();
            foreach (var i in _allItems)
            {
                if (i.IsDone) DoneItems.Add(i);
                else          PendingItems.Add(i);
            }
        }
    }

    public class ShoppingItem : BaseViewModel
    {
        public string   Name      { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   Category  { get; set; } = "";
        public DateTime AddedDate { get; set; }

        private bool _isDone;
        public bool IsDone { get => _isDone; set => Set(ref _isDone, value); }

        public string     AddedDateText => AddedDate.ToString("MM/dd");
        public Visibility MemoVisible   =>
            string.IsNullOrWhiteSpace(Memo) ? Visibility.Collapsed : Visibility.Visible;
    }
}
