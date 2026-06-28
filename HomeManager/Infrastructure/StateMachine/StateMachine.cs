namespace HomeManager.Infrastructure.StateMachine
{
    public class AppStateMachine
    {
        private AppState _currentState = AppState.Initializing;
        private readonly object _lock = new();

        public AppState CurrentState => _currentState;
        public event EventHandler<StateChangedEventArgs>? StateChanged;

        private readonly Dictionary<AppState, List<AppState>> _allowed = new()
        {
            [AppState.Initializing] = new() { AppState.Idle, AppState.Error },
            [AppState.Idle]         = new() { AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping },
            [AppState.Transaction]  = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Saving, AppState.Error },
            [AppState.Memo]         = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Saving, AppState.Error },
            [AppState.Diary]        = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Saving, AppState.Error },
            [AppState.Shopping]     = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Saving, AppState.Error },
            [AppState.Saving]       = new() { AppState.Idle, AppState.Error },
            [AppState.Error]        = new() { AppState.Idle },
        };

        public bool TryTransition(AppState next)
        {
            lock (_lock)
            {
                if (!_allowed.TryGetValue(_currentState, out var list) || !list.Contains(next))
                    return false;

                var prev = _currentState;
                _currentState = next;
                StateChanged?.Invoke(this, new StateChangedEventArgs(prev, next));
                return true;
            }
        }
    }
}
