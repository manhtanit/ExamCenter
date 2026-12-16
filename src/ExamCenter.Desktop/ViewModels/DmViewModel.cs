using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;
using ExamCenter.Desktop.Views;
using Microsoft.Web.WebView2.Core;

namespace ExamCenter.Desktop.ViewModels;

public sealed class DmRow(AppointmentDto a)
{
    public AppointmentDto Appointment { get; } = a;
    public Guid Id => Appointment.Id;
    public string Time => Formats.Time(SessionState.ParseLocal(Appointment.LocalStart));
    public string FirstName => Appointment.CandidateFirstName;
    public string LastName => Appointment.CandidateLastName;
    public string ExamTitle => Appointment.ExamTitle;
    public string Language => Appointment.Language;
    public string Status => AppointmentStatusText.Label(Appointment.Status);
    public string RegId => Appointment.RegId;
}

/// <summary>Appointment Selection: proctor view of one room. Mark Present, then Start opens the test.</summary>
public sealed partial class DmViewModel : WindowViewModel
{
    public const string ExamView = "Exam View";
    public const string AllView = "All Appointments";

    private readonly ApiClient _api;
    private readonly SessionState _session;
    private readonly AppNavigator _navigator;
    private readonly DialogService _dialogs;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private List<AppointmentDto> _loaded = [];
    private DateTime _lastRefresh = DateTime.MinValue;
    private bool _busy;
    private bool _refreshPending;
    private bool _rebuilding;
    private readonly bool _demo;
    private readonly EventHandler _connectionChanged;

    public DmViewModel(ApiClient api, SessionState session, AppNavigator navigator, DialogService dialogs, AppSettings settings)
    {
        _demo = settings.Demo;
        _api = api;
        _session = session;
        _navigator = navigator;
        _dialogs = dialogs;
        _date = session.SiteNow.Date;
        _timer.Tick += async (_, _) => await RefreshAsync();
        _connectionChanged = (_, _) => System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            IsOffline = !_api.IsOnline;
            NotifyActions();
        });
        api.ConnectionChanged += _connectionChanged;
    }

    public string Title => "Appointment Selection" + (_demo ? " — DEMO" : "");
    public bool HasRows => Rows.Count > 0;
    public string UserText => _session.Username;
    public string AssetText => $"Asset: {_session.Current?.Workstation?.Id ?? "Unknown"}";
    public string RoomText => _session.Current?.Workstation?.RoomName ?? "All permitted rooms";
    public bool CanOpenAdmissions => _session.HasArea(Areas.Admissions);
    public ObservableCollection<DmRow> Rows { get; } = [];

    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private string _searchName = "";
    [ObservableProperty] private string _viewMode = ExamView;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeHeader))]
    private bool _timeAscending = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CandidateName), nameof(TestingIdText))]
    private DmRow? _selectedRow;

    [ObservableProperty] private BitmapSource? _photo;
    [ObservableProperty] private bool _photoFailed;
    [ObservableProperty] private bool _isOffline;
    [ObservableProperty] private string _message = "";

    public string TimeHeader => TimeAscending ? "Time ▲" : "Time ▼";
    public bool HasSelection => SelectedRow is not null;
    public string CandidateName => SelectedRow is null ? "" : $"{SelectedRow.FirstName} {SelectedRow.LastName}";
    public string TestingIdText => SelectedRow is null ? "" : $"Testing ID : {SelectedRow.Appointment.TestingId}";

    partial void OnDateChanged(DateTime value) => _ = RefreshAsync();
    partial void OnSearchNameChanged(string value) => Rebuild();
    partial void OnViewModeChanged(string value) => Rebuild();
    partial void OnTimeAscendingChanged(bool value) => Rebuild();

    async partial void OnSelectedRowChanged(DmRow? oldValue, DmRow? newValue)
    {
        NotifyActions();
        if (_rebuilding) return; // Rebuild reloads the photo itself when the selection really changed
        await LoadPhotoAsync();
    }

    protected override async void OnLoaded()
    {
        _timer.Start();
        await RefreshAsync();
    }

    protected override void OnClosed()
    {
        _timer.Stop();
        _api.ConnectionChanged -= _connectionChanged;
    }

    // Returning to the window refreshes the list (at most every 5 s).
    protected override async void OnActivated()
    {
        if (DateTime.Now - _lastRefresh > TimeSpan.FromSeconds(5)) await RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsClosed) return;
        if (_busy)
        {
            // Run again when the current load finishes (e.g. the date changed meanwhile).
            _refreshPending = true;
            return;
        }
        _busy = true;
        _refreshPending = false;
        try
        {
            var page = await _api.AppointmentsAsync(date: Formats.Date(Date), roomId: _session.Current?.Workstation?.RoomId);
            _loaded = page.Items.ToList();
            _lastRefresh = DateTime.Now;
            Message = "";
            Rebuild();
        }
        catch (ServerUnavailableException)
        {
            // Keep the list on screen; actions stay locked until the server answers again.
            Message = _api.LastSuccess is { } t
                ? $"Offline — showing the list from {t.LocalDateTime.ToString("h:mm tt", Formats.En)}. Updates are paused."
                : "Offline — cannot reach the test center server.";
        }
        catch (ApiCallException ex)
        {
            Message = ex.Message;
        }
        finally
        {
            _busy = false;
            NotifyActions();
        }
        if (_refreshPending) await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(CanMarkPresent))]
    private async Task MarkPresentAsync()
    {
        var row = SelectedRow!;
        try
        {
            await _api.MarkPresentAsync(row.Id, row.Appointment.Version, Guid.NewGuid().ToString());
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            _dialogs.Error(Area.Dm, "Mark Present", ex);
        }
        await RefreshAsync();
    }

    private bool CanMarkPresent() => !IsOffline && SelectedRow is { } r && r.Appointment.Status == AppointmentStatus.Admitted &&
                                     _session.Has(Permissions.DeliveryMarkPresent, r.Appointment.RoomId);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        var row = SelectedRow!;
        if (row.Appointment.ExamCode == ReadinessSample.FormCode)
        {
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (WebView2RuntimeNotFoundException)
            {
                _dialogs.Info(Area.Dm, "Start Test", "Install Microsoft Edge WebView2 Runtime before starting the Readiness sample.", DialogIcon.Warning);
                return;
            }
        }
        var workstation = _session.Current?.Workstation?.Id;
        var where = workstation is null ? "this workstation" : $"Workstation {workstation}";
        if (!_dialogs.Confirm(Area.Dm, "Start test?",
                $"Open {row.ExamTitle} for {row.FirstName} {row.LastName} on {where}.\n\nCheck the candidate, the exam and the workstation before you continue.",
                okText: "Start Test"))
            return;

        StartResponse started;
        try
        {
            // The key is fixed per appointment so a resend after a lost response opens the same attempt.
            started = await _api.StartAsync(row.Id, row.Appointment.Version, workstation, $"start-{row.Id}");
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            _dialogs.Error(Area.Dm, "Start Test", ex);
            await RefreshAsync();
            return;
        }

        _timer.Stop();
        if (started.ExamFormCode == ReadinessSample.FormCode && started.ExamFormVersion == ReadinessSample.FormVersion)
            _dialogs.ShowModal(new ReadinessSampleWindow(), new ReadinessSampleViewModel(_api, _dialogs, started.AttemptId));
        else
            _dialogs.ShowModal(new TestWindow(), new TestViewModel(_api, _dialogs, started.AttemptId));
        if (IsClosed) return; // signed out while the test was open
        _timer.Start();
        await RefreshAsync();
    }

    private bool CanStart() => !IsOffline && SelectedRow is { } r &&
                               r.Appointment.Status is AppointmentStatus.Present or AppointmentStatus.Started &&
                               _session.Has(Permissions.DeliveryStart, r.Appointment.RoomId);

    [RelayCommand]
    private async Task RetryPhotoAsync() => await LoadPhotoAsync();

    [RelayCommand]
    private void SetView(string mode) => ViewMode = mode;

    [RelayCommand]
    private void ToggleTimeSort() => TimeAscending = !TimeAscending;

    [RelayCommand]
    private void RoomSummary()
    {
        int Count(AppointmentStatus s) => _loaded.Count(a => a.Status == s);
        _dialogs.Info(Area.Dm, "Room Summary",
            $"{RoomText} · {Date.ToString("dddd, MMMM d, yyyy", Formats.En)}\n\n" +
            $"Admitted: {Count(AppointmentStatus.Admitted)}\nPresent: {Count(AppointmentStatus.Present)}\nStarted: {Count(AppointmentStatus.Started)}",
            DialogIcon.None);
    }

    [RelayCommand]
    private void Help() => _dialogs.Info(Area.Dm, "Appointment Selection Help",
        "1. Pick the date and find the candidate (Search name…).\n" +
        "2. Compare the candidate with the photo under Candidate Information.\n" +
        "3. Select Mark Present when the candidate is at the workstation.\n" +
        "4. Select Start, check the name, exam and workstation, then select Start Test.\n\n" +
        "Tools > Refresh or F5 reloads the list. The list also refreshes every 30 seconds.", DialogIcon.None);

    [RelayCommand]
    private void About() => _dialogs.Info(Area.Dm, "About", $"Exam Center — Delivery Manager\nVersion {AppSettings.Version}", DialogIcon.None);

    [RelayCommand]
    private void OpenAdmissions() => _navigator.OpenArea(Areas.Admissions);

    [RelayCommand]
    private async Task ExitAsync()
    {
        if (ConfirmExit()) await _navigator.SignOutAsync();
    }

    protected override bool CanClose()
    {
        if (!ConfirmExit()) return false;
        _ = _navigator.SignOutAsync();
        return true;
    }

    private bool ConfirmExit() => _dialogs.Confirm(Area.Dm, "Exit",
        "Exit Delivery Manager? You will be signed out and returned to the login screen.", okText: "Exit");

    private void Rebuild()
    {
        var keep = SelectedRow?.Id;
        IEnumerable<AppointmentDto> items = _loaded;
        if (ViewMode == ExamView) items = items.Where(a => a.Status is AppointmentStatus.Admitted or AppointmentStatus.Present or AppointmentStatus.Started);
        var term = SearchName.Trim();
        if (term.Length > 0)
            items = items.Where(a => $"{a.CandidateFirstName} {a.CandidateLastName}".Contains(term, StringComparison.OrdinalIgnoreCase));
        items = TimeAscending ? items.OrderBy(a => a.StartsAt) : items.OrderByDescending(a => a.StartsAt);

        var keepPhoto = SelectedRow?.Appointment.PhotoEvidenceId;
        _rebuilding = true;
        try
        {
            Rows.Clear();
            foreach (var a in items) Rows.Add(new DmRow(a));
            SelectedRow = Rows.FirstOrDefault(r => r.Id == keep) ?? Rows.FirstOrDefault();
        }
        finally
        {
            _rebuilding = false;
        }
        OnPropertyChanged(nameof(HasRows));
        if (SelectedRow?.Id != keep || SelectedRow?.Appointment.PhotoEvidenceId != keepPhoto || (Photo is null && !PhotoFailed))
            _ = LoadPhotoAsync();
    }

    private async Task LoadPhotoAsync()
    {
        Photo = null;
        PhotoFailed = false;
        if (SelectedRow is not { } row) return;
        if (row.Appointment.PhotoEvidenceId is not { } evidence)
        {
            PhotoFailed = true;
            return;
        }
        try
        {
            var bytes = await _api.EvidenceAsync(row.Id, evidence);
            if (SelectedRow?.Id == row.Id) Photo = Images.FromBytes(bytes);
        }
        catch (Exception)
        {
            if (SelectedRow?.Id == row.Id) PhotoFailed = true;
        }
    }

    private void NotifyActions()
    {
        MarkPresentCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
    }
}
