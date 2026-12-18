using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;
using ExamCenter.Server.Services;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class LoginViewModel(
    ApiClient api, SessionState session, AppNavigator navigator, DialogService dialogs, AppSettings settings, DemoHandle demo) : WindowViewModel
{
    private const string XlsxFilter = "Excel workbook (*.xlsx)|*.xlsx";
    private static readonly CreateCandidateAppointmentRequest DefaultCandidateSetup =
        new("", "", "", "", "", "2026-12-14", "09:00", "R02");

    private SavedCandidateSetup? _savedCandidateSetup;
    private bool _candidateSetupLoadFailed;

    public CreateCandidateAppointmentRequest CandidateSetup => _savedCandidateSetup?.Appointment ?? DefaultCandidateSetup;

    protected override void OnLoaded()
    {
        try
        {
            _savedCandidateSetup = CandidateSetupStore.Load();
            if (_savedCandidateSetup is { } saved) Username = saved.Username;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _candidateSetupLoadFailed = true;
            LoginMessage = "Saved Candidate setup could not be read. Open Candidate setup to replace it.";
        }
    }

    public bool SaveCandidateSetup(CreateCandidateAppointmentRequest candidate, string username, string password)
    {
        var key = _savedCandidateSetup is { } existing && existing.Appointment == candidate && existing.Username == username
            ? existing.Key : $"candidate-setup-{Guid.NewGuid():N}";
        var setup = new SavedCandidateSetup(key, username, PasswordHasher.Hash(password), candidate);
        try
        {
            CandidateSetupStore.Save(setup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoginMessage = "Candidate setup could not be saved. Check access to the app's data folder and try again.";
            return false;
        }

        _savedCandidateSetup = setup;
        _candidateSetupLoadFailed = false;
        Username = username;
        LoginMessage = "Re-enter the password from Candidate setup.";
        return true;
    }

    /// <summary>Import before sign-in only exists in standalone mode; a real server imports with ExamCenter.Api --import.</summary>
    public bool CanImport => demo.Server is not null;
    public string DataSource => demo.Server is { } s ? (s.UsesImportedData ? "Data: imported workbook" : "Data: built-in demo") : "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand), nameof(CheckForUpdatesCommand))]
    private bool _isSigningIn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateMenuText))]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand), nameof(CheckForUpdatesCommand), nameof(ExitCommand))]
    private bool _isUpdating;

    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _loginMessage = "";
    [ObservableProperty] private ImageSource _logo = LoginBranding.LoadLogo();

    public ImageSource LoginBackground => LoginBranding.Background;
    public string AppVersion => AppSettings.Version;
    public string UpdateMenuText => IsUpdating ? "Updating DM…" : "Check for Updates…";
    public bool IsDemo => settings.Demo;
    private bool IsBuiltInDemo => IsDemo && demo.Server is { UsesImportedData: false };
    public string DemoHint => IsBuiltInDemo
        ? "Enter a user name and password to sign in to the built-in demo."
        : "Sign in with an account from the imported workbook.";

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

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        if (ImportDataCommand.IsRunning || ResetDataCommand.IsRunning) return;

        const string title = "DM Updates";
        var locator = VelopackLocator.Current;
        if (locator.CurrentlyInstalledVersion is null)
        {
            dialogs.Info(Area.Dm, title, "Open an installed copy of DM to check for updates.");
            return;
        }

        IsUpdating = true;
        try
        {
            var manager = new UpdateManager(CreateUpdateSource(settings.UpdateSource));
            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                dialogs.Info(Area.Dm, title, $"You already have the latest version available from this source ({AppVersion}).");
                return;
            }

            var release = update.TargetFullRelease;
            if (!string.Equals(release.PackageId, locator.AppId, StringComparison.OrdinalIgnoreCase))
            {
                dialogs.Info(Area.Dm, title, "This update package is for a different application.", DialogIcon.Warning);
                return;
            }

            if (!dialogs.Confirm(Area.Dm, title, $"Install version {release.Version}? DM will restart after downloading the update.",
                    okText: "Update and restart"))
                return;

            await manager.DownloadUpdatesAsync(update);
            manager.WaitExitThenApplyUpdates(release, silent: false, restart: true,
                restartArgs: Environment.GetCommandLineArgs().Skip(1).ToArray());
            navigator.Exit();
        }
        catch (Exception ex)
        {
            dialogs.Info(Area.Dm, title, $"DM could not complete the update.\n\n{ex.Message}", DialogIcon.Error);
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private static IUpdateSource CreateUpdateSource(string? source)
    {
        if (source is null)
            return new GithubSource("https://github.com/manhtanit/ExamCenter", accessToken: null, prerelease: false);

        if (Path.IsPathFullyQualified(source)) return new SimpleFileSource(new DirectoryInfo(source));
        if (Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
            return new SimpleWebSource(url.AbsoluteUri);
        throw new ArgumentException("The update source must be an HTTPS address or a full folder path.");
    }

    private bool CanCheckForUpdates() => !IsSigningIn && !IsUpdating;

    [RelayCommand]
    private async Task ImportDataAsync()
    {
        if (IsSigningIn || IsUpdating || ResetDataCommand.IsRunning || demo.Server is not { } server) return;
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
        if (IsSigningIn || IsUpdating || ImportDataCommand.IsRunning || demo.Server is not { } server) return;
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
        if (box is null || ImportDataCommand.IsRunning || ResetDataCommand.IsRunning) return;
        if (_candidateSetupLoadFailed)
        {
            LoginMessage = "Saved Candidate setup could not be read. Open Candidate setup to replace it.";
            return;
        }
        if (string.IsNullOrWhiteSpace(Username))
        {
            LoginMessage = "Enter your user name.";
            return;
        }

        var username = Username.Trim();
        var password = box.Password;
        if (_savedCandidateSetup is { } saved && !MatchesCandidateSetup(saved, username, password))
        {
            LoginMessage = "User and password must match Candidate setup.";
            box.Clear();
            box.Focus();
            return;
        }
        if (IsBuiltInDemo)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                LoginMessage = "Enter a password.";
                box.Focus();
                return;
            }

            // Keep the demo roles selectable while giving arbitrary names access to both areas.
            username = username.ToLowerInvariant() switch
            {
                "admissions.demo" => "admissions.demo",
                "proctor.demo" => "proctor.demo",
                _ => "supervisor.demo",
            };
            password = new DemoSeedOptions().Password;
        }

        IsSigningIn = true;
        LoginMessage = "";
        try
        {
            var result = await api.LoginAsync(username, password, settings.WorkstationId);
            if (result.Areas.Count == 0)
            {
                LoginMessage = "Your account has no access to Admissions or Delivery. Contact the test center administrator.";
                box.Clear();
                return;
            }
            api.SetToken(result.Token);
            AppointmentDto? appointment = null;
            if (_savedCandidateSetup is { } candidate)
            {
                try
                {
                    appointment = await api.CreateCandidateAppointmentAsync(candidate.Appointment, candidate.Key);
                }
                catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
                {
                    await api.LogoutAsync();
                    throw;
                }
            }
            session.Start(result);
            box.Clear();
            navigator.OpenDefaultArea(appointment);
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

    private bool CanLogin() => !IsSigningIn && !IsUpdating;

    private static bool MatchesCandidateSetup(SavedCandidateSetup setup, string username, string password)
    {
        try
        {
            return string.Equals(username, setup.Username, StringComparison.Ordinal) &&
                   PasswordHasher.Verify(password, setup.PasswordHash);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExit))]
    private void Exit() => navigator.Exit();

    private bool CanExit() => !IsUpdating;

    [RelayCommand]
    private void LoginHelp()
    {
        var help = "Use the user name and password issued by your test center.\n\n" +
                   "If you forgot your password or your account is locked, contact the test center administrator.";
        if (_savedCandidateSetup is not null) help = "Use the same user and password as in Candidate setup.";
        else if (IsBuiltInDemo) help = DemoHint;
        dialogs.Info(Area.Dm, "Login Help", help);
    }

    // × on the splash behaves like Exit.
    protected override bool CanClose()
    {
        if (navigator.IsExiting) return true;
        if (IsUpdating) return false;
        navigator.Exit();
        return true;
    }
}
