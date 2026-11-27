using HomeManager.Memo.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Memo.Views
{
    public partial class MemoView : UserControl
    {
        public MemoView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is MemoViewModel o) o.NewMemoFocus -= FocusTitle;
                if (e.NewValue is MemoViewModel n) n.NewMemoFocus += FocusTitle;
            };
            // 화면을 떠날 때 입력 중이던 내용 저장
            Unloaded += (_, _) => (DataContext as MemoViewModel)?.FlushPending();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control && DataContext is MemoViewModel vm)
                { vm.NewCommand.Execute(null); e.Handled = true; }
            };
        }

        private void FocusTitle() => Dispatcher.BeginInvoke(() => TitleBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }
}
