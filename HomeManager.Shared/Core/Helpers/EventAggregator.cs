namespace HomeManager.Core.Helpers
{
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

        public void Unsubscribe<T>(Action<T> h)
        {
            lock (_lock) { if (_subs.TryGetValue(typeof(T), out var l)) l.Remove(h); }
        }

        public void Publish<T>(T e)
        {
            lock (_lock)
            {
                if (_subs.TryGetValue(typeof(T), out var l))
                    foreach (var h in l.ToList()) ((Action<T>)h)(e);
            }
        }
    }

    // 앱 전역 이벤트 메시지 정의
    public record BudgetExceededEvent(decimal Budget, decimal Actual);
    public record NavigationRequestEvent(string TargetModule);
    public record AlarmRaisedEvent(string Message, string Level);
}
