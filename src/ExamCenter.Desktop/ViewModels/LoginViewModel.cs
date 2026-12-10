using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class LoginViewModel(
    ApiClient api, SessionState session, AppNavigator navigator, DialogService dialogs, AppSettings settings) : WindowViewModel
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private bool _isSigningIn;

    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _loginMessage = "";

    public string AppVersion => AppSettings.Version;
    public bool IsDemo => settings.Demo;
    public string DemoHint => "Demo: admissions.demo · proctor.demo · supervisor.demo — password demo123";

    /// <summary>The PasswordBox is passed as the parameter so the password never sits in a bound property.</summary>
    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync(PasswordBox? box)
    {
        if (box is null) return;
        if (string.IsNullOrWhiteSpace(Username))
        {
            LoginMessage = "Enter your user name.";
            return;
        }

        IsSigningIn = true;
        LoginMessage = "";
        try
        {
            var result = await api.LoginAsync(Username.Trim(), box.Password, settings.WorkstationId);
            if (result.Areas.Count == 0)
            {
                LoginMessage = "Your account has no access to Admissions or Delivery. Contact the test center administrator.";
                box.Clear();
                return;
            }
            api.SetToken(result.Token);
            session.Start(result);
            box.Clear();
            navigator.OpenDefaultArea();
            ForceClose();
        }
        catch (ApiCallException ex)
        {
            LoginMessage = ex.Message;
            box.Clear();
            box.Focus();
        }
        catch (ServerUnavailableException ex)
        {
            LoginMessage = ex.Message;
        }
        finally
        {
            IsSigningIn = false;
        }
    }

    private bool CanLogin() => !IsSigningIn;

    [RelayCommand]
    private void Exit() => navigator.Exit();

    [RelayCommand]
    private void LoginHelp() => dialogs.Info(Area.Dm, "Login Help",
        "Use the user name and password issued by your test center.\n\n" +
        "If you forgot your password or your account is locked, contact the test center administrator. " +
        "Accounts are managed by the test center's administration process, not in this application.");

    // × on the splash behaves like Exit.
    protected override bool CanClose()
    {
        if (navigator.IsExiting) return true;
        navigator.Exit();
        return true;
    }
}
