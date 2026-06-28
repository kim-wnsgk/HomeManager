using System.Windows.Input;

namespace HomeManager.Helpers
{
    // ── RelayCommand ──────────────────────────────────────────────────
    public class RelayCommand : ICommand
    {
        private readonly Action<object?> _exec;
        private readonly Func<object?, bool>? _canExec;

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
            : this(_ => execute(), canExecute == null ? null : _ => canExecute()) { }

        public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        {
            _exec    = execute;
            _canExec = canExecute;
        }

        public event EventHandler? CanExecuteChanged
        {
            add    => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? p) => _canExec?.Invoke(p) ?? true;
        public void Execute(object? p)    => _exec(p);
    }

    // ── EventAggregator ───────────────────────────────────────────────
    public class EventAggregator
    {
        public static readonly EventAggregator Instance = new();
        private readonly Dictionary<Type, List<object>> _subs = new();
        private readonly object _lock = new();

        public void Subscribe<T>(Action<T> h)
        {
            lock (_lock)
            {
                if (!_subs.ContainsKey(typeof(T))) _subs[typeof(T)] = new();
                _subs[typeof(T)].Add(h);
            }
        }

        public void Publish<T>(T e)
        {
            lock (_lock)
            {
                if (_subs.TryGetValue(typeof(T), out var list))
                    foreach (var h in list.ToList()) ((Action<T>)h)(e);
            }
        }
    }

    // ── 이벤트 메시지 ───────────────────────────────────────────────────
    public record BudgetExceededEvent(decimal Budget, decimal Actual);
}
