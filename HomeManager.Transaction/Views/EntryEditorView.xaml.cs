using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace HomeManager.Transaction.Views
{
    public partial class EntryEditorView : UserControl
    {
        public EntryEditorView()
        {
            InitializeComponent();
            Loaded += (_, _) => { AmountBox.Focus(); AmountBox.SelectAll(); };
            // 내용: 치는 글자가 들어간 예전 내용만 목록에 (자동 채우기 없음)
            DescBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => FilterDescriptions()));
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

        private void FilterDescriptions()
        {
            if (DescBox.ItemsSource == null) return;
            var q = (DescBox.Text ?? "").Trim();
            var view = CollectionViewSource.GetDefaultView(DescBox.ItemsSource);
            view.Filter = q == "" ? null : o => o is string s && s != q && s.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (DescBox.IsKeyboardFocusWithin && q != "" && !view.IsEmpty) DescBox.IsDropDownOpen = true;
        }
    }
}
