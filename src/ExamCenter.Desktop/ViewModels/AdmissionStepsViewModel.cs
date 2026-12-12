using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;
using ExamCenter.Desktop.Views;

namespace ExamCenter.Desktop.ViewModels;

public sealed partial class AdmissionStep(int number, string title, string[] instructions, string? confirmLabel) : ObservableObject
{
    public int Number { get; } = number;
    public string Title { get; } = title;
    public string Display => $"{Number}. {Title}";
    public string[] Instructions { get; } = instructions;
    /// <summary>Check box the proctor ticks before "Next step" (steps 1, 2, 3, 6, 7).</summary>
    public string? ConfirmLabel { get; } = confirmLabel;
    [ObservableProperty] private bool _isComplete;
    [ObservableProperty] private bool _isCurrent;
    [ObservableProperty] private bool _isConfirmed;
}

/// <summary>The 8 admission steps for one appointment. Admit is sent only after steps 1–7 and both evidence files are saved.</summary>
public sealed partial class AdmissionStepsViewModel : WindowViewModel
{
    private readonly AppointmentDto _appointment;
    private readonly ApiClient _api;
    private readonly DialogService _dialogs;
    private readonly Func<ISignaturePad> _pad;
    private readonly Func<ICameraCapture> _camera;
    private Guid? _photoEvidenceId;
    private Guid? _signatureEvidenceId;
    private bool _signaturePadOpen;

    public AdmissionStepsViewModel(AppointmentDto appointment, ApiClient api, DialogService dialogs, SessionState session,
        Func<ISignaturePad> pad, Func<ICameraCapture> camera)
    {
        _appointment = appointment;
        _api = api;
        _dialogs = dialogs;
        _pad = pad;
        _camera = camera;
        var local = SessionState.ParseLocal(appointment.LocalStart);
        CandidateName = $"{appointment.CandidateLastName}, {appointment.CandidateFirstName}";
        TimeText = Formats.Long(local);
        Steps =
        [
            new(1, "Distribute rules and complete the log sheet if applicable",
                ["Give the candidate the test center rules.", "Complete the log sheet when this session requires one.", "Confirm below, then select Next step."],
                "Rules distributed and log sheet completed"),
            new(2, "Request identification",
                ["Ask the candidate for the identification required for this exam.", "Keep the document in view for the next step."],
                "Identification requested"),
            new(3, "Manually check IDs",
                ["Check the ID is an accepted type for this exam.", "Confirm the ID is valid and has not expired.", "Match the name on the ID to the appointment.",
                 "Compare the candidate with the photograph on the ID.", "Record the name from the ID in the log sheet when required.",
                 "If the ID is invalid, select Report invalid ID and do not admit the candidate.", "Create a case to document the reason before returning to Schedule."],
                "ID checked"),
            new(4, "Capture signature and verify that signatures match",
                ["Select this step to open the signature pad.", "Compare the captured signature with the signature on the identification document.",
                 "Confirm that the signatures match before selecting OK."], null),
            new(5, "Capture photograph",
                ["Seat the candidate facing the camera.", "Select Capture and check the framing in Live mode.",
                 "Select Freeze to review the frame, then select Use this photo to accept it.", "Review the thumbnail, then select Next."], null),
            new(6, "Show candidate where to store belongings",
                ["Show the candidate the locker or storage area.", "Remind the candidate that personal items are not allowed in the testing room."],
                "Candidate shown where to store belongings"),
            new(7, "Offer an erasable noteboard and pen",
                ["Give the candidate an erasable noteboard and pen.", "Check that the noteboard is clean."],
                "Noteboard and pen provided"),
            new(8, "Admit",
                ["Check that steps 1–7 are complete.", "Select Admit and confirm the candidate, time and room.",
                 "The candidate then appears in Delivery Manager."], null),
        ];
        foreach (var s in Steps) s.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AdmissionStep.IsConfirmed)) NextStepCommand.NotifyCanExecuteChanged();
        };
        CanReportCase = session.Has(Permissions.AdmissionsAdmit, appointment.RoomId);
        _currentStep = Steps[0];
        _currentStep.IsCurrent = true;
    }

    public string WindowTitle => "Admissions Manager";
    public string CandidateName { get; }
    public string TestingId => _appointment.TestingId;
    public string TimeText { get; }
    public string ExamCode => _appointment.ExamCode;
    public string ExamTitle => _appointment.ExamTitle;
    public bool CanReportCase { get; }
    public ObservableCollection<AdmissionStep> Steps { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstructionsTitle), nameof(ShowConfirm), nameof(ShowSignature), nameof(ShowPhoto), nameof(ShowAdmit), nameof(ShowReportInvalid))]
    [NotifyCanExecuteChangedFor(nameof(NextStepCommand))]
    private AdmissionStep _currentStep;

    [ObservableProperty] private BitmapSource? _signatureThumb;
    [ObservableProperty] private BitmapSource? _photoThumb;
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AdmitCommand))]
    private bool _isSubmitting;

    public string InstructionsTitle => $"Instructions - Step {CurrentStep.Number} of 8: {CurrentStep.Title}";
    public bool ShowConfirm => CurrentStep.ConfirmLabel is not null;
    public bool ShowSignature => CurrentStep.Number == 4;
    public bool ShowPhoto => CurrentStep.Number == 5;
    public bool ShowAdmit => CurrentStep.Number == 8;
    public bool ShowReportInvalid => CurrentStep.Number == 3 && CanReportCase;
    public bool PreviousStepsComplete => Steps.Take(7).All(s => s.IsComplete);

    partial void OnCurrentStepChanged(AdmissionStep? oldValue, AdmissionStep newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        newValue.IsCurrent = true;
        ErrorText = "";
        // Selecting step 4 opens the signature pad.
        if (newValue.Number == 4 && !newValue.IsComplete && !_signaturePadOpen)
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => CaptureSignatureCommand.Execute(null));
    }

    [RelayCommand]
    private void SelectStep(AdmissionStep step)
    {
        // Selecting step 4 again (after cancelling the pad) reopens it.
        if (step == CurrentStep && step.Number == 4 && !step.IsComplete) CaptureSignatureCommand.Execute(null);
        CurrentStep = step;
    }

    [RelayCommand(CanExecute = nameof(CanNextStep))]
    private void NextStep()
    {
        CurrentStep.IsComplete = true;
        Refresh();
        MoveNext();
    }

    private bool CanNextStep() => ShowPhoto ? CurrentStep.IsComplete : CurrentStep.IsConfirmed && ShowConfirm;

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

    [RelayCommand]
    private void CaptureSignature()
    {
        if (_signaturePadOpen) return;
        _signaturePadOpen = true;
        try
        {
            using var pad = _pad();
            var vm = new SignaturePadViewModel($"{_appointment.CandidateFirstName} {_appointment.CandidateLastName}", pad, async png =>
            {
                var evidence = await _api.UploadEvidenceAsync(_appointment.Id, EvidenceKinds.Signature, png);
                _signatureEvidenceId = evidence.EvidenceId;
                SignatureThumb = Images.FromBytes(png);
            });
            if (_dialogs.ShowModal(new SignatureCaptureWindow(), vm))
            {
                Steps[3].IsComplete = true;
                Refresh();
                if (CurrentStep.Number == 4) MoveNext();
            }
        }
        finally
        {
            _signaturePadOpen = false;
        }
    }

    [RelayCommand]
    private async Task CapturePhotoAsync()
    {
        await using var camera = _camera();
        var vm = new CapturePhotoViewModel(camera, async png =>
        {
            var evidence = await _api.UploadEvidenceAsync(_appointment.Id, EvidenceKinds.Photo, png);
            _photoEvidenceId = evidence.EvidenceId;
            // The thumbnail only changes once the server has stored the photo.
            PhotoThumb = Images.FromBytes(png);
        });
        if (_dialogs.ShowModal(new CapturePhotoWindow(), vm))
        {
            Steps[4].IsComplete = true;
            NextStepCommand.NotifyCanExecuteChanged();
            Refresh();
        }
    }

    [RelayCommand(CanExecute = nameof(CanAdmit))]
    private async Task AdmitAsync()
    {
        if (!PreviousStepsComplete || _photoEvidenceId is null || _signatureEvidenceId is null) return;
        if (!_dialogs.Confirm(Area.Am, "Confirm Admission",
                $"Admit {CandidateName}?\n\nTime: {TimeText}\nRoom: {_appointment.RoomName}\nExam: {_appointment.ExamTitle}",
                okText: "Admit"))
            return;

        IsSubmitting = true;
        ErrorText = "";
        try
        {
            await _api.AdmitAsync(_appointment.Id,
                new AdmitRequest(_appointment.Version, [1, 2, 3, 4, 5, 6, 7], IdVerified: true, SignatureMatched: true,
                    _photoEvidenceId.Value, _signatureEvidenceId.Value),
                key: $"admit-{_appointment.Id}-{_photoEvidenceId}");
            Steps[7].IsComplete = true;
            Close(true);
        }
        catch (ApiCallException ex) when (ex.IsConflict)
        {
            _dialogs.Info(Area.Am, "Admission", ex.Message + "\n\nReturn to Schedule to see the current status.", DialogIcon.Warning);
            Close(false);
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            // Nothing changed on the server; the proctor can try again.
            ErrorText = ex.Message;
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    private bool CanAdmit() => !IsSubmitting && PreviousStepsComplete;

    [RelayCommand]
    private void Cancel()
    {
        if (ConfirmExit()) Close(false);
    }

    protected override bool CanClose() => ConfirmExit();

    private bool ConfirmExit() =>
        Steps.All(s => !s.IsComplete) ||
        _dialogs.Confirm(Area.Am, "Cancel admission",
            $"Stop admitting {CandidateName}? The candidate will not be admitted and the steps completed so far are not kept.",
            okText: "Stop admission", cancelText: "Continue", icon: DialogIcon.Warning);

    private void MoveNext()
    {
        var next = Steps.FirstOrDefault(s => s.Number > CurrentStep.Number && !s.IsComplete) ?? Steps[7];
        CurrentStep = next;
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(PreviousStepsComplete));
        AdmitCommand.NotifyCanExecuteChanged();
    }
}
