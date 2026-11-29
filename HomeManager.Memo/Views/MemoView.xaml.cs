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
                if (e.OldValue is MemoViewModel o) { o.NewMemoFocus -= FocusTitle; o.FocusContent -= FocusContentEnd; }
                if (e.NewValue is MemoViewModel n) { n.NewMemoFocus += FocusTitle; n.FocusContent += FocusContentEnd; }
            };
            // 화면을 떠날 때 입력 중이던 내용 저장
            Unloaded += (_, _) => (DataContext as MemoViewModel)?.FlushPending();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control && DataContext is MemoViewModel vm)
                { vm.NewCommand.Execute(null); e.Handled = true; }
            };
        }

        /// <summary>체크 줄에서 Enter → 다음 줄도 "[ ] " 로 시작 (빈 체크 줄에서 Enter면 체크 표시만 지움)</summary>
        private void ContentBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
            var tb = ContentBox;
            var text = tb.Text; var caret = tb.CaretIndex;
            var lineStart = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
            var line = text[lineStart..caret];
            if (!CheckLine.IsCheckLine(line)) return;
            e.Handled = true;
            if (line.Trim().Length <= 3)
            {
                tb.Text = text.Remove(lineStart, caret - lineStart);
                tb.CaretIndex = lineStart;
                return;
            }
            tb.Text = text.Insert(caret, "\n[ ] ");
            tb.CaretIndex = caret + 5;
        }

        private void FocusContentEnd() => Dispatcher.BeginInvoke(() => { ContentBox.Focus(); ContentBox.CaretIndex = ContentBox.Text.Length; }, System.Windows.Threading.DispatcherPriority.Input);
        private void FocusTitle() => Dispatcher.BeginInvoke(() => TitleBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }
}
