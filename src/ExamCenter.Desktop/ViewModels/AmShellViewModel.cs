using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class AmShellViewModel : WindowViewModel
{
    private readonly ApiClient _api;
    private readonly SessionState _session;
    private readonly AppNavigator _navigator;
    private readonly DialogService _dialogs;
    private readonly AppSettings _settings;
    private readonly EventHandler _connectionChanged;

    public AmShellViewModel(ApiClient api, SessionState session, AppNavigator navigator, DialogService dialogs, AppSettings settings,
        ScheduleViewModel schedule, ExamMonitorViewModel monitor)
    {
        _settings = settings;
        _api = api;
        _session = session;
        _navigator = navigator;
        _dialogs = dialogs;
        Schedule = schedule;
        Monitor = monitor;
        _currentPage = schedule;
        _connectionChanged = (_, _) => System.Windows.Application.Current.Dispatcher.BeginInvoke(UpdateConnection);
        api.ConnectionChanged += _connectionChanged;
        UpdateConnection();
    }

    public string Title => $"Exam Center — Admissions Manager (Site {_session.SiteCode})" + (_settings.Demo ? " — DEMO" : "");
    public ScheduleViewModel Schedule { get; }
    public ExamMonitorViewModel Monitor { get; }
    public bool CanOpenDelivery => _session.HasArea(Areas.Delivery);
    public string UserText => $"{_session.Current?.DisplayName} ({_session.Username})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScheduleSelected), nameof(IsMonitorSelected))]
    private object _currentPage;

    [ObservableProperty] private string _connectionText = "";
    [ObservableProperty] private bool _isOffline;

    public bool IsScheduleSelected => CurrentPage == Schedule;
    public bool IsMonitorSelected => CurrentPage == Monitor;

    protected override async void OnLoaded() => await Schedule.ActivateAsync();

    protected override void OnClosed() => _api.ConnectionChanged -= _connectionChanged;

    [RelayCommand]
    private async Task ShowScheduleAsync()
    {
        CurrentPage = Schedule;
        await Schedule.ActivateAsync();
    }

    [RelayCommand]
    private async Task ShowMonitorAsync()
    {
        CurrentPage = Monitor;
        await Monitor.ActivateAsync();
    }

    /// <summary>F5 refreshes the page that is open.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (CurrentPage == Monitor) await Monitor.RefreshAsync();
        else await Schedule.RefreshAsync();
    }

    [RelayCommand]
    private void OpenDelivery() => _navigator.OpenArea(Areas.Delivery);

    [RelayCommand]
    private async Task SignOutAsync() => await _navigator.SignOutAsync();

    [RelayCommand]
    private void ExitApp()
    {
        if (ConfirmExit()) _navigator.Exit();
    }

    [RelayCommand]
    private void About() => _dialogs.Info(Area.Am, "About Exam Center",
        $"Exam Center — Admissions Manager\nVersion {AppSettings.Version}\nSite {_session.SiteCode} · {_session.Current?.SiteName}");

    protected override bool CanClose()
    {
        if (_navigator.IsExiting) return true;
        if (!ConfirmExit()) return false;
        _navigator.Exit();
        return true;
    }

    private bool ConfirmExit() => _dialogs.Confirm(Area.Am, "Exit", "Exit Exam Center and sign out?", okText: "Exit");

    private void UpdateConnection()
    {
        IsOffline = !_api.IsOnline;
        var last = _api.LastSuccess is { } t ? $"last updated {t.LocalDateTime.ToString("h:mm:ss tt", Formats.En)}" : "";
        ConnectionText = _api.IsOnline ? $"Connected · {last}" : $"Disconnected from the test center server · {last}";
    }
}

public sealed record RoomOption(Guid? Id, string Name);

public sealed record MonitorRow(string Time, string Candidate, string Room, string ExamTitle, string Status, string Workstation);

/// <summary>Read-only view of Admitted, Present and Started appointments for a date and room.</summary>
public sealed partial class ExamMonitorViewModel(ApiClient api, SessionState session) : ObservableObject
{
    private bool _initialized;

    public ObservableCollection<RoomOption> Rooms { get; } = [];
    public ObservableCollection<MonitorRow> Rows { get; } = [];

    [ObservableProperty] private DateTime _date = session.SiteNow.Date;
    [ObservableProperty] private RoomOption? _selectedRoom;
    [ObservableProperty] private string _message = "";

    partial void OnDateChanged(DateTime value) => _ = RefreshAsync();
    partial void OnSelectedRoomChanged(RoomOption? value) => _ = RefreshAsync();

    public async Task ActivateAsync()
    {
        if (_initialized) { await RefreshAsync(); return; }
        try
        {
            var rooms = await api.RoomsAsync();
            Rooms.Clear();
            Rooms.Add(new RoomOption(null, "All rooms"));
            foreach (var r in rooms) Rooms.Add(new RoomOption(r.Id, r.Name));
            _initialized = true;
            SelectedRoom = Rooms[0]; // triggers RefreshAsync
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            Message = ex.Message; // retried on the next activation
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        try
        {
            var page = await api.AppointmentsAsync(date: Formats.Date(Date), roomId: SelectedRoom?.Id, status: "ADMITTED,PRESENT,STARTED");
            Rows.Clear();
            foreach (var a in page.Items)
                Rows.Add(new MonitorRow(Formats.Time(SessionState.ParseLocal(a.LocalStart)), $"{a.CandidateLastName}, {a.CandidateFirstName}",
                    a.RoomName, a.ExamTitle, AppointmentStatusText.Label(a.Status), a.WorkstationId ?? "—"));
            Message = page.Items.Count == 0 ? "No admitted, present or started appointments." : "";
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            Message = ex.Message;
        }
    }
}
