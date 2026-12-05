using System.Net.Sockets;
using System.Security.Authentication;

namespace Tali.Mobile.Models;

public enum AuthStage { Configuration, Request, Response, SecureStorage, Navigation, ConnectionCheck }
public enum AuthFailureCategory
{
    Ready, Dns, Tls, Network, Timeout, Cancelled, Configuration, Credentials,
    EmailUnconfirmed, EmailProviderDisabled, Account, Session, RateLimited,
    Server, Storage, Navigation, InvalidResponse, Unknown
}

public sealed record AuthDiagnostic
{
    private static readonly HashSet<string> ApprovedServerCodes = new(StringComparer.Ordinal)
    {
        "invalid_credentials", "email_not_confirmed", "email_provider_disabled", "user_banned",
        "user_not_found", "session_not_found", "refresh_token_not_found", "refresh_token_already_used",
        "over_request_rate_limit", "over_email_send_rate_limit", "request_timeout", "unexpected_failure",
        "captcha_failed", "validation_failed", "bad_jwt", "no_authorization", "provider_disabled"
    };

    public DateTimeOffset Utc { get; init; } = DateTimeOffset.UtcNow;
    public string Build { get; init; } = "unknown";
    public AuthStage Stage { get; init; }
    public AuthFailureCategory Category { get; init; }
    public int? Status { get; init; }
    public string ServerCode { get; }
    public bool ProjectMismatch { get; }
    public string Reference { get; }

    public AuthDiagnostic(AuthStage stage, AuthFailureCategory category, TaliConfig config,
        int? status = null, string? serverCode = null, string? reference = null)
    {
        Stage = stage;
        Category = category;
        Status = status;
        ServerCode = serverCode is not null && ApprovedServerCodes.Contains(serverCode) ? serverCode : "none";
        Reference = IsSafeReference(reference) ? reference! : "local-" + Guid.NewGuid().ToString("N")[..12];
        ProjectMismatch = !string.Equals(config.SupabaseUrl?.Trim().TrimEnd('/'), TaliConfig.DefaultSupabaseUrl, StringComparison.OrdinalIgnoreCase);
    }

    public string UserMessage => Category switch
    {
        AuthFailureCategory.Ready => "Este teléfono pudo contactar al servicio con la configuración guardada. El acceso por correo está habilitado. Esta prueba no verifica tu cuenta ni tu contraseña.",
        AuthFailureCategory.Dns => "Este teléfono no pudo encontrar el servidor. Prueba otra red y revisa si tienes un DNS privado configurado.",
        AuthFailureCategory.Tls => "Este teléfono no pudo validar la conexión segura. Revisa la fecha y hora automáticas y prueba otra red. No desactives la seguridad del teléfono.",
        AuthFailureCategory.Network => "No se pudo contactar al servidor desde este teléfono. Prueba otra red y vuelve a intentar.",
        AuthFailureCategory.Timeout when Stage == AuthStage.Response => "El servicio agotó el tiempo de respuesta. Espera un momento y vuelve a intentar.",
        AuthFailureCategory.Timeout => "El servicio no respondió dentro del tiempo de espera. Prueba otra red y vuelve a intentar.",
        AuthFailureCategory.Cancelled => "La solicitud fue cancelada. Puedes volver a intentar.",
        AuthFailureCategory.Configuration => "La configuración de acceso no fue aceptada. Contacta a soporte con la referencia.",
        AuthFailureCategory.Credentials => "El correo o la contraseña no son correctos. Revisa los datos e intenta nuevamente.",
        AuthFailureCategory.EmailUnconfirmed => "Confirma tu correo con el enlace que recibiste antes de iniciar sesión.",
        AuthFailureCategory.EmailProviderDisabled => "El servicio no tiene habilitado el acceso por correo. Contacta al administrador.",
        AuthFailureCategory.Account => "El servicio no permitió el acceso a esta cuenta. Contacta al administrador para revisar su estado.",
        AuthFailureCategory.Session => "Tu sesión necesita renovarse. Inicia sesión con tu correo y contraseña.",
        AuthFailureCategory.RateLimited => "El servicio recibió demasiados intentos. Espera unos minutos antes de volver a intentar.",
        AuthFailureCategory.Server => "El servicio no pudo completar el acceso. Intenta más tarde o contacta a soporte.",
        AuthFailureCategory.Storage => "El acceso no se pudo guardar en este teléfono. No borres los datos de la app; contacta a soporte.",
        AuthFailureCategory.Navigation => "Tu sesión fue aceptada, pero no se pudo abrir TALI. Contacta a soporte sin borrar los datos de la app.",
        AuthFailureCategory.InvalidResponse => "El servicio devolvió una respuesta que la app no pudo validar. Contacta a soporte.",
        _ => "No fue posible completar el acceso. Contacta a soporte con la referencia."
    };

    public string DisplayMessage => UserMessage
        + (ProjectMismatch ? " La conexión guardada corresponde a una configuración diferente de esta versión; soporte debe revisarla." : "")
        + $" Referencia: {Stage}/{Category} · {Reference}";

    // This explicit allowlist is the only copied diagnostic payload. No exception text or identities.
    public string ToSupportText() => string.Join(Environment.NewLine,
        $"UTC={Utc.UtcDateTime:O}", $"Build={SafeBuild(Build)}", $"Stage={Stage}", $"Category={Category}",
        $"HTTP={Status?.ToString() ?? "none"}", $"ServerCode={ServerCode}",
        $"ProjectMismatch={ProjectMismatch.ToString().ToLowerInvariant()}", $"Ref={Reference}");

    public static AuthDiagnostic FromException(Exception error, AuthStage stage, TaliConfig config, bool requestTimedOut = false)
    {
        if (error is AuthFailureException failure) return failure.Diagnostic;
        var category = stage switch
        {
            AuthStage.SecureStorage => AuthFailureCategory.Storage,
            AuthStage.Navigation => AuthFailureCategory.Navigation,
            AuthStage.Configuration => AuthFailureCategory.Configuration,
            _ => ClassifyTransport(error, requestTimedOut)
        };
        return new(stage, category, config);
    }

    private static AuthFailureCategory ClassifyTransport(Exception error, bool requestTimedOut)
    {
        if (requestTimedOut || error is TimeoutException) return AuthFailureCategory.Timeout;
        if (error is HttpRequestException request)
        {
            if (request.HttpRequestError == HttpRequestError.NameResolutionError) return AuthFailureCategory.Dns;
            if (request.HttpRequestError == HttpRequestError.SecureConnectionError) return AuthFailureCategory.Tls;
        }
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            if (current is SocketException socket && socket.SocketErrorCode is SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData)
                return AuthFailureCategory.Dns;
            if (current is AuthenticationException) return AuthFailureCategory.Tls;
            // Android handlers can surface Java transport exceptions below HttpRequestException.
            for (var type = current.GetType(); type is not null; type = type.BaseType)
            {
                if (type.FullName is "Java.Net.UnknownHostException") return AuthFailureCategory.Dns;
                if (type.FullName is "Javax.Net.Ssl.SSLException" or "Javax.Net.Ssl.SSLHandshakeException" or "Javax.Net.Ssl.SSLPeerUnverifiedException" or "Java.Security.Cert.CertificateException")
                    return AuthFailureCategory.Tls;
                if (type.FullName is "Java.Net.SocketTimeoutException") return AuthFailureCategory.Timeout;
            }
        }
        if (error is OperationCanceledException) return AuthFailureCategory.Cancelled;
        return error is HttpRequestException || error.GetType().FullName?.StartsWith("Java.Net.", StringComparison.Ordinal) == true
            ? AuthFailureCategory.Network : AuthFailureCategory.Unknown;
    }

    private static bool IsSafeReference(string? value)
        => !string.IsNullOrEmpty(value) && value.Length <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static string SafeBuild(string value)
        => value.Length <= 40 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '(' or ')' or ' ')
            ? value : "unknown";
}

public sealed class AuthFailureException(AuthDiagnostic diagnostic) : Exception($"Authentication failed: {diagnostic.Stage}/{diagnostic.Category}")
{
    public AuthDiagnostic Diagnostic { get; } = diagnostic;
}
