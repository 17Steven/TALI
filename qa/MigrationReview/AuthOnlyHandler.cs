namespace Tali.Mobile;

// Test-host transport: credentials may reach only the existing Supabase Auth endpoints.
public sealed class AuthOnlyHandler(HttpMessageHandler inner, string allowedHost) : DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        var permittedPath = uri?.AbsolutePath;
        var permitted = uri is not null && uri.Scheme == "https" && uri.Host == allowedHost && uri.IsDefaultPort
            && string.IsNullOrEmpty(uri.UserInfo)
            && ((request.Method == HttpMethod.Get && permittedPath == "/auth/v1/settings")
                || (request.Method == HttpMethod.Post && permittedPath is "/auth/v1/token" or "/auth/v1/logout"));
        if (!permitted) throw new HttpRequestException("El ensayo de migración solo permite autenticación; acceso de negocio bloqueado.");
        return base.SendAsync(request, cancellationToken);
    }
}
