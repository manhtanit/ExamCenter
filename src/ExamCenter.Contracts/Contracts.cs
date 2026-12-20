namespace ExamCenter.Contracts;

/// <summary>Appointment lifecycle. Wire names are the upper-case constants (SCHEDULED…).</summary>
public enum AppointmentStatus
{
    Scheduled,
    Admitted,
    Present,
    Started,
    Submitted,
    Archived,
}

public static class AppointmentStatusText
{
    /// <summary>Label shown in the desktop app ("Prepared", "Admitted", …).</summary>
    public static string Label(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Scheduled => "Prepared",
        AppointmentStatus.Admitted => "Admitted",
        AppointmentStatus.Present => "Present",
        AppointmentStatus.Started => "Started",
        AppointmentStatus.Submitted => "Submitted",
        _ => status.ToString(),
    };
}

public static class Permissions
{
    public const string AdmissionsRead = "admissions.read";
    public const string AdmissionsAdmit = "admissions.admit";
    public const string AdmissionsRevoke = "admissions.revoke";
    public const string AdmissionsPhone = "admissions.phone";
    public const string DeliveryRead = "delivery.read";
    public const string DeliveryMarkPresent = "delivery.mark-present";
    public const string DeliveryStart = "delivery.start";
}

public static class Areas
{
    public const string Admissions = "AM";
    public const string Delivery = "DM";
}

public static class EvidenceKinds
{
    public const string Photo = "photo";
    public const string Signature = "signature";
}

// ---------- Auth ----------

public sealed record LoginRequest(string Username, string Password, string? WorkstationId);

public sealed record PermissionDto(string Permission, Guid? RoomId);

public sealed record SessionDto(
    string Token,
    string Username,
    string DisplayName,
    string SiteCode,
    string SiteName,
    string TimeZoneId,
    IReadOnlyList<PermissionDto> Permissions,
    IReadOnlyList<string> Areas,
    DateTimeOffset ExpiresAt,
    WorkstationDto? Workstation);

// ---------- Rooms / workstations ----------

public sealed record RoomDto(Guid Id, string Code, string Name);

public sealed record WorkstationDto(string Id, Guid RoomId, string RoomName);

// ---------- Appointments ----------

public sealed record AppointmentDto(
    Guid Id,
    DateTimeOffset StartsAt,
    string LocalStart,           // site-local "yyyy-MM-ddTHH:mm"
    string CandidateFirstName,
    string CandidateLastName,
    string? NativeFirstName,
    string? NativeLastName,
    string TestingId,
    string? Ccid,
    string RegId,
    string Client,
    string ExamCode,
    string ExamTitle,
    int LengthMinutes,
    string Language,
    bool Deliverable,
    AppointmentStatus Status,
    Guid RoomId,
    string RoomName,
    string? WorkstationId,
    Guid? PhotoEvidenceId,
    int Version);

public sealed record AppointmentDetailDto(
    AppointmentDto Appointment,
    string? Phone,
    IReadOnlyList<int> VerifiedSteps,
    Guid? SignatureEvidenceId,
    Guid? AttemptId);

public sealed record CreateCandidateAppointmentRequest(string FirstName, string LastName, string? Phone,
    string? Ccid, string RegId, string Date, string Time, string RoomCode);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>Number of appointments per site-local date and hour (Schedule grid).</summary>
public sealed record HourCountDto(string Date, int Hour, int Count);

public sealed record EvidenceDto(Guid EvidenceId, string Kind, string ContentType, long Size);

public sealed record AdmitRequest(
    int ExpectedVersion,
    IReadOnlyList<int> CompletedSteps,
    bool IdVerified,
    bool SignatureMatched,
    Guid PhotoEvidenceId,
    Guid SignatureEvidenceId);

public sealed record AdmitChecklistRequest(int ExpectedVersion, IReadOnlyList<int> CompletedSteps);

public sealed record VersionedRequest(int ExpectedVersion);

public sealed record StartRequest(int ExpectedVersion, string? WorkstationId);

public sealed record StartResponse(Guid AttemptId, string ExamFormCode, int ExamFormVersion, DateTimeOffset ExpiresAt, AppointmentDto Appointment);
public sealed record DirectAdmissionResponse(StartResponse? StartedTest);

public sealed record ReportCaseRequest(string Reason);

public sealed record CaseDto(Guid CaseId, Guid AppointmentId, string Reason, DateTimeOffset CreatedAt);

// ---------- Test attempts ----------

public static class ReadinessSample
{
    // Stored form identifier shared by existing appointments and attempts.
    public const string FormCode = "B1-READINESS-SAMPLE";
    public const string ExamCode = "B2-READINESS";
    public const int LegacyFormVersion = 1;
    public const int PreviousFormVersion = 2;
    public const int ReadingReviewFormVersion = 4;
    public const int FormVersion = ReadingReviewFormVersion;
    public const string Title = "Readiness Sample Test B2";
    public const int DurationMinutes = 120;
    public const string CheckpointId = "readiness-checkpoint";
    public const int LegacyLastScreenIndex = 17;
    public const int PreviousLastScreenIndex = 19;
    public const int LastScreenIndex = 25;
    public const int FirstReadingScreenIndex = 3;
    public const int LastReadingScreenIndex = 12;
}

public sealed record ExamContentDto(string Title, int DurationMinutes, IReadOnlyList<ExamSectionDto> Sections);

public sealed record ExamSectionDto(
    string Id,
    int Number,
    string Skill,
    string Name,
    string Instruction,
    string? Audio,
    int? AudioPlayLimit,
    string? Passage,
    IReadOnlyList<ExamQuestionDto> Questions);

/// <summary>Kinds include "choice" (radio), "multi_choice" (checkboxes), "short" (one line), "text", "essay", and "topic".</summary>
public sealed record ExamQuestionDto(
    string Id,
    string Kind,
    string Prompt,
    IReadOnlyList<string>? Options,
    string? WordTarget,
    int? MinWords,
    int? MaxWords,
    int? SelectionCount = null);

public sealed record AttemptAnswerDto(string QuestionId, string Value, int Revision);

public sealed record AttemptDto(
    Guid Id,
    Guid AppointmentId,
    string CandidateName,
    string Status,               // "OPEN" | "SUBMITTED"
    DateTimeOffset ServerNow,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? SubmittedAt,
    int ExamFormVersion,
    ExamContentDto Content,
    IReadOnlyList<AttemptAnswerDto> Answers);

public sealed record SaveAnswerRequest(string Value, int Revision);

public sealed record SaveAnswerResponse(string QuestionId, int Revision, DateTimeOffset SavedAt);

public sealed record SubmitResponse(Guid AttemptId, string Status, DateTimeOffset SubmittedAt);

// ---------- Errors ----------

/// <summary>Body of every 4xx response. <c>Code</c> is stable; <c>Message</c> is shown to the user.</summary>
public sealed record ApiError(string Code, string Message, AppointmentDto? Current = null);

public static class ErrorCodes
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string VersionConflict = "version_conflict";
    public const string InvalidState = "invalid_state";
    public const string Validation = "validation";
    public const string ExamNotReady = "exam_not_ready";
    public const string AttemptClosed = "attempt_closed";
}

public static class ApiJson
{
    /// <summary>JSON settings used by both the API and the desktop client.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions Options = Create();

    public static void Configure(System.Text.Json.JsonSerializerOptions o)
    {
        o.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        o.PropertyNameCaseInsensitive = true;
        o.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.SnakeCaseUpper));
    }

    private static System.Text.Json.JsonSerializerOptions Create()
    {
        var o = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        Configure(o);
        return o;
    }
}
