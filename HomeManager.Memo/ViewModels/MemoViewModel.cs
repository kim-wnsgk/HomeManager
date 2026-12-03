using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Windows.Threading;

namespace HomeManager.Memo.ViewModels
{

    public partial class MemoViewModel : ModuleViewModelBase
    {
        public static readonly (string Name, string Bg, string Accent)[] Palette =
        {
            ("노랑", "#FFF8DB", "#F0B429"), ("파랑", "#E7EFFE", "#3D63DD"), ("초록", "#E3F6EC", "#12A26B"),
            ("분홍", "#FCE8EF", "#DB5C8A"), ("보라", "#EFE9FB", "#7C5CD6"), ("회색", "#F1F3F6", "#6B7280"),
        };
        public string[] ColorNames => Palette.Select(p => p.Name).ToArray();
        public string[] AuthorFilters { get; } = { "전체", "남편", "아내", "공동" };
        public const string ManualSort = "내 순서";
        public string[] SortList { get; } = { ManualSort, "최근 수정순", "만든 순", "제목순" };
        [ObservableProperty] private string _sort = ManualSort;
        partial void OnSortChanged(string value) { OnPropertyChanged(nameof(IsManualSort)); Refresh(); }
        /// <summary>"내 순서"일 때만 끌어서 순서 바꾸기</summary>
        public bool IsManualSort => Sort == ManualSort;

        /// <summary>끌어서 놓기: 저장된 목록에서 자리를 옮김 (고정 메모는 늘 위에 보임)</summary>
        [RelayCommand]
        private void Reorder(DragReorderArgs? a)
        {
            if (!IsManualSort || a?.Item is not MemoCard item || a.Target is not MemoCard target) return;
            FlushPending();
            if (!ListOrder.Move(_store.Data.Items, item.Item, target.Item)) return;
            _store.Save(ListOrder.Label("메모"));
            Refresh();
        }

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
        // ── 체크리스트: "[ ] 할 일" / "[x] 한 일" 줄 ──
        public List<CheckLine> Checks => CheckLine.Parse(EditContent);
        public bool HasChecks => Checks.Count > 0;
        public string ChecksText => HasChecks ? $"체크리스트 {Checks.Count(c => c.Done)}/{Checks.Count}" : "";
        public string CountText => EditContent.Length == 0 ? "" : $"{EditContent.Replace("\r", "").Replace("\n", "").Length:N0}자";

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
            var checkedIds = Cards.Where(c => c.IsChecked).Select(c => c.Item.Id).ToHashSet();
            IEnumerable<MemoItem> q = _store.Data.Items;
            if (AuthorFilter != "전체") q = q.Where(m => m.Author == AuthorFilter);
            if (!string.IsNullOrWhiteSpace(Search))
            {
                var s = Search.Trim();
                q = q.Where(m => m.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || m.Content.Contains(s, StringComparison.OrdinalIgnoreCase));
            }
            var ordered = q.OrderByDescending(m => m.Pinned);
            Cards = (Sort switch
            {
                ManualSort => ordered,   // 고정 먼저, 그 안은 저장된 순서
                "만든 순" => ordered.ThenByDescending(m => m.CreatedAt),
                "제목순"  => ordered.ThenBy(m => string.IsNullOrWhiteSpace(m.Title) ? "\uFFFF" : m.Title, StringComparer.CurrentCulture),
                _         => ordered.ThenByDescending(m => m.UpdatedAt),
            }).Select(m => new MemoCard(m)).ToList();
            Count = _store.Data.Items.Count;
            _loading = true;
            _selected = Cards.FirstOrDefault(c => c.Item.Id == id);
            OnPropertyChanged(nameof(Selected)); OnPropertyChanged(nameof(HasSelection));
            _loading = false;
            foreach (var c in Cards) c.IsSelected = c.Item.Id == id;
            // 체크 상태는 새로 읽어도 유지
            foreach (var c in Cards) { c.IsChecked = checkedIds.Contains(c.Item.Id); c.CheckChanged = NotifyChecks; }
            NotifyChecks();
        }

        // ── 체크해서 한꺼번에 삭제 ──
        public int CheckedCount => Cards.Count(c => c.IsChecked);
        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
        /// <summary>보이는 메모 전체 선택/해제</summary>
        public bool AllChecked
        {
            get => Cards.Count > 0 && Cards.All(c => c.IsChecked);
            set { foreach (var c in Cards) c.IsChecked = value; NotifyChecks(); }
        }
        private void NotifyChecks()
        {
            foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteCheckedText), nameof(AllChecked) }) OnPropertyChanged(p);
        }

        [RelayCommand]
        private void DeleteChecked()
        {
            var del = Cards.Where(c => c.IsChecked).Select(c => c.Item).ToList();
            if (del.Count == 0) return;
            if (System.Windows.MessageBox.Show($"{del.Count}개를 삭제할까요?", "삭제 확인",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            FlushPending();
            _autoSave.Stop();
            // 되돌리기용: 원래 자리 기억
            var removed = del.Select(m => (Idx: _store.Data.Items.IndexOf(m), Item: m)).Where(x => x.Idx >= 0).OrderBy(x => x.Idx).ToList();
            foreach (var m in del) _store.Data.Items.Remove(m);
            foreach (var c in Cards) c.IsChecked = false;
            _store.Save($"메모 삭제: {removed.Count}개");
            Refresh();
            Selected = Cards.FirstOrDefault();
            ShowToast($"메모 {removed.Count}개를 지웠어요", () =>
            {
                foreach (var (idx, m) in removed) _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), m);
                _store.Save($"메모 복구: {removed.Count}개");
                Refresh();
            });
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
        partial void OnEditContentChanged(string value)
        {
            foreach (var p in new[] { nameof(Checks), nameof(HasChecks), nameof(ChecksText), nameof(CountText) }) OnPropertyChanged(p);
            Touch();
        }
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
            _store.Data.Items.Insert(0, m);   // 새 메모는 맨 위 (폰·맥과 같음)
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

        private static string[] Lines(string s) => s.Replace("\r\n", "\n").Split('\n');

        /// <summary>체크 줄 하나 체크/해제</summary>
        [RelayCommand]
        private void ToggleCheck(CheckLine? c)
        {
            if (c == null) return;
            var lines = Lines(EditContent);
            if (c.LineIndex >= lines.Length) return;
            var t = lines[c.LineIndex].TrimStart();
            var indent = lines[c.LineIndex][..(lines[c.LineIndex].Length - t.Length)];
            lines[c.LineIndex] = indent + (c.Done ? "[ ] " : "[x] ") + t[3..].TrimStart();
            EditContent = string.Join("\n", lines);
            Touch(immediate: true);
        }

        /// <summary>체크리스트로: 체크 줄이 없으면 모든 줄을 체크 항목으로, 있으면 빈 체크 줄 하나 추가</summary>
        [RelayCommand]
        private void MakeChecklist()
        {
            if (Selected == null) return;
            if (!HasChecks && EditContent.Trim() != "")
                EditContent = string.Join("\n", Lines(EditContent).Select(l => l.Trim() == "" ? l : "[ ] " + l.Trim()));
            else
                EditContent = (EditContent.TrimEnd() == "" ? "" : EditContent.TrimEnd() + "\n") + "[ ] ";
            Touch(immediate: true);
            FocusContent?.Invoke();
        }
        public event Action? FocusContent;

        /// <summary>체크한 줄 지우기</summary>
        [RelayCommand]
        private void ClearChecked()
        {
            var lines = Lines(EditContent);
            var keep = lines.Where(l => !CheckLine.IsDoneLine(l)).ToList();
            if (keep.Count == lines.Length) return;
            EditContent = string.Join("\n", keep);
            Touch(immediate: true);
            ShowToast($"체크한 항목 {lines.Length - keep.Count}개를 지웠어요");
        }

        /// <summary>메모 복제</summary>
        [RelayCommand]
        private void Duplicate()
        {
            FlushPending();
            var src = Selected?.Item;
            if (src == null) return;
            var m = new MemoItem
            {
                Id = Guid.NewGuid().ToString("N"), Title = (src.Title == "" ? "" : src.Title + " (복사본)"), Content = src.Content,
                Author = src.Author, Color = src.Color
            };
            _store.Data.Items.Insert(Math.Max(0, _store.Data.Items.IndexOf(src)) + 1, m);   // 복제본은 원본 바로 아래 (폰·맥과 같음)
            _store.Save($"메모 복제: {Display(src)}");
            Search = "";
            Refresh();
            Selected = Cards.FirstOrDefault(c => c.Item.Id == m.Id);
            ShowToast("메모를 복제했어요");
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
        /// <summary>한꺼번에 삭제할 체크 (저장 안 함)</summary>
        [ObservableProperty] private bool _isChecked;
        public Action? CheckChanged;
        partial void OnIsCheckedChanged(bool value) => CheckChanged?.Invoke();
        public string Title => string.IsNullOrWhiteSpace(Item.Title) ? "(제목 없음)" : Item.Title;
        public string Preview
        {
            get
            {
                var s = string.Join(" ", Item.Content.Split('\n').Select(l => l.Trim()).Where(l => l != "")
                    .Select(l => l.StartsWith("[ ]") ? "☐" + l[3..] : l.StartsWith("[x]") || l.StartsWith("[X]") ? "☑" + l[3..] : l));
                return s.Length > 0 ? Trunc(s, 70) : "내용 없음";
            }
        }
        private static string Trunc(string s, int n) => s.Length > n ? s[..n] + "…" : s;
        public string DateText => Item.UpdatedAt.Date == DateTime.Today ? Item.UpdatedAt.ToString("오늘 HH:mm")
                                : Item.UpdatedAt.Year == DateTime.Today.Year ? Item.UpdatedAt.ToString("M월 d일") : Item.UpdatedAt.ToString("yyyy.M.d");
        public string Bg => MemoViewModel.Palette.FirstOrDefault(p => p.Name == Item.Color).Bg ?? "#FFF8DB";
        public string Accent => MemoViewModel.Palette.FirstOrDefault(p => p.Name == Item.Color).Accent ?? "#F0B429";
        /// <summary>체크리스트 진행 (예: ✔ 2/5)</summary>
        public string CheckText
        {
            get
            {
                var c = CheckLine.Parse(Item.Content);
                return c.Count == 0 ? "" : $"✔ {c.Count(x => x.Done)}/{c.Count}";
            }
        }
        public void Notify()
        {
            foreach (var p in new[] { nameof(Title), nameof(Preview), nameof(DateText), nameof(Bg), nameof(Accent), nameof(CheckText) }) OnPropertyChanged(p);
            OnPropertyChanged(nameof(Item));
        }
    }
}

namespace HomeManager.Memo.ViewModels
{
    /// <summary>메모 안의 체크 줄: "[ ] 할 일" 또는 "[x] 한 일"</summary>
    public record CheckLine(int LineIndex, string Text, bool Done)
    {
        public static bool IsCheckLine(string l) { var t = l.TrimStart(); return t.StartsWith("[ ]") || t.StartsWith("[x]") || t.StartsWith("[X]"); }
        public static bool IsDoneLine(string l) { var t = l.TrimStart(); return t.StartsWith("[x]") || t.StartsWith("[X]"); }
        public static List<CheckLine> Parse(string? content)
        {
            var list = new List<CheckLine>();
            if (string.IsNullOrEmpty(content)) return list;
            var lines = content.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (IsCheckLine(lines[i])) list.Add(new CheckLine(i, lines[i].TrimStart()[3..].Trim(), IsDoneLine(lines[i])));
            return list;
        }
    }
}
