using HomeManager.Helpers;
using HomeManager.Infrastructure.Alarm;
using HomeManager.Infrastructure.Logging;
using HomeManager.Infrastructure.StateMachine;
using System.Windows;

namespace HomeManager.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        // ── 인프라 ────────────────────────────────────────────────────
        public  readonly AppStateMachine StateMachine = new();
        public  readonly AlarmManager    AlarmMgr     = new();
        public  readonly AppLogger       Logger       = new();

        // ── 현재 화면 ─────────────────────────────────────────────────
        private object? _currentView;
        public object? CurrentView { get => _currentView; set => Set(ref _currentView, value); }

        // ── 상태 텍스트 ───────────────────────────────────────────────
        private string _statusText = "준비";
        public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

        // ── 알람 ──────────────────────────────────────────────────────
        private int _activeAlarmCount;
        public int ActiveAlarmCount { get => _activeAlarmCount; set => Set(ref _activeAlarmCount, value); }

        private string _latestAlarmMessage = "";
        public string LatestAlarmMessage { get => _latestAlarmMessage; set => Set(ref _latestAlarmMessage, value); }

        // ── 네비게이션 스타일 바인딩 ──────────────────────────────────
        private AppState _activeNav = AppState.Idle;

        public Style TransactionNavStyle => NavStyle(AppState.Transaction);
        public Style MemoNavStyle        => NavStyle(AppState.Memo);
        public Style DiaryNavStyle       => NavStyle(AppState.Diary);
        public Style ShoppingNavStyle    => NavStyle(AppState.Shopping);

        private Style NavStyle(AppState s) =>
            Application.Current.Resources[_activeNav == s ? "NavButtonActive" : "NavButton"] as Style
            ?? new Style();

        // ── 커맨드 ────────────────────────────────────────────────────
        public RelayCommand NavigateTransactionCommand { get; }
        public RelayCommand NavigateMemoCommand        { get; }
        public RelayCommand NavigateDiaryCommand       { get; }
        public RelayCommand NavigateShoppingCommand    { get; }
        public RelayCommand ClearAllAlarmsCommand      { get; }

        public MainViewModel()
        {
            StateMachine.StateChanged    += OnStateChanged;
            AlarmMgr.AlarmOccurred       += (_, a) => RefreshAlarm();
            AlarmMgr.AlarmCleared        += (_, _) => RefreshAlarm();

            EventAggregator.Instance.Subscribe<BudgetExceededEvent>(e =>
                AlarmMgr.Set(AlarmLevel.Warning,
                    $"예산 초과! 예산 {e.Budget:N0}원 / 실제 {e.Actual:N0}원"));

            NavigateTransactionCommand = new RelayCommand(() => Navigate(AppState.Transaction));
            NavigateMemoCommand        = new RelayCommand(() => Navigate(AppState.Memo));
            NavigateDiaryCommand       = new RelayCommand(() => Navigate(AppState.Diary));
            NavigateShoppingCommand    = new RelayCommand(() => Navigate(AppState.Shopping));
            ClearAllAlarmsCommand      = new RelayCommand(() => { AlarmMgr.ClearAll(); RefreshAlarm(); });

            StateMachine.TryTransition(AppState.Idle);
            Navigate(AppState.Transaction);   // 기본 화면
            Logger.Info("HomeManager 시작");
        }

        private void Navigate(AppState target)
        {
            StateMachine.TryTransition(target);
            _activeNav = target;

            CurrentView = target switch
            {
                AppState.Transaction => new TransactionViewModel(this),
                AppState.Memo        => new MemoViewModel(this),
                AppState.Diary       => new DiaryViewModel(this),
                AppState.Shopping    => new ShoppingViewModel(this),
                _                    => CurrentView
            };

            // 네비 버튼 스타일 갱신
            OnPropertyChanged(nameof(TransactionNavStyle));
            OnPropertyChanged(nameof(MemoNavStyle));
            OnPropertyChanged(nameof(DiaryNavStyle));
            OnPropertyChanged(nameof(ShoppingNavStyle));
        }

        private void OnStateChanged(object? sender, StateChangedEventArgs e)
        {
            StatusText = e.CurrentState switch
            {
                AppState.Transaction => "가계부",
                AppState.Memo        => "메모",
                AppState.Diary       => "일기",
                AppState.Shopping    => "쇼핑 리스트",
                AppState.Saving      => "저장 중...",
                AppState.Error       => "⚠ 오류",
                _                   => "준비"
            };
            Logger.Info($"상태 전이: {e.PreviousState} → {e.CurrentState}");
        }

        private void RefreshAlarm()
        {
            ActiveAlarmCount    = AlarmMgr.ActiveAlarms.Count;
            LatestAlarmMessage  = AlarmMgr.ActiveAlarms.LastOrDefault()?.Message ?? "";
        }
    }
}
