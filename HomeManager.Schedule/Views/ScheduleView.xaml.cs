using HomeManager.Schedule.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Schedule.Views
{
    public partial class ScheduleView : UserControl
    {
        public ScheduleView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is ScheduleViewModel o) o.FocusTitle -= Focus;
                if (e.NewValue is ScheduleViewModel n) n.FocusTitle += Focus;
            };
        }

        private void Focus() => Dispatcher.BeginInvoke(() => TitleBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);

        // 한 번 클릭 = 선택, 두 번 = 그 날 일정 추가
        private void OnDay(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not ScheduleDayCell cell || DataContext is not ScheduleViewModel vm) return;
            vm.PickDayCommand.Execute(cell);
            if (e.ClickCount >= 2) vm.NewCommand.Execute(null);
        }
    }
}
