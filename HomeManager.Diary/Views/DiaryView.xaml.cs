using HomeManager.Diary.ViewModels;
using System.Windows.Controls;

namespace HomeManager.Diary.Views
{
    public partial class DiaryView : UserControl
    {
        public DiaryView()
        {
            InitializeComponent();
            Unloaded += (_, _) => { if (DataContext is DiaryViewModel vm) { vm.Husband.Flush(); vm.Wife.Flush(); } };
        }
    }
}
