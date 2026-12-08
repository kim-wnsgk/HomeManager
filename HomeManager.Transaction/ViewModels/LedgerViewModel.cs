using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Alarm;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>가계부 메인 화면 (상단 사용자 선택 + 탭)</summary>
    public partial class LedgerViewModel : ObservableObject
    {
        public LedgerStore Store => LedgerStore.Instance;
        private readonly AlarmManager? _alarm;
        private readonly AppLogger? _logger;
        private readonly DispatcherTimer _syncTimer;
        private readonly HashSet<string> _alarmKeys = new();

        public DashboardViewModel Home      { get; }
        public CalendarViewModel  Calendar  { get; }
        public HistoryViewModel   History   { get; }
        public AssetsViewModel    Assets    { get; }
        public RecurringViewModel Recurring { get; }
        public StatsViewModel     Stats     { get; }
        public CarViewModel       Car       { get; }
        public CardsViewModel     Cards     { get; }
        public SettingsViewModel  Settings  { get; }

        public string[] OwnerFilters { get; } = { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint };

        [ObservableProperty] private string _owner = Owners.All;
        [ObservableProperty] private string _tab = "Home";
        [ObservableProperty] private LedgerPageBase? _currentPage;
        [ObservableProperty] private string _notice = "";

        // ── 되돌리기 / 알림 토스트 ──
        [ObservableProperty] private string _toast = "";
        [ObservableProperty] private bool _toastCanUndo;
        private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(8) };
        public bool CanUndo => Store.CanUndo;
        public bool CanRedo => Store.CanRedo;
        public string UndoTip => Store.UndoLabel is { } u ? $"되돌리기: {u}  (Ctrl+Z)" : "되돌릴 작업이 없어요";
        public string RedoTip => Store.RedoLabel is { } r ? $"다시 하기: {r}  (Ctrl+Y)" : "다시 할 작업이 없어요";

        public LedgerViewModel(AlarmManager? alarm = null, AppLogger? logger = null)
        {
            _alarm = alarm; _logger = logger;
            Home = new(this); Calendar = new(this); History = new(this); Assets = new(this);
            Recurring = new(this); Stats = new(this); Settings = new(this); Car = new(this); Cards = new(this);

            Store.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => { CurrentPage?.Render(); CheckAlarms(); });
            Store.HistoryChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => OnHistoryChanged());
            // 날짜가 된 고정 항목: 자동으로 넣지 않고 "빠져나갔나요?" 물어봄 (켤 때, 동기화로 바뀔 때, 켜둔 채 날짜가 바뀔 때)
            Store.RecurringsDue += (_, _) => Application.Current?.Dispatcher.BeginInvoke(DueRecurringDialog.ShowIfAny, DispatcherPriority.ApplicationIdle);
            Application.Current?.Dispatcher.BeginInvoke(DueRecurringDialog.ShowIfAny, DispatcherPriority.ApplicationIdle);
            _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast = ""; };
            HomeManager.Core.Helpers.AppToast.Requested += t => Application.Current?.Dispatcher.BeginInvoke(() => ShowToast(t, canUndo: false));

            _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            var lastDay = DateTime.Today;
            _syncTimer.Tick += (_, _) =>
            {
                Store.ReloadIfChanged();
                if (DateTime.Today != lastDay)
                {
                    // 켜둔 채 날짜가 바뀌면 고정 항목 확인 창 + 화면 갱신
                    lastDay = DateTime.Today;
                    if (Store.ProcessRecurrings() + Store.ProcessCommutes() == 0) CurrentPage?.Render();
                }
            };
            _syncTimer.Start();

            // 주식 시세: 시작할 때 + 1분마다
            _quoteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            _quoteTimer.Tick += async (_, _) => await RefreshQuotesAsync(false);
            _quoteTimer.Start();
            _ = RefreshQuotesAsync(false);

            if (Store.LastError != null) Notice = Store.LastError;
            OnTabChanged(Tab);
            CheckAlarms();
        }

        partial void OnOwnerChanged(string value) { AppLog.Info($"보기 전환: {value}"); CurrentPage?.Render(); }

        partial void OnTabChanged(string value)
        {
            if (IsCarMode || IsAppMode) return;
            AppLog.Info($"화면: {value}");
            Store.ReloadIfChanged();
            CurrentPage = value switch
            {
                "Calendar"  => Calendar,
                "History"   => History,
                "Assets"    => Assets,
                "Recurring" => Recurring,
                "Stats"     => Stats,
                "Cards"     => Cards,
                "Settings"  => Settings,
                _           => Home,
            };
            CurrentPage.RenderIfStale();   // 데이터가 그대로면 지난번 화면 그대로 (빠른 탭 이동)
        }

        // ── 가계부 / 차계부 전환 (사이드바 하위 메뉴) ──
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(PageTitle)), NotifyPropertyChangedFor(nameof(PageIcon)), NotifyPropertyChangedFor(nameof(AddButtonText))]
        private bool _isCarMode;
        /// <summary>왼쪽 메뉴 › 앱 › 설정 (가계부 탭 없이 앱 설정만)</summary>
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(PageTitle)), NotifyPropertyChangedFor(nameof(PageIcon)), NotifyPropertyChangedFor(nameof(HideTabs)), NotifyPropertyChangedFor(nameof(ShowHeaderActions)), NotifyPropertyChangedFor(nameof(ShowReceiptButton))]
        private bool _isAppMode;
        /// <summary>가계부 탭 줄을 숨김 (차계부·앱 설정)</summary>
        public bool HideTabs => IsCarMode || IsAppMode;
        /// <summary>머리글의 보는 사람·되돌리기·추가 버튼 (앱 설정에서는 숨김)</summary>
        public bool ShowHeaderActions => !IsAppMode;
        partial void OnIsCarModeChanged(bool value) => OnPropertyChanged(nameof(HideTabs));
        public string TodayText => DateTime.Today.ToString("yyyy년 M월 d일 dddd");
        public string PageTitle => IsAppMode ? "설정" : IsCarMode ? "차계부" : "가계부";
        public string PageIcon => IsAppMode ? "\uE713" : IsCarMode ? "" : "";
        public string AddButtonText => IsCarMode ? "운행·주유 기록" : "내역 추가";

        public LedgerViewModel ShowLedger()
        {
            IsCarMode = false; IsAppMode = false; Settings.AppMode = false;
            OnTabChanged(Tab);
            return this;
        }
        /// <summary>왼쪽 메뉴 › 앱 › 설정: 동기화·이 PC 사용자·업데이트·데이터·로그</summary>
        public LedgerViewModel ShowAppSettings()
        {
            IsCarMode = false; IsAppMode = true;
            Settings.AppMode = true;
            AppLog.Info("화면: 앱 설정");
            CurrentPage = Settings;
            Settings.Render();
            return this;
        }
        public LedgerViewModel ShowCar()
        {
            IsCarMode = true; IsAppMode = false; Settings.AppMode = false;
            AppLog.Info("화면: 차계부");
            Store.ReloadIfChanged();
            CurrentPage = Car;
            Car.RenderIfStale();
            return this;
        }

        /// <summary>새 내역의 기본 사용자: 상단에서 남편/아내/공동을 골랐으면 그 사람</summary>
        public string DefaultOwner => Owner == Owners.All ? EntryEditorViewModel.LastOwner : Owner;

        [RelayCommand]
        public void AddEntry()
        {
            if (IsCarMode) Car.FocusQuickInput();
            else Dialogs.EditEntry(null, DateTime.Today, DefaultOwner);
        }

        // ── 영수증 사진으로 추가: 글자 인식 → 칸 채운 내역 추가 창 (확인 후 저장) ──
        public bool ShowReceiptButton => ShowHeaderActions && ReceiptReader.Available;

        [RelayCommand]
        private async Task AddFromReceipt()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "영수증 사진 고르기",
                Filter = "사진 (*.jpg;*.jpeg;*.png;*.bmp;*.heic;*.webp)|*.jpg;*.jpeg;*.png;*.bmp;*.heic;*.webp|모든 파일|*.*",
            };
            if (dlg.ShowDialog() != true) return;
            await OpenReceiptAsync(dlg.FileName);
        }

        /// <summary>사진 파일로 영수증 내역 추가 창 열기 (끌어다 놓기·붙여넣기에서도 씀)</summary>
        public async Task OpenReceiptAsync(string path)
        {
            var owner = DefaultOwner;
            ReceiptResult r;
            try
            {
                Notice = "영수증 읽는 중…";
                r = await ReceiptReader.ReadAsync(path, Store.Data, owner);
            }
            catch (Exception ex)
            {
                AppLog.Error($"영수증 인식 실패: {ex.Message}");
                Notice = "영수증 사진을 읽지 못했어요: " + ex.Message;
                return;
            }
            Notice = "";
            AppLog.Info($"영수증 인식: {(r.Found ? "금액 찾음" : "금액 못 찾음")}");
            Dialogs.EditEntry(r.ToEntry(owner), null, owner, isCopy: true,
                title: "영수증으로 추가", notice: ReceiptReader.Notice(r, Store.Data));
        }

        [RelayCommand]
        private void DismissNotice() => Notice = "";

        private void OnHistoryChanged()
        {
            OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(UndoTip)); OnPropertyChanged(nameof(RedoTip));
            if (Store.LastActionLabel is { } label)
            {
                ShowToast($"✔ {label}", canUndo: true);
            }
        }

        private void ShowToast(string text, bool canUndo)
        {
            Toast = text; ToastCanUndo = canUndo;
            _toastTimer.Stop(); _toastTimer.Start();
        }

        [RelayCommand] public void Undo()
        {
            var label = Store.Undo();
            if (label != null) ShowToast($"↶ 되돌림: {label}", canUndo: false);
        }
        [RelayCommand] public void Redo()
        {
            var label = Store.Redo();
            if (label != null) ShowToast($"↷ 다시 함: {label}", canUndo: false);
        }
        [RelayCommand] private void CloseToast() { _toastTimer.Stop(); Toast = ""; }

        /// <summary>예정 항목 [기록]/[납부]</summary>
        public void RecordUpcoming(UpcomingItem? u)
        {
            if (u == null) return;
            if (u.IsLoan && u.Loan != null) { Dialogs.RecordLoanPayment(u.Loan, u.Date); return; }
            if (u.IsCardBill && u.Card != null)
            {
                // 결제일이 지났으면 결제일, 미리 내는 거면 오늘 날짜로
                var date = u.Date <= DateTime.Today ? u.Date : DateTime.Today;
                Dialogs.EditEntry(Store.NewCardPayment(u.Card, date, u.Amount), null, u.Card.Owner, isCopy: true);
            }
            else if (u.Recurring is { } r)
            {
                if (u.Date <= DateTime.Today) { Store.RecordOccurrence(r, u.Date); return; }
                // 아직 날짜가 안 된 회차: 확인 창에서 날짜/금액을 보고 저장 (미리 낸 경우 오늘 날짜로 바꿔도 됨)
                var occ = u.Date;
                var e = Store.EntryFromRecurring(r, occ);
                Dialogs.EditEntry(e, null, r.Owner, isCopy: true,
                    beforeSave: saved =>
                    {
                        if (saved.Date.Date != occ.Date && !r.SkippedDates.Contains(occ.Date)) r.SkippedDates.Add(occ.Date);
                        Store.Compact(r);
                    },
                    title: $"미리 기록: {r.Name} ({occ:M월 d일} 예정분)");
            }
        }

        /// <summary>예정 항목 이름 클릭: 카드대금 → 청구서, 고정 → 수정, 만기 → 자산</summary>
        public void OpenUpcoming(UpcomingItem? u)
        {
            if (u == null) return;
            if (u.Loan != null) Dialogs.EditLoan(u.Loan, u.Loan.Owner);
            else if (u.Card != null) Dialogs.ShowCardStatement(u.Card);
            else if (u.Recurring != null) Dialogs.EditRecurring(u.Recurring, u.Recurring.Owner);
            else if (u.IsMaturity) Tab = "Assets";
        }

        public void SkipUpcoming(UpcomingItem? u)
        {
            if (u?.Recurring != null) Store.SkipOccurrence(u.Recurring, u.Date);
        }

        // ── 주식 시세 ──
        private readonly DispatcherTimer _quoteTimer;
        private bool _quoting;
        public DateTime LastQuoteRefresh { get; private set; }

        public async Task RefreshQuotesAsync(bool manual)
        {
            if (_quoting || Store.Data.Stocks.Count == 0) return;
            _quoting = true;
            try
            {
                var ok = await StockQuoteService.RefreshAsync(Store.Data);
                LastQuoteRefresh = DateTime.Now;
                if (manual) { AppLog.Info($"주식 시세 새로고침: {ok}/{Store.Data.Stocks.Count}종목"); ShowToast(ok > 0 ? $"시세를 새로 받았어요 ({ok}종목)" : "시세를 받지 못했어요. 인터넷 연결을 확인해 주세요.", false); }
                if (CurrentPage is AssetsViewModel or DashboardViewModel) CurrentPage.Render();
            }
            finally { _quoting = false; }
        }

        public void Log(string msg) => _logger?.Info(msg);

        // ── 알림: 예산 초과 / 만기 임박 / 미기록 고정지출 ──
        private void CheckAlarms()
        {
            if (_alarm == null) return;
            var today = DateTime.Today;
            var mStart = new DateTime(today.Year, today.Month, 1);
            var mEnd = mStart.AddMonths(1).AddDays(-1);

            foreach (var b in Store.Data.Budgets.Where(b => b.Amount > 0))
            {
                var spent = Store.Query(mStart, mEnd, b.Owner)
                                 .Where(e => e.Type == EntryTypes.Expense && (b.Category == "전체" || e.Category == b.Category))
                                 .Sum(e => e.Amount);
                var r = spent / b.Amount;
                var who = b.Owner == Owners.All ? "" : $"[{b.Owner}] ";
                if (r >= 1m) Raise($"budget100|{b.Owner}|{b.Category}|{mStart:yyyyMM}", AlarmLevel.Warning,
                                   $"{who}{b.Category} 예산 초과! {spent:N0} / {b.Amount:N0}원");
                else if (r >= 0.8m) Raise($"budget80|{b.Owner}|{b.Category}|{mStart:yyyyMM}", AlarmLevel.Info,
                                   $"{who}{b.Category} 예산 {r:P0} 사용 (남은 {b.Amount - spent:N0}원)");
            }

            foreach (var a in Store.Data.Accounts.Where(a => !a.IsClosed && a.MaturityDate.HasValue && AccountKinds.HasMaturity(a.Kind)))
            {
                var d = (a.MaturityDate!.Value.Date - today).Days;
                if (d >= 0 && d <= 14) Raise($"mat|{a.Id}", AlarmLevel.Info, $"{a.Display} 만기 D-{d} ({a.MaturityDate:yyyy.MM.dd})");
            }

            // 대출 납입일 임박 (3일 이내, 아직 기록 안 함)
            foreach (var u in Store.GetUpcoming(today.AddDays(3), Owners.All).Where(u => u.IsLoan))
                Raise($"loan|{u.Loan!.Id}|{u.Date:yyyyMMdd}", AlarmLevel.Info, $"{u.Name} {u.DDay} · 예상 {u.Amount:N0}원");

            var overdue = Store.GetUpcoming(today.AddDays(-1), Owners.All).Count(u => u.IsOverdue && u.Recurring != null);
            if (overdue > 0) Raise($"overdue|{today:yyyyMMdd}|{overdue}", AlarmLevel.Info, $"기록 안 된 고정지출 {overdue}건이 있어요 (고정지출 탭)");
        }

        private void Raise(string key, AlarmLevel level, string msg)
        {
            if (_alarmKeys.Add(key)) _alarm!.Set(level, msg);
        }
    }

    /// <summary>탭 화면 공통</summary>
    public abstract class LedgerPageBase : ObservableObject
    {
        protected LedgerViewModel Root { get; }
        protected LedgerStore Store => LedgerStore.Instance;
        protected LedgerData Data => Store.Data;
        protected string Owner => Root.Owner;
        protected LedgerPageBase(LedgerViewModel root) => Root = root;
        public abstract void Refresh();

        // 탭을 옮길 때 데이터·보기 필터·날짜가 그대로면 다시 계산하지 않음 (화면 이동이 빨라짐)
        private (int version, string owner, DateTime day) _drawn = (-1, "", default);
        /// <summary>새로 그리고 표시해 둠 (데이터가 바뀌었을 때)</summary>
        public void Render() { _drawn = (Store.Version, Owner, DateTime.Today); Refresh(); }
        /// <summary>지난번 그린 뒤 바뀐 게 있을 때만 새로 그림 (탭 이동)</summary>
        public void RenderIfStale() { if (_drawn != (Store.Version, Owner, DateTime.Today)) Render(); }

        /// <summary>끌어서 놓기: item을 target 자리로 옮기고 저장 (되돌리기·변경 기록·동기화 됨)</summary>
        protected void Reorder<T>(List<T> list, T? item, T? target, string what) where T : class
        {
            if (item == null || target == null) return;
            if (HomeManager.Core.Helpers.ListOrder.Move(list, item, target)) Store.Save(HomeManager.Core.Helpers.ListOrder.Label(what));
        }
    }

    /// <summary>목록 표시용 내역 한 줄</summary>
    public partial class EntryRow : ObservableObject
    {
        public LedgerEntry Entry { get; }
        public EntryRow(LedgerEntry e, LedgerStore store)
        {
            Entry = e;
            MethodText = store.EntryMethodLabel(e);
            PayIcon = store.EntryMethodIcon(e);
        }
        /// <summary>결제수단 옆 작은 은행·카드사 아이콘</summary>
        public BankIcons.Icon? PayIcon { get; }
        public bool HasPayIcon => PayIcon != null;
        /// <summary>여러 개 골라 지우기용 체크 (저장 안 됨)</summary>
        [ObservableProperty] private bool _isChecked;
        public DateTime Date        => Entry.Date;
        public string   DateText    => Entry.Date.ToString("yyyy.MM.dd (ddd)");
        public string   ShortDate   => Entry.Date.ToString("MM.dd (ddd)");
        public string   Owner       => Entry.Owner;
        public string   Type        => Entry.Type;
        public string   Category    => Entry.Category;
        public string   Description => string.IsNullOrWhiteSpace(Entry.Description) ? Entry.Category : Entry.Description;
        public string   Memo        => Entry.Memo;
        public string   MethodText  { get; }
        public decimal  Amount      => Entry.Amount;
        public bool     IsRecurring => !string.IsNullOrEmpty(Entry.RecurringId);
        public string   AmountText  => Entry.Type switch
        {
            EntryTypes.Income   => $"+{Entry.Amount:N0}원",
            EntryTypes.Transfer => $"{Entry.Amount:N0}원",
            EntryTypes.CardPayment => $"{Entry.Amount:N0}원",
            _                   => $"-{Entry.Amount:N0}원",
        };

        // ── 내역 '날짜별' 보기용 ──
        private CategoryLook.Look? _look;
        private CategoryLook.Look Look => _look ??= CategoryLook.For(Entry);
        public string CatText => Look.Text;
        public string CatFg   => Look.Fg;
        public string CatBg   => Look.Bg;
        public bool   HasMemo => !string.IsNullOrWhiteSpace(Entry.Memo);
        public string MemoLine => HasMemo ? Entry.Memo.Replace("\r", "").Replace("\n", " · ") : "";
        /// <summary>둘째 줄: 분류 (지출·수입만) — 결제수단은 아이콘과 따로</summary>
        public string CategoryLine => Entry.Type is EntryTypes.Expense or EntryTypes.Income ? Entry.Category : Entry.Type;
        /// <summary>금액 아래 작은 글씨: 이체·카드대금은 합계에 안 들어감을 표시</summary>
        public string TypeMark => Entry.Type switch
        {
            EntryTypes.Transfer => "이체", EntryTypes.CardPayment => "카드대금",
            _ => Entry.Installment > 1 ? $"{Entry.Installment}개월 할부" : IsRecurring ? "고정" : ""
        };
        public bool HasTypeMark => TypeMark != "";
        /// <summary>그날 마지막 줄 (아래 칸 띄우기)</summary>
        public bool IsLastInDay { get; set; }
    }

    /// <summary>내역 '날짜별' 보기의 날짜 머리줄</summary>
    public class HistoryDayHeader
    {
        public DateTime Date { get; init; }
        public decimal Income { get; init; }
        public decimal Expense { get; init; }
        public int Count { get; init; }
        public string DateText => Date.Year == DateTime.Today.Year ? Date.ToString("M월 d일 (ddd)") : Date.ToString("yyyy년 M월 d일 (ddd)");
        public string WhenText => (DateTime.Today - Date.Date).Days switch { 0 => "오늘", 1 => "어제", _ => "" };
        public bool HasWhen => WhenText != "";
        public bool HasIncome => Income > 0;
        public bool HasExpense => Expense > 0;
        public string IncomeText => $"+{Income:N0}";
        public string ExpenseText => $"-{Expense:N0}";
        public string CountText => $"{Count}건";
        public bool IsSunday => Date.DayOfWeek == DayOfWeek.Sunday || HomeManager.Core.Helpers.KoreanHolidays.Name(Date) != null;
        public bool IsSaturday => Date.DayOfWeek == DayOfWeek.Saturday;
    }

    /// <summary>막대 그래프 한 줄</summary>
    public class BarItem
    {
        public string  Label  { get; set; } = "";
        public decimal Amount { get; set; }
        public double  Ratio  { get; set; }
        public string  Sub    { get; set; } = "";
        public string  Color  { get; set; } = "#4F6FA0";
        public string  Unit   { get; set; } = "원";
        public string  AmountText => Unit == "원" ? $"{Amount:N0}원" : $"{Amount:N1} {Unit}";

        public static List<BarItem> From(IEnumerable<(string label, decimal amount, string sub)> src, decimal? total = null, string color = "#4F6FA0")
        {
            var list = src.Where(x => x.amount != 0).OrderByDescending(x => x.amount).ToList();
            var max = list.Count == 0 ? 0 : list.Max(x => x.amount);
            var sum = total ?? list.Sum(x => x.amount);
            return list.Select(x => new BarItem
            {
                Label = x.label, Amount = x.amount, Color = color,
                Ratio = max == 0 ? 0 : (double)(x.amount / max),
                Sub = (sum == 0 ? "" : $"{x.amount / sum:P0}") + (string.IsNullOrEmpty(x.sub) ? "" : $" · {x.sub}")
            }).ToList();
        }
    }

    public static class Money
    {
        public static decimal? Parse(string? s) => HomeManager.Transaction.Services.MoneyText.Parse(s);
        public static string Format(decimal v) => v == 0 ? "" : v.ToString("N0");
    }

    /// <summary>기간 빠른 선택</summary>
    public static class Periods
    {
        public const string Monthly = "월별";
        public const string Custom = "직접 선택";
        public static readonly string[] List = { Monthly, "최근 3개월", "최근 6개월", "올해", "작년", "전체", Custom };
        public static (DateTime from, DateTime to) Range(string p)
        {
            var t = DateTime.Today;
            var m = new DateTime(t.Year, t.Month, 1);
            return p switch
            {
                "지난 달"     => (m.AddMonths(-1), m.AddDays(-1)),
                "최근 3개월"  => (m.AddMonths(-2), m.AddMonths(1).AddDays(-1)),
                "최근 6개월"  => (m.AddMonths(-5), m.AddMonths(1).AddDays(-1)),
                "올해"        => (new DateTime(t.Year, 1, 1), new DateTime(t.Year, 12, 31)),
                "작년"        => (new DateTime(t.Year - 1, 1, 1), new DateTime(t.Year - 1, 12, 31)),
                "전체"        => (new DateTime(2000, 1, 1), new DateTime(2100, 12, 31)),
                _             => (m, m.AddMonths(1).AddDays(-1)),
            };
        }
    }
}

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>기간 선택이 있는 화면 공통: 기본은 '월별' (◀ 2026년 11월 ▶)</summary>
    public abstract partial class PeriodPageBase : LedgerPageBase
    {
        protected PeriodPageBase(LedgerViewModel root) : base(root)
        {
            _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            _from = _month; _to = _month.AddMonths(1).AddDays(-1);
        }

        public string[] PeriodList => Periods.List;
        [ObservableProperty] private string _period = Periods.Monthly;
        [ObservableProperty] private DateTime _month;
        [ObservableProperty] private DateTime _from;
        [ObservableProperty] private DateTime _to;

        public bool IsMonthMode => Period == Periods.Monthly;
        public bool IsCustomMode => Period == Periods.Custom;
        public bool ShowRangeText => !IsMonthMode && !IsCustomMode;
        public string MonthLabel => Month.ToString("yyyy년 M월");
        public bool IsThisMonth => Month.Year == DateTime.Today.Year && Month.Month == DateTime.Today.Month;
        public string RangeText => $"{From:yyyy.MM.dd} ~ {To:yyyy.MM.dd}";

        private bool _settingRange;
        private void SetRange(DateTime from, DateTime to)
        {
            _settingRange = true;
            From = from; To = to;
            _settingRange = false;
            OnPropertyChanged(nameof(RangeText));
            Refresh();
        }

        partial void OnPeriodChanged(string value)
        {
            OnPropertyChanged(nameof(IsMonthMode)); OnPropertyChanged(nameof(IsCustomMode)); OnPropertyChanged(nameof(ShowRangeText));
            if (value == Periods.Custom) return;
            if (value == Periods.Monthly) SetRange(Month, Month.AddMonths(1).AddDays(-1));
            else { var (f, t) = Periods.Range(value); SetRange(f, t); }
        }
        partial void OnMonthChanged(DateTime value)
        {
            OnPropertyChanged(nameof(MonthLabel)); OnPropertyChanged(nameof(IsThisMonth));
            if (IsMonthMode) SetRange(value, value.AddMonths(1).AddDays(-1));
        }
        partial void OnFromChanged(DateTime value) { if (!_settingRange) { OnPropertyChanged(nameof(RangeText)); Refresh(); } }
        partial void OnToChanged(DateTime value) { if (!_settingRange) { OnPropertyChanged(nameof(RangeText)); Refresh(); } }

        [RelayCommand] private void PrevMonth() { Period = Periods.Monthly; Month = Month.AddMonths(-1); }
        [RelayCommand] private void NextMonth() { Period = Periods.Monthly; Month = Month.AddMonths(1); }
        [RelayCommand] private void ThisMonth() { Period = Periods.Monthly; Month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); }

        /// <summary>이 달(월 단위)로 맞춤</summary>
        public void ShowMonth(DateTime m) { Month = new DateTime(m.Year, m.Month, 1); Period = Periods.Monthly; SetRange(Month, Month.AddMonths(1).AddDays(-1)); }
        public void CopyPeriodFrom(PeriodPageBase other)
        {
            if (other.IsMonthMode) { Month = other.Month; Period = Periods.Monthly; SetRange(Month, Month.AddMonths(1).AddDays(-1)); }
            else { Period = Periods.Custom; SetRange(other.From, other.To); }
        }
    }
}
