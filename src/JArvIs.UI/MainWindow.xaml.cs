using System.Windows;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}