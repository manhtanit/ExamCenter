using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ExamCenter.Desktop.ViewModels;

namespace ExamCenter.Desktop.Views;

public partial class LoginWindow
{
    public LoginWindow() => InitializeComponent();

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OpenCandidateSetup_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not LoginViewModel login || login.IsSigningIn || login.IsUpdating ||
            login.ImportDataCommand.IsRunning || login.ResetDataCommand.IsRunning) return;

        var setup = new CandidateSetupWindow(login.Username, login.CandidateSetup) { Owner = this, Icon = Icon };
        try
        {
            if (setup.ShowDialog() != true) return;
            if (!login.SaveCandidateSetup(setup.Candidate, setup.Username, setup.Password)) return;
            PasswordField.Clear();
            PasswordField.Focus();
        }
        finally
        {
            setup.ClearPassword();
        }
    }
}
