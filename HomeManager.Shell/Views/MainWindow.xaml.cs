using HomeManager.Shell.ViewModels;
using System.Windows;

namespace HomeManager.Shell.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContext = new ShellViewModel();
        }
    }
}
