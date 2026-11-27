using HomeManager.Transaction.ViewModels;
using System.Windows.Controls;

namespace HomeManager.Transaction.Views
{
    public partial class CarView : UserControl
    {
        public CarView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is CarViewModel o) o.FocusRequested -= FocusQuick;
                if (e.NewValue is CarViewModel n) n.FocusRequested += FocusQuick;
            };
        }

        // 상단 [운행·주유 기록] 버튼 / Ctrl+N → 빠른 입력의 이동거리 칸으로
        private void FocusQuick() => Dispatcher.BeginInvoke(() => { QuickDistance.Focus(); QuickDistance.SelectAll(); });
    }
}
