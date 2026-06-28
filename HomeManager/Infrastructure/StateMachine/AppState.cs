// ── AppState.cs ──────────────────────────────────────
namespace HomeManager.Infrastructure.StateMachine
{
    public enum AppState
    {
        Initializing,
        Idle,
        Transaction,
        Memo,
        Diary,
        Shopping,
        Saving,
        Error
    }

    public class StateChangedEventArgs : EventArgs
    {
        public AppState PreviousState { get; }
        public AppState CurrentState  { get; }
        public DateTime Timestamp     { get; }

        public StateChangedEventArgs(AppState prev, AppState curr)
        {
            PreviousState = prev;
            CurrentState  = curr;
            Timestamp     = DateTime.Now;
        }
    }
}
