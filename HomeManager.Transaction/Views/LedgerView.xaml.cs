using HomeManager.Transaction.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Transaction.Views
{
    public partial class LedgerView : UserControl
    {
        public LedgerView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var w = Window.GetWindow(this);
                if (w == null) return;
                w.PreviewKeyDown -= OnKey;
                w.PreviewKeyDown += OnKey;
            };
            Unloaded += (_, _) => { var w = Window.GetWindow(this); if (w != null) w.PreviewKeyDown -= OnKey; };
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (DataContext is not LedgerViewModel vm || !IsVisible) return;
            if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
            {
                vm.AddEntry();
                e.Handled = true;
            }
            // 글자 입력 중이 아닐 때만 가계부 되돌리기
            else if (Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox
                     && Window.GetWindow(this)?.IsActive == true)
            {
                if (e.Key == Key.Z) { vm.Undo(); e.Handled = true; }
                else if (e.Key == Key.Y) { vm.Redo(); e.Handled = true; }
            }
        }
    }
}
