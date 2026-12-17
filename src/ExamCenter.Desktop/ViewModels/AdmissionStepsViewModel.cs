using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class AdmissionStep(int number, string title, string[] instructions, string confirmLabel) : ObservableObject
{
    public int Number { get; } = number;
    public string Title { get; } = title;
    public string Display => $"{Number}. {Title}";
    public string[] Instructions { get; } = instructions;
    public string ConfirmLabel { get; } = confirmLabel;
    [ObservableProperty] private bool _isComplete;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>Six confirmations for admitting one appointment.</summary>
public sealed partial class AdmissionStepsViewModel : WindowViewModel
{
    private readonly AppointmentDto _appointment;
    private readonly ApiClient _api;
    private readonly DialogService _dialogs;
    private readonly AppNavigator _navigator;
    private readonly bool _canStartAfterAdmission;

    public AdmissionStepsViewModel(AppointmentDto appointment, ApiClient api, DialogService dialogs, SessionState session, AppNavigator navigator)
    {
        _appointment = appointment;
        _api = api;
        _dialogs = dialogs;
        _navigator = navigator;
        _canStartAfterAdmission = session.Has(Permissions.DeliveryMarkPresent, appointment.RoomId)
                                  && session.Has(Permissions.DeliveryStart, appointment.RoomId)
                                  && session.Has(Permissions.DeliveryRead, appointment.RoomId);
        var local = SessionState.ParseLocal(appointment.LocalStart);
        CandidateName = $"{appointment.CandidateLastName}, {appointment.CandidateFirstName}";
        TimeText = Formats.Long(local);
        Steps =
        [
            new(1, "Distribute rules and complete the log sheet if applicable",
                ["Give the candidate the test center rules.", "Complete the log sheet when this session requires one.", "Confirm below, then select Next step."],
                "Rules distributed and log sheet completed if applicable"),
            new(2, "Request identification",
                ["Ask the candidate for the identification required for this exam.", "Keep the document in view for the next step."],
                "Identification requested"),
            new(3, "Manually check IDs",
                ["Check the ID is an accepted type for this exam.", "Confirm the ID is valid and has not expired.", "Match the name on the ID to the appointment.",
                 "Compare the candidate with the photograph on the ID.", "Record the name from the ID in the log sheet when required.",
                 "If the ID is invalid, select Report invalid ID and do not admit the candidate.", "Create a case to document the reason before returning to Schedule."],
                "ID checked"),
            new(4, "Show candidate where to store belongings",
                ["Show the candidate the locker or storage area.", "Remind the candidate that personal items are not allowed in the testing room."],
                "Storage instructions given"),
            new(5, "Offer an erasable noteboard and pen",
                ["Give the candidate an erasable noteboard and pen.", "Check that the noteboard is clean."],
                "Materials offered"),
            new(6, "Admit",
                ["Review the completed checks and verify the appointment.", "Confirm the candidate is ready, then select Next step to review the admission."],
                "Candidate ready to be admitted"),
        ];
        foreach (var step in Steps)
            step.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AdmissionStep.IsComplete))
                    NextStepCommand.NotifyCanExecuteChanged();
            };
        CanReportCase = session.Has(Permissions.AdmissionsAdmit, appointment.RoomId);
        _currentStep = Steps[0];
        _currentStep.IsCurrent = true;
    }

    public string WindowTitle => "Admissions Manager";
    public string CandidateName { get; }
    public string TestingId => _appointment.TestingId;
    public string TimeText { get; }
    public string RoomName => _appointment.RoomName;
    public string ExamCode => _appointment.ExamCode;
    public string ExamTitle => _appointment.ExamTitle;
    public bool CanReportCase { get; }
    public StartResponse? StartedTest { get; private set; }
    public ObservableCollection<AdmissionStep> Steps { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstructionsTitle), nameof(ShowReportInvalid))]
    [NotifyCanExecuteChangedFor(nameof(NextStepCommand))]
    private AdmissionStep _currentStep;

    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSteps))]
    [NotifyCanExecuteChangedFor(nameof(NextStepCommand), nameof(CancelCommand))]
    private bool _isSubmitting;

    public string InstructionsTitle => $"Instructions - Step {CurrentStep.Number} of {Steps.Count}: {CurrentStep.Title}";
    public bool ShowReportInvalid => CurrentStep.Number == 3 && CanReportCase;
    public bool CanEditSteps => !IsSubmitting;

    partial void OnCurrentStepChanged(AdmissionStep? oldValue, AdmissionStep newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        newValue.IsCurrent = true;
        ErrorText = "";
    }

    [RelayCommand]
    private void SelectStep(AdmissionStep step) => CurrentStep = step;

    [RelayCommand(CanExecute = nameof(CanNextStep))]
    private async Task NextStepAsync()
    {
        if (CurrentStep.Number < Steps.Count)
        {
            CurrentStep = Steps[CurrentStep.Number];
            return;
        }

        await AdmitAsync();
    }

    private bool CanNextStep() => CanEditSteps && CurrentStep.IsComplete &&
                                  (CurrentStep.Number < Steps.Count || Steps.All(step => step.IsComplete));

    [RelayCommand]
    private async Task ReportInvalidIdAsync()
    {
        var reason = _dialogs.Prompt(Area.Am, "Report invalid ID",
            $"{CandidateName} will not be admitted. Describe why the identification was not accepted.", "Reason:", "Create case");
        if (reason is null) return;
        try
        {
            await _api.ReportInvalidIdAsync(_appointment.Id, reason);
            _dialogs.Info(Area.Am, "Case created", "The case has been recorded. The candidate was not admitted.");
            Close(false);
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            ErrorText = ex.Message;
        }
    }

    private async Task AdmitAsync()
    {
        if (_canStartAfterAdmission && !_navigator.CanOpenTest(Area.Am, ExamCode)) return;

        var nextAction = _canStartAfterAdmission
            ? $"Admit {CandidateName} and start the test?"
            : $"Admit {CandidateName}? A Delivery operator can start the test.";
        if (!_dialogs.Confirm(Area.Am, "Confirm Admission",
                $"{nextAction}\n\nTime: {TimeText}\nRoom: {_appointment.RoomName}\nExam: {_appointment.ExamTitle}",
                okText: "Admit"))
            return;

        IsSubmitting = true;
        ErrorText = "";
        try
        {
            var completedSteps = Steps.Where(step => step.IsComplete).Select(step => step.Number).ToArray();
            var request = new AdmitChecklistRequest(_appointment.Version, completedSteps);
            if (_canStartAfterAdmission)
                StartedTest = await _api.AdmitAndStartAsync(_appointment.Id, request,
                    key: $"admit-and-start-{_appointment.Id}-{_appointment.Version}");
            else
                await _api.AdmitChecklistAsync(_appointment.Id, request,
                    key: $"admit-checklist-{_appointment.Id}-{_appointment.Version}");
            Close(true);
        }
        catch (ApiCallException ex) when (ex.IsConflict && ex.Error.Code != ErrorCodes.ExamNotReady)
        {
            _dialogs.Info(Area.Am, "Admission", ex.Message + "\n\nReturn to Schedule to see the current status.", DialogIcon.Warning);
            Close(false);
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditSteps))]
    private void Cancel()
    {
        if (ConfirmExit()) Close(false);
    }

    protected override bool CanClose() => CanEditSteps && ConfirmExit();

    private bool ConfirmExit() =>
        Steps.All(s => !s.IsComplete) ||
        _dialogs.Confirm(Area.Am, "Cancel admission",
            $"Stop admitting {CandidateName}? The candidate will not be admitted and the steps completed so far are not kept.",
            okText: "Stop admission", cancelText: "Continue", icon: DialogIcon.Warning);
}
