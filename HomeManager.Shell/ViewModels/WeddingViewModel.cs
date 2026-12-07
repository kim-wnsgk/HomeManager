using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Wedding;
using System.Globalization;

namespace HomeManager.Shell.ViewModels
{
    /// <summary>목록 한 줄</summary>
    public class WeddingRow
    {
        public WeddingRow(WeddingItem i) => Item = i;
        public WeddingItem Item { get; }
        public string Category => Item.Category;
        public string Name => Item.Name;
        public string Vendor => Item.Vendor;
        public bool HasVendor => Item.Vendor != "";
        public string Memo => Item.Memo;
        public bool HasMemo => Item.Memo != "";
        public string Status => Item.Status;
        public bool IsDone => Item.Status == WeddingBooks.DoneStatus(Item.Book);
        public bool IsIncome => Item.IsIncome;
        public string PaidBy => Item.PaidBy;
        /// <summary>결제 방식 · 누구 카드·계좌 (예: "신용카드 · 남편 삼성카드 iD")</summary>
        public string PayText => WeddingPay.Label(HomeManager.Transaction.Services.LedgerStore.Instance, Item);
        public HomeManager.Transaction.Models.BankIcons.Icon? PayIcon => WeddingPay.IconOf(HomeManager.Transaction.Services.LedgerStore.Instance, Item);
        public bool HasPayIcon => PayIcon != null;
        public DateTime? Date => Item.Date;
        public string DateText => WeddingLogic.DatesText(Item);
        public string DDay => WeddingLogic.DueDDay(Item);
        public string ContractLine => WeddingLogic.ContractLine(Item);
        public string DueLine => WeddingLogic.DueLine(Item);
        public bool HasContractLine => ContractLine != "";
        public bool HasDueLine => DueLine != "";
        public decimal Budget => Item.Budget;
        public decimal Amount => Item.Amount;
        public string BudgetText => Item.Budget > 0 ? $"{Item.Budget:N0}" : "";
        public string BudgetLine => WeddingLogic.MoneyLine(Item);
        /// <summary>혼수 '살 것': 금액 자리에 예산만 보임</summary>
        public bool IsToBuy => WeddingLogic.IsToBuy(Item);
        public string PriceText => Item.Price > 0 ? $"{Item.Price:N0}" : "";
        public string PaidText => IsIncome ? "" : Item.Paid > 0 ? $"{Item.Paid:N0}" : "";
        public string RemainText => "";
        /// <summary>예산보다 비싸게 샀으면 빨간 표시</summary>
        public bool OverBudget => false;
        /// <summary>상태 색: 처음 회색 · 중간 파랑 · 완료 초록</summary>
        public string StatusColor
        {
            get
            {
                var s = WeddingBooks.Statuses(Item.Book);
                return Item.Status == s[^1] ? "#2E9E6A" : Item.Status == s[0] ? "#8A93A0" : "#3B6FE0";
            }
        }
    }

    public class WeddingGroup
    {
        public string Category { get; init; } = "";
        public List<WeddingRow> Rows { get; init; } = new();
        public string SumText { get; init; } = "";
    }

    /// <summary>
    /// 결혼가계부 / 혼수준비부 / 신행부 화면 하나 (book으로 구분). 데이터는 wedding.json 하나를 셋이 같이 씀.
    /// 맥 Pages/Desk/WeddingDesk.cs, 폰 Pages/WeddingPage.cs와 같은 기능
    /// </summary>
    public partial class WeddingViewModel : ModuleViewModelBase
    {
        private static LifeStore<WeddingData>? _sharedStore;
        private static LifeStore<WeddingData> Store => _sharedStore ??= new(WeddingBooks.FileName);
        private WeddingData Data => Store.Data;

        public string Book { get; }
        public string Title => WeddingBooks.Title(Book);
        public string Help => WeddingBooks.Help(Book);
        /// <summary>분류 목록 (사용자가 편집한 것, 없으면 기본) — 바뀔 때만 새로 알림</summary>
        private string[] _categoryList = Array.Empty<string>();
        public string[] CategoryList => _categoryList;
        public string[] StatusList => WeddingBooks.Statuses(Book);
        public string[] PayerList => WeddingBooks.Payers;
        public bool IsWedding => Book == WeddingBooks.Wedding;
        public bool IsHoneymoon => Book == WeddingBooks.Honeymoon;
        public string PriceLabel => Book switch { WeddingBooks.Dowry => "산 가격", WeddingBooks.Honeymoon => "결제 금액", _ => "계약 금액" };
        public string DateLabel => WeddingLogic.DateLabel(Book);
        public bool HasContract => WeddingLogic.HasContract(Book);

        // ── 한눈에 보기: 누가 얼마나 · 어떤 카드·계좌로 (이 장부 / 세 장부 합쳐서) ──
        private static bool _overviewMode, _overviewAllMode;
        [ObservableProperty] private bool _overview = _overviewMode;
        [ObservableProperty] private bool _overviewAll = _overviewAllMode;
        public bool IsListMode => !Overview;
        public bool IsBookScope => !OverviewAll;
        [ObservableProperty] private List<WeddingSummary.Person> _people = new();
        [ObservableProperty] private List<WeddingSummary.Pay> _pays = new();
        [ObservableProperty] private string _overviewHead = "";
        [ObservableProperty] private string _ownerLine = "";
        public bool HasOwnerLine => OwnerLine != "";
        partial void OnOwnerLineChanged(string value) => OnPropertyChanged(nameof(HasOwnerLine));
        partial void OnOverviewChanged(bool value) { _overviewMode = value; OnPropertyChanged(nameof(IsListMode)); }
        partial void OnOverviewAllChanged(bool value) { _overviewAllMode = value; OnPropertyChanged(nameof(IsBookScope)); RefreshOverview(); }
        [RelayCommand] private void SetOverview(string? on) => Overview = on == "True";
        [RelayCommand] private void SetOverviewAll(string? on) => OverviewAll = on == "True";
        private void RefreshOverview()
        {
            var store = HomeManager.Transaction.Services.LedgerStore.Instance;
            var items = WeddingSummary.Items(Data, OverviewAll ? null : Book);
            People = WeddingSummary.ByPerson(items);
            Pays = WeddingSummary.ByPay(store, items);
            OwnerLine = WeddingSummary.OwnerLine(store, items);
            OverviewHead = $"{(OverviewAll ? "결혼·혼수·신행 합쳐서" : Title)} · 지출 {items.Count}개 · 낸 돈 {items.Sum(i => i.Paid):N0}원 · 남은 돈 {items.Sum(i => i.Remaining):N0}원";
        }

        // ── 목록·필터 ──
        [ObservableProperty] private List<WeddingGroup> _groups = new();
        [ObservableProperty] private List<string> _filterCategories = new();
        [ObservableProperty] private string _categoryFilter = "전체";
        [ObservableProperty] private string _statusFilter = "전체";
        [ObservableProperty] private string _search = "";
        /// <summary>상태 필터 (혼수는 '산 것' 칸에서만 보이니 주문함·받음만)</summary>
        public List<string> StatusFilters => new[] { "전체" }.Concat(IsDowry ? StatusList.Skip(1) : StatusList).ToList();
        partial void OnCategoryFilterChanged(string value) { if (value != null) Refresh(); }
        partial void OnStatusFilterChanged(string value) { if (value != null) Refresh(); }
        partial void OnSearchChanged(string value) => Refresh();
        public bool IsEmpty => Groups.Count == 0;
        [ObservableProperty] private string _emptyText = "";

        // ── 혼수준비부: 살 것 / 산 것 두 칸 (화면 열려 있는 동안 유지) ──
        public bool IsDowry => Book == WeddingBooks.Dowry;
        [ObservableProperty] private string _tab = WeddingLogic.ToBuyTab;
        [ObservableProperty] private string _toBuyTabText = WeddingLogic.ToBuyTab;
        [ObservableProperty] private string _boughtTabText = WeddingLogic.BoughtTab;
        public bool IsToBuyTab => Tab == WeddingLogic.ToBuyTab;
        public bool IsBoughtTab => !IsToBuyTab;
        /// <summary>상태 필터: 혼수 '살 것' 칸에선 숨김</summary>
        public bool ShowStatusFilter => !IsDowry || !IsToBuyTab;
        [RelayCommand] private void SetTab(string? tab) => Tab = tab == WeddingLogic.BoughtTab ? WeddingLogic.BoughtTab : WeddingLogic.ToBuyTab;
        partial void OnTabChanged(string value)
        {
            OnPropertyChanged(nameof(IsToBuyTab)); OnPropertyChanged(nameof(IsBoughtTab)); OnPropertyChanged(nameof(ShowStatusFilter));
            if (StatusFilter != "전체") StatusFilter = "전체";   // Refresh 함께
            else Refresh();
            if (Editing == null) EStatus = NewStatus;           // 새 항목은 지금 칸의 상태로
        }
        /// <summary>새 항목 상태: 혼수는 '살 것' 칸이면 살 것, '산 것' 칸이면 주문함</summary>
        private string NewStatus => IsDowry && !IsToBuyTab ? StatusList[1] : WeddingBooks.FirstStatus(Book);

        // ── 합계 ──
        [ObservableProperty] private string _budgetText = "";      // 전체 예산 입력칸
        [ObservableProperty] private string _expectedText = "";
        [ObservableProperty] private string _paidText = "";
        [ObservableProperty] private string _remainText = "";
        [ObservableProperty] private string _budgetLeftText = "";
        [ObservableProperty] private bool _overBudget;
        [ObservableProperty] private string _incomeText = "";
        [ObservableProperty] private string _progressText = "";
        [ObservableProperty] private double _progress;
        [ObservableProperty] private string _ddayText = "";
        [ObservableProperty] private DateTime? _mainDate;            // 결혼식 날 / 신행 출발일
        [ObservableProperty] private DateTime? _endDate;             // 신행 돌아오는 날
        [ObservableProperty] private string _place = "";             // 신행 장소

        // ── 편집 칸 ──
        [ObservableProperty] private WeddingItem? _editing;
        [ObservableProperty] private string _eCategory = "";
        [ObservableProperty] private string _eName = "";
        [ObservableProperty] private string _eVendor = "";
        [ObservableProperty] private string _ePaid = "";     // 이미 낸 돈
        [ObservableProperty] private string _eRemain = "";   // 앞으로 낼 돈 (수입이면 받는 돈)
        public string EPaidLabel => WeddingLogic.PaidLabel;
        public string ERemainLabel => WeddingLogic.RemainLabel(EIsIncome);
        public string EMoneyHint => WeddingLogic.MoneyHint(EIsIncome, MoneyOrNull(EPaid), MoneyOrNull(ERemain));
        public bool HasMoneyHint => !EBudgetOnly && EMoneyHint != "";
        partial void OnEPaidChanged(string value) { OnPropertyChanged(nameof(EMoneyHint)); OnPropertyChanged(nameof(HasMoneyHint)); }
        partial void OnERemainChanged(string value) { OnPropertyChanged(nameof(EMoneyHint)); OnPropertyChanged(nameof(HasMoneyHint)); }
        // 혼수 '살 것': 예산 한 칸만 (주문함·받음이 되면 낸 돈·낼 돈 두 칸)
        [ObservableProperty] private string _eBudget = "";
        public string EBudgetLabel => WeddingLogic.BudgetLabel;
        public bool EBudgetOnly => WeddingLogic.BudgetOnly(Book, EStatus);
        public bool EShowPair => !EBudgetOnly;
        private bool _filling;      // 편집 칸 채우는 중엔 칸 옮기기 안 함
        partial void OnEStatusChanged(string value)
        {
            if (!_filling && IsDowry)
            {
                bool wasBudget = _eWasBudgetOnly, nowBudget = EBudgetOnly;
                // 살 것 → 주문함·받음: 두 칸이 비었으면 예산을 '앞으로 낼 돈'으로
                if (wasBudget && !nowBudget && string.IsNullOrWhiteSpace(EPaid) && string.IsNullOrWhiteSpace(ERemain)) ERemain = EBudget;
                // 주문함·받음 → 살 것: 예산이 비었으면 총액을 예산으로
                if (!wasBudget && nowBudget && string.IsNullOrWhiteSpace(EBudget))
                {
                    var total = MoneyOf(EPaid) + MoneyOf(ERemain);
                    if (total > 0) EBudget = $"{total:N0}";
                }
            }
            _eWasBudgetOnly = EBudgetOnly;
            OnPropertyChanged(nameof(EBudgetOnly)); OnPropertyChanged(nameof(EShowPair)); OnPropertyChanged(nameof(HasMoneyHint));
        }
        private bool _eWasBudgetOnly;
        [ObservableProperty] private string _ePaidBy = "공동";
        // 결제 방식 + 어떤 카드·계좌로 (누구 것) — 폰·맥과 같음
        /// <summary>결제 칸: 우리 카드·계좌 한 목록 (Id = "방식|카드·계좌Id"), 가계부 내역엔 안 들어감</summary>
        public List<HomeManager.Transaction.ViewModels.Option> PayChoices { get; } =
            WeddingPay.AllChoices(HomeManager.Transaction.Services.LedgerStore.Instance)
                .Select(c => new HomeManager.Transaction.ViewModels.Option(c.Key, c.Text, c.Owner, "", c.Group, c.Order) { Icon = c.Icon }).ToList();
        [ObservableProperty] private string _ePayKey = WeddingPay.KeyOf("", "");
        [ObservableProperty] private string _eStatus = "";
        [ObservableProperty] private DateTime? _eDate;
        [ObservableProperty] private DateTime? _eContractDate;
        [ObservableProperty] private string _eMemo = "";
        [ObservableProperty] private string _error = "";
        public bool IsEditing => Editing != null;
        public string EditorTitle => IsEditing ? "항목 수정" : "새 항목";
        public string SaveText => IsEditing ? "수정 저장" : "추가";
        public bool EIsIncome => WeddingCategories.IsIncome(Data, Book, ECategory ?? "");
        partial void OnEditingChanged(WeddingItem? value) { OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(EditorTitle)); OnPropertyChanged(nameof(SaveText)); }
        partial void OnECategoryChanged(string value)
        {
            OnPropertyChanged(nameof(EIsIncome)); OnPropertyChanged(nameof(ERemainLabel));
            OnPropertyChanged(nameof(EMoneyHint)); OnPropertyChanged(nameof(HasMoneyHint));
        }

        private bool _loading;

        public WeddingViewModel(string book)
        {
            Book = book;
            _categoryList = WeddingCategories.List(Data, Book);
            NewItem();
            Refresh();
        }

        protected override bool ReloadIfChanged() => Store.ReloadIfChanged();

        public override void Refresh()
        {
            _loading = true;
            var cats = WeddingCategories.List(Data, Book);
            if (!cats.SequenceEqual(_categoryList)) { _categoryList = cats; OnPropertyChanged(nameof(CategoryList)); }
            var all = Data.Items.Where(i => i.Book == Book).ToList();
            FilterCategories = new[] { "전체" }.Concat(CategoryList.Where(c => all.Any(i => i.Category == c)))
                .Concat(all.Select(i => i.Category).Where(c => !CategoryList.Contains(c)).Distinct()).ToList();
            if (!FilterCategories.Contains(CategoryFilter)) CategoryFilter = "전체";

            var s = Search?.Trim() ?? "";
            if (IsDowry)
            {
                ToBuyTabText = WeddingLogic.TabText(Data, WeddingLogic.ToBuyTab);
                BoughtTabText = WeddingLogic.TabText(Data, WeddingLogic.BoughtTab);
            }
            var shown = all.Where(i => !IsDowry || WeddingLogic.InTab(i, Tab))
                .Where(i => CategoryFilter == "전체" || i.Category == CategoryFilter)
                .Where(i => StatusFilter == "전체" || i.Status == StatusFilter)
                .Where(i => s == "" || $"{i.Name} {i.Vendor} {i.Memo} {i.Category}".Contains(s, StringComparison.OrdinalIgnoreCase));
            int Ord(string c) { var k = Array.IndexOf(CategoryList, c); return k < 0 ? 999 : k; }
            Groups = shown.GroupBy(i => i.Category).OrderBy(g => Ord(g.Key)).ThenBy(g => g.Key)
                .Select(g => new WeddingGroup
                {
                    Category = g.Key,
                    Rows = g.OrderBy(WeddingLogic.SortDate).ThenBy(i => i.CreatedAt).Select(i => new WeddingRow(i)).ToList(),
                    SumText = g.All(i => i.IsIncome) ? $"+{g.Sum(i => i.Amount):N0}원" : $"{g.Where(i => !i.IsIncome).Sum(i => i.Amount):N0}원",
                }).ToList();
            OnPropertyChanged(nameof(IsEmpty));
            EmptyText = all.Count == 0 ? "아직 항목이 없어요.\n오른쪽에서 하나씩 추가해 보세요."
                : IsDowry && IsToBuyTab && !all.Any(WeddingLogic.IsToBuy) ? "살 것이 없어요.\n오른쪽에서 살 것을 추가해 보세요."
                : IsDowry && !IsToBuyTab && all.All(WeddingLogic.IsToBuy) ? "아직 산 것이 없어요.\n'살 것'의 상태를 누르면 주문함으로 넘어와요."
                : "조건에 맞는 항목이 없어요.";
            RefreshOverview();

            var t = WeddingLogic.Totals(Data, Book);
            BudgetText = t.BookBudget > 0 ? $"{t.BookBudget:N0}" : "";
            ExpectedText = $"{t.Expected:N0}원";
            PaidText = $"{t.Paid:N0}원";
            RemainText = $"{t.Remaining:N0}원";
            OverBudget = t.BookBudget > 0 && t.BudgetLeft < 0;
            BudgetLeftText = t.BookBudget <= 0 ? "전체 예산을 적으면 남은 예산이 보여요"
                : t.BudgetLeft >= 0 ? $"예산에서 {t.BudgetLeft:N0}원 남음" : $"예산보다 {-t.BudgetLeft:N0}원 초과";
            IncomeText = $"{t.Income:N0}원";
            Progress = t.Progress;
            ProgressText = t.Count == 0 ? "아직 항목이 없어요" : $"{WeddingBooks.DoneStatus(Book)} {t.Done} / {t.Count}개";

            MainDate = IsHoneymoon ? Data.HoneymoonStart : Data.WeddingDate;
            EndDate = Data.HoneymoonEnd;
            Place = Data.HoneymoonPlace;
            DdayText = MainDate is { } md ? $"{(IsHoneymoon ? "출발" : "결혼식")} {WeddingLogic.DDay(md)}" : "";
            _loading = false;
        }

        // ── 날짜·예산 저장 ──
        partial void OnMainDateChanged(DateTime? value)
        {
            if (_loading) return;
            if (IsHoneymoon) Data.HoneymoonStart = value; else Data.WeddingDate = value;
            SaveWithUndo(IsHoneymoon ? "신행 출발일" : "결혼식 날짜");
        }
        partial void OnEndDateChanged(DateTime? value)
        {
            if (_loading || !IsHoneymoon) return;
            Data.HoneymoonEnd = value; SaveWithUndo("신행 돌아오는 날");
        }

        [RelayCommand]
        private void SavePlace()
        {
            if (Data.HoneymoonPlace == (Place ?? "").Trim()) return;
            Data.HoneymoonPlace = (Place ?? "").Trim(); SaveWithUndo("신행 장소");
        }

        [RelayCommand]
        private void SaveBudget()
        {
            var v = MoneyOf(BudgetText);
            var cur = Data.Budgets.TryGetValue(Book, out var b) ? b : 0;
            if (v == cur) { Refresh(); return; }
            if (v > 0) Data.Budgets[Book] = v; else Data.Budgets.Remove(Book);
            SaveWithUndo($"{Title} 예산");
        }

        // ── 편집 ──
        [RelayCommand]
        private void NewItem()
        {
            Editing = null; Error = "";
            ECategory = CategoryFilter != "전체" ? CategoryFilter : CategoryList[0];
            _filling = true;
            EName = ""; EVendor = ""; EPaid = ""; ERemain = ""; EBudget = ""; EPaidBy = "공동"; EPayKey = WeddingPay.KeyOf("", "");
            EStatus = NewStatus; EDate = null; EContractDate = null; EMemo = "";
            _filling = false;
        }

        [RelayCommand]
        private void Edit(WeddingRow? row)
        {
            if (row == null) return;
            var i = row.Item;
            Editing = i; Error = "";
            _filling = true;
            ECategory = i.Category; EName = i.Name; EVendor = i.Vendor;
            if (WeddingLogic.IsToBuy(i)) { EPaid = ""; ERemain = ""; EBudget = WeddingLogic.BudgetInput(i); }
            else { (EPaid, ERemain) = WeddingLogic.MoneyInputs(i); EBudget = ""; }
            EPaidBy = i.PaidBy; EStatus = i.Status; EDate = i.Date; EContractDate = i.ContractDate; EMemo = i.Memo;
            EPayKey = PayChoices.FirstOrDefault(o => o.Id == WeddingPay.KeyOf(i))?.Id ?? WeddingPay.KeyOf(i.PayMethod ?? "", "");
            _filling = false;
        }

        [RelayCommand]
        private void SaveItem()
        {
            if (string.IsNullOrWhiteSpace(EName)) { Error = "이름을 적어 주세요 (예: " + Example + ")"; return; }
            var budgetOnly = EBudgetOnly;
            decimal? remain = budgetOnly ? 0 : MoneyOrNull(ERemain), paid = budgetOnly ? 0 : MoneyOrNull(EPaid), budget = budgetOnly ? MoneyOrNull(EBudget) : 0;
            if (remain == null || paid == null || budget == null) { Error = "금액은 숫자로 적어 주세요 (예: 1500000, 150만)"; return; }
            var isNew = Editing == null;
            var snapshot = Snapshot();
            var i = Editing ?? new WeddingItem { Book = Book };
            i.Category = string.IsNullOrWhiteSpace(ECategory) ? "기타" : ECategory.Trim();
            i.Name = EName; i.Vendor = EVendor ?? "";
            if (budgetOnly) WeddingLogic.ApplyBudget(i, budget.Value);
            else WeddingLogic.ApplyMoney(i, EIsIncome, paid.Value, remain.Value);
            i.PaidBy = EPaidBy ?? "공동"; i.Status = EStatus ?? ""; i.Date = EDate; i.ContractDate = EContractDate; i.Memo = (EMemo ?? "").Trim();
            WeddingPay.Apply(i, EPayKey);
            WeddingLogic.FixUp(i, Data);
            if (isNew) Data.Items.Add(i);
            Store.Save($"{Title} {(isNew ? "추가" : "수정")}: {i.Name}");
            ShowToast(isNew ? $"✔ '{i.Name}' 추가했어요" : $"✔ '{i.Name}' 수정했어요", () => Restore(snapshot));
            NewItem();
            Refresh();
        }

        [RelayCommand]
        private void DeleteItem()
        {
            if (Editing is not { } i) return;
            var snapshot = Snapshot();
            Data.Items.Remove(i);
            Store.Save($"{Title} 삭제: {i.Name}");
            ShowToast($"'{i.Name}' 삭제했어요", () => Restore(snapshot));
            NewItem(); Refresh();
        }

        /// <summary>상태 버튼: 다음 단계로 (마지막이면 처음으로)</summary>
        [RelayCommand]
        private void NextStatus(WeddingRow? row)
        {
            if (row == null) return;
            var snapshot = Snapshot();
            WeddingLogic.Advance(row.Item);
            Store.Save($"{Title} 상태: {row.Item.Name} → {row.Item.Status}");
            ShowToast($"'{row.Item.Name}' → {row.Item.Status}", () => Restore(snapshot));
            Refresh();
        }

        /// <summary>분류 편집 창 (이 장부만) — 바뀔 때마다 목록·필터·입력칸 새로</summary>
        [RelayCommand]
        private void EditCategories() => HomeManager.Shell.Views.WeddingCategoryDialog.Show(Store, Book, AfterCategoriesChanged);

        private void AfterCategoriesChanged()
        {
            Refresh();
            // 입력칸 분류: 이름이 바뀌었거나 지워졌으면 맞춰 줌
            if (!CategoryList.Contains(ECategory))
                ECategory = Editing != null ? Editing.Category : CategoryList[0];
            OnPropertyChanged(nameof(EIsIncome)); OnPropertyChanged(nameof(ERemainLabel));
            OnPropertyChanged(nameof(EMoneyHint)); OnPropertyChanged(nameof(HasMoneyHint));
        }

        [RelayCommand] private void ClearFilters() { CategoryFilter = "전체"; StatusFilter = "전체"; Search = ""; }

        private string Example => WeddingLogic.Example(Book);

        // ── 저장·되돌리기 ──
        private string Snapshot() => System.Text.Json.JsonSerializer.Serialize(Data);
        private void Restore(string json)
        {
            if (System.Text.Json.JsonSerializer.Deserialize<WeddingData>(json) is not { } d) return;
            ObjectSync.CopyInto(Data, d);
            Store.Save($"{Title} 되돌리기");
            NewItem(); Refresh();
        }
        private void SaveWithUndo(string label)
        {
            Store.Save(label);
            Refresh();
        }

        private static decimal MoneyOf(string? s) => MoneyOrNull(s) ?? 0;
        /// <summary>빈칸 = 0, 숫자 아니면 null. "150만", "1,500,000" 가능</summary>
        private static decimal? MoneyOrNull(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            return HomeManager.Transaction.Services.MoneyText.Parse(s) is { } v ? v : null;
        }
    }
}
