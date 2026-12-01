using System.Collections.Specialized;
using System.Windows.Controls;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI.Views;

public partial class AssistantView : UserControl
{
    public AssistantView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is not AssistantViewModel vm) return;
            vm.Messages.CollectionChanged -= OnMessagesChanged;   // pas de doublon si l'écran est rouvert
            vm.Messages.CollectionChanged += OnMessagesChanged;
            await vm.LoadIncidentsAsync();
        };
    }

    // La conversation défile jusqu'au dernier message.
    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Scroll.ScrollToEnd());
}