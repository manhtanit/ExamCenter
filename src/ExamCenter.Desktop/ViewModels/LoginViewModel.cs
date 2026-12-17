using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Desktop.Services;
using ExamCenter.Server.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class LoginViewModel(
    ApiClient api, SessionState session, AppNavigator navigator, DialogService dialogs, AppSettings settings, DemoHandle demo) : WindowViewModel
{
    private const string XlsxFilter = "Excel workbook (*.xlsx)|*.xlsx";

    /// <summary>Import before sign-in only exists in standalone mode; a real server imports with ExamCenter.Api --import.</summary>
    public bool CanImport => demo.Server is not null;
    public string DataSource => demo.Server is { } s ? (s.UsesImportedData ? "Data: imported workbook" : "Data: built-in demo") : "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private bool _isSigningIn;

    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _loginMessage = "";
    [ObservableProperty] private ImageSource _logo = LoginBranding.LoadLogo();

    public ImageSource LoginBackground => LoginBranding.Background;
    public string AppVersion => AppSettings.Version;
    public bool IsDemo => settings.Demo;
    public string DemoHint => demo.Server?.UsesImportedData == true
        ? "Sign in with an account from the imported workbook."
        : "Demo: admissions.demo · proctor.demo · supervisor.demo — password demo123";

    [RelayCommand]
    private void ChangeLogo()
    {
        var path = dialogs.OpenFile("Change login logo", "Image files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp");
        if (path is null) return;
        try { Logo = LoginBranding.ReplaceLogo(path); }
        catch (Exception ex) when (LoginBranding.IsImageFileError(ex))
        {
            dialogs.Info(Area.Dm, "Change login logo", $"The logo could not be loaded.\n\n{ex.Message}", DialogIcon.Error);
        }
    }

    [RelayCommand]
    private void ResetLogo()
    {
        try
        {
            LoginBranding.ResetLogo();
            Logo = LoginBranding.DefaultLogo;
        }
        catch (Exception ex) when (LoginBranding.IsImageFileError(ex))
        {
            dialogs.Info(Area.Dm, "Reset login logo", $"The logo could not be reset.\n\n{ex.Message}", DialogIcon.Error);
        }
    }

    [RelayCommand]
    private async Task ImportDataAsync()
    {
        if (demo.Server is not { } server) return;
        var path = dialogs.OpenFile("Import data", XlsxFilter);
        if (path is null) return;

        ImportResult check;
        try
        {
            await using var file = File.OpenRead(path);
            check = Workbook.Read(file);
        }
        catch (IOException ex)
        {
            dialogs.Info(Area.Dm, "Import data", $"The file could not be opened. Close it in Excel and try again.\n\n{ex.Message}", DialogIcon.Error);
            return;
        }
        if (!check.Ok)
        {
            ShowErrors(check);
            return;
        }
        if (!dialogs.Confirm(Area.Dm, "Import data",
                $"{check.Data!.Summary}.\n\nImport replaces ALL data in the app (accounts, schedule, admissions and test answers). Continue?",
                okText: "Import", icon: DialogIcon.Warning))
            return;

        try
        {
            var result = await server.ImportAsync(path);
            if (!result.Ok) { ShowErrors(result); return; }
            Refresh();
            dialogs.Info(Area.Dm, "Import data", $"Imported: {result.Data!.Summary}.\n\nThe data is kept when the app is opened again.");
        }
        catch (Exception ex)
        {
            dialogs.Info(Area.Dm, "Import data", $"The import failed; nothing was changed.\n\n{ex.Message}", DialogIcon.Error);
        }
    }

    [RelayCommand]
    private void GetTemplate()
    {
        if (demo.Server is not { } server) return;
        var path = dialogs.SaveFile("Save data template", XlsxFilter, "ExamCenter-data.xlsx");
        if (path is null) return;
        try
        {
            server.WriteTemplate(path);
            dialogs.Info(Area.Dm, "Data template",
                "The template was saved with the demo data. Edit the sheets (see the Instructions sheet), then select Import data.");
        }
        catch (IOException ex)
        {
            dialogs.Info(Area.Dm, "Data template", $"The file could not be saved. {ex.Message}", DialogIcon.Error);
        }
    }

    [RelayCommand]
    private async Task ResetDataAsync()
    {
        if (demo.Server is not { } server) return;
        if (!dialogs.Confirm(Area.Dm, "Reset to demo data",
                "Replace all data with the built-in demo data? The imported workbook is forgotten.", okText: "Reset", icon: DialogIcon.Warning))
            return;
        await server.ResetToDemoDataAsync();
        Refresh();
    }

    private void ShowErrors(ImportResult result)
    {
        var lines = result.Errors.Take(15).Select(e => "• " + e).ToList();
        if (result.Errors.Count > 15) lines.Add($"… and {result.Errors.Count - 15} more.");
        dialogs.ShowMessage(Area.Dm, new MessageViewModel
        {
            Title = "Import data", Icon = DialogIcon.Error, MaxDialogWidth = 640,
            Message = $"The workbook has {result.Errors.Count} error(s). Nothing was imported.\n\n" + string.Join("\n", lines),
        });
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(DemoHint));
        OnPropertyChanged(nameof(DataSource));
    }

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
