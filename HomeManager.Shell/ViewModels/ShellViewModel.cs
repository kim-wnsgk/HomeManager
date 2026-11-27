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

        private Style NavStyle(string menu) =>
            Application.Current.Resources[ActiveMenu == menu ? "NavButtonActive" : "NavButton"] as Style
            ?? new Style();

        public ShellViewModel()
        {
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
                "Memo"        => Shown(_memo ??= new MemoViewModel(Logger)),
                "Diary"       => Shown(_diary ??= new DiaryViewModel(Logger)),
                "Shopping"    => Shown(_shopping ??= new ShoppingViewModel(Logger)),
                "Schedule"    => Shown(_schedule ??= new ScheduleViewModel(Logger)),
                _             => CurrentView
            };

            // 네비 버튼 스타일 갱신
            OnPropertyChanged(nameof(TransactionNavStyle));
            OnPropertyChanged(nameof(CarNavStyle));
            StatusText = menu switch { "Car" => "차계부", "Transaction" => "가계부", _ => StatusText };
            OnPropertyChanged(nameof(MemoNavStyle));
            OnPropertyChanged(nameof(DiaryNavStyle));
            OnPropertyChanged(nameof(ShoppingNavStyle));
            OnPropertyChanged(nameof(ScheduleNavStyle));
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
