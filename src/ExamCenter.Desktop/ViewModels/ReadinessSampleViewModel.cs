using System.Text.Json;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

public sealed class ReadinessSampleViewModel(ApiClient api, DialogService dialogs, Guid attemptId) : WindowViewModel
{
    private readonly SemaphoreSlim _requests = new(1);
    private int _revision;
    private bool _submitted;

    public async Task<object?> HandleAsync(string action, JsonElement state)
    {
        await _requests.WaitAsync();
        try
        {
            if (IsClosed) return null;
            switch (action)
            {
                case "load":
                    var attempt = await api.AttemptAsync(attemptId);
                    var saved = attempt.Answers.SingleOrDefault(answer => answer.QuestionId == ReadinessSample.CheckpointId);
                    _revision = saved?.Revision ?? 0;
                    _submitted = attempt.Status == "SUBMITTED";
                    return new
                    {
                        state = saved is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(saved.Value),
                        remainingMilliseconds = (attempt.ExpiresAt - attempt.ServerNow).TotalMilliseconds,
                        submitted = _submitted,
                    };
                case "checkpoint":
                    if (state.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("The practice state is invalid.");
                    var result = await api.SaveAnswerAsync(attemptId, ReadinessSample.CheckpointId, state.GetRawText(), _revision + 1);
                    _revision = result.Revision;
                    return null;
                case "finish":
                    await api.SubmitAsync(attemptId);
                    _submitted = true;
                    return null;
                case "close":
                    Close(_submitted);
                    return null;
                default:
                    throw new InvalidOperationException("Unknown practice command.");
            }
        }
        finally
        {
            _requests.Release();
        }
    }

    protected override bool CanClose() => _submitted || dialogs.Confirm(
        Area.Dm, "Return to Delivery Manager?",
        "You can reopen this attempt from Delivery Manager while time remains.",
        okText: "Return");
}
