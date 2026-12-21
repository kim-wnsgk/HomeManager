using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Notes;

namespace HomeManager.Shell.ViewModels
{
    /// <summary>왼쪽 트리의 페이지 한 줄</summary>
    public partial class PageNode : ObservableObject
    {
        public PageNode(NotePage p, int depth) { Page = p; Depth = depth; }
        public NotePage Page { get; }
        public int Depth { get; }
        public string Id => Page.Id;
        public string Title => NoteLogic.TitleOf(Page);
        public string Icon => NoteLogic.IconOf(Page);
        public bool IsNotion => Page.NotionId != "";
        public ObservableCollection<PageNode> Children { get; } = new();
        public bool HasChildren => Children.Count > 0;
        [ObservableProperty] private bool _isExpanded;
        [ObservableProperty] private bool _isSelected;
        partial void OnIsExpandedChanged(bool value)
        {
            if (value) NotesViewModel.Expanded.Add(Id); else NotesViewModel.Expanded.Remove(Id);
        }
        public void Notify() { OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(Icon)); OnPropertyChanged(nameof(IsNotion)); }
    }

    public class SearchRow
    {
        public SearchRow(NotePage p, string snippet, string path) { Page = p; Snippet = snippet; Path = path; }
        public NotePage Page { get; }
        public string Title => NoteLogic.TitleOf(Page);
        public string Icon => NoteLogic.IconOf(Page);
        public string Snippet { get; }
        public string Path { get; }
        public bool HasSnippet => Snippet != "";
    }

    /// <summary>
    /// 노트: 노션 같은 페이지 (페이지 안 페이지, 블록 편집, 데이터베이스 표·보드·달력, 노션 불러오기·보내기).
    /// 데이터는 pages.json (공통 NoteLogic). 편집 화면은 NotesView/NoteEditor가 코드로 그림
    /// </summary>
    public partial class NotesViewModel : ModuleViewModelBase
    {
        private static LifeStore<NoteData>? _store;
        public static LifeStore<NoteData> Store => _store ??= new LifeStore<NoteData>(NoteLogic.FileName);
        public NoteData Data => Store.Data;
        public static readonly HashSet<string> Expanded = new();
        private static string _lastSelected = "";

        public NotesViewModel()
        {
            if (Data.Pages.Count == 0 && Store.LastError == null) { NoteLogic.EnsureWelcome(Data); Store.Save("노트 시작 페이지"); }
            _selectedId = _lastSelected;
            if (Sel == null) _selectedId = NoteLogic.Children(Data, "").FirstOrDefault()?.Id ?? "";
            Refresh();
        }

        /// <summary>편집 중이라 아직 저장 안 한 것이 있으면 (화면이 알려 줌)</summary>
        public Func<bool>? FlushEditor { get; set; }
        /// <summary>보여 줄 페이지가 바뀌었거나 다시 그려야 할 때 (화면이 받음)</summary>
        public event Action? PageChanged;

        protected override bool ReloadIfChanged()
        {
            FlushEditor?.Invoke();
            return Store.ReloadIfChanged();
        }

        public void Save(string label)
        {
            Store.Save(label);
            if (Store.LastError is { } err) ShowToast(err);
        }
        public void Toast(string text, Action? undo = null) => ShowToast(text, undo);

        // ── 선택한 페이지 ──
        private string _selectedId = "";
        public string SelectedId => _selectedId;
        public NotePage? Sel => NoteLogic.Find(Data, _selectedId) is { Trashed: false } p ? p : null;
        public bool HasPage => Sel != null && !ShowTrash;
        public bool NoPage => !HasPage && !ShowTrash;

        private readonly Stack<string> _back = new();
        public void Open(string id, bool remember = true)
        {
            FlushEditor?.Invoke();
            if (remember && _selectedId != "" && _selectedId != id) _back.Push(_selectedId);
            _selectedId = id; _lastSelected = id;
            ShowTrash = false;
            // 트리에서 보이게 위 페이지들을 펼침
            if (Sel is { } p) foreach (var x in NoteLogic.PathOf(Data, p).SkipLast(1)) Expanded.Add(x.Id);
            Refresh();
        }
        [RelayCommand] private void Back() { while (_back.Count > 0) { var id = _back.Pop(); if (NoteLogic.Find(Data, id) is { Trashed: false }) { Open(id, false); return; } } }
        public bool CanBack => _back.Count > 0;

        // ── 트리 ──
        public ObservableCollection<PageNode> Tree { get; } = new();
        [ObservableProperty] private List<PageNode> _favorites = new();
        public bool HasFavorites => Favorites.Count > 0;
        [ObservableProperty] private List<PageNode> _crumbs = new();

        // ── 검색 ──
        [ObservableProperty] private string _searchText = "";
        partial void OnSearchTextChanged(string value) => RefreshSearch();
        [ObservableProperty] private List<SearchRow> _results = new();
        public bool IsSearching => SearchText.Trim() != "";
        private void RefreshSearch()
        {
            Results = NoteLogic.Search(Data, SearchText).Select(r => new SearchRow(r.Page, r.Snippet,
                string.Join(" / ", NoteLogic.PathOf(Data, r.Page).SkipLast(1).Select(NoteLogic.TitleOf)))).ToList();
            OnPropertyChanged(nameof(IsSearching));
        }

        // ── 휴지통 ──
        [ObservableProperty] private bool _showTrash;
        partial void OnShowTrashChanged(bool value) { OnPropertyChanged(nameof(HasPage)); OnPropertyChanged(nameof(NoPage)); RefreshTrash(); PageChanged?.Invoke(); }
        [ObservableProperty] private List<SearchRow> _trash = new();
        public int TrashCount => Trash.Count;
        private void RefreshTrash()
        {
            // 휴지통 맨 위 것만 (부모가 휴지통에 없는 것)
            Trash = Data.Pages.Where(p => p.Trashed && NoteLogic.Find(Data, p.ParentId) is not { Trashed: true })
                .OrderByDescending(p => p.UpdatedAt)
                .Select(p => new SearchRow(p, $"{p.UpdatedAt:M월 d일 HH:mm}에 지움", string.Join(" / ", NoteLogic.PathOf(Data, p).SkipLast(1).Select(NoteLogic.TitleOf)))).ToList();
            OnPropertyChanged(nameof(TrashCount));
        }
        [RelayCommand] private void OpenTrash() => ShowTrash = !ShowTrash;
        [RelayCommand]
        private void Restore(SearchRow r)
        {
            NoteLogic.Restore(Data, r.Page);
            Save($"노트 되살림: {r.Title}");
            Open(r.Page.Id);
            ShowToast($"'{r.Title}'을(를) 되살렸어요");
        }
        [RelayCommand]
        private void Purge(SearchRow r)
        {
            if (System.Windows.MessageBox.Show($"'{r.Title}'과(와) 그 안의 페이지를 완전히 지울까요? 되돌릴 수 없어요.", "완전히 지우기",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            NoteLogic.Purge(Data, r.Page);
            Save($"노트 완전히 지움: {r.Title}");
            RefreshTrash();
        }

        public override void Refresh()
        {
            var sel = Sel;
            var keep = Tree.ToList();
            Tree.Clear();
            foreach (var p in NoteLogic.Children(Data, "")) Tree.Add(Build(p, 0));
            Favorites = Data.Pages.Where(p => p.Favorite && !p.Trashed).OrderBy(p => p.Title).Select(p => new PageNode(p, 0) { IsSelected = p.Id == _selectedId }).ToList();
            OnPropertyChanged(nameof(HasFavorites));
            Crumbs = sel == null ? new() : NoteLogic.PathOf(Data, sel).Select(p => new PageNode(p, 0)).ToList();
            OnPropertyChanged(nameof(HasPage)); OnPropertyChanged(nameof(NoPage)); OnPropertyChanged(nameof(CanBack));
            RefreshTrash();
            if (IsSearching) RefreshSearch();
            NotionRefresh();
            PageChanged?.Invoke();
        }

        private PageNode Build(NotePage p, int depth)
        {
            var n = new PageNode(p, depth) { IsSelected = p.Id == _selectedId };
            if (depth < 12)
                foreach (var c in NoteLogic.TreeChildren(Data, p.Id)) n.Children.Add(Build(c, depth + 1));
            n.IsExpanded = Expanded.Contains(p.Id);
            return n;
        }

        /// <summary>제목·아이콘만 바뀌었을 때 트리 글씨만 고침 (다시 그리지 않음)</summary>
        public void TitleChanged(NotePage p)
        {
            foreach (var n in All(Tree)) if (n.Page == p) n.Notify();
            foreach (var f in Favorites) if (f.Page == p) f.Notify();
            foreach (var c in Crumbs) if (c.Page == p) c.Notify();
        }
        private static IEnumerable<PageNode> All(IEnumerable<PageNode> nodes)
        {
            foreach (var n in nodes) { yield return n; foreach (var c in All(n.Children)) yield return c; }
        }

        // ── 페이지 만들기·지우기 ──
        [RelayCommand]
        private void NewPage(PageNode? parent)
        {
            FlushEditor?.Invoke();
            var p = NoteLogic.NewPage(Data, parent?.Id ?? "");
            if (parent != null) Expanded.Add(parent.Id);
            Save("노트 새 페이지");
            Open(p.Id);
            FocusTitle?.Invoke();
        }
        public Action? FocusTitle { get; set; }

        public NotePage NewChild(NotePage parent, bool database)
        {
            var p = database ? NoteLogic.NewDatabase(Data, parent.Id, "") : NoteLogic.NewPage(Data, parent.Id);
            Expanded.Add(parent.Id);
            return p;
        }

        [RelayCommand]
        private void NewDatabase()
        {
            FlushEditor?.Invoke();
            var p = NoteLogic.NewDatabase(Data, "", "");
            Save("노트 새 데이터베이스");
            Open(p.Id);
            FocusTitle?.Invoke();
        }

        [RelayCommand]
        public void TrashPage(NotePage? p)
        {
            p ??= Sel;
            if (p == null) return;
            FlushEditor?.Invoke();
            var list = NoteLogic.Trash(Data, p);
            var title = NoteLogic.TitleOf(p);
            var parent = p.ParentId;
            Save($"노트 휴지통: {title}");
            if (list.Any(x => x.Id == _selectedId)) Open(parent != "" && NoteLogic.Find(Data, parent) is { Trashed: false } ? parent : NoteLogic.Children(Data, "").FirstOrDefault()?.Id ?? "", false);
            else Refresh();
            ShowToast($"'{title}'을(를) 휴지통에 넣었어요", () => { foreach (var x in list) x.Trashed = false; Save("노트 되살림"); Open(p.Id); });
        }

        [RelayCommand]
        private void ToggleFavorite(NotePage? p)
        {
            p ??= Sel; if (p == null) return;
            p.Favorite = !p.Favorite;
            Save(p.Favorite ? "노트 즐겨찾기" : "노트 즐겨찾기 뺌");
            Refresh();
        }

        [RelayCommand]
        private void Duplicate(NotePage? p)
        {
            p ??= Sel; if (p == null) return;
            FlushEditor?.Invoke();
            var c = NoteLogic.Duplicate(Data, p);
            Save($"노트 복제: {NoteLogic.TitleOf(p)}");
            Open(c.Id);
            ShowToast("복제했어요");
        }

        public void MovePage(NotePage p, string newParent)
        {
            FlushEditor?.Invoke();
            if (!NoteLogic.Move(Data, p, newParent)) { ShowToast("거기로는 옮길 수 없어요"); return; }
            if (newParent != "") Expanded.Add(newParent);
            Save($"노트 옮김: {NoteLogic.TitleOf(p)}");
            Refresh();
            ShowToast(newParent == "" ? "맨 위로 옮겼어요" : $"'{NoteLogic.TitleOf(NoteLogic.Find(Data, newParent)!)}' 안으로 옮겼어요");
        }

        public void ReorderPage(NotePage p, NotePage target, bool after)
        {
            FlushEditor?.Invoke();
            NoteLogic.Reorder(Data, p, target, after);
            Save("노트 순서 바꿈");
            Refresh();
        }

        // ── 노션 ──
        public NotionSettings Notion { get; private set; } = NotionSettings.Load();
        public void ReloadNotion() { Notion = NotionSettings.Load(); NotionRefresh(); }
        [ObservableProperty] private string _notionStatus = "";
        [ObservableProperty] private bool _isNotionPage;
        [ObservableProperty] private int _notionPending;
        [ObservableProperty] private bool _notionBusy;
        public void NotionRefresh()
        {
            var root = Sel == null ? null : NotionClient.NotionRoot(Data, Sel);
            IsNotionPage = root != null;
            NotionPending = root == null ? 0 : NotionClient.Pending(Data, root);
            NotionStatus = root == null ? "" : NotionPending > 0 ? $"노션으로 보낼 것 {NotionPending}개" : root.NotionSynced is { } t ? $"노션과 맞춤 · {t:M/d HH:mm}" : "노션에서 가져옴";
        }

        public async Task NotionPull()
        {
            var root = Sel == null ? null : NotionClient.NotionRoot(Data, Sel);
            if (root == null) return;
            var token = Notion.GetToken();
            if (token == "") { ShowToast("노션 토큰을 먼저 넣어 주세요 (가져오기 → 노션에서 바로 받기)"); return; }
            if (NotionPending > 0 && System.Windows.MessageBox.Show($"여기서 고친 것 {NotionPending}개가 아직 노션에 안 갔어요. 노션 내용으로 덮어쓸까요?", "노션에서 다시 받기",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes) return;
            FlushEditor?.Invoke();
            NotionBusy = true;
            try
            {
                var client = new NotionClient(token) { Progress = s => NotionStatus = s };
                var item = new NotionClient.Item(root.NotionId, root.IsDatabase ? "database" : "page", root.Title, root.Icon, root.NotionUrl, DateTime.Now, "");
                var r = await client.Pull(Data, item, root.ParentId);
                Save($"노션에서 다시 받음: {NoteLogic.TitleOf(root)}");
                Notion.LastPull = DateTime.Now; Notion.Save();
                Refresh();
                ShowToast($"노션에서 받았어요 · 페이지 {r.Pages} · 블록 {r.Blocks}" + (r.Rows > 0 ? $" · 행 {r.Rows}" : "") + (client.Warnings.Count > 0 ? $" · 확인할 것 {client.Warnings.Count}" : ""));
            }
            catch (Exception ex) { ShowToast(ex.Message); NotionRefresh(); }
            finally { NotionBusy = false; }
        }

        public async Task NotionPush()
        {
            var root = Sel == null ? null : NotionClient.NotionRoot(Data, Sel);
            if (root == null) return;
            var token = Notion.GetToken();
            if (token == "") { ShowToast("노션 토큰을 먼저 넣어 주세요"); return; }
            FlushEditor?.Invoke();
            NotionBusy = true;
            try
            {
                var client = new NotionClient(token) { Progress = s => NotionStatus = s };
                var r = await client.Push(Data, root);
                Save($"노션으로 보냄: {NoteLogic.TitleOf(root)}");
                Notion.LastPush = DateTime.Now; Notion.Save();
                Refresh();
                var msg = $"노션으로 보냈어요 · 고침 {r.Updated} · 추가 {r.Added} · 지움 {r.Deleted}" + (r.Pages > 0 ? $" · 새 페이지 {r.Pages}" : "") + (r.Rows > 0 ? $" · 행 {r.Rows}" : "");
                if (r.Skipped.Count > 0) msg += $" · 못 보낸 것 {r.Skipped.Count}개 ({r.Skipped[0]})";
                ShowToast(msg);
            }
            catch (Exception ex)
            {
                // 보내다 멈춰도 이미 보낸 것의 노션 id는 남겨야 다음에 두 번 만들지 않음
                Save("노션으로 보내다 멈춤");
                ShowToast(ex.Message); NotionRefresh();
            }
            finally { NotionBusy = false; }
        }

        // ── 가져오기 (노션 내보내기 파일) ──
        public void ImportFile(string path)
        {
            FlushEditor?.Invoke();
            try
            {
                var before = Data.Pages.Select(p => p.Id).ToHashSet();
                var r = NoteImport.Import(Data, path);
                if (r.Top.Count == 0 && r.Pages == 0 && r.Databases == 0) { ShowToast(r.Warnings.FirstOrDefault() ?? "가져올 게 없어요"); return; }
                Save($"노션 내보내기 가져옴 ({r.Summary})");
                var first = r.Top.FirstOrDefault();
                if (first != null) Open(first.Id); else Refresh();
                ShowToast($"가져왔어요 · {r.Summary}", () =>
                {
                    Data.Pages.RemoveAll(p => !before.Contains(p.Id));
                    foreach (var p in Data.Pages) p.Blocks.RemoveAll(b => b.Type == NoteLogic.PageLink && !before.Contains(b.PageId));
                    Save("노션 가져오기 취소");
                    Open(NoteLogic.Children(Data, "").FirstOrDefault()?.Id ?? "", false);
                });
            }
            catch (Exception ex) { ShowToast($"가져오기 실패: {ex.Message}"); }
        }
    }
}
