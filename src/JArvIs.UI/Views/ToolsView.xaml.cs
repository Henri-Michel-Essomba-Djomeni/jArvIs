using System.Windows;
using System.Windows.Controls;
using JArvIs.UI.ViewModels;
using Microsoft.Win32;

namespace JArvIs.UI.Views;

public partial class ToolsView : UserControl
{
    public ToolsView() => InitializeComponent();

    private void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choisir un fichier à analyser" };
        if (dialog.ShowDialog() == true && DataContext is ToolsViewModel vm) vm.FilePath = dialog.FileName;
    }

    private void BrowseEmail_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choisir un e-mail",
            Filter = "E-mails (*.eml)|*.eml|Tous les fichiers|*.*"
        };
        if (dialog.ShowDialog() == true && DataContext is ToolsViewModel vm) vm.EmailPath = dialog.FileName;
    }
}