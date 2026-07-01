// ── StateMachine ─────────────────────────────────────────────────────
using System.IO;

namespace HomeManager.Core.Infrastructure.StateMachine
{
    public enum AppState
    {
        Initializing, Idle,
        Transaction, Memo, Diary, Shopping, Schedule,
        Saving, Error
    }

    public class StateChangedEventArgs : EventArgs
    {
        public AppState PreviousState { get; }
        public AppState CurrentState  { get; }
        public DateTime Timestamp     { get; } = DateTime.Now;
        public StateChangedEventArgs(AppState prev, AppState curr)
        { PreviousState = prev; CurrentState = curr; }
    }

    public class AppStateMachine
    {
        private AppState _state = AppState.Initializing;
        private readonly object _lock = new();
        public AppState CurrentState => _state;
        public event EventHandler<StateChangedEventArgs>? StateChanged;

        private readonly Dictionary<AppState, List<AppState>> _allowed = new()
        {
            [AppState.Initializing] = new() { AppState.Idle, AppState.Error },
            [AppState.Idle]         = new() { AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Schedule },
            [AppState.Transaction]  = new() { AppState.Idle, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Schedule, AppState.Saving, AppState.Error },
            [AppState.Memo]         = new() { AppState.Idle, AppState.Transaction, AppState.Diary, AppState.Shopping, AppState.Schedule, AppState.Saving, AppState.Error },
            [AppState.Diary]        = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Shopping, AppState.Schedule, AppState.Saving, AppState.Error },
            [AppState.Shopping]     = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Schedule, AppState.Saving, AppState.Error },
            [AppState.Schedule]     = new() { AppState.Idle, AppState.Transaction, AppState.Memo, AppState.Diary, AppState.Shopping, AppState.Saving, AppState.Error },
            [AppState.Saving]       = new() { AppState.Idle, AppState.Error },
            [AppState.Error]        = new() { AppState.Idle },
        };

        public bool TryTransition(AppState next)
        {
            lock (_lock)
            {
                if (!_allowed.TryGetValue(_state, out var list) || !list.Contains(next)) return false;
                var prev = _state; _state = next;
                StateChanged?.Invoke(this, new StateChangedEventArgs(prev, next));
                return true;
            }
        }
    }
}

// ── AlarmManager ─────────────────────────────────────────────────────
namespace HomeManager.Core.Infrastructure.Alarm
{
    public enum AlarmLevel { Info, Warning, Error }

    public class AlarmItem
    {
        public int        Id         { get; set; }
        public AlarmLevel Level      { get; set; }
        public string     Message    { get; set; } = "";
        public DateTime   OccurredAt { get; set; }
        public bool       IsActive   { get; set; }
    }

    public class AlarmManager
    {
        private readonly List<AlarmItem> _active = new();
        private readonly object _lock = new();
        private int _counter = 1;
        public event EventHandler<AlarmItem>? AlarmOccurred;
        public event EventHandler<AlarmItem>? AlarmCleared;
        public IReadOnlyList<AlarmItem> ActiveAlarms => _active.AsReadOnly();

        public AlarmItem Set(AlarmLevel level, string message)
        {
            lock (_lock)
            {
                var item = new AlarmItem { Id = _counter++, Level = level, Message = message, OccurredAt = DateTime.Now, IsActive = true };
                _active.Add(item); AlarmOccurred?.Invoke(this, item); return item;
            }
        }

        public void ClearAll()
        {
            lock (_lock)
            {
                foreach (var a in _active) { a.IsActive = false; AlarmCleared?.Invoke(this, a); }
                _active.Clear();
            }
        }
    }
}

// ── AppLogger ─────────────────────────────────────────────────────────
namespace HomeManager.Core.Infrastructure.Logging
{
    public class AppLogger
    {
        private readonly string _dir;
        private readonly object _lock = new();
        public AppLogger(string dir = "Logs") { _dir = dir; Directory.CreateDirectory(_dir); }
        public void Info(string msg)    => Write("INFO ", msg);
        public void Warning(string msg) => Write("WARN ", msg);
        public void Error(string msg)   => Write("ERROR", msg);
        private void Write(string level, string msg)
        {
            lock (_lock)
                File.AppendAllText(Path.Combine(_dir, $"{DateTime.Now:yyyy-MM-dd}.log"),
                    $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {msg}{Environment.NewLine}");
        }
    }
}
