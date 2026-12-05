using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Views;
using System.Globalization;

namespace HomeManager.Shopping.ViewModels
{

    public partial class ShoppingViewModel : ModuleViewModelBase
    {
        /// <summary>분류 목록 (사용자가 고칠 수 있음, 공통 ShopCategories)</summary>
        public List<string> CategoryList => ShopCategories.Of(_store.Data);

        private readonly LifeStore<ShoppingData> _store = new("shopping.json");
        private readonly AppLogger _logger;

        [ObservableProperty] private List<ShopGroup> _groups = new();
        [ObservableProperty] private List<ShopRow> _doneRows = new();
        [ObservableProperty] private List<ShopHistory> _frequent = new();
        [ObservableProperty] private string _summary = "";
        [ObservableProperty] private decimal _todoTotal;
        [ObservableProperty] private decimal _doneUnrecorded;

        // 입력칸
        [ObservableProperty] private string _inName = "";
        [ObservableProperty] private string _inQty = "";
        [ObservableProperty] private string _inCategory = "식품";
        [ObservableProperty] private string _inPrice = "";
        [ObservableProperty] private string _inMemo = "";
        [ObservableProperty] private string _inBy = "남편";
        [ObservableProperty] private bool _inUrgent;
        [ObservableProperty] private string _inLink = "";
        /// <summary>링크 칸 옆에 보이는 쇼핑몰 이름</summary>
        public string InShopName => ShopLinks.ShopName(InLink) is { Length: > 0 } s ? $"🔗 {s}" : "";
        partial void OnInLinkChanged(string? oldValue, string newValue)
        {
            var value = newValue;
            // 링크 칸에 공유 글 통째로 붙여넣으면 주소만 남기고, 이름이 비었으면 글로 채움
            if (ShopLinks.Pasted(oldValue, value) && !value.TrimStart().StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var (text, url) = ShopLinks.Split(value);
                if (string.IsNullOrWhiteSpace(InName) && text != "") InName = text;
                InLink = url;
                return;
            }
            OnPropertyChanged(nameof(InShopName));
        }
        [ObservableProperty] private ShopItem? _editing;

        public bool IsEditing => Editing != null;
        public string AddButtonText => IsEditing ? "수정 저장" : "추가";
        public List<string> Suggestions => _store.Data.History.OrderByDescending(h => h.Count).Select(h => h.Name).Take(100).ToList();
        public bool HasDone => DoneRows.Count > 0;
        public bool HasUnrecorded => DoneRows.Any(r => !r.Recorded);

        public ShoppingViewModel(AppLogger logger)
        {
            _logger = logger;
            FixUp();
            Refresh();
        }

        private void FixUp()
        {
            bool changed = false;
            foreach (var i in _store.Data.Items.Where(i => string.IsNullOrEmpty(i.Id))) { i.Id = Guid.NewGuid().ToString("N"); changed = true; }
            _store.Data.History ??= new();
            if (changed) _store.Save("쇼핑 형식 정리");
        }

        protected override bool ReloadIfChanged()
        {
            if (!_store.ReloadIfChanged()) return false;
            FixUp(); return true;
        }

        public override void Refresh()
        {
            var todo = _store.Data.Items.Where(i => !i.IsDone).ToList();
            var checkedIds = TodoRows.Where(r => r.IsChecked).Select(r => r.Item.Id).ToHashSet();
            Groups = MakeGroups(UrgentOnly ? todo.Where(i => i.Urgent) : todo);
            // 체크 상태는 새로 읽어도 유지
            foreach (var r in TodoRows) { r.IsChecked = checkedIds.Contains(r.Item.Id); r.CheckChanged = NotifyChecks; }
            NotifyChecks();
            DoneRows = _store.Data.Items.Where(i => i.IsDone).OrderByDescending(i => i.DoneAt).Select(i => new ShopRow(i)).ToList();
            TodoTotal = todo.Sum(i => i.Price);
            DoneUnrecorded = _store.Data.Items.Where(i => i.IsDone && string.IsNullOrEmpty(i.LedgerEntryId)).Sum(i => i.Price);
            Summary = todo.Count == 0 ? "살 것이 없어요" : $"살 것 {todo.Count}개" + (todo.Count(i => i.Urgent) is var u && u > 0 ? $" (급한 것 {u}개)" : "") + (TodoTotal > 0 ? $" · 예상 {TodoTotal:N0}원" : "");
            var inList = _store.Data.Items.Where(i => !i.IsDone).Select(i => i.Name).ToHashSet();
            Frequent = _store.Data.History.Where(h => !inList.Contains(h.Name)).OrderByDescending(h => h.Count).ThenByDescending(h => h.Last).Take(14).ToList();
            OnPropertyChanged(nameof(CategoryList));
            if (!CategoryList.Contains(InCategory)) InCategory = ShopCategories.First(_store.Data);
            OnPropertyChanged(nameof(Suggestions)); OnPropertyChanged(nameof(HasDone)); OnPropertyChanged(nameof(HasUnrecorded));
        }

        // ── 살 것 체크해서 한꺼번에 삭제 ──
        private IEnumerable<ShopRow> TodoRows => Groups.SelectMany(g => g.Items);
        public int CheckedCount => TodoRows.Count(r => r.IsChecked);
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        public bool HasTodoRows => TodoRows.Any();
        /// <summary>보이는 살 것 전체 선택/해제</summary>
        public bool AllChecked
        {
            get => TodoRows.Any() && TodoRows.All(r => r.IsChecked);
            set { foreach (var r in TodoRows) r.IsChecked = value; NotifyChecks(); }
        }
        private void NotifyChecks()
        {
            foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteCheckedText), nameof(AllChecked), nameof(HasTodoRows) }) OnPropertyChanged(p);
        }

        [RelayCommand]
        private void DeleteChecked()
        {
            var del = TodoRows.Where(r => r.IsChecked).Select(r => r.Item).ToList();
            if (del.Count == 0) return;
            if (System.Windows.MessageBox.Show($"{del.Count}개를 삭제할까요?", "삭제 확인",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            // 되돌리기용: 원래 자리 기억
            var removed = del.Select(it => (Idx: _store.Data.Items.IndexOf(it), Item: it)).Where(x => x.Idx >= 0).OrderBy(x => x.Idx).ToList();
            foreach (var it in del) _store.Data.Items.Remove(it);
            foreach (var r in TodoRows) r.IsChecked = false;
            _store.Save($"쇼핑 삭제: {removed.Count}개");
            Refresh();
            ShowToast($"{removed.Count}개를 지웠어요", () =>
            {
                foreach (var (idx, it) in removed) _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it);
                _store.Save($"쇼핑 복구: {removed.Count}개");
                Refresh();
            });
        }

        /// <summary>끌어서 놓기: 자리 옮기기 — 다른 분류의 물건 위에 놓으면 그 분류로 바뀜</summary>
        [RelayCommand]
        private void Reorder(DragReorderArgs? a)
        {
            if (a?.Item is not ShopRow item || a.Target is not ShopRow target || item == target) return;
            var it = item.Item;
            var moved = it.Category != target.Item.Category;
            if (moved) it.Category = target.Item.Category;
            if (!ListOrder.Move(_store.Data.Items, it, target.Item) && !moved) return;
            _store.Save(moved ? $"쇼핑 분류 바꿈: {it.Name} → {it.Category}" : ListOrder.Label("쇼핑"));
            Refresh();
        }

        private List<ShopGroup> MakeGroups(IEnumerable<ShopItem> items) => items.GroupBy(i => i.Category)
                .OrderBy(g => ShopCategories.Order(_store.Data, g.Key))
                .Select(g => new ShopGroup(g.Key, g.Select(i => new ShopRow(i)).ToList()))   // 분류 안은 저장된 순서 (끌어서 바꿈)
                .ToList();

        partial void OnInNameChanged(string? oldValue, string newValue)
        {
            var value = newValue;
            // 이름 칸에 링크(쇼핑앱 공유 글)를 붙여넣으면 링크는 링크 칸으로
            if (ShopLinks.Pasted(oldValue, value))
            {
                var (text, url) = ShopLinks.Split(value);
                if (url != "") { InLink = url; InName = text; return; }
            }
            if (IsEditing) return;
            // 예전에 산 적 있으면 분류·가격 채우기
            var h = _store.Data.History.FirstOrDefault(x => x.Name == value.Trim());
            if (h != null) { InCategory = h.Category; if (string.IsNullOrEmpty(InPrice) && h.Price > 0) InPrice = h.Price.ToString("N0"); }
        }
        partial void OnEditingChanged(ShopItem? value) { OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(AddButtonText)); }

        private static decimal ParsePrice(string s) =>
            decimal.TryParse(s.Replace(",", "").Replace("원", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0;

        public event Action? FocusName;

        [RelayCommand]
        private void Add()
        {
            var name = InName.Trim();
            if (name == "") { FocusName?.Invoke(); return; }

            // "우유, 계란, 두부" 처럼 쉼표로 여러 개를 한 번에
            var names = name.Split(new[] { ',', '，', '、', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
            if (Editing == null && names.Count > 1)
            {
                foreach (var n in names)
                {
                    var h = _store.Data.History.FirstOrDefault(x => x.Name == n);
                    var item = new ShopItem
                    {
                        Id = Guid.NewGuid().ToString("N"), AddedDate = DateTime.Now, Name = n, AddedBy = InBy, Urgent = InUrgent,
                        Category = h?.Category ?? InCategory, Price = h?.Price ?? 0
                    };
                    _store.Data.Items.Add(item);
                    Remember(item);
                }
                _store.Save($"쇼핑 추가 {names.Count}개: {string.Join(", ", names)}");
                InName = ""; InQty = ""; InPrice = ""; InMemo = ""; InUrgent = false; InLink = "";
                Refresh();
                ShowToast($"{names.Count}개를 한 번에 추가했어요");
                FocusName?.Invoke();
                return;
            }
            var it = Editing ?? new ShopItem { Id = Guid.NewGuid().ToString("N"), AddedDate = DateTime.Now };
            it.Name = name; it.Qty = InQty.Trim(); it.Category = InCategory; it.Price = ParsePrice(InPrice); it.Memo = InMemo.Trim();
            it.AddedBy = InBy; it.Urgent = InUrgent; it.Link = ShopLinks.Normalize(InLink);
            bool isNew = Editing == null;
            if (isNew) _store.Data.Items.Add(it);
            Remember(it);
            _store.Save($"쇼핑 {(isNew ? "추가" : "수정")}: {name}");
            Editing = null;
            InName = ""; InQty = ""; InPrice = ""; InMemo = ""; InUrgent = false; InLink = "";
            Refresh();
            FocusName?.Invoke();
        }

        private void Remember(ShopItem it)
        {
            var h = _store.Data.History.FirstOrDefault(x => x.Name == it.Name);
            if (h == null) { h = new ShopHistory { Name = it.Name }; _store.Data.History.Add(h); }
            h.Category = it.Category; if (it.Price > 0) h.Price = it.Price; h.Count++; h.Last = DateTime.Now;
        }

        [RelayCommand] private void CancelEdit() { Editing = null; InName = ""; InQty = ""; InPrice = ""; InMemo = ""; InUrgent = false; InLink = ""; }

        /// <summary>링크 열기 (없으면 네이버 쇼핑에서 이름으로 찾기)</summary>
        [RelayCommand]
        private void OpenLink(ShopRow? r)
        {
            if (r == null) return;
            var url = r.HasLink ? ShopLinks.Normalize(r.Item.Link) : ShopLinks.SearchUrl(r.Item.Name);
            if (url == "") { ShowToast("링크 주소가 올바르지 않아요"); return; }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { ShowToast("링크를 열지 못했어요"); }
        }

        [RelayCommand]
        private void Edit(ShopRow? r)
        {
            if (r == null) return;
            Editing = r.Item;
            InName = r.Item.Name; InQty = r.Item.Qty; InCategory = r.Item.Category; InPrice = r.Item.Price > 0 ? r.Item.Price.ToString("N0") : "";
            InMemo = r.Item.Memo; InBy = r.Item.AddedBy; InUrgent = r.Item.Urgent; InLink = r.Item.Link ?? "";
            FocusName?.Invoke();
        }

        [RelayCommand]
        private void Toggle(ShopRow? r)
        {
            if (r == null) return;
            var it = r.Item;
            it.IsDone = !it.IsDone; it.DoneAt = it.IsDone ? DateTime.Now : null;
            _store.Save($"쇼핑 {(it.IsDone ? "샀음" : "다시 살 것")}: {it.Name}");
            Refresh();
            if (it.IsDone) ShowToast($"'{it.Name}' 샀어요 ✔", () => { it.IsDone = false; it.DoneAt = null; _store.Save($"쇼핑 되돌림: {it.Name}"); Refresh(); });
        }

        [RelayCommand]
        private void QuickAdd(ShopHistory? h)
        {
            if (h == null) return;
            var it = new ShopItem { Id = Guid.NewGuid().ToString("N"), Name = h.Name, Category = h.Category, Price = h.Price, AddedBy = InBy };
            _store.Data.Items.Add(it); Remember(it);
            _store.Save($"쇼핑 추가: {h.Name}");
            Refresh();
        }

        [RelayCommand]
        private void Delete(ShopRow? r)
        {
            if (r == null) return;
            var it = r.Item; var idx = _store.Data.Items.IndexOf(it);
            _store.Data.Items.Remove(it);
            _store.Save($"쇼핑 삭제: {it.Name}");
            Refresh();
            ShowToast($"'{it.Name}' 지웠어요", () => { _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it); _store.Save($"쇼핑 복구: {it.Name}"); Refresh(); });
        }

        [RelayCommand]
        private void ClearDone()
        {
            var done = _store.Data.Items.Where(i => i.IsDone).ToList();
            if (done.Count == 0) return;
            _store.Data.Items.RemoveAll(i => i.IsDone);
            _store.Save($"산 것 정리 {done.Count}개");
            Refresh();
            ShowToast($"산 것 {done.Count}개를 정리했어요", () => { _store.Data.Items.AddRange(done); _store.Save("산 것 정리 취소"); Refresh(); });
        }

        /// <summary>살 것 목록을 글자로 복사 (카톡으로 보내기 좋게)</summary>
        [RelayCommand]
        private void CopyList()
        {
            var todo = _store.Data.Items.Where(i => !i.IsDone).ToList();
            if (todo.Count == 0) { ShowToast("복사할 살 것이 없어요"); return; }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"🛒 장볼 것 ({DateTime.Today:M/d}) · {todo.Count}개");
            foreach (var g in MakeGroups(todo))
            {
                sb.AppendLine();
                sb.AppendLine($"[{g.Category}]");
                foreach (var r in g.Items)
                {
                    sb.AppendLine($"☐ {r.Name}" + (r.Item.Urgent ? " ‼급함" : "") + (r.HasMemo ? $" ({r.Item.Memo})" : "") + (r.Item.Price > 0 ? $" · {r.Item.Price:N0}원" : ""));
                    if (r.HasLink) sb.AppendLine($"   {r.Item.Link}");
                }
            }
            if (TodoTotal > 0) { sb.AppendLine(); sb.AppendLine($"예상 {TodoTotal:N0}원"); }
            try { System.Windows.Clipboard.SetText(sb.ToString().TrimEnd()); ShowToast("목록을 복사했어요. 카톡에 붙여넣기(Ctrl+V) 하세요"); }
            catch { ShowToast("복사하지 못했어요. 잠시 뒤 다시 눌러주세요"); }
        }

        /// <summary>분류 편집 창 (추가·이름 바꾸기·순서·지우기)</summary>
        [RelayCommand]
        private void EditCategories()
        {
            var keep = InCategory;
            HomeManager.Shopping.Views.ShopCategoryDialog.Show(_store);
            Refresh();
            if (CategoryList.Contains(keep)) InCategory = keep;
        }

        /// <summary>급한 것만 / 전체 보기</summary>
        [ObservableProperty] private bool _urgentOnly;
        partial void OnUrgentOnlyChanged(bool value) => Refresh();

        [RelayCommand]
        private void ForgetFrequent(ShopHistory? h)
        {
            if (h == null) return;
            _store.Data.History.Remove(h); _store.Save($"자주 사는 물건에서 뺌: {h.Name}"); Refresh();
        }

        /// <summary>산 것(가계부에 아직 안 적은 것)을 한 번에 가계부 지출로</summary>
        [RelayCommand]
        private void RecordToLedger()
        {
            var items = _store.Data.Items.Where(i => i.IsDone && string.IsNullOrEmpty(i.LedgerEntryId)).ToList();
            if (items.Count == 0) { ShowToast("가계부에 적을 산 것이 없어요"); return; }
            var food = items.Count(i => i.Category is "식품" or "간식/음료");
            var names = string.Join(", ", items.Select(i => i.Name).Take(6)) + (items.Count > 6 ? $" 외 {items.Count - 6}개" : "");
            var entry = new LedgerEntry
            {
                Type = EntryTypes.Expense, Date = DateTime.Today, Amount = items.Sum(i => i.Price),
                Category = food * 2 >= items.Count ? "식비" : "생활용품",
                Description = "장보기", Memo = names, Owner = items.GroupBy(i => i.AddedBy).OrderByDescending(g => g.Count()).First().Key
            };
            string? entryId = null;
            var ok = Dialogs.EditEntry(entry, null, entry.Owner, isCopy: true, beforeSave: e => entryId = e.Id, title: "장본 것 가계부에 기록");
            if (!ok || entryId == null) return;
            foreach (var i in items) i.LedgerEntryId = entryId;
            _store.Save($"쇼핑 → 가계부 기록 {items.Count}개");
            Refresh();
            ShowToast($"가계부에 기록했어요 ({items.Count}개)");
        }
    }

    public record ShopGroup(string Category, List<ShopRow> Items)
    {
        public string Header => $"{Category}  {Items.Count}";
    }

    public partial class ShopRow : ObservableObject
    {
        public ShopItem Item { get; }
        public ShopRow(ShopItem i) => Item = i;
        /// <summary>한꺼번에 삭제할 체크 (저장 안 함)</summary>
        [ObservableProperty] private bool _isChecked;
        public Action? CheckChanged;
        partial void OnIsCheckedChanged(bool value) => CheckChanged?.Invoke();
        public string Name => Item.Name + (string.IsNullOrWhiteSpace(Item.Qty) ? "" : $"  ×{Item.Qty}");
        public string PriceText => Item.Price > 0 ? $"{Item.Price:N0}원" : "";
        public bool HasMemo => !string.IsNullOrWhiteSpace(Item.Memo);
        public bool Recorded => !string.IsNullOrEmpty(Item.LedgerEntryId);
        public bool HasLink => !string.IsNullOrWhiteSpace(Item.Link);
        /// <summary>링크 버튼 글자: "쿠팡" (링크 없으면 "찾기")</summary>
        public string LinkText => HasLink ? ShopLinks.ShopName(Item.Link) : "찾기";
        public string LinkTip => HasLink ? $"{Item.Link}\n눌러서 열기" : "네이버 쇼핑에서 찾아보기";
        public string DoneText => Item.DoneAt is { } d ? (d.Date == DateTime.Today ? d.ToString("오늘 HH:mm") : d.ToString("M월 d일")) : "";
    }
}
