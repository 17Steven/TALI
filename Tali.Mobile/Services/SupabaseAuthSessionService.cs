using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public interface ISupabaseAuthSessionService
{
    string AccessRole => "";
    Task<SupabaseAuthSessionState> GetSessionStateAsync();
    Task<SupabaseAuthSessionState> SignInAsync(TaliConfig config, string email, string password, CancellationToken cancellationToken = default);
    Task<SupabaseAuthSessionState> RefreshSessionAsync(TaliConfig config, CancellationToken cancellationToken = default);
    Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default);
    Task SignOutAsync(TaliConfig config, CancellationToken cancellationToken = default);
    Task<AuthDiagnostic> CheckConnectionAsync(TaliConfig config, CancellationToken cancellationToken = default)
        => Task.FromException<AuthDiagnostic>(new NotSupportedException());
}

public sealed record SupabaseAuthSessionState(
    bool IsSignedIn,
    bool HasRefreshToken,
    string Email,
    string UserId,
    DateTimeOffset? ExpiresAtUtc)
{
    public static SupabaseAuthSessionState SignedOut { get; } = new(false, false, "", "", null);
}

public sealed class SupabaseAuthSessionService(HttpClient httpClient) : ISupabaseAuthSessionService
{
    public string AccessRole { get; private set; } = "";

    private async Task VerifyMembershipAsync(TaliConfig config, string token, CancellationToken cancellationToken)
    {
        AccessRole = "";
        using var request = new HttpRequestMessage(HttpMethod.Post, config.SupabaseUrl.TrimEnd('/') + "/rest/v1/rpc/tali_current_access");
        request.Headers.Add("apikey", config.SupabaseAnonKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(JsonSerializer.Serialize(new { business = config.NegocioSyncId }), Encoding.UTF8, "application/json");
        using var timeout = CreateRequestTimeout(cancellationToken);
        using var response = await httpClient.SendAsync(request, timeout.Token);
        if (response.IsSuccessStatusCode)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            if (json.RootElement.TryGetProperty("role", out var role) && role.GetString() is "admin" or "operator" or "viewer")
            { AccessRole = role.GetString()!; return; }
        }
        ClearSession();
        throw new InvalidOperationException("Tu cuenta no tiene acceso activo a este negocio o el servidor aún no tiene configurados los permisos.");
    }
    private const string AccessTokenKey = "tali.supabase.auth.access_token.v1";
    private const string RefreshTokenKey = "tali.supabase.auth.refresh_token.v1";
    private const string EmailKey = "tali.supabase.auth.email.v1";
    private const string UserIdKey = "tali.supabase.auth.user_id.v1";
    private const string ExpiresAtKey = "tali.supabase.auth.expires_at_utc.v1";
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(45);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<SupabaseAuthSessionState> GetSessionStateAsync()
    {
        var refreshToken = await SecureStorage.Default.GetAsync(RefreshTokenKey);
        var accessToken = await SecureStorage.Default.GetAsync(AccessTokenKey);
        var email = await SecureStorage.Default.GetAsync(EmailKey) ?? "";
        var userId = await SecureStorage.Default.GetAsync(UserIdKey) ?? "";
        var expiresAt = await ReadExpiresAtAsync();

        return new SupabaseAuthSessionState(
            !string.IsNullOrWhiteSpace(accessToken) && !string.IsNullOrWhiteSpace(refreshToken),
            !string.IsNullOrWhiteSpace(refreshToken),
            email,
            userId,
            expiresAt);
    }

    public async Task<SupabaseAuthSessionState> SignInAsync(TaliConfig config, string email, string password, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        return await RequestSessionAsync(config, "token?grant_type=password", new PasswordGrantRequest(email.Trim(), password), cancellationToken);
    }

    public async Task<SupabaseAuthSessionState> RefreshSessionAsync(TaliConfig config, CancellationToken cancellationToken = default)
    {
        ValidateAuthConfig(config);
        string? refreshToken;
        try { refreshToken = await SecureStorage.Default.GetAsync(RefreshTokenKey); }
        catch (Exception error) { throw new AuthFailureException(AuthDiagnostic.FromException(error, AuthStage.SecureStorage, config)); }
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new AuthFailureException(new(AuthStage.SecureStorage, AuthFailureCategory.Session, config));

        return await RequestSessionAsync(config, "token?grant_type=refresh_token", new RefreshTokenRequest(refreshToken), cancellationToken);
    }

    private async Task<SupabaseAuthSessionState> RequestSessionAsync(TaliConfig config, string path, object body, CancellationToken cancellationToken)
    {
        ValidateAuthConfig(config);
        using var message = CreateAuthRequest(config, HttpMethod.Post, BuildAuthEndpoint(config, path), body);
        using var response = await SendAuthRequestAsync(config, message, AuthStage.Request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await ReadResponseFailureAsync(config, response);

        SupabaseAuthResponse session;
        try { session = await ReadSessionResponseAsync(response); }
        catch (Exception) { throw new AuthFailureException(new(AuthStage.Response, AuthFailureCategory.InvalidResponse, config, (int)response.StatusCode, reference: ReadRequestId(response))); }

        await VerifyMembershipAsync(config, session.AccessToken!, cancellationToken);
        try { await SaveSessionAsync(session); }
        catch (Exception error) { throw new AuthFailureException(AuthDiagnostic.FromException(error, AuthStage.SecureStorage, config)); }

        var expiresAt = session.ExpiresAt.HasValue ? DateTimeOffset.FromUnixTimeSeconds(session.ExpiresAt.Value)
            : DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, session.ExpiresIn));
        return new(true, true, session.User?.Email ?? "", session.User?.Id ?? "", expiresAt);
    }

    public async Task<AuthDiagnostic> CheckConnectionAsync(TaliConfig config, CancellationToken cancellationToken = default)
    {
        ValidateAuthConfig(config);
        using var message = CreateAuthRequest(config, HttpMethod.Get, BuildAuthEndpoint(config, "settings"));
        using var response = await SendAuthRequestAsync(config, message, AuthStage.ConnectionCheck, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await ReadResponseFailureAsync(config, response, AuthStage.ConnectionCheck);
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("external", out var providers)
                || providers.ValueKind != JsonValueKind.Object
                || !providers.TryGetProperty("email", out var email)
                || email.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new JsonException();
            return new(AuthStage.ConnectionCheck, email.GetBoolean() ? AuthFailureCategory.Ready : AuthFailureCategory.EmailProviderDisabled,
                config, (int)response.StatusCode, reference: ReadRequestId(response));
        }
        catch (JsonException)
        {
            throw new AuthFailureException(new(AuthStage.ConnectionCheck, AuthFailureCategory.InvalidResponse, config, (int)response.StatusCode, reference: ReadRequestId(response)));
        }
    }

    private async Task<HttpResponseMessage> SendAuthRequestAsync(TaliConfig config, HttpRequestMessage message, AuthStage stage, CancellationToken cancellationToken)
    {
        using var timeout = CreateRequestTimeout(cancellationToken);
        try { return await httpClient.SendAsync(message, timeout.Token); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            throw new AuthFailureException(AuthDiagnostic.FromException(error, stage, config, requestTimedOut: timeout.IsCancellationRequested));
        }
    }

    private static void ValidateAuthConfig(TaliConfig config)
    {
        try { EnsureAuthConfig(config); }
        catch (Exception error) { throw new AuthFailureException(AuthDiagnostic.FromException(error, AuthStage.Configuration, config)); }
    }

    public async Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default)
    {
        ValidateAuthConfig(config);
        var accessToken = await ReadStoredValueAsync(config, AccessTokenKey);
        var refreshToken = await ReadStoredValueAsync(config, RefreshTokenKey);
        var expiresAtText = await ReadStoredValueAsync(config, ExpiresAtKey);
        DateTimeOffset? expiresAt = DateTimeOffset.TryParse(expiresAtText, out var parsed) ? parsed.ToUniversalTime() : null;

        if (!string.IsNullOrWhiteSpace(accessToken)
            && !string.IsNullOrWhiteSpace(refreshToken)
            && (!expiresAt.HasValue || expiresAt.Value > DateTimeOffset.UtcNow.Add(RefreshSkew)))
        {
            await VerifyMembershipAsync(config, accessToken, cancellationToken);
            return accessToken;
        }

        await RefreshSessionAsync(config, cancellationToken);
        accessToken = await ReadStoredValueAsync(config, AccessTokenKey);
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new AuthFailureException(new(AuthStage.SecureStorage, AuthFailureCategory.Session, config));

        return accessToken;
    }

    private static async Task<string?> ReadStoredValueAsync(TaliConfig config, string key)
    {
        try { return await SecureStorage.Default.GetAsync(key); }
        catch (Exception error) { throw new AuthFailureException(AuthDiagnostic.FromException(error, AuthStage.SecureStorage, config)); }
    }

    public async Task SignOutAsync(TaliConfig config, CancellationToken cancellationToken = default)
    {
        AccessRole = "";
        try
        {
            var accessToken = await SecureStorage.Default.GetAsync(AccessTokenKey);
            if (!string.IsNullOrWhiteSpace(accessToken)
                && !string.IsNullOrWhiteSpace(config.SupabaseUrl)
                && !string.IsNullOrWhiteSpace(config.SupabaseAnonKey)
                && !TaliConfig.IsBlockedSupabaseSecret(config.SupabaseAnonKey))
            {
                var endpoint = BuildAuthEndpoint(config, "logout");
                using var message = CreateAuthRequest(config, HttpMethod.Post, endpoint);
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var timeout = CreateRequestTimeout(cancellationToken);
                using var response = await httpClient.SendAsync(message, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    var details = await BoundedDetailsAsync(response);
                    throw new InvalidOperationException($"Supabase no permitió cerrar sesión. Código {(int)response.StatusCode}: {details}");
                }
            }
        }
        finally
        {
            ClearSession();
        }
    }

    private static void EnsureAuthConfig(TaliConfig config)
    {
        if (!Uri.TryCreate(config.SupabaseUrl, UriKind.Absolute, out var parsedUrl) || parsedUrl.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("La URL de Supabase debe comenzar con https://");
        if (string.IsNullOrWhiteSpace(config.SupabaseAnonKey))
            throw new InvalidOperationException("Falta la publishable/anon key de Supabase.");
        if (TaliConfig.IsBlockedSupabaseSecret(config.SupabaseAnonKey))
            throw new InvalidOperationException("No uses service_role dentro de la app Android. Usa publishable/anon key.");
        if (!Guid.TryParse(config.NegocioSyncId, out _))
            throw new InvalidOperationException("El ID del negocio debe ser el UUID de la tabla negocios.");
    }

    private static CancellationTokenSource CreateRequestTimeout(CancellationToken cancellationToken)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        return timeout;
    }

    private static Uri BuildAuthEndpoint(TaliConfig config, string relativePath)
        => new($"{config.SupabaseUrl.TrimEnd('/')}/auth/v1/{relativePath}");

    private static HttpRequestMessage CreateAuthRequest(TaliConfig config, HttpMethod method, Uri endpoint, object? body = null)
    {
        var message = new HttpRequestMessage(method, endpoint);
        message.Headers.Add("apikey", config.SupabaseAnonKey.Trim());
        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            message.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return message;
    }

    private static async Task<AuthFailureException> ReadResponseFailureAsync(TaliConfig config, HttpResponseMessage response, AuthStage stage = AuthStage.Response)
    {
        string? serverCode = response.Headers.TryGetValues("x-sb-error-code", out var codes) ? codes.FirstOrDefault() : null;
        var malformed = false;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error_code", out var code) && code.ValueKind == JsonValueKind.String)
                serverCode = code.GetString();
            else if (document.RootElement.ValueKind != JsonValueKind.Object) malformed = true;
        }
        catch (JsonException) { malformed = true; }
        var status = (int)response.StatusCode;
        var category = malformed ? AuthFailureCategory.InvalidResponse : serverCode switch
        {
            "invalid_credentials" => AuthFailureCategory.Credentials,
            "email_not_confirmed" => AuthFailureCategory.EmailUnconfirmed,
            "email_provider_disabled" => AuthFailureCategory.EmailProviderDisabled,
            "user_banned" or "user_not_found" => AuthFailureCategory.Account,
            "refresh_token_not_found" or "refresh_token_already_used" or "session_not_found" => AuthFailureCategory.Session,
            "over_request_rate_limit" or "over_email_send_rate_limit" => AuthFailureCategory.RateLimited,
            "request_timeout" => AuthFailureCategory.Timeout,
            "captcha_failed" => AuthFailureCategory.Account,
            _ when status == 429 => AuthFailureCategory.RateLimited,
            _ when status == 408 => AuthFailureCategory.Timeout,
            _ when status is 401 or 403 => AuthFailureCategory.Configuration,
            _ when status >= 500 => AuthFailureCategory.Server,
            _ => AuthFailureCategory.Account
        };
        return new(new(stage, category, config, status, serverCode, ReadRequestId(response)));
    }

    private static string? ReadRequestId(HttpResponseMessage response)
        => response.Headers.TryGetValues("sb-request-id", out var values) ? values.FirstOrDefault() : null;

    private static async Task<SupabaseAuthResponse> ReadSessionResponseAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        var session = await JsonSerializer.DeserializeAsync<SupabaseAuthResponse>(stream, JsonOptions)
            ?? throw new InvalidOperationException("Supabase no devolvió una sesión válida.");

        if (string.IsNullOrWhiteSpace(session.AccessToken) || !TaliConfig.LooksLikeSupabaseAuthUserJwt(session.AccessToken))
            throw new InvalidOperationException("Supabase no devolvió un access token Auth válido.");
        if (string.IsNullOrWhiteSpace(session.RefreshToken))
            throw new InvalidOperationException("Supabase no devolvió refresh_token; no se puede mantener sesión.");

        return session;
    }

    private static async Task SaveSessionAsync(SupabaseAuthResponse session)
    {
        var expiresAt = session.ExpiresAt.HasValue
            ? DateTimeOffset.FromUnixTimeSeconds(session.ExpiresAt.Value)
            : DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, session.ExpiresIn));

        await SecureStorage.Default.SetAsync(AccessTokenKey, session.AccessToken);
        await SecureStorage.Default.SetAsync(RefreshTokenKey, session.RefreshToken);
        await SecureStorage.Default.SetAsync(EmailKey, session.User?.Email ?? "");
        await SecureStorage.Default.SetAsync(UserIdKey, session.User?.Id ?? "");
        await SecureStorage.Default.SetAsync(ExpiresAtKey, expiresAt.UtcDateTime.ToString("O"));
    }

    private static async Task<DateTimeOffset?> ReadExpiresAtAsync()
    {
        var value = await SecureStorage.Default.GetAsync(ExpiresAtKey);
        return DateTimeOffset.TryParse(value, out var expiresAt) ? expiresAt.ToUniversalTime() : null;
    }

    private static void ClearSession()
    {
        SecureStorage.Default.Remove(AccessTokenKey);
        SecureStorage.Default.Remove(RefreshTokenKey);
        SecureStorage.Default.Remove(EmailKey);
        SecureStorage.Default.Remove(UserIdKey);
        SecureStorage.Default.Remove(ExpiresAtKey);
    }

    private static async Task<string> BoundedDetailsAsync(HttpResponseMessage response)
    {
        var details = await response.Content.ReadAsStringAsync();
        return details.Length > 240 ? details[..240] : details;
    }

    private sealed record PasswordGrantRequest(string Email, string Password);
    private sealed record RefreshTokenRequest(string RefreshToken);

    private sealed class SupabaseAuthResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = "";
        [JsonPropertyName("refresh_token")] public string RefreshToken { get; set; } = "";
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("expires_at")] public long? ExpiresAt { get; set; }
        [JsonPropertyName("user")] public SupabaseAuthUser? User { get; set; }
    }

    private sealed class SupabaseAuthUser
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("email")] public string Email { get; set; } = "";
    }
}
