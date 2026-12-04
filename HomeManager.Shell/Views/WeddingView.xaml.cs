using HomeManager.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Shell.Views
{
    public partial class WeddingView : UserControl
    {
        public WeddingView() => InitializeComponent();

        private WeddingViewModel? Vm => DataContext as WeddingViewModel;

        // 전체 예산·신행 장소: Enter 또는 칸을 벗어나면 저장
        private void Budget_LostFocus(object sender, RoutedEventArgs e) => Vm?.SaveBudgetCommand.Execute(null);
        private void Budget_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Vm?.SaveBudgetCommand.Execute(null); }
        private void Place_LostFocus(object sender, RoutedEventArgs e) => Vm?.SavePlaceCommand.Execute(null);
        private void Place_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Vm?.SavePlaceCommand.Execute(null); }
    }
}
