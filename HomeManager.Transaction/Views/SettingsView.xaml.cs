using HomeManager.Transaction.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace HomeManager.Transaction.Views
{
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is SettingsViewModel o) o.ClearTokenBox -= Clear;
                if (e.NewValue is SettingsViewModel n) n.ClearTokenBox += Clear;
            };
        }

        // 토큰은 바인딩하지 않고 입력한 순간에만 넘김 (화면에 남지 않게)
        private void OnTokenChanged(object sender, RoutedEventArgs e)
        {
            if (DataContext is SettingsViewModel vm) vm.TokenInput = TokenBox.Password;
            TokenHint.Visibility = TokenBox.Password.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Clear() { TokenBox.Password = ""; }
    }
}
