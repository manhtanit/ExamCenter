using System.Security.Cryptography;
using System.Text.Json;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

/// <summary>Stores the response of a state change under (Idempotency-Key, staff) so a resend returns the same result.</summary>
public sealed class IdempotencyStore(ExamCenterDb db, TimeProvider clock)
{
    public async Task<IResult?> FindAsync(string? key, Guid staffId, string route)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var rec = await db.Idempotency.AsNoTracking().FirstOrDefaultAsync(r => r.Key == key && r.StaffAccountId == staffId);
        if (rec is null) return null;
        if (rec.Route != route) throw ApiException.Validation("This Idempotency-Key was already used for a different request.");
        return Results.Text(rec.ResponseJson, "application/json", statusCode: rec.StatusCode);
    }

    /// <summary>Adds the record to the current unit of work; it commits with the state change.</summary>
    public async Task SaveAsync(string? key, Guid staffId, string route, int status, object body)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        db.Idempotency.Add(new IdempotencyRecord
        {
            Key = key, StaffAccountId = staffId, Route = route, StatusCode = status,
            ResponseJson = JsonSerializer.Serialize(body, body.GetType(), ApiJson.Options), CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync();
    }
}

public sealed record StoredFile(string Key, string Sha256, long Size);

/// <summary>Private file store for photos and signatures. Files are only served through the API after a permission check.</summary>
public sealed class EvidenceStore(ServerOptions options)
{
    public async Task<StoredFile> SaveAsync(Stream body, string contentType)
    {
        using var buffer = new MemoryStream();
        await body.CopyToAsync(buffer);
        if (buffer.Length == 0) throw ApiException.Validation("The uploaded file is empty.");
        if (buffer.Length > options.MaxEvidenceBytes) throw ApiException.Validation("The uploaded file is too large.");
        var bytes = buffer.ToArray();
        if (!LooksLikeImage(bytes, contentType)) throw ApiException.Validation("The uploaded file is not a valid image.");

        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{(contentType == "image/png" ? ".png" : ".jpg")}";
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes);
        return new StoredFile(key, Convert.ToHexString(SHA256.HashData(bytes)), bytes.Length);
    }

    public Stream Open(string key)
    {
        var path = PathFor(key);
        if (!File.Exists(path)) throw ApiException.NotFound("Evidence file");
        return File.OpenRead(path);
    }

    private string PathFor(string key)
    {
        var root = Path.GetFullPath(options.EvidenceRoot);
        var full = Path.GetFullPath(Path.Combine(root, key));
        if (!full.StartsWith(root, StringComparison.Ordinal)) throw ApiException.Validation("Invalid evidence key.");
        return full;
    }

    private static bool LooksLikeImage(byte[] b, string contentType) => contentType switch
    {
        "image/png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        "image/jpeg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8,
        _ => false,
    };
}
