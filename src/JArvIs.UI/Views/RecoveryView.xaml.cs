using System.Windows;
using System.Windows.Controls;
using JArvIs.UI.ViewModels;

namespace JArvIs.UI.Views;

public partial class RecoveryView : UserControl
{
    public RecoveryView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is RecoveryViewModel vm) await vm.LoadStatusAsync();
        };
    }

    private async void Enroll_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not RecoveryViewModel vm) return;
        await vm.EnrollAsync(EnrollPin.Password, EnrollPinConfirm.Password);
        EnrollPin.Clear();            // le PIN ne reste pas dans l'interface
        EnrollPinConfirm.Clear();
    }

    private async void Regenerate_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not RecoveryViewModel vm) return;
        await vm.RegenerateCodesAsync(EnrollPin.Password);
        EnrollPin.Clear();
        EnrollPinConfirm.Clear();
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not RecoveryViewModel vm) return;

        var factor = (Factor.SelectedItem as ComboBoxItem)?.Tag as string ?? "totp";
        await vm.VerifyAsync(Account.Text, VerifyPin.Password, factor, FactorValue.Text, NewPassword.Password);

        VerifyPin.Clear();            // tous les champs secrets sont vidés après l'envoi
        NewPassword.Clear();
        FactorValue.Clear();
    }

    private void ClearSecrets_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is RecoveryViewModel vm) vm.ClearSecrets();
    }
}