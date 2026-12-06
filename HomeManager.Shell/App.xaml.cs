using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Update;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace HomeManager.Shell
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // 날짜/요일/숫자를 항상 한국어 형식으로 (날짜칸은 2026.11.29 (일))
            HomeManager.Core.Helpers.AppCulture.Apply();
            // 변경 기록·동기화에 남을 "누가·어느 기기" (폰·맥과 같은 형식)
            HomeManager.Core.Sync.ChangeLog.Who = () => HomeManager.Core.Services.DeviceSettings.Me;
            HomeManager.Core.Sync.GitHubSync.DeviceName = $"PC ({Environment.MachineName})";

            DispatcherUnhandledException += OnUnhandled;
            AppDomain.CurrentDomain.UnhandledException += (_, ev) => AppLog.Error($"치명적 오류: {ev.ExceptionObject}");
            AppLog.Cleanup();
            AppLog.Info($"===== 앱 시작 (버전 {AppUpdater.CurrentText}, 사용자 {Environment.UserName}) =====");
            // 지난번에 받아둔 새 버전이 적용 안 됐으면(강제 종료 등) 지금 바꿔 끼우고 새 버전으로 다시 켬
            if (AppUpdater.TryApplyPending(restart: true)) { Environment.Exit(0); return; }
            // 영수증 사진 → 내역 추가에 쓸 글자 인식 연결
            HomeManager.Shell.Services.WindowsOcr.Register();
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLog.Info("===== 앱 종료 =====");
            // 우리집 게임 서버를 이 앱이 켰으면 저장하고 끔
            HomeManager.Shell.Services.OurHomeHost.Stop();
            // 받아둔 업데이트는 끌 때 바꿔 끼움 → 다음에 켜면 새 버전
            AppUpdater.TryApplyPending(restart: AppUpdater.RestartRequested);
            base.OnExit(e);
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show($"예상치 못한 오류가 났어요. 데이터는 저장되어 있습니다.\n\n{e.Exception.Message}", "HomeManager",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            AppLog.Error("처리되지 않은 오류", e.Exception);
            e.Handled = true;
        }
    }
}
