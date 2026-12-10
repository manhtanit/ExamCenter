using System.Security.Cryptography;
using System.Text;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

public static class PasswordHasher
{
    private const int Iterations = 100_000;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256") return false;
        var iterations = int.Parse(parts[1]);
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public static class TokenHasher
{
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

/// <summary>The signed-in staff member of the current request (filled by <see cref="StaffAuthFilter"/>).</summary>
public sealed class StaffContext
{
    public Guid StaffId { get; private set; }
    public Guid SessionId { get; private set; }
    public string Username { get; private set; } = "";
    public string SiteCode { get; private set; } = "";
    public string? WorkstationId { get; private set; }
    public IReadOnlyList<PermissionGrant> Grants { get; private set; } = [];
    public bool IsAuthenticated { get; private set; }

    public void Set(StaffSession session, StaffAccount staff)
    {
        StaffId = staff.Id;
        SessionId = session.Id;
        Username = staff.Username;
        SiteCode = staff.SiteCode;
        WorkstationId = session.WorkstationId;
        Grants = staff.Grants;
        IsAuthenticated = true;
    }

    /// <summary>True when the permission is granted for the whole site or for this room.</summary>
    public bool Has(string permission, Guid? roomId = null) =>
        Grants.Any(g => g.Permission == permission && g.SiteCode == SiteCode && (g.RoomId == null || g.RoomId == roomId));

    /// <summary>True when the permission is granted anywhere on the site.</summary>
    public bool HasAny(string permission) => Grants.Any(g => g.Permission == permission && g.SiteCode == SiteCode);

    /// <summary>Rooms where the permission applies; null means every room of the site.</summary>
    public HashSet<Guid>? RoomsWith(string permission)
    {
        var grants = Grants.Where(g => g.Permission == permission && g.SiteCode == SiteCode).ToList();
        if (grants.Any(g => g.RoomId == null)) return null;
        return grants.Select(g => g.RoomId!.Value).ToHashSet();
    }

    public static IReadOnlyList<string> AreasFor(IEnumerable<PermissionGrant> grants)
    {
        var list = new List<string>();
        if (grants.Any(g => g.Permission == Permissions.AdmissionsRead)) list.Add(Areas.Admissions);
        if (grants.Any(g => g.Permission == Permissions.DeliveryRead)) list.Add(Areas.Delivery);
        return list;
    }
}
