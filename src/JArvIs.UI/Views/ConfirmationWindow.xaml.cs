using System.Windows;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI.Views;

public partial class ConfirmationWindow : Window
{
    public ConfirmationWindow(ConfirmationViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    // DialogResult : true = Autoriser, false = Refuser, null = fenêtre fermée (aucune décision).
    private void OnApprove(object sender, RoutedEventArgs e) => DialogResult = true;
    private void OnRefuse(object sender, RoutedEventArgs e) => DialogResult = false;
}