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
            Title = "HomeManager · 동기화하고 닫는 중...";
            IsEnabled = false;
            try { await SyncCenter.RunAsync(); } catch { }
            Close();
        }
    }
}
