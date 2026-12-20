using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class HourCell(DateTime date, int hour) : ObservableObject
{
    public DateTime Date { get; } = date;
    public int Hour { get; } = hour;
    [ObservableProperty] private int _count;
    [ObservableProperty] private bool _isSelected;
    public string AutomationName => $"{Date:dddd d MMMM} {Formats.HourLabel(Hour)}, {Count} exams";
}

public sealed class HourRow(int hour, IReadOnlyList<HourCell> cells)
{
    public int Hour { get; } = hour;
    public string Label { get; } = Formats.HourLabel(hour);
    public IReadOnlyList<HourCell> Cells { get; } = cells;
}

/// <summary>One line of the Schedule table.</summary>
public sealed class ScheduleRow(AppointmentDto a, bool nativeNames, bool firstInSlot)
{
    public AppointmentDto Appointment { get; } = a;
    public Guid Id => Appointment.Id;
    public DateTime Local { get; } = SessionState.ParseLocal(a.LocalStart);
    public string Time => Formats.Time(Local);
    public string Candidate { get; } = nativeNames && (a.NativeLastName ?? a.NativeFirstName) is not null
        ? $"{a.NativeLastName} {a.NativeFirstName}".Trim()
        : $"{a.CandidateLastName}, {a.CandidateFirstName}";
    public string Client => Appointment.Client;
    public string Ccid => Appointment.Ccid ?? "";
    public string ExamCode => Appointment.ExamCode;
    public int Length => Appointment.LengthMinutes;
    public bool D => Appointment.Deliverable;
    public bool A => Appointment.Status >= AppointmentStatus.Admitted;
    public bool IsFirstInSlot { get; } = firstInSlot;
    public bool IsDeliverable => Appointment.Deliverable;
}

public sealed partial class ScheduleViewModel : ObservableObject
{
    public static readonly string[] SortChoices = ["Time-Candidate", "Candidate-Time", "Exam Code-Time", "CCID-Time"];
    private const int FirstHour = 7, LastHour = 21;

    private readonly ApiClient _api;
    private readonly SessionState _session;
    private readonly DialogService _dialogs;
    private readonly AppNavigator _navigator;
    private List<AppointmentDto> _loaded = [];
    private bool _initialized;
    private bool _rebuilding;
    private int _countsVersion;
    private int _listVersion;

    public ScheduleViewModel(ApiClient api, SessionState session, DialogService dialogs, AppNavigator navigator)
    {
        _api = api;
        _session = session;
        _dialogs = dialogs;
        _navigator = navigator;
        var today = session.SiteNow.Date;
        _weekStart = today.AddDays(-(int)today.DayOfWeek);
        BuildGrid();
    }

    public ObservableCollection<string> Days { get; } = [];
    public ObservableCollection<HourRow> Rows { get; } = [];
    public ObservableCollection<ScheduleRow> Appointments { get; } = [];
    public IReadOnlyList<string> SortOptions => SortChoices;
    internal AppointmentDto? InitialAppointment { get; set; }
    internal event Action<ScheduleRow>? InitialAppointmentSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeekHeader))]
    private DateTime _weekStart;

    public string WeekHeader => $"Week beginning {WeekStart.ToString("dddd, MMMM d, yyyy", Formats.En)}";

    [ObservableProperty] private HourCell? _selectedCell;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(ExamText), nameof(PhoneText))]
    [NotifyCanExecuteChangedFor(nameof(AdmitCommand), nameof(RevokeCommand), nameof(ResetAdmissionCommand))]
    private ScheduleRow? _selectedRow;

    [ObservableProperty] private string _ccidQuery = "";
    [ObservableProperty] private bool _isSearchActive;
    [ObservableProperty] private bool _showNativeNames;
    [ObservableProperty] private string _selectedSort = SortChoices[0];
    [ObservableProperty] private bool _ascending = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _message = "";

    public string StatusText => SelectedRow is null ? "" : AppointmentStatusText.Label(SelectedRow.Appointment.Status) +
                                                            (SelectedRow.D ? "" : " (not deliverable)");
    public string ExamText => SelectedRow?.Appointment.ExamTitle ?? "";
    public string PhoneText => SelectedRow is null ? "" : _session.Has(Permissions.AdmissionsPhone, SelectedRow.Appointment.RoomId) ? Phone : "";

    partial void OnShowNativeNamesChanged(bool value) => RebuildRows();
    partial void OnSelectedSortChanged(string value) => RebuildRows();
    partial void OnAscendingChanged(bool value) => RebuildRows();

    async partial void OnSelectedRowChanged(ScheduleRow? value)
    {
        if (_rebuilding) return;
        Phone = "";
        if (value is null || !_session.Has(Permissions.AdmissionsPhone, value.Appointment.RoomId)) return;
        try
        {
            var detail = await _api.AppointmentAsync(value.Id);
            if (SelectedRow?.Id == value.Id) Phone = detail.Phone ?? "";
        }
        catch (Exception) { /* detail is optional */ }
        OnPropertyChanged(nameof(PhoneText));
    }

    public async Task ActivateAsync()
    {
        if (_initialized) return;
        if (InitialAppointment is { } appointment)
        {
            var start = SessionState.ParseLocal(appointment.LocalStart);
            WeekStart = start.Date.AddDays(-(int)start.DayOfWeek);
            BuildGrid(start.Hour);
            if (!await LoadCountsAsync()) return;
            _initialized = true;
            InitialAppointment = null;
            var bookedCell = Rows.First(row => row.Hour == start.Hour).Cells[(int)start.DayOfWeek];
            bookedCell.IsSelected = true;
            SelectedCell = bookedCell;
            await LoadAppointmentsAsync(appointment.Id);
            if (SelectedRow is { } row && row.Id == appointment.Id)
                InitialAppointmentSelected?.Invoke(row);
            return;
        }
        if (!await LoadCountsAsync()) return; // retried on the next activation / F5
        _initialized = true;
        var today = _session.SiteNow.Date;
        var cell = Rows.SelectMany(r => r.Cells).Where(c => c.Date == today && c.Count > 0).OrderBy(c => c.Hour).FirstOrDefault()
                   ?? Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c.Date == today && c.Hour == Math.Clamp(_session.SiteNow.Hour, FirstHour, LastHour));
        if (cell is not null) await SelectCellAsync(cell);
    }

    [RelayCommand]
    private async Task PreviousWeekAsync() => await MoveWeekAsync(-7);

    [RelayCommand]
    private async Task NextWeekAsync() => await MoveWeekAsync(7);

    private async Task MoveWeekAsync(int days)
    {
        var hour = SelectedCell?.Hour;
        var dayOffset = SelectedCell is null ? (int?)null : (SelectedCell.Date - WeekStart).Days;
        WeekStart = WeekStart.AddDays(days);
        BuildGrid(hour);
        await LoadCountsAsync();
        if (hour is not null && dayOffset is not null)
            await SelectCellAsync(Rows.First(r => r.Hour == hour).Cells[dayOffset.Value]);
        else
        {
            SelectedCell = null;
            Appointments.Clear();
        }
    }

    [RelayCommand]
    private async Task SelectCellAsync(HourCell? cell)
    {
        if (cell is null) return;
        if (SelectedCell is not null) SelectedCell.IsSelected = false;
        SelectedCell = cell;
        cell.IsSelected = true;
        IsSearchActive = false;
        await LoadAppointmentsAsync(keepSelection: null);
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(CcidQuery)) return;
        IsSearchActive = true;
        await LoadAppointmentsAsync(keepSelection: null);
    }

    [RelayCommand]
    private async Task ClearSearchAsync()
    {
        CcidQuery = "";
        IsSearchActive = false;
        await LoadAppointmentsAsync(keepSelection: SelectedRow?.Id);
    }

    /// <summary>F5 / Refresh Schedule: keeps the week, hour, sort order and a still-valid selection.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (!_initialized) { await ActivateAsync(); return; }
        var keep = SelectedRow?.Id;
        await LoadCountsAsync();
        await LoadAppointmentsAsync(keep);
    }

    [RelayCommand(CanExecute = nameof(CanAdmit))]
    private async Task AdmitAsync()
    {
        var row = SelectedRow!;
        var appointment = row.Appointment;
        var canStart = _session.Has(Permissions.DeliveryMarkPresent, appointment.RoomId) &&
            _session.Has(Permissions.DeliveryStart, appointment.RoomId) && _session.Has(Permissions.DeliveryRead, appointment.RoomId);
        if (canStart && !_navigator.CanOpenTest(Area.Am, appointment.ExamCode)) return;

        try
        {
            var admission = await _api.AdmitDirectAsync(appointment.Id, appointment.Version,
                $"admit-direct-{appointment.Id}-{appointment.Version}");
            if (admission.StartedTest is { } started)
                _navigator.OpenTest(started, Area.Am);
            else
                _dialogs.Info(Area.Am, "Admitted", $"{row.Candidate} has been admitted. A Delivery operator can start the test.");
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            _dialogs.Error(Area.Am, "Admission", ex);
        }
        await RefreshAsync();
    }

    private bool CanAdmit() => SelectedRow is { } r && r.Appointment.Status == AppointmentStatus.Scheduled && r.D &&
                               _session.Has(Permissions.AdmissionsAdmit, r.Appointment.RoomId);

    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private async Task RevokeAsync()
    {
        var row = SelectedRow!;
        if (!_dialogs.Confirm(Area.Am, "Confirm Revoke Admission",
                $"Revoke admission for {row.Candidate}?\n\nThe appointment returns to Prepared and leaves the Delivery Manager queue.",
                okText: "Revoke Admission", icon: DialogIcon.Warning))
            return;
        try
        {
            await _api.RevokeAsync(row.Id, row.Appointment.Version, Guid.NewGuid().ToString());
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            _dialogs.Error(Area.Am, "Revoke Admission", ex);
        }
        await RefreshAsync();
    }

    private bool CanRevoke() => SelectedRow is { } r && r.Appointment.Status == AppointmentStatus.Admitted &&
                                _session.Has(Permissions.AdmissionsRevoke, r.Appointment.RoomId);

    [RelayCommand(CanExecute = nameof(CanResetAdmission))]
    private async Task ResetAdmissionAsync()
    {
        var row = SelectedRow!;
        if (!_dialogs.Confirm(Area.Am, "Reset admission",
                $"Reset admission for {row.Candidate}? The appointment will return to Prepared. Any previous test attempt will be kept in the history.",
                okText: "Reset", icon: DialogIcon.Warning))
            return;
        try
        {
            await _api.ResetAdmissionAsync(row.Id, row.Appointment.Version, $"reset-admission-{row.Id}-{row.Appointment.Version}");
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            _dialogs.Error(Area.Am, "Reset admission", ex);
        }
        await RefreshAsync();
    }

    private bool CanResetAdmission() => SelectedRow is { } row &&
        row.Appointment.Status is AppointmentStatus.Admitted or AppointmentStatus.Present or AppointmentStatus.Started or AppointmentStatus.Submitted &&
        _session.Has(Permissions.AdmissionsRevoke, row.Appointment.RoomId);

    [RelayCommand]
    private void Print()
    {
        if (Appointments.Count == 0) return;
        var title = IsSearchActive ? $"Schedule — CCID {CcidQuery.Trim()}"
            : SelectedCell is null ? "Schedule" : $"Schedule — {Formats.Long(SelectedCell.Date.AddHours(SelectedCell.Hour))}";
        PrintService.PrintSchedule(title, $"Site {_session.SiteCode} · sorted by {SelectedSort} ({(Ascending ? "ascending" : "descending")})", Appointments);
    }

    // ---------- Loading ----------

    private void BuildGrid(int? featuredHour = null)
    {
        Days.Clear();
        for (var i = 0; i < 7; i++) Days.Add(WeekStart.AddDays(i).ToString("ddd d", Formats.En));
        Rows.Clear();
        for (var h = Math.Min(FirstHour, featuredHour ?? FirstHour); h <= Math.Max(LastHour, featuredHour ?? LastHour); h++)
        {
            var hour = h;
            Rows.Add(new HourRow(hour, Enumerable.Range(0, 7).Select(d => new HourCell(WeekStart.AddDays(d), hour)).ToList()));
        }
    }

    /// <summary>Loads the grid counts; a newer call (week changed again) discards older results.</summary>
    private async Task<bool> LoadCountsAsync()
    {
        var version = ++_countsVersion;
        try
        {
            var counts = await _api.HourCountsAsync(Formats.Date(WeekStart));
            if (version != _countsVersion) return true;
            foreach (var cell in Rows.SelectMany(r => r.Cells))
                cell.Count = counts.FirstOrDefault(c => c.Date == Formats.Date(cell.Date) && c.Hour == cell.Hour)?.Count ?? 0;
            Message = "";
            return true;
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            Message = ex.Message;
            return false;
        }
    }

    private async Task LoadAppointmentsAsync(Guid? keepSelection)
    {
        var version = ++_listVersion;
        IsBusy = true;
        try
        {
            PagedResult<AppointmentDto> page;
            if (IsSearchActive)
                page = await _api.AppointmentsAsync(weekStart: Formats.Date(WeekStart), ccid: CcidQuery.Trim());
            else if (SelectedCell is not null)
                page = await _api.AppointmentsAsync(date: Formats.Date(SelectedCell.Date), hour: SelectedCell.Hour);
            else
                page = new PagedResult<AppointmentDto>([], 0, 1, 0);
            if (version != _listVersion) return; // a newer load is in flight
            _loaded = page.Items.ToList();
            Message = "";
            RebuildRows(keepSelection);
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            // Keep the current list; the status bar shows the connection state.
            Message = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RebuildRows(Guid? keepSelection = null)
    {
        keepSelection ??= SelectedRow?.Id;
        // Stable sort: ties keep the server order (time, last name, id).
        var indexed = _loaded.Select((a, i) => (a, i)).ToList();
        IOrderedEnumerable<(AppointmentDto a, int i)> sorted = SelectedSort switch
        {
            "Candidate-Time" => indexed.OrderBy(x => x.a.CandidateLastName).ThenBy(x => x.a.CandidateFirstName).ThenBy(x => x.a.StartsAt),
            "Exam Code-Time" => indexed.OrderBy(x => x.a.ExamCode).ThenBy(x => x.a.StartsAt),
            "CCID-Time" => indexed.OrderBy(x => x.a.Ccid ?? "￿").ThenBy(x => x.a.StartsAt),
            _ => indexed.OrderBy(x => x.a.StartsAt).ThenBy(x => x.a.CandidateLastName),
        };
        var list = sorted.ThenBy(x => x.i).Select(x => x.a).ToList();
        if (!Ascending) list.Reverse();

        var before = SelectedRow?.Id;
        _rebuilding = true;
        Appointments.Clear();
        DateTime? previousSlot = null;
        foreach (var a in list)
        {
            var local = SessionState.ParseLocal(a.LocalStart);
            var slot = local.Date.AddHours(local.Hour);
            Appointments.Add(new ScheduleRow(a, ShowNativeNames, firstInSlot: previousSlot != slot));
            previousSlot = slot;
        }
        SelectedRow = Appointments.FirstOrDefault(r => r.Id == keepSelection) ?? Appointments.FirstOrDefault();
        _rebuilding = false;
        if (SelectedRow?.Id != before) OnSelectedRowChanged(SelectedRow);
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ExamText));
    }
}
