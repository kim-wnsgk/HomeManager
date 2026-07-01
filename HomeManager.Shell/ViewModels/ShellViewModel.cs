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
        [ObservableProperty] private string   _statusText          = "준비";
        [ObservableProperty] private int      _activeAlarmCount;
        [ObservableProperty] private string   _latestAlarmMessage  = "";

        // 사이드바 활성 탭
        [ObservableProperty] private string _activeMenu = "Transaction";

        public Style TransactionNavStyle => NavStyle("Transaction");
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
        }

        [RelayCommand] private void NavigateTransaction() => Navigate("Transaction", AppState.Transaction);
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

            CurrentView = menu switch
            {
                "Transaction" => new TransactionViewModel(AlarmMgr, Logger),
                "Memo"        => new MemoViewModel(Logger),
                "Diary"       => new DiaryViewModel(Logger),
                "Shopping"    => new ShoppingViewModel(Logger),
                "Schedule"    => new ScheduleViewModel(Logger),
                _             => CurrentView
            };

            // 네비 버튼 스타일 갱신
            OnPropertyChanged(nameof(TransactionNavStyle));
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
