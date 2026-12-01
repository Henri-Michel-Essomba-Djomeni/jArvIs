using System.Windows.Controls;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is SettingsViewModel vm) await vm.RefreshAllAsync();
        };
    }
}