using System.Windows.Controls;
using System.Windows.Input;
using HomeManager.Shell.ViewModels;

namespace HomeManager.Shell.Views
{
    public partial class TravelView : UserControl
    {
        public TravelView() => InitializeComponent();

        // Enter로 바로 추가 (일정 · 준비물)
        private void OnStopKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || DataContext is not TravelViewModel vm) return;
            (sender as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            vm.AddStopCommand.Execute(null);
            PlaceBox.Focus();
            e.Handled = true;
        }
        private void OnCheckKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || DataContext is not TravelViewModel vm) return;
            (sender as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            vm.AddCheckCommand.Execute(null);
            e.Handled = true;
        }
    }
}
