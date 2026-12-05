using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using Tali.Mobile;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class AuthDiagnosticsRegression
{
    private static T Field<T>(LoginPage page, string name) => (T)typeof(LoginPage).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;
    private static Task Invoke(LoginPage page, string method, params object?[] arguments)
        => (Task)typeof(LoginPage).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, arguments)!;
    private static LoginPage Page(ISupabaseAuthSessionService auth, Func<Task>? unlock = null)
    {
        var page = new LoginPage(new LocalAuthenticationService(), auth, new TaliStore(), unlock ?? (() => Task.CompletedTask));
        typeof(LoginPage).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
        return page;
    }

    internal static async Task RunAsync(Action<bool, string> check)
    {
        var config = new TaliConfig();
        var initial = Page(new FakeAuth());
        check(!Field<VerticalStackLayout>(initial, "_supportPanel").IsVisible && Field<Button>(initial, "_helpButton").IsVisible,
            "production login starts with a discreet reachable help action and collapsed support controls");
        foreach (var (exception, expected) in new (Exception, AuthFailureCategory)[]
        {
            (new HttpRequestException("secret-url", new SocketException((int)SocketError.HostNotFound)), AuthFailureCategory.Dns),
            (new HttpRequestException("secret-url", new AuthenticationException("secret-certificate")), AuthFailureCategory.Tls),
            (new HttpRequestException("secret-url", new Java.Net.UnknownHostException()), AuthFailureCategory.Dns),
            (new HttpRequestException("secret-url", new Javax.Net.Ssl.SSLHandshakeException()), AuthFailureCategory.Tls),
            (new HttpRequestException(HttpRequestError.NameResolutionError, "secret-url"), AuthFailureCategory.Dns),
            (new HttpRequestException(HttpRequestError.SecureConnectionError, "secret-url"), AuthFailureCategory.Tls),
            (new HttpRequestException("secret-url"), AuthFailureCategory.Network)
        })
        {
            using var http = new HttpClient(new Handler((request, token) => throw exception));
            var page = Page(new SupabaseAuthSessionService(http));
            await Invoke(page, "SignInAsync", "private@example.test", "private-password");
            var diagnostic = Field<AuthDiagnostic>(page, "_lastDiagnostic");
            check(diagnostic.Stage == AuthStage.Request && diagnostic.Category == expected, $"transport classifies {exception.InnerException?.GetType().FullName ?? exception.GetType().Name} without raw text");
            check(!diagnostic.ToSupportText().Contains("secret") && !diagnostic.ToSupportText().Contains("private"), "transport support text excludes raw exception and credentials");
            check(Field<Label>(page, "_signInFeedback").IsVisible && !Field<Label>(page, "_signInFeedback").Text.Contains("Referencia:")
                && !Field<VerticalStackLayout>(page, "_supportPanel").IsVisible,
                "failed login keeps immediate friendly feedback while technical references stay in help");
        }

        foreach (var (status, code, expected) in new[]
        {
            (400, "invalid_credentials", AuthFailureCategory.Credentials),
            (400, "email_not_confirmed", AuthFailureCategory.EmailUnconfirmed),
            (403, "user_banned", AuthFailureCategory.Account),
            (422, "email_provider_disabled", AuthFailureCategory.EmailProviderDisabled),
            (429, "over_request_rate_limit", AuthFailureCategory.RateLimited),
            (500, "unexpected_failure", AuthFailureCategory.Server),
            (504, "request_timeout", AuthFailureCategory.Timeout),
            (408, "", AuthFailureCategory.Timeout),
            (401, "UNTRUSTED-SECRET", AuthFailureCategory.Configuration)
        })
        {
            using var http = new HttpClient(new Handler((request, token) =>
            {
                var response = new HttpResponseMessage((HttpStatusCode)status)
                { Content = new StringContent($"{{\"error_code\":\"{code}\",\"msg\":\"private@example.test private-password secret-token\"}}") };
                response.Headers.Add("sb-request-id", "12345678-abcd-1234-abcd-123456789012");
                return Task.FromResult(response);
            }));
            try { await new SupabaseAuthSessionService(http).SignInAsync(config, "private@example.test", "private-password"); throw new Exception("Failure expected"); }
            catch (AuthFailureException error)
            {
                var diagnostic = error.Diagnostic;
                check(diagnostic.Category == expected && diagnostic.Status == status && diagnostic.Reference == "12345678-abcd-1234-abcd-123456789012", $"HTTP {status} {code} has structured status/category/server reference");
                check(!diagnostic.ToSupportText().Contains("private") && !diagnostic.ToSupportText().Contains("UNTRUSTED-SECRET") && !error.ToString().Contains("secret-token"), "HTTP auth failures discard bodies and unknown server codes");
            }
        }

        var getRequests = 0;
        using var settingsHttp = new HttpClient(new Handler((request, token) =>
        {
            getRequests++;
            check(request.Method == HttpMethod.Get && request.RequestUri!.PathAndQuery == "/auth/v1/settings" && request.Content is null,
                "connection probe only reads public auth settings, without credentials or database requests");
            check(request.Headers.GetValues("apikey").Single() == config.SupabaseAnonKey && request.Headers.Authorization is null,
                "connection probe uses saved public key without user bearer token");
            var reply = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"external\":{\"email\":true}}") };
            reply.Headers.TryAddWithoutValidation("sb-request-id", "private@example.test");
            return Task.FromResult(reply);
        }));
        var service = new SupabaseAuthSessionService(settingsHttp);
        var available = await service.CheckConnectionAsync(config);
        check(available.Category == AuthFailureCategory.Ready && available.Reference.StartsWith("local-") && !available.UserMessage.Contains("correctos"),
            "valid settings proves email provider availability, rejects unsafe server reference, and does not claim account validity");
        check(getRequests == 1, "probe has no automatic retry");

        using var disabledHttp = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"external\":{\"email\":false}}") })));
        check((await new SupabaseAuthSessionService(disabledHttp).CheckConnectionAsync(config)).Category == AuthFailureCategory.EmailProviderDisabled,
            "settings detects disabled email provider");
        using var malformedHttp = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"version\":\"health-only\"}") })));
        try { await new SupabaseAuthSessionService(malformedHttp).CheckConnectionAsync(config); throw new Exception("Invalid settings accepted"); }
        catch (AuthFailureException error) { check(error.Diagnostic.Category == AuthFailureCategory.InvalidResponse, "health-like success cannot masquerade as validated auth settings"); }
        using var rejectedHttp = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{\"message\":\"Invalid API key\"}") })));
        try { await new SupabaseAuthSessionService(rejectedHttp).CheckConnectionAsync(config); throw new Exception("Rejected key accepted"); }
        catch (AuthFailureException error) { check(error.Diagnostic.Category == AuthFailureCategory.Configuration && error.Diagnostic.Status == 401, "gateway key rejection is configuration failure"); }

        using var headerHttp = new HttpClient(new Handler((request, token) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
            response.Headers.Add("x-sb-error-code", "invalid_credentials");
            return Task.FromResult(response);
        }));
        try { await new SupabaseAuthSessionService(headerHttp).SignInAsync(config, "user@example.test", "synthetic-password"); throw new Exception("Expected rejection"); }
        catch (AuthFailureException error) { check(error.Diagnostic.Category == AuthFailureCategory.Credentials && error.Diagnostic.ServerCode == "invalid_credentials", "structured auth error header works without JSON error_code"); }

        foreach (var body in new[] { "[]", "null", "{\"external\":[]}" })
        {
            using var malformedSettings = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) })));
            try { await new SupabaseAuthSessionService(malformedSettings).CheckConnectionAsync(config); throw new Exception("Malformed settings accepted"); }
            catch (AuthFailureException error) { check(error.Diagnostic.Category == AuthFailureCategory.InvalidResponse, $"malformed settings {body} stays a response-validation failure"); }
        }
        using var malformedError = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("[]") })));
        try { await new SupabaseAuthSessionService(malformedError).SignInAsync(config, "user@example.test", "synthetic-password"); throw new Exception("Malformed error accepted"); }
        catch (AuthFailureException error) { check(error.Diagnostic.Stage == AuthStage.Response && error.Diagnostic.Category == AuthFailureCategory.InvalidResponse, "non-object auth error cannot escape structured response handling"); }

        var before = SecureStorage.Default.Values.ToDictionary();
        using var networkHttp = new HttpClient(new Handler((request, token) => throw new HttpRequestException("private network failure")));
        try { await new SupabaseAuthSessionService(networkHttp).RefreshSessionAsync(config); } catch (AuthFailureException) { }
        check(before.Count == SecureStorage.Default.Values.Count && before.All(pair => SecureStorage.Default.Values.GetValueOrDefault(pair.Key) == pair.Value),
            "transient refresh failure preserves saved tokens");
        SecureStorage.Default.Values.Clear();
        try { await service.GetValidAccessTokenAsync(config); throw new Exception("Missing session accepted"); }
        catch (AuthFailureException error) { check(error.Diagnostic.Category == AuthFailureCategory.Session, "missing saved refresh token requests login instead of blaming device storage"); }
        foreach (var item in before) SecureStorage.Default.Values[item.Key] = item.Value;

        var invalidStore = new TaliStore();
        invalidStore.Data.Config.SupabaseUrl = "http://invalid.example.test";
        var invalidPage = new LoginPage(new LocalAuthenticationService(), new FakeAuth(), invalidStore, () => Task.CompletedTask);
        typeof(LoginPage).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(invalidPage, null);
        await Invoke(invalidPage, "SignInAsync", "user@example.test", "synthetic-password");
        check(Field<AuthDiagnostic>(invalidPage, "_lastDiagnostic").Category == AuthFailureCategory.Configuration && Field<Button>(invalidPage, "_copyDiagnosticButton").IsVisible,
            "invalid saved configuration produces a copyable configuration diagnostic");
        check(new AuthDiagnostic(AuthStage.Configuration, AuthFailureCategory.Configuration, new TaliConfig { SupabaseUrl = null! }).ProjectMismatch,
            "diagnosing null persisted URL does not fail inside the error handler");

        var openingPage = Page(new FakeAuth(), () => throw new OperationCanceledException("Synthetic navigation cancellation"));
        await Invoke(openingPage, "SignInAsync", "private@example.test", "private-password");
        check(Field<AuthDiagnostic>(openingPage, "_lastDiagnostic").Category == AuthFailureCategory.Navigation
            && !Field<Label>(openingPage, "_signInFeedback").Text.Contains("red"), "post-auth navigation cancellation is not mislabeled as network");

        var mismatchConfig = new TaliConfig { SupabaseUrl = "https://old-private-project.example.test", SupabaseAnonKey = "private-key" };
        var mismatch = new AuthDiagnostic(AuthStage.ConnectionCheck, AuthFailureCategory.Ready, mismatchConfig, 200, "private@example.test", "unsafe@example.test") { Build = "1.11 (13)" };
        check(mismatch.ProjectMismatch && mismatchConfig.SupabaseUrl == "https://old-private-project.example.test" && mismatchConfig.SupabaseAnonKey == "private-key", "configuration drift is reported without overwriting saved connection");
        var probe = Page(new FakeAuth { Probe = () => Task.FromResult(mismatch) });
        await Invoke(probe, "CheckConnectionAsync");
        check(probe.GetVisualTreeDescendants().OfType<ScrollView>().Any() && Field<Button>(probe, "_copyDiagnosticButton").IsVisible,
            "connection result/copy controls remain inside a scrollable form");
        typeof(LoginPage).GetMethod("ToggleHelp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(probe, null);
        check(Field<VerticalStackLayout>(probe, "_supportPanel").IsVisible && Field<Label>(probe, "_supportDetails").Text.Contains("Referencia:")
            && Field<Button>(probe, "_connectionButton").IsEnabled,
            "opening help exposes preserved diagnostic details and usable connection check");
        await Invoke(probe, "CopyDiagnosticAsync");
        var copied = Clipboard.Default.Text!;
        var keys = copied.Split(Environment.NewLine).Select(line => line.Split('=')[0]).ToArray();
        check(keys.SequenceEqual(new[] { "UTC", "Build", "Stage", "Category", "HTTP", "ServerCode", "ProjectMismatch", "Ref" }), "copy action contains only approved support fields");
        check(copied.Contains("Build=1.11 (13)") && copied.Contains("ProjectMismatch=true") && !copied.Contains("private") && !copied.Contains("unsafe") && !copied.Contains("http"),
            "copied diagnostic includes build/drift but no identity, URL, key, token or unsafe reference");
        typeof(LoginPage).GetMethod("ToggleHelp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(probe, null);
        check(!Field<VerticalStackLayout>(probe, "_supportPanel").IsVisible && Field<AuthDiagnostic>(probe, "_lastDiagnostic").ProjectMismatch,
            "closing help preserves the current diagnostic for later support");
    }
}
