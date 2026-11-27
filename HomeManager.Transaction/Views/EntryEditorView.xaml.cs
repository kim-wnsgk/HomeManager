using System.Windows.Controls;
using System.Windows.Input;

namespace HomeManager.Transaction.Views
{
    public partial class EntryEditorView : UserControl
    {
        public EntryEditorView()
        {
            InitializeComponent();
            Loaded += (_, _) => { AmountBox.Focus(); AmountBox.SelectAll(); };
            // 저장 후 계속 입력 시 금액칸으로 포커스
            DataContextChanged += (_, _) =>
            {
                if (DataContext is ViewModels.EntryEditorViewModel vm)
                    vm.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(vm.AmountText) && vm.AmountText == "") AmountBox.Focus();
                    };
            };
        }
    }
}
