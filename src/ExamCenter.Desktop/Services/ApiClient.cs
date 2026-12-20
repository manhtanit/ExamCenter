using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ExamCenter.Contracts;

namespace ExamCenter.Desktop.Services;

/// <summary>Server answered with an error (4xx/5xx). <see cref="Error"/> carries the message to show.</summary>
public sealed class ApiCallException(HttpStatusCode status, ApiError error) : Exception(error.Message)
{
    public HttpStatusCode Status { get; } = status;
    public ApiError Error { get; } = error;
    public bool IsConflict => Status == HttpStatusCode.Conflict;
}

/// <summary>The server could not be reached (network down, server stopped, timeout).</summary>
public sealed class ServerUnavailableException(Exception inner)
    : Exception("Cannot connect to the test center server. Please try again.", inner);

/// <summary>Typed HTTP client for /api/v1. Tracks the connection state for the status bars.</summary>
public sealed class ApiClient
{
    private readonly HttpClient _http;

    public ApiClient(string baseUrl)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(20) };
    }

    public bool IsOnline { get; private set; } = true;
    public DateTimeOffset? LastSuccess { get; private set; }
    public event EventHandler? ConnectionChanged;
    /// <summary>Raised on 401 after sign-in (session ended or expired).</summary>
    public event EventHandler? SessionEnded;

    public void SetToken(string? token) =>
        _http.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);

    // ---------- Auth ----------

    public Task<SessionDto> LoginAsync(string username, string password, string? workstationId) =>
        SendAsync<SessionDto>(HttpMethod.Post, "api/v1/auth/sessions", new LoginRequest(username, password, workstationId), signIn: true, retry: false);

    public async Task LogoutAsync()
    {
        // Bounded: signing out locally is enough when the server is gone.
        var call = SendAsync<object?>(HttpMethod.Delete, "api/v1/auth/sessions/current", null, retry: false);
        try { await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(3))); }
        catch (Exception) { }
        _ = call.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
        SetToken(null);
    }

    // ---------- Appointments ----------

    public Task<IReadOnlyList<RoomDto>> RoomsAsync() => SendAsync<IReadOnlyList<RoomDto>>(HttpMethod.Get, "api/v1/rooms", null);

    public Task<PagedResult<AppointmentDto>> AppointmentsAsync(
        string? date = null, int? hour = null, string? weekStart = null, Guid? roomId = null, string? status = null, string? q = null, string? ccid = null)
    {
        var query = new List<string>();
        void Add(string k, object? v) { if (v is not null && v.ToString() != "") query.Add($"{k}={Uri.EscapeDataString(v.ToString()!)}"); }
        Add("date", date); Add("hour", hour); Add("weekStart", weekStart); Add("roomId", roomId); Add("status", status); Add("q", q); Add("ccid", ccid);
        Add("pageSize", 500);
        return SendAsync<PagedResult<AppointmentDto>>(HttpMethod.Get, "api/v1/appointments?" + string.Join('&', query), null);
    }

    public Task<IReadOnlyList<HourCountDto>> HourCountsAsync(string weekStart) =>
        SendAsync<IReadOnlyList<HourCountDto>>(HttpMethod.Get, $"api/v1/appointments/hour-counts?weekStart={weekStart}", null);

    public Task<AppointmentDetailDto> AppointmentAsync(Guid id) =>
        SendAsync<AppointmentDetailDto>(HttpMethod.Get, $"api/v1/appointments/{id}", null);

    public Task<AppointmentDto> CreateCandidateAppointmentAsync(CreateCandidateAppointmentRequest request, string key) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, "api/v1/appointments/candidate-setup", request, idempotencyKey: key);

    public async Task<EvidenceDto> UploadEvidenceAsync(Guid appointmentId, string kind, byte[] png)
    {
        var content = new ByteArrayContent(png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return await SendRawAsync<EvidenceDto>(new HttpRequestMessage(HttpMethod.Post, $"api/v1/appointments/{appointmentId}/evidence?kind={kind}") { Content = content });
    }

    public async Task<byte[]> EvidenceAsync(Guid appointmentId, Guid evidenceId)
    {
        var res = await ExecuteAsync(() => new HttpRequestMessage(HttpMethod.Get, $"api/v1/appointments/{appointmentId}/evidence/{evidenceId}"));
        return await res.Content.ReadAsByteArrayAsync();
    }

    public Task<AppointmentDto> AdmitChecklistAsync(Guid id, AdmitChecklistRequest req, string key) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, $"api/v1/appointments/{id}/admit-checklist", req, idempotencyKey: key);

    public Task<StartResponse> AdmitAndStartAsync(Guid id, AdmitChecklistRequest req, string key) =>
        SendAsync<StartResponse>(HttpMethod.Post, $"api/v1/appointments/{id}/admit-and-start", req, idempotencyKey: key);

    public Task<DirectAdmissionResponse> AdmitDirectAsync(Guid id, int version, string key) =>
        SendAsync<DirectAdmissionResponse>(HttpMethod.Post, $"api/v1/appointments/{id}/admit-direct", new VersionedRequest(version), idempotencyKey: key);

    public Task<AppointmentDto> RevokeAsync(Guid id, int version, string key) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, $"api/v1/appointments/{id}/revoke-admission", new VersionedRequest(version), idempotencyKey: key);

    public Task<AppointmentDto> ResetAdmissionAsync(Guid id, int version, string key) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, $"api/v1/appointments/{id}/reset-admission", new VersionedRequest(version), idempotencyKey: key);

    public Task<AppointmentDto> MarkPresentAsync(Guid id, int version, string key) =>
        SendAsync<AppointmentDto>(HttpMethod.Post, $"api/v1/appointments/{id}/mark-present", new VersionedRequest(version), idempotencyKey: key);

    public Task<StartResponse> StartAsync(Guid id, int version, string? workstationId, string key) =>
        SendAsync<StartResponse>(HttpMethod.Post, $"api/v1/appointments/{id}/start", new StartRequest(version, workstationId), idempotencyKey: key);

    public Task<CaseDto> ReportInvalidIdAsync(Guid id, string reason) =>
        SendAsync<CaseDto>(HttpMethod.Post, $"api/v1/appointments/{id}/cases", new ReportCaseRequest(reason), retry: false);

    // ---------- Test attempts ----------

    public Task<AttemptDto> AttemptAsync(Guid id) => SendAsync<AttemptDto>(HttpMethod.Get, $"api/v1/test-attempts/{id}", null);

    public Task<SaveAnswerResponse> SaveAnswerAsync(Guid id, string questionId, string value, int revision) =>
        SendAsync<SaveAnswerResponse>(HttpMethod.Put, $"api/v1/test-attempts/{id}/answers/{Uri.EscapeDataString(questionId)}", new SaveAnswerRequest(value, revision));

    public Task<SubmitResponse> SubmitAsync(Guid id) => SendAsync<SubmitResponse>(HttpMethod.Post, $"api/v1/test-attempts/{id}/submit", null);

    public async Task<byte[]> AttemptAssetAsync(Guid id, string name)
    {
        var res = await ExecuteAsync(() => new HttpRequestMessage(HttpMethod.Get, $"api/v1/test-attempts/{id}/assets/{Uri.EscapeDataString(name)}"));
        return await res.Content.ReadAsByteArrayAsync();
    }

    // ---------- Plumbing ----------

    private Task<T> SendAsync<T>(HttpMethod method, string url, object? body, string? idempotencyKey = null, bool signIn = false, bool retry = true) =>
        SendRawAsync<T>(() =>
        {
            var msg = new HttpRequestMessage(method, url);
            if (body is not null) msg.Content = JsonContent.Create(body, body.GetType(), options: ApiJson.Options);
            // The same key is reused on the automatic resend, so the server applies the change once.
            if (idempotencyKey is not null) msg.Headers.Add("Idempotency-Key", idempotencyKey);
            return msg;
        }, signIn, retry);

    private Task<T> SendRawAsync<T>(HttpRequestMessage message) => SendRawAsync<T>(() => message, false, retry: false);

    private async Task<T> SendRawAsync<T>(Func<HttpRequestMessage> build, bool signIn = false, bool retry = true)
    {
        var res = await ExecuteAsync(build, signIn, retry);
        if (res.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object)) return default!;
        return (await res.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
    }

    private async Task<HttpResponseMessage> ExecuteAsync(Func<HttpRequestMessage> build, bool signIn = false, bool retry = true)
    {
        HttpResponseMessage res;
        try
        {
            try
            {
                res = await _http.SendAsync(build());
            }
            catch (Exception ex) when (retry && ex is HttpRequestException or TaskCanceledException)
            {
                // One resend after a lost response; state changes carry the same Idempotency-Key.
                await Task.Delay(500);
                res = await _http.SendAsync(build());
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            SetOnline(false);
            throw new ServerUnavailableException(ex);
        }

        SetOnline(true);
        if (res.IsSuccessStatusCode) return res;

        ApiError error;
        try { error = await res.Content.ReadFromJsonAsync<ApiError>(ApiJson.Options) ?? new ApiError("error", res.ReasonPhrase ?? "Error"); }
        catch (Exception) { error = new ApiError("error", $"The server returned {(int)res.StatusCode} {res.ReasonPhrase}."); }

        if (res.StatusCode == HttpStatusCode.Unauthorized && !signIn) SessionEnded?.Invoke(this, EventArgs.Empty);
        throw new ApiCallException(res.StatusCode, error);
    }

    private void SetOnline(bool online)
    {
        if (online) LastSuccess = DateTimeOffset.Now;
        if (IsOnline == online && !online) return;
        IsOnline = online;
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
