using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Windows.Threading;

namespace HomeManager.Core.Helpers
{
    /// <summary>메모/일기/쇼핑/일정 공통: 아래쪽 알림(되돌리기 버튼) + 다른 PC 변경 자동 반영</summary>
    public abstract partial class ModuleViewModelBase : ObservableObject
    {
        public static readonly string[] Owners = { "남편", "아내", "공동" };

        [ObservableProperty] private string _toast = "";
        [ObservableProperty] private bool _toastCanUndo;
        private Action? _undo;
        private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };   // 아래 버튼을 오래 가리지 않게
        private readonly DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromSeconds(20) };

        protected ModuleViewModelBase()
        {
            _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast = ""; _undo = null; ToastCanUndo = false; };
            _syncTimer.Tick += (_, _) => { if (ReloadIfChanged()) Refresh(); };
            _syncTimer.Start();
        }

        /// <summary>저장소가 다른 곳에서 바뀌었으면 다시 읽고 true</summary>
        protected abstract bool ReloadIfChanged();
        public abstract void Refresh();

        /// <summary>화면에 들어올 때마다 호출 (공유 폴더 변경 반영)</summary>
        public void OnShown() { ReloadIfChanged(); Refresh(); }

        protected void ShowToast(string text, Action? undo = null)
        {
            Toast = text; _undo = undo; ToastCanUndo = undo != null;
            _toastTimer.Stop(); _toastTimer.Start();
        }

        [RelayCommand]
        private void UndoToast()
        {
            var u = _undo; _undo = null; ToastCanUndo = false;
            if (u == null) return;
            u();
            ShowToast("↶ 되돌렸어요");
        }

        [RelayCommand] private void CloseToast() { _toastTimer.Stop(); Toast = ""; _undo = null; ToastCanUndo = false; }
    }
}
