namespace HomeManager.Core.Sync
{
    /// <summary>앱 어디서든 동기화를 시작하고 결과를 알리는 곳 (사이드바 버튼, 설정 화면, 시작/종료 자동 동기화)</summary>
    public static class SyncCenter
    {
        /// <summary>동기화 직전: 입력 중인 내용 저장 등</summary>
        public static event Action? BeforeSync;
        public static event Action? Started;
        public static event Action<SyncResult>? Completed;

        private static Task<SyncResult>? _current;

        /// <summary>지금 동기화가 진행 중인지</summary>
        public static bool IsRunning => _current is { IsCompleted: false } || GitHubSync.IsRunning;

        /// <summary>
        /// 동기화 시작. 이미 진행 중이면 새로 시작하지 않고 진행 중인 것을 기다림
        /// (예전엔 "이미 동기화 중" 결과가 바로 돌아와서, 끌 때 창 닫기가 꼬였음)
        /// </summary>
        public static Task<SyncResult> RunAsync()
        {
            if (_current is { IsCompleted: false } running) return running;
            _current = RunCoreAsync();
            return _current;
        }

        /// <summary>진행 중인 동기화가 있으면 끝날 때까지 기다림</summary>
        public static Task WaitAsync() => _current is { IsCompleted: false } running ? running : Task.CompletedTask;

        private static async Task<SyncResult> RunCoreAsync()
        {
            await Task.Yield();   // 부른 쪽(예: 창 닫기 이벤트)이 먼저 끝나도록
            BeforeSync?.Invoke();
            Started?.Invoke();
            var r = await GitHubSync.SyncAsync(SyncSettings.Load());
            Completed?.Invoke(r);
            return r;
        }
    }
}
