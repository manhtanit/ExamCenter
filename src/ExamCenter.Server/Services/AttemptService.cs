using System.Text.Json;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

public sealed class AttemptService(ExamCenterDb db, StaffContext staff, TimeProvider clock, ServerOptions options)
{
    public async Task<AttemptDto> GetAsync(Guid id)
    {
        var (attempt, appointment) = await LoadAsync(id);
        await FinalizeIfExpiredAsync(attempt, appointment);
        var form = await FormAsync(attempt);
        var content = JsonSerializer.Deserialize<ExamContentDto>(form.ContentJson, ApiJson.Options)!;
        if (attempt.ExamFormCode == ReadinessSample.FormCode) content = content with { Title = ReadinessSample.Title };
        var answers = await db.Answers.AsNoTracking().Where(x => x.AttemptId == id)
            .Select(x => new AttemptAnswerDto(x.QuestionId, x.Value, x.Revision)).ToListAsync();
        return new AttemptDto(
            attempt.Id, attempt.AppointmentId, $"{appointment.Candidate!.FirstName} {appointment.Candidate.LastName}",
            attempt.IsSubmitted ? "SUBMITTED" : "OPEN", clock.GetUtcNow(), attempt.ExpiresAt, attempt.SubmittedAt,
            attempt.ExamFormVersion, content, answers);
    }

    /// <summary>Saves one answer. Revisions only move forward, so a resent or out-of-order write is harmless.</summary>
    public async Task<SaveAnswerResponse> SaveAnswerAsync(Guid id, string questionId, SaveAnswerRequest req)
    {
        var (attempt, appointment) = await LoadAsync(id, tracking: true);
        await FinalizeIfExpiredAsync(attempt, appointment);
        if (attempt.IsSubmitted)
            throw new ApiException(409, ErrorCodes.AttemptClosed, "This test has been submitted. Answers can no longer be changed.");

        var isCheckpoint = attempt.ExamFormCode == ReadinessSample.FormCode && questionId == ReadinessSample.CheckpointId;
        if (!isCheckpoint)
        {
            var form = await FormAsync(attempt);
            var content = JsonSerializer.Deserialize<ExamContentDto>(form.ContentJson, ApiJson.Options)!;
            if (!content.Sections.SelectMany(s => s.Questions).Any(q => q.Id == questionId)) throw ApiException.NotFound("Question");
        }
        if (req.Value.Length > (isCheckpoint ? 150_000 : 20_000)) throw ApiException.Validation("The answer is too long.");
        var lastScreenIndex = attempt.ExamFormVersion switch
        {
            ReadinessSample.LegacyFormVersion => ReadinessSample.LegacyLastScreenIndex,
            ReadinessSample.PreviousFormVersion => ReadinessSample.PreviousLastScreenIndex,
            _ => ReadinessSample.LastScreenIndex,
        };
        var screenIndex = isCheckpoint ? ReadinessScreenIndex(req.Value, lastScreenIndex) : -1;

        var now = clock.GetUtcNow();
        var row = await db.Answers.FirstOrDefaultAsync(x => x.AttemptId == id && x.QuestionId == questionId);
        if (isCheckpoint && row is not null && req.Revision > row.Revision)
        {
            var previousScreen = ReadinessScreenIndex(row.Value, lastScreenIndex);
            var readingBack = attempt.ExamFormVersion >= ReadinessSample.ReadingReviewFormVersion &&
                previousScreen <= ReadinessSample.LastReadingScreenIndex &&
                screenIndex >= ReadinessSample.FirstReadingScreenIndex && screenIndex == previousScreen - 1;
            if (screenIndex < previousScreen && !readingBack)
                throw new ApiException(409, ErrorCodes.VersionConflict, "The practice test has already moved past this screen. Reopen the attempt to continue.");
        }
        if (row is null)
        {
            row = new AttemptAnswer { AttemptId = id, QuestionId = questionId, Value = req.Value, Revision = req.Revision, UpdatedAt = now };
            db.Answers.Add(row);
        }
        else if (req.Revision > row.Revision)
        {
            row.Value = req.Value;
            row.Revision = req.Revision;
            row.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        return new SaveAnswerResponse(questionId, row.Revision, row.UpdatedAt);
    }

    private static int ReadinessScreenIndex(string value, int lastScreenIndex)
    {
        try
        {
            using var state = JsonDocument.Parse(value);
            if (state.RootElement.ValueKind == JsonValueKind.Object &&
                state.RootElement.TryGetProperty("index", out var index) &&
                index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out var screen) &&
                screen >= 0 && screen <= lastScreenIndex &&
                state.RootElement.TryGetProperty("drafts", out var drafts) && drafts.ValueKind == JsonValueKind.Object &&
                state.RootElement.TryGetProperty("entered", out var entered) && entered.ValueKind == JsonValueKind.Number &&
                entered.TryGetInt64(out var enteredAt) && enteredAt > 0)
                return screen;
        }
        catch (JsonException) { }
        throw ApiException.Validation("Invalid readiness test progress.");
    }

    public async Task<SubmitResponse> SubmitAsync(Guid id)
    {
        var (attempt, appointment) = await LoadAsync(id, tracking: true);
        if (!attempt.IsSubmitted)
        {
            var expired = attempt.ExpiresAt <= clock.GetUtcNow();
            Close(attempt, appointment, expired ? "EXPIRED" : "SUBMIT", expired ? attempt.ExpiresAt : clock.GetUtcNow(), staff.StaffId);
            await db.SaveChangesAsync();
        }
        return new SubmitResponse(attempt.Id, "SUBMITTED", attempt.SubmittedAt!.Value);
    }

    public async Task<(string Path, string ContentType)> AssetAsync(Guid id, string name)
    {
        var (attempt, _) = await LoadAsync(id);
        if (name.Contains('/') || name.Contains('\\') || name.Contains("..")) throw ApiException.NotFound("Asset");
        var form = await FormAsync(attempt);
        var path = Path.Combine(options.ContentRoot, form.MediaFolder, name);
        if (!File.Exists(path)) throw ApiException.NotFound("Asset");
        var type = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream",
        };
        return (path, type);
    }

    /// <summary>Closes every attempt whose time is up, keeping only the answers already saved. Used by <see cref="ExpiryWorker"/>.</summary>
    public static async Task<int> FinalizeExpiredAsync(ExamCenterDb db, DateTimeOffset now)
    {
        var due = await db.Attempts.Where(a => !a.IsSubmitted && a.ExpiresAt <= now).ToListAsync();
        foreach (var attempt in due)
        {
            var appointment = await db.Appointments.FirstAsync(a => a.Id == attempt.AppointmentId);
            Close(db, attempt, appointment, "EXPIRED", attempt.ExpiresAt, Guid.Empty, now);
        }
        if (due.Count > 0) await db.SaveChangesAsync();
        return due.Count;
    }

    private async Task FinalizeIfExpiredAsync(ExamAttempt attempt, Appointment appointment)
    {
        if (attempt.IsSubmitted || attempt.ExpiresAt > clock.GetUtcNow()) return;
        var tracked = await db.Attempts.FirstAsync(a => a.Id == attempt.Id);
        var trackedAppt = await db.Appointments.FirstAsync(a => a.Id == appointment.Id);
        Close(tracked, trackedAppt, "EXPIRED", tracked.ExpiresAt, staff.StaffId);
        await db.SaveChangesAsync();
        attempt.IsSubmitted = true;
        attempt.SubmittedAt = tracked.SubmittedAt;
    }

    private void Close(ExamAttempt attempt, Appointment appointment, string action, DateTimeOffset at, Guid by) =>
        Close(db, attempt, appointment, action, at, by, clock.GetUtcNow());

    private static void Close(ExamCenterDb db, ExamAttempt attempt, Appointment appointment, string action, DateTimeOffset at, Guid by, DateTimeOffset now)
    {
        attempt.IsSubmitted = true;
        attempt.SubmittedAt = at;
        if (appointment.Status == AppointmentStatus.Started)
        {
            appointment.Status = AppointmentStatus.Submitted;
            appointment.Version += 1;
            db.Events.Add(new AppointmentEvent
            {
                Id = Guid.NewGuid(), AppointmentId = appointment.Id, Action = action,
                FromStatus = AppointmentStatus.Started, ToStatus = AppointmentStatus.Submitted,
                StaffAccountId = by, WorkstationId = attempt.WorkstationId, RoomId = appointment.RoomId, OccurredAt = now,
                Details = JsonSerializer.Serialize(new { attempt = attempt.Id }),
            });
        }
    }

    private async Task<(ExamAttempt, Appointment)> LoadAsync(Guid id, bool tracking = false)
    {
        var attempts = tracking ? db.Attempts : db.Attempts.AsNoTracking();
        var attempt = await attempts.FirstOrDefaultAsync(a => a.Id == id) ?? throw ApiException.NotFound("Test attempt");
        var appts = tracking ? db.Appointments : db.Appointments.AsNoTracking();
        var appointment = await appts.Include(a => a.Candidate).FirstAsync(a => a.Id == attempt.AppointmentId);
        if (appointment.SiteCode != staff.SiteCode || !staff.Has(Permissions.DeliveryRead, appointment.RoomId))
            throw ApiException.NotFound("Test attempt");
        return (attempt, appointment);
    }

    private async Task<ExamForm> FormAsync(ExamAttempt attempt) =>
        await db.ExamForms.AsNoTracking().FirstAsync(f => f.Code == attempt.ExamFormCode && f.Version == attempt.ExamFormVersion);
}

/// <summary>Locks attempts whose time is up even when no client is connected.</summary>
public sealed class ExpiryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ExpiryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ExamCenterDb>();
                var closed = await AttemptService.FinalizeExpiredAsync(db, clock.GetUtcNow());
                if (closed > 0) log.LogInformation("Closed {Count} expired test attempts", closed);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "Expiry check failed");
            }
        }
    }
}
