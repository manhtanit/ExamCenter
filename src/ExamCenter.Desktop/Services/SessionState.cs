using System.Globalization;
using ExamCenter.Contracts;

namespace ExamCenter.Desktop.Services;

/// <summary>The signed-in staff member, shared by both areas.</summary>
public sealed class SessionState
{
    public SessionDto? Current { get; private set; }
    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Local;

    public void Start(SessionDto session)
    {
        Current = session;
        try { Zone = TimeZoneInfo.FindSystemTimeZoneById(session.TimeZoneId); }
        catch (TimeZoneNotFoundException) { Zone = TimeZoneInfo.Local; }
    }

    public void End() => Current = null;

    public string Username => Current?.Username ?? "";
    public string SiteCode => Current?.SiteCode ?? "";

    public bool Has(string permission, Guid? roomId = null) =>
        Current?.Permissions.Any(p => p.Permission == permission && (p.RoomId == null || p.RoomId == roomId)) == true;

    public bool HasArea(string area) => Current?.Areas.Contains(area) == true;

    /// <summary>Now, in the test center's time zone.</summary>
    public DateTime SiteNow => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime;

    public static DateTime ParseLocal(string localStart) =>
        DateTime.ParseExact(localStart, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
}

public static class Formats
{
    public static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    /// <summary>"3:00 PM"</summary>
    public static string Time(DateTime t) => t.ToString("h:mm tt", En);

    /// <summary>"2:00pm" (Schedule grid labels)</summary>
    public static string HourLabel(int hour) => new DateTime(2000, 1, 1, hour, 0, 0).ToString("h:mmtt", En).ToLowerInvariant();

    /// <summary>"Friday, November 20, 2026 at 3:45 PM"</summary>
    public static string Long(DateTime t) => t.ToString("dddd, MMMM d, yyyy", En) + " at " + Time(t);

    public static string Date(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
