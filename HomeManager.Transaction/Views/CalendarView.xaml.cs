using HomeManager.Transaction.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Transaction.Views
{
    public partial class CalendarView : UserControl
    {
        public CalendarView() => InitializeComponent();

        private void OnDayClicked(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not DayCell cell || DataContext is not CalendarViewModel vm) return;
            if (e.ClickCount >= 2) vm.AddOn(cell);
            else vm.Select(cell);
        }
    }
}
