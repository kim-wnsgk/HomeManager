using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Alarm;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Infrastructure.StateMachine;
using HomeManager.Diary.ViewModels;
using HomeManager.Memo.ViewModels;
using HomeManager.Schedule.ViewModels;
using HomeManager.Shopping.ViewModels;
using HomeManager.Transaction.ViewModels;
using System.Windows;

namespace HomeManager.Shell.ViewModels
{
    public partial class ShellViewModel : ObservableObject
    {
        public readonly AppStateMachine StateMachine = new();
        public readonly AlarmManager    AlarmMgr     = new();
        public readonly AppLogger       Logger       = new();

        [ObservableProperty] private object?  _currentView;
        private LedgerViewModel? _ledger;
        private MemoViewModel? _memo;
        private DiaryViewModel? _diary;
        private ShoppingViewModel? _shopping;
        private ScheduleViewModel? _schedule;
        private static T Shown<T>(T vm) where T : HomeManager.Core.Helpers.ModuleViewModelBase { vm.OnShown(); return vm; }
        private LedgerViewModel Ledger => _ledger ??= new LedgerViewModel(AlarmMgr, Logger);
        [ObservableProperty] private string   _statusText          = "준비";
        [ObservableProperty] private int      _activeAlarmCount;
        [ObservableProperty] private string   _latestAlarmMessage  = "";

        // 사이드바 활성 탭
        [ObservableProperty] private string _activeMenu = "Transaction";

        public Style TransactionNavStyle => NavStyle("Transaction");
        public Style CarNavStyle => Application.Current.Resources[ActiveMenu == "Car" ? "NavSubButtonActive" : "NavSubButton"] as Style ?? new Style();
        public Style MemoNavStyle        => NavStyle("Memo");
        public Style DiaryNavStyle       => NavStyle("Diary");
        public Style ShoppingNavStyle    => NavStyle("Shopping");
        // ── 메모·쇼핑: 왼쪽 메뉴 하나 + 위쪽 탭 두 개 (폰·맥과 같음) ──
        public Style MemoShopNavStyle => Application.Current.Resources[IsMemoShop ? "NavButtonActive" : "NavButton"] as Style ?? new Style();
        public bool IsMemoShop => ActiveMenu is "Memo" or "Shopping";
        private string _lastMemoShop = "Memo";
        /// <summary>위쪽 탭 (Memo / Shopping). 바꾸면 그 화면으로</summary>
        public string MemoShopTab
        {
            get => ActiveMenu;
            set { if (value is "Memo" or "Shopping" && value != ActiveMenu) Navigate(value, value == "Memo" ? AppState.Memo : AppState.Shopping); }
        }
        [RelayCommand] private void NavigateMemoShop() => Navigate(_lastMemoShop, _lastMemoShop == "Memo" ? AppState.Memo : AppState.Shopping);
        public Style ScheduleNavStyle    => NavStyle("Schedule");
        public Style AppSettingsNavStyle => NavStyle("AppSettings");
        public Style ChangeLogNavStyle   => NavStyle("ChangeLog");
        // 변경 기록·설정은 왼쪽 아래 작은 버튼 (지금 화면이면 파랑)
        public string IsChangeLog => ActiveMenu == "ChangeLog" ? "#3D63DD" : "#14FFFFFF";
        public string IsAppSettings => ActiveMenu == "AppSettings" ? "#3D63DD" : "#14FFFFFF";
        public Style OurHomeNavStyle     => NavStyle("OurHome");
        // ── 우리 둘: 부탁 · 사고 싶은 것과 상의 · 추억 ──
        public Style TogetherNavStyle    => NavStyle("Together");
        public Style TravelNavStyle      => NavStyle("Travel");
        public Style NotesNavStyle       => NavStyle("Notes");
        private TogetherViewModel? _together;
        /// <summary>내가 할 일 (받은 부탁 + 상의 요청 + 확인할 큰 지출) — 왼쪽 메뉴 숫자</summary>
        [ObservableProperty] private int _togetherPending;
        [ObservableProperty] private string _togetherTip = "서로에게 부탁 · 사고 싶은 것 상의 · 데이트·추억";
        private void UpdateTogether()
        {
            TogetherPending = TogetherViewModel.Pending();
            var t = TogetherViewModel.PendingText();
            TogetherTip = t == "" ? "서로에게 부탁 · 사고 싶은 것 상의 · 데이트·추억" : t;
        }
        [RelayCommand] private void NavigateTogether() => Navigate("Together", AppState.Idle);
        [RelayCommand] private void NavigateTravel() => Navigate("Travel", AppState.Idle);
        [RelayCommand] private void NavigateNotes() => Navigate("Notes", AppState.Idle);
        private NotesViewModel? _notes;
        private OurHomeViewModel? _ourHome;
        public Style WeddingNavStyle     => NavStyle("Wedding:결혼");
        public Style DowryNavStyle       => NavStyle("Wedding:혼수");
        public Style HoneymoonNavStyle   => NavStyle("Wedding:신행");

        // ── 결혼 준비 (결혼가계부·혼수준비부·신행부) ──
        private readonly Dictionary<string, WeddingViewModel> _wedding = new();
        [RelayCommand] private void NavigateWedding(string book) => Navigate("Wedding:" + book, AppState.Idle);
        // 왼쪽 메뉴는 '결혼 준비' 하나, 화면 위쪽에서 탭 세 개 (메뉴가 너무 길어서 합침)
        public bool IsWedding => ActiveMenu.StartsWith("Wedding:");
        public Style WeddingGroupNavStyle => Application.Current.Resources[IsWedding ? "NavButtonActive" : "NavButton"] as Style ?? new Style();
        private string _lastWedding = "결혼";
        /// <summary>위쪽 탭 (결혼 / 혼수 / 신행). 바꾸면 그 장부로</summary>
        public string WeddingTab
        {
            get => IsWedding ? ActiveMenu[8..] : _lastWedding;
            set { if (value is "결혼" or "혼수" or "신행" && "Wedding:" + value != ActiveMenu) NavigateWedding(value); }
        }
        [RelayCommand] private void NavigateWeddingGroup() => NavigateWedding(_lastWedding);

        // ── 변경 기록 ──
        private ChangeLogViewModel? _changeLog;
        /// <summary>다른 기기에서 받아 아직 안 본 변경 기록 수 (왼쪽 메뉴 빨간 숫자)</summary>
        [ObservableProperty] private int _unseenChanges;

        private void UpdateUnseen()
        {
            try { UnseenChanges = HomeManager.Core.Sync.ChangeLog.UnseenIds().Count; } catch { }
        }

        private Style NavStyle(string menu) =>
            Application.Current.Resources[ActiveMenu == menu ? "NavButtonActive" : "NavButton"] as Style
            ?? new Style();

        // ── 동기화 ──
        [ObservableProperty] private string _syncText = "";
        [ObservableProperty] private bool _syncBusy;
        [ObservableProperty] private bool _syncConfigured;

        private void UpdateSyncText()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            SyncConfigured = s.IsConfigured;
            SyncText = !s.IsConfigured ? "설정 필요" : s.LastSync is { } t ? $"마지막 {Ago(t)}" : "아직 안 함";
        }
        private static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            return d.TotalMinutes < 1 ? "방금" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes}분 전" : d.TotalDays < 1 ? $"{(int)d.TotalHours}시간 전" : t.ToString("M/d HH:mm");
        }

        [RelayCommand]
        private async Task Sync()
        {
            if (!HomeManager.Core.Sync.SyncSettings.Load().IsConfigured)
            {
                NavigateTransaction();
                Ledger.Tab = "Settings"; Ledger.Settings.Section = "동기화";
                return;
            }
            await HomeManager.Core.Sync.SyncCenter.RunAsync();
        }

        /// <summary>앱 시작 때 자동 동기화 + 업데이트 확인</summary>
        public async Task AutoSyncOnStartAsync()
        {
            var s = HomeManager.Core.Sync.SyncSettings.Load();
            if (s.IsConfigured && s.AutoOnStart) await HomeManager.Core.Sync.SyncCenter.RunAsync();
            // 우리집 게임: 이 PC가 서버면 미리 켜 둠 (다른 PC가 바로 들어올 수 있게)
            _ = OurHomeViewModel.AutoStartAsync();
            await CheckUpdateAsync();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(3) };
            t.Tick += async (_, _) => await CheckUpdateAsync();
            t.Start();
        }

        // ── 자동 업데이트 ──
        [ObservableProperty] private bool _updateReady;
        [ObservableProperty] private string _updateText = "";

        public async Task CheckUpdateAsync()
        {
            if (UpdateReady || !HomeManager.Core.Update.AppUpdater.IsPublishedBuild) return;
            var info = await HomeManager.Core.Update.AppUpdater.CheckAsync();
            if (info == null || !await HomeManager.Core.Update.AppUpdater.DownloadAsync(info)) return;
            UpdateText = $"새 버전 {info.VersionText} 준비됨";
            UpdateReady = true;
        }

        [RelayCommand]
        private void RestartForUpdate()
        {
            HomeManager.Core.Update.AppUpdater.RestartRequested = true;
            Application.Current.MainWindow?.Close();   // 닫을 때 동기화 → 새 버전으로 다시 켜짐
        }

        public ShellViewModel()
        {
            HomeManager.Core.Sync.SyncCenter.BeforeSync += () =>
            {
                _memo?.FlushPending();
                _diary?.Husband.Flush(); _diary?.Wife.Flush();
            };
            HomeManager.Core.Sync.SyncCenter.Started += () => { SyncBusy = true; SyncText = "동기화 중..."; };
            HomeManager.Core.Sync.SyncCenter.Completed += r =>
            {
                SyncBusy = false;
                // 받아온 내용을 화면에 반영
                HomeManager.Transaction.Services.LedgerStore.Instance.ReloadIfChanged();
                if (CurrentView is HomeManager.Core.Helpers.ModuleViewModelBase m) m.OnShown();
                UpdateSyncText();
                if (!r.Ok) AlarmMgr.Set(AlarmLevel.Warning, $"동기화: {r.Message}");
                else StatusText = $"동기화 · {r.Message}";
                // 두 기기가 같은 칸을 따로 고친 게 있으면 꼭 알림 (빠진 값은 변경 기록에 남아 있음)
                if (r.Ok && r.Conflicts > 0)
                    AlarmMgr.Set(AlarmLevel.Warning, $"두 기기에서 같은 칸을 고친 {r.Conflicts}건 — 빠진 값은 왼쪽 메뉴 '변경 기록'에서 확인하세요");
                UpdateUnseen();
                var before = TogetherPending;
                UpdateTogether();
                if (TogetherPending > before) AlarmMgr.Set(AlarmLevel.Info, $"우리 둘: {TogetherViewModel.PendingText()} — 왼쪽 메뉴 '우리 둘'");
            };
            UpdateSyncText();
            // 우리 둘: 왼쪽 메뉴 숫자 (내가 할 일) — 저장·가계부 변경·1분마다
            TogetherViewModel.Changed += () => Application.Current?.Dispatcher.BeginInvoke(UpdateTogether);
            HomeManager.Transaction.Services.LedgerStore.Instance.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(UpdateTogether);
            var togetherClock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            togetherClock.Tick += (_, _) => UpdateTogether();
            togetherClock.Start();
            UpdateTogether();
            HomeManager.Core.Sync.ChangeLog.Changed += () => Application.Current?.Dispatcher.BeginInvoke(UpdateUnseen);
            UpdateUnseen();
            var syncClock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            syncClock.Tick += (_, _) => { if (!SyncBusy) UpdateSyncText(); };
            syncClock.Start();

            StateMachine.StateChanged += OnStateChanged;
            AlarmMgr.AlarmOccurred   += (_, _) => RefreshAlarm();
            AlarmMgr.AlarmCleared    += (_, _) => RefreshAlarm();

            EventAggregator.Instance.Subscribe<BudgetExceededEvent>(e =>
                AlarmMgr.Set(AlarmLevel.Warning, $"예산 초과! 예산 {e.Budget:N0}원 / 실제 {e.Actual:N0}원"));

            StateMachine.TryTransition(AppState.Idle);
            NavigateTransaction();

            // 다가오는 일정 알림
            try { foreach (var a in ScheduleViewModel.Alerts().Take(5)) AlarmMgr.Set(AlarmLevel.Info, $"일정: {a}"); }
            catch (Exception ex) { Logger.Error($"일정 알림 실패: {ex.Message}"); }
            // PC 켜 둔 동안: 일정 '10분 전' 같은 시간 알림 · 출근 알림 (30초마다 확인)
            var noticeFrom = DateTime.Now;
            var noticeClock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            noticeClock.Tick += (_, _) =>
            {
                var now = DateTime.Now;
                try
                {
                    foreach (var n in ScheduleViewModel.Notices(noticeFrom, now))
                    {
                        AlarmMgr.Set(AlarmLevel.Info, $"{n.Title} — {n.Body}");
                        System.Media.SystemSounds.Asterisk.Play();
                    }
                }
                catch (Exception ex) { Logger.Error($"일정 시간 알림 실패: {ex.Message}"); }
                noticeFrom = now;
            };
            noticeClock.Start();
            // 받은 부탁·상의 요청·확인할 큰 지출
            if (TogetherViewModel.PendingText() is { Length: > 0 } tp) AlarmMgr.Set(AlarmLevel.Info, $"우리 둘: {tp}");
        }

        [RelayCommand] private void NavigateTransaction() => Navigate("Transaction", AppState.Transaction);
        [RelayCommand] private void NavigateCar()         => Navigate("Car",         AppState.Transaction);
        [RelayCommand] private void NavigateMemo()        => Navigate("Memo",        AppState.Memo);
        [RelayCommand] private void NavigateDiary()       => Navigate("Diary",       AppState.Diary);
        [RelayCommand] private void NavigateShopping()    => Navigate("Shopping",    AppState.Shopping);
        [RelayCommand] private void NavigateSchedule()    => Navigate("Schedule",    AppState.Schedule);
        [RelayCommand] private void NavigateAppSettings() => Navigate("AppSettings", AppState.Transaction);
        [RelayCommand] private void NavigateChangeLog()   => Navigate("ChangeLog",   AppState.Idle);
        /// <summary>우리집 게임은 이제 '우리 둘' 안의 탭 (알림·다른 곳에서 부르면 그 탭을 열어 줌)</summary>
        [RelayCommand] private void NavigateOurHome() => Navigate("OurHome", AppState.Idle);   // 게임은 왼쪽 메뉴에 따로 (우리 둘 탭에서 뺌)

        [RelayCommand]
        private void ClearAllAlarms() { AlarmMgr.ClearAll(); RefreshAlarm(); }

        private void Navigate(string menu, AppState state)
        {
            StateMachine.TryTransition(state);
            ActiveMenu   = menu;

            if (CurrentView is MemoViewModel m && menu != "Memo") m.FlushPending();
            if (CurrentView is NotesViewModel nv && menu != "Notes") nv.FlushEditor?.Invoke();
            CurrentView = menu switch
            {
                "Transaction" => Ledger.ShowLedger(),
                "Car"         => Ledger.ShowCar(),
                "AppSettings" => Ledger.ShowAppSettings(),
                "Memo"        => Shown(_memo ??= new MemoViewModel(Logger)),
                "Diary"       => Shown(_diary ??= new DiaryViewModel(Logger)),
                "Shopping"    => Shown(_shopping ??= new ShoppingViewModel(Logger)),
                "Schedule"    => Shown(_schedule ??= new ScheduleViewModel(Logger)),
                "ChangeLog"   => ShowChangeLog(),
                "OurHome"     => ShowOurHome(),
                "Together"    => Shown(_together ??= CreateTogether()),
                "Travel"      => Shown(_travel ??= new TravelViewModel()),
                "Notes"       => Shown(_notes ??= new NotesViewModel()),
                _ when menu.StartsWith("Wedding:") => Shown(_wedding.TryGetValue(menu[8..], out var w) ? w : _wedding[menu[8..]] = new WeddingViewModel(menu[8..])),
                _             => CurrentView
            };

            // 네비 버튼 스타일 갱신
            OnPropertyChanged(nameof(TransactionNavStyle));
            OnPropertyChanged(nameof(CarNavStyle));
            StatusText = menu switch { "Car" => "차계부", "Transaction" => "가계부", "AppSettings" => "설정", "ChangeLog" => "변경 기록", "OurHome" => "우리집 게임", _ => StatusText };
            OnPropertyChanged(nameof(OurHomeNavStyle));
            OnPropertyChanged(nameof(TogetherNavStyle));
            if (menu == "Together") StatusText = "우리 둘";
            if (menu == "Travel") StatusText = "우리 여행";
            OnPropertyChanged(nameof(TravelNavStyle));
            if (menu == "Notes") StatusText = "노트";
            OnPropertyChanged(nameof(NotesNavStyle));
            OnPropertyChanged(nameof(ChangeLogNavStyle));
            OnPropertyChanged(nameof(WeddingNavStyle)); OnPropertyChanged(nameof(DowryNavStyle)); OnPropertyChanged(nameof(HoneymoonNavStyle));
            if (menu.StartsWith("Wedding:")) { StatusText = HomeManager.Wedding.WeddingBooks.Title(menu[8..]); _lastWedding = menu[8..]; }
            OnPropertyChanged(nameof(IsWedding)); OnPropertyChanged(nameof(WeddingGroupNavStyle)); OnPropertyChanged(nameof(WeddingTab));
            OnPropertyChanged(nameof(IsChangeLog)); OnPropertyChanged(nameof(IsAppSettings));
            OnPropertyChanged(nameof(MemoNavStyle));
            OnPropertyChanged(nameof(DiaryNavStyle));
            OnPropertyChanged(nameof(ShoppingNavStyle));
            if (menu is "Memo" or "Shopping") _lastMemoShop = menu;
            OnPropertyChanged(nameof(MemoShopNavStyle)); OnPropertyChanged(nameof(IsMemoShop)); OnPropertyChanged(nameof(MemoShopTab));
            OnPropertyChanged(nameof(ScheduleNavStyle));
            OnPropertyChanged(nameof(AppSettingsNavStyle));
        }

        private TravelViewModel? _travel;

        private TogetherViewModel CreateTogether()
        {
            TogetherViewModel.GameFactory = null;   // 게임은 우리 둘 탭이 아니라 왼쪽 메뉴에서 엶
            return new TogetherViewModel();
        }

        private OurHomeViewModel ShowOurHome()
        {
            _ourHome ??= new OurHomeViewModel();
            _ourHome.OnShown();
            return _ourHome;
        }

        private ChangeLogViewModel ShowChangeLog()
        {
            _changeLog ??= new ChangeLogViewModel();
            _changeLog.Refresh();
            return _changeLog;
        }

        private void OnStateChanged(object? sender, StateChangedEventArgs e)
        {
            StatusText = e.CurrentState switch
            {
                AppState.Transaction => "가계부",
                AppState.Memo        => "메모",
                AppState.Diary       => "일기",
                AppState.Shopping    => "쇼핑 리스트",
                AppState.Schedule    => "일정",
                AppState.Saving      => "저장 중...",
                AppState.Error       => "⚠ 오류",
                _                   => "준비"
            };
            Logger.Info($"상태 전이: {e.PreviousState} → {e.CurrentState}");
        }

        private void RefreshAlarm()
        {
            ActiveAlarmCount   = AlarmMgr.ActiveAlarms.Count;
            LatestAlarmMessage = AlarmMgr.ActiveAlarms.LastOrDefault()?.Message ?? "";
        }
    }
}
