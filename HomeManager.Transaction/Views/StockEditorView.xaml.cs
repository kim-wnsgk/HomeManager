using System.Windows.Controls;

namespace HomeManager.Transaction.Views
{
    public partial class StockEditorView : UserControl
    {
        public StockEditorView()
        {
            InitializeComponent();
            Loaded += (_, _) => { if (DataContext is ViewModels.StockEditorViewModel { IsEdit: false }) SearchBox.Focus(); };
        }
    }
}
