using HomeManager.Core.Sync;
using HomeManager.Shell.ViewModels;
using System.ComponentModel;
using System.Windows;

namespace HomeManager.Shell.Views
{
    public partial class MainWindow : Window
    {
        private bool _exitSyncDone;

        public MainWindow()
        {
            InitializeComponent();
            var vm = new ShellViewModel();
            DataContext = vm;
            // 켜질 때 자동 동기화 (화면이 뜬 다음)
            ContentRendered += async (_, _) => await vm.AutoSyncOnStartAsync();
        }

        // 끌 때 자동 동기화: 한 번 닫기를 멈추고 동기화 후 다시 닫음
        protected override async void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_exitSyncDone || e.Cancel) return;
            var s = SyncSettings.Load();
            if (!s.IsConfigured || !s.AutoOnExit) return;
            e.Cancel = true;
            _exitSyncDone = true;
            var title = Title;
            Title = "HomeManager · 동기화하고 닫는 중...";
            IsEnabled = false;
            try
            {
                // 켤 때 동기화가 아직 진행 중이면 그게 끝날 때까지 기다린 뒤, 그 사이 바뀐 것까지 한 번 더 올림
                if (SyncCenter.IsRunning) await SyncCenter.WaitAsync();
                await SyncCenter.RunAsync();
            }
            catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Error("끌 때 동기화 실패", ex); }
            // 닫기 이벤트가 완전히 끝난 다음에 닫음 (닫는 도중에 Close를 부르면 오류)
            await Dispatcher.InvokeAsync(() =>
            {
                try { Close(); }
                catch (InvalidOperationException)
                {
                    // 그래도 못 닫으면 다시 쓸 수 있게 되돌림 (화면이 먹통이 되지 않게)
                    _exitSyncDone = false; IsEnabled = true; Title = title;
                }
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
    }
}
