using ExamCenter.Contracts;

namespace ExamCenter.Server.Services;

/// <summary>Thrown by services; turned into an <see cref="ApiError"/> JSON response by <see cref="ApiErrorMiddleware"/>.</summary>
public sealed class ApiException(int status, string code, string message, AppointmentDto? current = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public AppointmentDto? Current { get; } = current;

    public static ApiException NotFound(string what) => new(404, ErrorCodes.NotFound, $"{what} was not found.");
    public static ApiException Forbidden() => new(403, ErrorCodes.Forbidden, "You do not have permission for this action.");
    public static ApiException Validation(string message) => new(422, ErrorCodes.Validation, message);
    public static ApiException InvalidState(string message, AppointmentDto? current = null) => new(409, ErrorCodes.InvalidState, message, current);
    public static ApiException Conflict(AppointmentDto current) =>
        new(409, ErrorCodes.VersionConflict, "This appointment was changed on another workstation. The latest status has been loaded.", current);
}

public sealed class ApiErrorMiddleware(RequestDelegate next, ILogger<ApiErrorMiddleware> log)
{
    public async Task Invoke(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (ApiException ex)
        {
            if (ctx.Response.HasStarted) throw;
            ctx.Response.StatusCode = ex.Status;
            await ctx.Response.WriteAsJsonAsync(new ApiError(ex.Code, ex.Message, ex.Current), ApiJson.Options);
        }
        catch (BadHttpRequestException ex)
        {
            if (ctx.Response.HasStarted) throw;
            ctx.Response.StatusCode = 400;
            await ctx.Response.WriteAsJsonAsync(new ApiError(ErrorCodes.Validation, ex.Message), ApiJson.Options);
        }
        catch (Exception ex)
        {
            // Never log request bodies: they may hold passwords, photos or signatures.
            log.LogError(ex, "Unhandled error on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            if (ctx.Response.HasStarted) throw;
            ctx.Response.StatusCode = 500;
            await ctx.Response.WriteAsJsonAsync(new ApiError("server_error", "The test center server could not complete the request."), ApiJson.Options);
        }
    }
}
