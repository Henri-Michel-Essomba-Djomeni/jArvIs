using System.Windows.Controls;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI.Views;

public partial class LearningView : UserControl
{
    public LearningView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is LearningViewModel vm) await vm.RefreshAsync();
        };
    }
}