using System.Windows;
using JArvIs.UI.Services;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI;

public partial class App : Application
{
    private IpcClient? _ipc;
    private ConfirmationService? _confirmations;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _ipc = new IpcClient();
        _confirmations = new ConfirmationService(_ipc);
        new MainWindow(new ShellViewModel(_ipc)).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _ipc?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        base.OnExit(e);
    }
}