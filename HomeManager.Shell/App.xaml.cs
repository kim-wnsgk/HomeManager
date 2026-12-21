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

            // 화면 점검용: HOMEMANAGER_BINDLOG=파일 경로 를 주면 바인딩 오류를 그 파일에 씀 (평소엔 꺼져 있음)
            if (Environment.GetEnvironmentVariable("HOMEMANAGER_BINDLOG") is { Length: > 0 } bindLog)
            {
                var src = System.Diagnostics.PresentationTraceSources.DataBindingSource;
                src.Switch.Level = System.Diagnostics.SourceLevels.Warning;
                src.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(new System.IO.StreamWriter(bindLog, true) { AutoFlush = true }));
            }
            // 화면 점검용: HOMEMANAGER_SNAP=파일 경로(.png) 를 주면 1.5초마다 열린 창을 그림 파일로 저장 (평소엔 꺼져 있음)
            if (Environment.GetEnvironmentVariable("HOMEMANAGER_SNAP") is { Length: > 0 } snap)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                t.Tick += (_, _) =>
                {
                    int i = 0;
                    // 창 + 열린 팝업·메뉴(따로 그려지는 것)까지
                    foreach (var src in PresentationSource.CurrentSources.OfType<PresentationSource>().OrderBy(x => x.RootVisual == MainWindow ? 0 : 1).ToList())
                    {
                        try
                        {
                            var root = src.RootVisual is Window w ? w.Content : src.RootVisual;
                            if (root is not FrameworkElement fe || fe.ActualWidth < 1 || !fe.IsVisible) continue;
                            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(fe);
                            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(fe.ActualWidth * dpi.DpiScaleX), (int)(fe.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
                            var dv = new System.Windows.Media.DrawingVisual();
                            using (var dc = dv.RenderOpen()) dc.DrawRectangle(new System.Windows.Media.VisualBrush(fe), null, new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                            bmp.Render(dv);
                            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                            var path = i == 0 ? snap : snap.Replace(".png", $"_{i}.png");
                            using (var fs = System.IO.File.Create(path + ".tmp")) enc.Save(fs);
                            System.IO.File.Move(path + ".tmp", path, true);
                        }
                        catch { }
                        i++;
                    }
                };
                t.Start();
            }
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
