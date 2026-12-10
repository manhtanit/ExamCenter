using ExamCenter.Contracts;

namespace ExamCenter.Server.Data;

public sealed class Site
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>IANA id, e.g. "Asia/Ho_Chi_Minh". All times are stored in UTC and shown in this zone.</summary>
    public string TimeZoneId { get; set; } = "UTC";
}

public sealed class Room
{
    public Guid Id { get; set; }
    public string SiteCode { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class Workstation
{
    public string Id { get; set; } = "";
    public string SiteCode { get; set; } = "";
    public Guid RoomId { get; set; }
}

public sealed class StaffAccount
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string SiteCode { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public List<PermissionGrant> Grants { get; set; } = [];
}

public sealed class PermissionGrant
{
    public Guid Id { get; set; }
    public Guid StaffAccountId { get; set; }
    public string Permission { get; set; } = "";
    public string SiteCode { get; set; } = "";
    /// <summary>Null = whole site.</summary>
    public Guid? RoomId { get; set; }
}

public sealed class StaffSession
{
    public Guid Id { get; set; }
    public string TokenHash { get; set; } = "";
    public Guid StaffAccountId { get; set; }
    public string? WorkstationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
}

public sealed class Candidate
{
    public Guid Id { get; set; }
    public string TestingId { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string? NativeFirstName { get; set; }
    public string? NativeLastName { get; set; }
    public string? Phone { get; set; }
}

public sealed class Appointment
{
    public Guid Id { get; set; }
    public string SiteCode { get; set; } = "";
    public Guid RoomId { get; set; }
    public Room? Room { get; set; }
    public Guid CandidateId { get; set; }
    public Candidate? Candidate { get; set; }
    public string? Ccid { get; set; }
    public string RegId { get; set; } = "";
    public string Client { get; set; } = "";
    public string ExamCode { get; set; } = "";
    public string ExamTitle { get; set; } = "";
    public string ExamFormCode { get; set; } = "";
    public int LengthMinutes { get; set; }
    public string Language { get; set; } = "ENU";
    public DateTimeOffset StartsAt { get; set; }
    public bool Deliverable { get; set; } = true;
    public bool RequiresWorkstation { get; set; }
    public AppointmentStatus Status { get; set; }
    /// <summary>Optimistic concurrency: every state change increments it.</summary>
    public int Version { get; set; } = 1;
    public string? WorkstationId { get; set; }
    public Guid? PhotoEvidenceId { get; set; }
    public Guid? SignatureEvidenceId { get; set; }
    /// <summary>Comma separated admission steps confirmed at Admit (e.g. "1,2,3,4,5,6,7").</summary>
    public string VerifiedSteps { get; set; } = "";
}

public sealed class EvidenceFile
{
    public Guid Id { get; set; }
    public Guid AppointmentId { get; set; }
    public string Kind { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Audit trail: one row per state change or reported case. Never updated or deleted.</summary>
public sealed class AppointmentEvent
{
    public Guid Id { get; set; }
    public Guid AppointmentId { get; set; }
    public string Action { get; set; } = "";
    public AppointmentStatus FromStatus { get; set; }
    public AppointmentStatus ToStatus { get; set; }
    public Guid StaffAccountId { get; set; }
    public string? WorkstationId { get; set; }
    public Guid? RoomId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? Details { get; set; }
}

public sealed class IdempotencyRecord
{
    public string Key { get; set; } = "";
    public Guid StaffAccountId { get; set; }
    public string Route { get; set; } = "";
    public int StatusCode { get; set; }
    public string ResponseJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ExamForm
{
    public string Code { get; set; } = "";
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public int DurationMinutes { get; set; }
    public bool IsReady { get; set; } = true;
    /// <summary>ExamContentDto as JSON.</summary>
    public string ContentJson { get; set; } = "";
    /// <summary>Folder under the content root that holds the media files.</summary>
    public string MediaFolder { get; set; } = "";
}

public sealed class ExamAttempt
{
    public Guid Id { get; set; }
    public Guid AppointmentId { get; set; }
    public string ExamFormCode { get; set; } = "";
    public int ExamFormVersion { get; set; }
    public string? WorkstationId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public bool IsSubmitted { get; set; }
}

public sealed class AttemptAnswer
{
    public Guid AttemptId { get; set; }
    public string QuestionId { get; set; } = "";
    public string Value { get; set; } = "";
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
