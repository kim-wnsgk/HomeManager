using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Windows.Threading;

namespace HomeManager.Memo.ViewModels
{
    // ── 저장 형식 (예전 memos.json 그대로 읽힘) ──
    public class MemoData { public List<MemoItem> Items { get; set; } = new(); }

    public class MemoItem
    {
        public string   Id        { get; set; } = "";
        public string   Title     { get; set; } = "";
        public string   Content   { get; set; } = "";
        public string   Author    { get; set; } = "공동";
        public string   Color     { get; set; } = "노랑";
        public bool     Pinned    { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    public partial class MemoViewModel : ModuleViewModelBase
    {
        public static readonly (string Name, string Bg, string Accent)[] Palette =
        {
            ("노랑", "#FFF8DB", "#F0B429"), ("파랑", "#E7EFFE", "#3D63DD"), ("초록", "#E3F6EC", "#12A26B"),
            ("분홍", "#FCE8EF", "#DB5C8A"), ("보라", "#EFE9FB", "#7C5CD6"), ("회색", "#F1F3F6", "#6B7280"),
        };
        public string[] ColorNames => Palette.Select(p => p.Name).ToArray();
        public string[] AuthorFilters { get; } = { "전체", "남편", "아내", "공동" };

        private readonly LifeStore<MemoData> _store = new("memos.json");
        private readonly AppLogger _logger;
        private readonly DispatcherTimer _autoSave = new() { Interval = TimeSpan.FromMilliseconds(800) };
        private bool _loading;

        [ObservableProperty] private List<MemoCard> _cards = new();
        [ObservableProperty] private MemoCard? _selected;
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private string _authorFilter = "전체";
        [ObservableProperty] private int _count;

        // 편집 중인 메모
        [ObservableProperty] private string _editTitle = "";
        [ObservableProperty] private string _editContent = "";
        [ObservableProperty] private string _editAuthor = "남편";
        [ObservableProperty] private string _editColor = "노랑";
        [ObservableProperty] private bool _editPinned;
        [ObservableProperty] private string _savedText = "";

        public bool HasSelection => Selected != null;
        public string EditBg => Palette.FirstOrDefault(p => p.Name == EditColor).Bg ?? "#FFF8DB";

        public MemoViewModel(AppLogger logger)
        {
            _logger = logger;
            _autoSave.Tick += (_, _) => { _autoSave.Stop(); SaveCurrent(); };
            FixIds();
            Refresh();
            Selected = Cards.FirstOrDefault();
        }

        private void FixIds()
        {
            bool changed = false;
            foreach (var m in _store.Data.Items.Where(m => string.IsNullOrEmpty(m.Id))) { m.Id = Guid.NewGuid().ToString("N"); changed = true; }
            if (changed) _store.Save("메모 형식 정리");
        }

        protected override bool ReloadIfChanged()
        {
            if (!_store.ReloadIfChanged()) return false;
            FixIds();
            return true;
        }

        public override void Refresh()
        {
            var id = Selected?.Item.Id;
            IEnumerable<MemoItem> q = _store.Data.Items;
            if (AuthorFilter != "전체") q = q.Where(m => m.Author == AuthorFilter);
            if (!string.IsNullOrWhiteSpace(Search))
            {
                var s = Search.Trim();
                q = q.Where(m => m.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || m.Content.Contains(s, StringComparison.OrdinalIgnoreCase));
            }
            Cards = q.OrderByDescending(m => m.Pinned).ThenByDescending(m => m.UpdatedAt).Select(m => new MemoCard(m)).ToList();
            Count = _store.Data.Items.Count;
            _loading = true;
            _selected = Cards.FirstOrDefault(c => c.Item.Id == id);
            OnPropertyChanged(nameof(Selected)); OnPropertyChanged(nameof(HasSelection));
            _loading = false;
            foreach (var c in Cards) c.IsSelected = c.Item.Id == id;
        }

        partial void OnSearchChanged(string value) => Refresh();
        partial void OnAuthorFilterChanged(string value) => Refresh();

        partial void OnSelectedChanged(MemoCard? value)
        {
            if (_loading) return;
            FlushPending();
            _loading = true;
            EditTitle = value?.Item.Title ?? ""; EditContent = value?.Item.Content ?? "";
            EditAuthor = value?.Item.Author ?? "남편"; EditColor = value?.Item.Color ?? "노랑"; EditPinned = value?.Item.Pinned ?? false;
            SavedText = value == null ? "" : $"{value.Item.UpdatedAt:yyyy.MM.dd HH:mm} 저장됨";
            _loading = false;
            foreach (var c in Cards) c.IsSelected = c == value;
            OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(EditBg));
        }

        // 입력하면 잠시 뒤 자동 저장
        partial void OnEditTitleChanged(string value) => Touch();
        partial void OnEditContentChanged(string value) => Touch();
        partial void OnEditAuthorChanged(string value) => Touch(immediate: true);
        partial void OnEditColorChanged(string value) { OnPropertyChanged(nameof(EditBg)); Touch(immediate: true); }
        partial void OnEditPinnedChanged(bool value) => Touch(immediate: true);

        private void Touch(bool immediate = false)
        {
            if (_loading || Selected == null) return;
            SavedText = "입력 중...";
            _autoSave.Stop();
            if (immediate) SaveCurrent(); else _autoSave.Start();
        }

        /// <summary>다른 메모로 넘어가기 전에 저장 안 된 내용 저장</summary>
        public void FlushPending()
        {
            if (_autoSave.IsEnabled) { _autoSave.Stop(); SaveCurrent(); }
        }

        private void SaveCurrent()
        {
            var m = Selected?.Item;
            if (m == null) return;
            if (m.Title == EditTitle && m.Content == EditContent && m.Author == EditAuthor && m.Color == EditColor && m.Pinned == EditPinned)
            { SavedText = $"{m.UpdatedAt:HH:mm} 저장됨"; return; }
            bool reorder = m.Pinned != EditPinned;
            m.Title = EditTitle; m.Content = EditContent; m.Author = EditAuthor; m.Color = EditColor; m.Pinned = EditPinned;
            m.UpdatedAt = DateTime.Now;
            _store.Save($"메모 수정: {Display(m)}");
            SavedText = $"{m.UpdatedAt:HH:mm} 자동 저장됨";
            Selected?.Notify();
            if (reorder) Refresh();
        }

        private static string Display(MemoItem m) => string.IsNullOrWhiteSpace(m.Title) ? (m.Content.Length > 20 ? m.Content[..20] + "…" : m.Content) : m.Title;

        [RelayCommand]
        private void New()
        {
            FlushPending();
            var m = new MemoItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Author = AuthorFilter == "전체" ? "남편" : AuthorFilter,
                Color = "노랑"
            };
            _store.Data.Items.Add(m);
            _store.Save("메모 추가");
            Search = "";
            Refresh();
            Selected = Cards.FirstOrDefault(c => c.Item.Id == m.Id);
            NewMemoFocus?.Invoke();
        }
        public event Action? NewMemoFocus;

        [RelayCommand]
        private void Delete()
        {
            var m = Selected?.Item;
            if (m == null) return;
            _autoSave.Stop();
            var idx = _store.Data.Items.IndexOf(m);
            _store.Data.Items.Remove(m);
            _store.Save($"메모 삭제: {Display(m)}");
            Refresh();
            Selected = Cards.FirstOrDefault();
            ShowToast($"메모를 지웠어요: {Display(m)}", () =>
            {
                _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), m);
                _store.Save($"메모 복구: {Display(m)}");
                Refresh();
                Selected = Cards.FirstOrDefault(c => c.Item.Id == m.Id);
            });
        }

        [RelayCommand] private void TogglePin() => EditPinned = !EditPinned;
        [RelayCommand] private void SetColor(string? c) { if (c != null) EditColor = c; }
        [RelayCommand] private void Open(MemoCard? c) { if (c != null) Selected = c; }
    }

    public partial class MemoCard : ObservableObject
    {
        public MemoItem Item { get; }
        public MemoCard(MemoItem m) => Item = m;
        [ObservableProperty] private bool _isSelected;
        public string Title => string.IsNullOrWhiteSpace(Item.Title) ? "(제목 없음)" : Item.Title;
        public string Preview => string.Join(" ", Item.Content.Split('\n').Select(l => l.Trim()).Where(l => l != "")).Length is var n && n > 0
            ? Trunc(string.Join(" ", Item.Content.Split('\n').Select(l => l.Trim()).Where(l => l != "")), 70) : "내용 없음";
        private static string Trunc(string s, int n) => s.Length > n ? s[..n] + "…" : s;
        public string DateText => Item.UpdatedAt.Date == DateTime.Today ? Item.UpdatedAt.ToString("오늘 HH:mm")
                                : Item.UpdatedAt.Year == DateTime.Today.Year ? Item.UpdatedAt.ToString("M월 d일") : Item.UpdatedAt.ToString("yyyy.M.d");
        public string Bg => MemoViewModel.Palette.FirstOrDefault(p => p.Name == Item.Color).Bg ?? "#FFF8DB";
        public string Accent => MemoViewModel.Palette.FirstOrDefault(p => p.Name == Item.Color).Accent ?? "#F0B429";
        public void Notify()
        {
            foreach (var p in new[] { nameof(Title), nameof(Preview), nameof(DateText), nameof(Bg), nameof(Accent) }) OnPropertyChanged(p);
            OnPropertyChanged(nameof(Item));
        }
    }
}
