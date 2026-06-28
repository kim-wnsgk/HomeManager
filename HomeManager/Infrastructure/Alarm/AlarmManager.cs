namespace HomeManager.Infrastructure.Alarm
{
    public enum AlarmLevel { Info, Warning, Error }

    public class AlarmItem
    {
        public int       Id        { get; set; }
        public AlarmLevel Level    { get; set; }
        public string    Message   { get; set; } = "";
        public DateTime  OccurredAt { get; set; }
        public bool      IsActive  { get; set; }
    }

    public class AlarmManager
    {
        private readonly List<AlarmItem> _active  = new();
        private readonly List<AlarmItem> _history = new();
        private readonly object _lock = new();
        private int _counter = 1;

        public event EventHandler<AlarmItem>? AlarmOccurred;
        public event EventHandler<AlarmItem>? AlarmCleared;

        public IReadOnlyList<AlarmItem> ActiveAlarms  => _active.AsReadOnly();
        public bool HasActiveAlarms => _active.Count > 0;

        public AlarmItem Set(AlarmLevel level, string message)
        {
            lock (_lock)
            {
                var item = new AlarmItem
                {
                    Id = _counter++, Level = level,
                    Message = message, OccurredAt = DateTime.Now, IsActive = true
                };
                _active.Add(item);
                _history.Add(item);
                AlarmOccurred?.Invoke(this, item);
                return item;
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
