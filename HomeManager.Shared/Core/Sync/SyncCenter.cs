namespace HomeManager.Core.Sync
{
    /// <summary>앱 어디서든 동기화를 시작하고 결과를 알리는 곳 (사이드바 버튼, 설정 화면, 시작/종료 자동 동기화)</summary>
    public static class SyncCenter
    {
        /// <summary>동기화 직전: 입력 중인 내용 저장 등</summary>
        public static event Action? BeforeSync;
        public static event Action? Started;
        public static event Action<SyncResult>? Completed;

        public static bool IsRunning => GitHubSync.IsRunning;

        public static async Task<SyncResult> RunAsync()
        {
            BeforeSync?.Invoke();
            Started?.Invoke();
            var r = await GitHubSync.SyncAsync(SyncSettings.Load());
            Completed?.Invoke(r);
            return r;
        }
    }
}
