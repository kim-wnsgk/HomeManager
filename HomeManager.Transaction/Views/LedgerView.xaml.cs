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
            // Ctrl+1~8: 가계부 탭 바로 가기
            else if (Keyboard.Modifiers == ModifierKeys.Control && TabKeys.TryGetValue(e.Key, out var tab) && !vm.HideTabs)
            {
                vm.Tab = tab;
                e.Handled = true;
            }
            // Ctrl+F: 내역 탭의 검색 칸으로
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F && !vm.HideTabs)
            {
                vm.Tab = "History";
                Dispatcher.BeginInvoke(() => { if (FindTextBox(this, "SearchBox") is { } box) { box.Focus(); box.SelectAll(); } },
                    System.Windows.Threading.DispatcherPriority.Loaded);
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

        private static readonly Dictionary<Key, string> TabKeys = new()
        {
            [Key.D1] = "Home", [Key.D2] = "Calendar", [Key.D3] = "History", [Key.D4] = "Cards",
            [Key.D5] = "Assets", [Key.D6] = "Recurring", [Key.D7] = "Stats", [Key.D8] = "Settings",
        };

        private static TextBox? FindTextBox(DependencyObject root, string name)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (c is TextBox t && t.Name == name && t.IsVisible) return t;
                if (FindTextBox(c, name) is { } found) return found;
            }
            return null;
        }
    }
}
