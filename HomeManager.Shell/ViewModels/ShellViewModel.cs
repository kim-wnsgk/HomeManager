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
        public Style ScheduleNavStyle    => NavStyle("Schedule");
        public Style AppSettingsNavStyle => NavStyle("AppSettings");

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
            };
            UpdateSyncText();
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
        }

        [RelayCommand] private void NavigateTransaction() => Navigate("Transaction", AppState.Transaction);
        [RelayCommand] private void NavigateCar()         => Navigate("Car",         AppState.Transaction);
        [RelayCommand] private void NavigateMemo()        => Navigate("Memo",        AppState.Memo);
        [RelayCommand] private void NavigateDiary()       => Navigate("Diary",       AppState.Diary);
        [RelayCommand] private void NavigateShopping()    => Navigate("Shopping",    AppState.Shopping);
        [RelayCommand] private void NavigateSchedule()    => Navigate("Schedule",    AppState.Schedule);
        [RelayCommand] private void NavigateAppSettings() => Navigate("AppSettings", AppState.Transaction);

        [RelayCommand]
        private void ClearAllAlarms() { AlarmMgr.ClearAll(); RefreshAlarm(); }

        private void Navigate(string menu, AppState state)
        {
            StateMachine.TryTransition(state);
            ActiveMenu   = menu;

            if (CurrentView is MemoViewModel m && menu != "Memo") m.FlushPending();
            CurrentView = menu switch
            {
                "Transaction" => Ledger.ShowLedger(),
                "Car"         => Ledger.ShowCar(),
                "AppSettings" => Ledger.ShowAppSettings(),
                "Memo"        => Shown(_memo ??= new MemoViewModel(Logger)),
                "Diary"       => Shown(_diary ??= new DiaryViewModel(Logger)),
                "Shopping"    => Shown(_shopping ??= new ShoppingViewModel(Logger)),
                "Schedule"    => Shown(_schedule ??= new ScheduleViewModel(Logger)),
                _             => CurrentView
            };

            // 네비 버튼 스타일 갱신
            OnPropertyChanged(nameof(TransactionNavStyle));
            OnPropertyChanged(nameof(CarNavStyle));
            StatusText = menu switch { "Car" => "차계부", "Transaction" => "가계부", "AppSettings" => "설정", _ => StatusText };
            OnPropertyChanged(nameof(MemoNavStyle));
            OnPropertyChanged(nameof(DiaryNavStyle));
            OnPropertyChanged(nameof(ShoppingNavStyle));
            OnPropertyChanged(nameof(ScheduleNavStyle));
            OnPropertyChanged(nameof(AppSettingsNavStyle));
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
