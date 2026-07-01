using HomeManager.Schedule.ViewModels;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Schedule.Views
{
    public partial class ScheduleView : UserControl
    {
        public ScheduleView() => InitializeComponent();

        private void OnDayClicked(object sender, MouseButtonEventArgs e)
        {
            if (sender is System.Windows.FrameworkElement fe &&
                fe.DataContext is CalendarDayCell cell &&
                DataContext is ScheduleViewModel vm)
                vm.SelectDay(cell);
        }
    }
}
