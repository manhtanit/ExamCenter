using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ExamCenter.Desktop.ViewModels;

public enum DialogIcon { None, Info, Warning, Error, Question }

/// <summary>Message, confirmation and prompt dialogs (AM and DM styles share this view model).</summary>
public sealed partial class MessageViewModel : WindowViewModel
{
    public required string Title { get; init; }
    public required string Message { get; init; }
    public DialogIcon Icon { get; init; } = DialogIcon.Info;
    public string OkText { get; init; } = "OK";
    /// <summary>Null hides the Cancel button.</summary>
    public string? CancelText { get; init; }
    public double MaxDialogWidth { get; init; } = 420;
    /// <summary>Non-null shows a text box (e.g. reason for a case).</summary>
    public string? InputLabel { get; init; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OkCommand))]
    private string _input = "";

    public bool HasCancel => CancelText is not null;
    public bool HasInput => InputLabel is not null;
    public string IconGlyph => Icon switch
    {
        DialogIcon.Info => "i",
        DialogIcon.Warning => "!",
        DialogIcon.Error => "×",
        DialogIcon.Question => "?",
        _ => "",
    };

    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok() => Close(true);

    private bool CanOk() => !HasInput || !string.IsNullOrWhiteSpace(Input);

    [RelayCommand]
    private void Cancel() => Close(false);
}
