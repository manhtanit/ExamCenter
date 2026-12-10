using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public enum TestScreen { Loading, Section, Review, Submitted, Error }

public sealed partial class OptionVm(QuestionVm owner, int index, string text) : ObservableObject
{
    public int Index { get; } = index;
    public string Letter { get; } = ((char)('A' + index)).ToString();
    public string Text { get; } = text;
    public string GroupName => owner.Id;

    public bool IsSelected
    {
        get => owner.Value == Index.ToString();
        set { if (value) owner.Value = Index.ToString(); }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

public sealed partial class QuestionVm : ObservableObject
{
    private readonly Action<QuestionVm> _changed;
    private bool _loading;

    public QuestionVm(ExamQuestionDto dto, Action<QuestionVm> changed)
    {
        Dto = dto;
        _changed = changed;
        Options = (dto.Options ?? []).Select((o, i) => new OptionVm(this, i, o)).ToList();
    }

    public ExamQuestionDto Dto { get; }
    public string Id => Dto.Id;
    public string Prompt => Dto.Prompt;
    public IReadOnlyList<OptionVm> Options { get; }
    public bool IsChoice => Dto.Kind is "choice" or "topic";
    public bool IsShort => Dto.Kind == "short";
    public bool IsLongText => Dto.Kind is "text" or "essay";
    public bool HasWordCount => Dto.Kind == "essay";
    public int Revision { get; set; }
    public int SavedRevision { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WordCount), nameof(WordCountText), nameof(IsAnswered))]
    private string _value = "";

    [ObservableProperty] private bool _isLocked;

    public bool IsAnswered => !string.IsNullOrWhiteSpace(Value);
    public int WordCount => string.IsNullOrWhiteSpace(Value) ? 0 : Regex.Matches(Value.Trim(), @"\S+").Count;
    public string WordCountText => Dto.WordTarget is { } t ? $"{WordCount} words · target {t}" : $"{WordCount} words";

    public void Load(string value, int revision)
    {
        _loading = true;
        Value = value;
        Revision = SavedRevision = revision;
        _loading = false;
        foreach (var o in Options) o.Refresh();
    }

    partial void OnValueChanged(string value)
    {
        foreach (var o in Options) o.Refresh();
        if (_loading) return;
        Revision++;
        _changed(this);
    }
}

public sealed partial class SectionVm(ExamSectionDto dto, IReadOnlyList<QuestionVm> questions) : ObservableObject
{
    public ExamSectionDto Dto { get; } = dto;
    public int Number => Dto.Number;
    public string Name => Dto.Name;
    public string Label => $"Section {Dto.Number} / {Dto.Skill}";
    public string Instruction => Dto.Instruction;
    public string? Passage => Dto.Passage;
    public bool HasPassage => !string.IsNullOrWhiteSpace(Dto.Passage);
    public bool HasAudio => Dto.Audio is not null;
    public IReadOnlyList<QuestionVm> Questions { get; } = questions;
    public bool IsAnswered => Questions.All(q => q.IsAnswered);
    public string ReviewText => IsAnswered ? "Answered" : Questions.Any(q => q.IsAnswered) ? "Partly answered" : "Not answered";

    [ObservableProperty] private bool _isCurrent;
    [ObservableProperty] private Uri? _audioSource;
    [ObservableProperty] private string _audioError = "";

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsAnswered));
        OnPropertyChanged(nameof(ReviewText));
    }
}

/// <summary>
/// Full-screen test for one attempt. Answers save per question (debounced) and before changing section or submitting;
/// the server's deadline drives the timer; when time is up everything locks on the saved answers.
/// </summary>
public sealed partial class TestViewModel : WindowViewModel
{
    private readonly ApiClient _api;
    private readonly DialogService _dialogs;
    private readonly Guid _attemptId;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly HashSet<QuestionVm> _dirty = [];
    private TimeSpan _serverOffset;
    private DateTimeOffset _expiresAt;
    private bool _proctorExit;
    private Task? _saveTask;

    public TestViewModel(ApiClient api, DialogService dialogs, Guid attemptId)
    {
        _api = api;
        _dialogs = dialogs;
        _attemptId = attemptId;
        _clock.Tick += async (_, _) => await TickAsync();
        _saveTimer.Tick += async (_, _) => await SaveOnceAsync();
    }

    public ObservableCollection<SectionVm> Sections { get; } = [];

    [ObservableProperty] private string _examTitle = "Loading…";
    [ObservableProperty] private string _candidateName = "";
    [ObservableProperty] private string _timeRemaining = "--:--:--";
    [ObservableProperty] private bool _isTimeLow;
    [ObservableProperty] private TestScreen _screen = TestScreen.Loading;
    [ObservableProperty] private bool _isConfirmingSubmit;
    [ObservableProperty] private string _saveError = "";
    [ObservableProperty] private string _submittedText = "";
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFirstSection), nameof(IsLastSection))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    private SectionVm? _currentSection;

    public bool IsFirstSection => CurrentSection == Sections.FirstOrDefault();
    public bool IsLastSection => CurrentSection == Sections.LastOrDefault();
    public int AnsweredCount => Sections.Count(s => s.IsAnswered);
    public string ProgressText => $"{AnsweredCount} of {Sections.Count} sections answered";
    public string SubmitPrompt => $"You have answered {AnsweredCount} of {Sections.Count} sections. After you submit, you cannot change your answers.";

    protected override async void OnLoaded() => await LoadAsync();

    protected override void OnClosed()
    {
        _clock.Stop();
        _saveTimer.Stop();
        // Exam media must not stay on the workstation after the test.
        try { Directory.Delete(Path.Combine(AppSettings.DataRoot, "cache", _attemptId.ToString("N")), recursive: true); }
        catch (Exception) { /* MediaElement may still hold the file; removed next time */ }
    }

    /// <summary>The candidate cannot close the window; it closes after submission or through the proctor exit.</summary>
    protected override bool CanClose() => Screen is TestScreen.Submitted or TestScreen.Error || _proctorExit;

    private async Task LoadAsync()
    {
        try
        {
            var before = DateTimeOffset.UtcNow;
            var attempt = await _api.AttemptAsync(_attemptId);
            _serverOffset = attempt.ServerNow - before;
            _expiresAt = attempt.ExpiresAt;
            ExamTitle = attempt.Content.Title;
            CandidateName = attempt.CandidateName;

            var saved = attempt.Answers.ToDictionary(a => a.QuestionId);
            foreach (var s in attempt.Content.Sections.OrderBy(s => s.Number))
            {
                var questions = s.Questions.Select(q =>
                {
                    var vm = new QuestionVm(q, OnAnswerChanged);
                    if (saved.TryGetValue(q.Id, out var a)) vm.Load(a.Value, a.Revision);
                    return vm;
                }).ToList();
                Sections.Add(new SectionVm(s, questions));
            }
            OnPropertyChanged(nameof(ProgressText));

            if (attempt.Status == "SUBMITTED")
            {
                ShowSubmitted(timeUp: false);
                return;
            }
            await GoToAsync(Sections[0]);
            _clock.Start();
            await TickAsync();
        }
        catch (Exception ex)
        {
            ErrorText = $"The test could not be opened. {ex.Message}";
            Screen = TestScreen.Error;
        }
    }

    // ---------- Navigation ----------

    [RelayCommand]
    private async Task SelectSectionAsync(SectionVm section) => await GoToAsync(section);

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private async Task PreviousAsync()
    {
        if (Screen == TestScreen.Review) { await GoToAsync(Sections[^1]); return; }
        var i = Sections.IndexOf(CurrentSection!);
        if (i > 0) await GoToAsync(Sections[i - 1]);
    }

    private bool CanPrevious() => Screen == TestScreen.Review || !IsFirstSection;

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        var i = Sections.IndexOf(CurrentSection!);
        if (i < Sections.Count - 1) await GoToAsync(Sections[i + 1]);
    }

    private bool CanNext() => Screen == TestScreen.Section && !IsLastSection;

    [RelayCommand]
    private async Task ReviewAsync()
    {
        await FlushAsync();
        foreach (var s in Sections) s.Refresh();
        OnPropertyChanged(nameof(ProgressText));
        if (CurrentSection is not null) CurrentSection.IsCurrent = false;
        Screen = TestScreen.Review;
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void AskSubmit()
    {
        OnPropertyChanged(nameof(SubmitPrompt));
        IsConfirmingSubmit = true;
    }

    [RelayCommand]
    private void CancelSubmit() => IsConfirmingSubmit = false;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        IsConfirmingSubmit = false;
        if (!await FlushAsync())
        {
            SaveError = "Some answers have not been saved yet. Check the connection, then submit again.";
            return;
        }
        try
        {
            await _api.SubmitAsync(_attemptId);
            ShowSubmitted(timeUp: false);
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            SaveError = $"The test could not be submitted. {ex.Message} Try again.";
        }
    }

    /// <summary>Close after submission (proctor), or the proctor exit (Ctrl+Shift+F12) which leaves the attempt open.</summary>
    [RelayCommand]
    private async Task CloseTestAsync()
    {
        if (Screen is TestScreen.Submitted or TestScreen.Error) { Close(true); return; }
        if (!_dialogs.Confirm(Area.Dm, "Proctor exit",
                "Close the test window without submitting? Saved answers are kept and the candidate can continue later until the time runs out.",
                okText: "Close test", icon: DialogIcon.Warning))
            return;
        await FlushAsync();
        _proctorExit = true;
        Close(false);
    }

    private async Task GoToAsync(SectionVm section)
    {
        await FlushAsync();
        if (CurrentSection is not null)
        {
            CurrentSection.IsCurrent = false;
            CurrentSection.Refresh();
        }
        CurrentSection = section;
        section.IsCurrent = true;
        Screen = TestScreen.Section;
        OnPropertyChanged(nameof(ProgressText));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        if (section.HasAudio && section.AudioSource is null) await LoadAudioAsync(section);
    }

    private async Task LoadAudioAsync(SectionVm section)
    {
        try
        {
            var folder = Path.Combine(AppSettings.DataRoot, "cache", _attemptId.ToString("N"));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, section.Dto.Audio!);
            if (!File.Exists(path))
            {
                var tmp = path + ".tmp";
                await File.WriteAllBytesAsync(tmp, await _api.AttemptAssetAsync(_attemptId, section.Dto.Audio!));
                File.Move(tmp, path, overwrite: true);
            }
            section.AudioSource = new Uri(path);
            section.AudioError = "";
        }
        catch (Exception ex)
        {
            section.AudioError = $"The recording could not be loaded. Ask the proctor for help. ({ex.Message})";
        }
    }

    // ---------- Saving ----------

    private void OnAnswerChanged(QuestionVm q)
    {
        _dirty.Add(q);
        _saveTimer.Stop();
        _saveTimer.Start();
        CurrentSection?.Refresh();
        OnPropertyChanged(nameof(ProgressText));
    }

    /// <summary>Saves all pending answers now. Returns false if any could not be confirmed by the server.</summary>
    private async Task<bool> FlushAsync()
    {
        _saveTimer.Stop();
        // Wait for a save already in flight, then keep saving until nothing is dirty or a save fails.
        for (var attempt = 0; attempt < 5 && _dirty.Count > 0; attempt++)
        {
            await SaveOnceAsync();
            if (SaveError.Length > 0) break;
        }
        if (_saveTask is { IsCompleted: false } running) await running;
        return _dirty.Count == 0;
    }

    /// <summary>One save pass; concurrent callers share the pass that is already running.</summary>
    private Task SaveOnceAsync()
    {
        _saveTimer.Stop();
        if (_saveTask is { IsCompleted: false } running) return running.ContinueWith(_ => SaveOnceAsync(), TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();
        _saveTask = SaveDirtyAsync();
        return _saveTask;
    }

    private async Task SaveDirtyAsync()
    {
        if (_dirty.Count == 0) return;
        try
        {
            foreach (var q in _dirty.ToList())
            {
                var revision = q.Revision;
                try
                {
                    var res = await _api.SaveAnswerAsync(_attemptId, q.Id, q.Value, revision);
                    q.SavedRevision = res.Revision;
                    if (q.Revision == revision) _dirty.Remove(q);
                }
                catch (ApiCallException ex) when (ex.Error.Code == ErrorCodes.AttemptClosed)
                {
                    _dirty.Clear();
                    ShowSubmitted(timeUp: true);
                    return;
                }
            }
            SaveError = "";
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException)
        {
            SaveError = "Your latest answer has not been saved yet. Retrying…";
            _saveTimer.Interval = TimeSpan.FromSeconds(3);
            if (Screen != TestScreen.Submitted) _saveTimer.Start();
            return;
        }
        _saveTimer.Interval = TimeSpan.FromMilliseconds(700);
        if (_dirty.Count > 0 && Screen != TestScreen.Submitted) _saveTimer.Start();
    }

    // ---------- Timer ----------

    private async Task TickAsync()
    {
        var left = _expiresAt - (DateTimeOffset.UtcNow + _serverOffset);
        if (left <= TimeSpan.Zero)
        {
            TimeRemaining = "00:00:00";
            _clock.Stop();
            await TimeUpAsync();
            return;
        }
        TimeRemaining = $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}";
        IsTimeLow = left < TimeSpan.FromMinutes(5);
    }

    private async Task TimeUpAsync()
    {
        foreach (var q in Sections.SelectMany(s => s.Questions)) q.IsLocked = true;
        await FlushAsync();
        try { await _api.SubmitAsync(_attemptId); }
        catch (Exception) { /* the server closes the attempt at its deadline anyway */ }
        ShowSubmitted(timeUp: true);
    }

    private void ShowSubmitted(bool timeUp)
    {
        _clock.Stop();
        _saveTimer.Stop();
        IsConfirmingSubmit = false;
        foreach (var q in Sections.SelectMany(s => s.Questions)) q.IsLocked = true;
        if (CurrentSection is not null) CurrentSection.IsCurrent = false;
        SubmittedText = timeUp
            ? "Time is up. Your saved answers have been submitted. Please wait for the proctor."
            : "Your answers have been submitted. Please wait for the proctor.";
        Screen = TestScreen.Submitted;
    }
}
