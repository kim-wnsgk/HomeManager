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
            // 날짜/요일/숫자를 항상 한국어 형식으로
            var ko = new CultureInfo("ko-KR");
            CultureInfo.DefaultThreadCurrentCulture = ko;
            CultureInfo.DefaultThreadCurrentUICulture = ko;
            Thread.CurrentThread.CurrentCulture = ko;
            Thread.CurrentThread.CurrentUICulture = ko;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ko.IetfLanguageTag)));

            DispatcherUnhandledException += OnUnhandled;
            AppDomain.CurrentDomain.UnhandledException += (_, ev) => AppLog.Error($"치명적 오류: {ev.ExceptionObject}");
            AppLog.Cleanup();
            AppLog.Info($"===== 앱 시작 (버전 {AppUpdater.CurrentText}, 사용자 {Environment.UserName}) =====");
            // 지난번에 받아둔 새 버전이 적용 안 됐으면(강제 종료 등) 지금 바꿔 끼우고 새 버전으로 다시 켬
            if (AppUpdater.TryApplyPending(restart: true)) { Environment.Exit(0); return; }
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLog.Info("===== 앱 종료 =====");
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
