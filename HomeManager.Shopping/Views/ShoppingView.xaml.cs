using HomeManager.Shopping.ViewModels;
using System.Windows.Controls;

namespace HomeManager.Shopping.Views
{
    public partial class ShoppingView : UserControl
    {
        public ShoppingView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is ShoppingViewModel o) o.FocusName -= FocusName;
                if (e.NewValue is ShoppingViewModel n) n.FocusName += FocusName;
            };
        }

        private void FocusName() => Dispatcher.BeginInvoke(() => NameBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }
}
