using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

public sealed class AuthService(ExamCenterDb db, ServerOptions options, TimeProvider clock)
{
    public async Task<SessionDto> LoginAsync(LoginRequest req)
    {
        var username = (req.Username ?? "").Trim();
        var staff = await db.Staff.Include(s => s.Grants).FirstOrDefaultAsync(s => s.Username == username && s.IsActive);
        // Same message for unknown user and wrong password.
        if (staff is null || !PasswordHasher.Verify(req.Password ?? "", staff.PasswordHash))
            throw new ApiException(401, ErrorCodes.InvalidCredentials, "The user name or password is incorrect.");

        if (req.WorkstationId is { Length: > 0 } ws && !await db.Workstations.AnyAsync(w => w.Id == ws && w.SiteCode == staff.SiteCode))
            throw ApiException.Validation($"Workstation {ws} is not registered at this test center.");

        var token = TokenHasher.NewToken();
        var now = clock.GetUtcNow();
        var session = new StaffSession
        {
            Id = Guid.NewGuid(), TokenHash = TokenHasher.Hash(token), StaffAccountId = staff.Id,
            WorkstationId = string.IsNullOrWhiteSpace(req.WorkstationId) ? null : req.WorkstationId,
            CreatedAt = now, ExpiresAt = now + options.SessionLifetime,
        };
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        var site = await db.Sites.AsNoTracking().FirstAsync(s => s.Code == staff.SiteCode);
        WorkstationDto? workstation = null;
        if (session.WorkstationId is { } wsId)
        {
            var station = await db.Workstations.AsNoTracking().FirstAsync(w => w.Id == wsId);
            var room = await db.Rooms.AsNoTracking().FirstAsync(r => r.Id == station.RoomId);
            workstation = new WorkstationDto(station.Id, room.Id, room.Name);
        }
        return new SessionDto(
            token, staff.Username, staff.DisplayName, site.Code, site.Name, site.TimeZoneId,
            staff.Grants.Select(g => new PermissionDto(g.Permission, g.RoomId)).ToList(),
            StaffContext.AreasFor(staff.Grants), session.ExpiresAt, workstation);
    }

    public async Task LogoutAsync(Guid sessionId)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session is null || session.EndedAt is not null) return;
        session.EndedAt = clock.GetUtcNow();
        await db.SaveChangesAsync();
    }

    /// <summary>Resolves a bearer token to a live session; null when missing, unknown, ended or expired.</summary>
    public async Task<(StaffSession, StaffAccount)?> ResolveAsync(string token)
    {
        var hash = TokenHasher.Hash(token);
        var now = clock.GetUtcNow();
        var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.TokenHash == hash && s.EndedAt == null);
        if (session is null || session.ExpiresAt <= now) return null;
        var staff = await db.Staff.AsNoTracking().Include(s => s.Grants).FirstOrDefaultAsync(s => s.Id == session.StaffAccountId && s.IsActive);
        return staff is null ? null : (session, staff);
    }
}

/// <summary>Endpoint filter: requires "Authorization: Bearer &lt;token&gt;" and fills <see cref="StaffContext"/>.</summary>
public sealed class StaffAuthFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var header = http.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new ApiException(401, ErrorCodes.Unauthorized, "Your session has ended. Sign in again.");

        var auth = http.RequestServices.GetRequiredService<AuthService>();
        var resolved = await auth.ResolveAsync(header[prefix.Length..].Trim())
                       ?? throw new ApiException(401, ErrorCodes.Unauthorized, "Your session has ended. Sign in again.");
        http.RequestServices.GetRequiredService<StaffContext>().Set(resolved.Item1, resolved.Item2);
        return await next(ctx);
    }
}
