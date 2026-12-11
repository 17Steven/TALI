using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Tali.Mobile;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    checks++;
}

T Field<T>(LoginPage page, string name) => (T)typeof(LoginPage).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;
Task SignIn(LoginPage page, string? email = "user@example.test", string? password = "synthetic-password")
    => (Task)typeof(LoginPage).GetMethod("SignInAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [email, password])!;
LoginPage Page(ISupabaseAuthSessionService auth, TaliStore? store = null, Func<Task>? unlock = null)
{
    var page = new LoginPage(new LocalAuthenticationService(), auth, store ?? new TaliStore(), unlock ?? (() => Task.CompletedTask));
    typeof(LoginPage).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
    return page;
}

if (args.Contains("--production-ui-baseline"))
{
    var initialPage = Page(new FakeAuth());
    var control = Field<Button>(initialPage, "_connectionButton");
    var displayed = true;
    for (Element? current = control; current is not null; current = current.Parent)
        if (current is VisualElement view && !view.IsVisible) displayed = false;
    Check(!displayed, "production login keeps technical support controls collapsed initially");
    return;
}

if (args.Contains("--stage-baseline"))
{
    var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"role\":\"authenticated\",\"email\":\"user@example.test\",\"sub\":\"synthetic-id\"}")).TrimEnd('=');
    var body = JsonSerializer.Serialize(new { access_token = "eyJhbGciOiJIUzI1NiJ9." + encoded + ".signature", refresh_token = "synthetic-refresh", expires_in = 3600 });
    using var client = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) })));
    SecureStorage.Default.WriteError = new OperationCanceledException("Synthetic local keystore cancellation");
    var storagePage = Page(new SupabaseAuthSessionService(client));
    await SignIn(storagePage);
    SecureStorage.Default.WriteError = null;
    Check(Field<Label>(storagePage, "_signInFeedback").Text.Contains("guardar") && !Field<Label>(storagePage, "_signInFeedback").Text.Contains("conectar"),
        "post-auth secure storage cancellation is not mislabeled as internet failure");
    return;
}

var pending = new TaskCompletionSource<SupabaseAuthSessionState>();
var fake = new FakeAuth { SignIn = () => pending.Task };
var unlocked = 0;
var page = Page(fake, unlock: () => { unlocked++; return Task.CompletedTask; });
var attempt = SignIn(page);
var submit = page.GetVisualTreeDescendants().OfType<Button>().Single(button => button.Text == "Iniciando sesión…");
Check(!attempt.IsCompleted && !submit.IsEnabled && page.GetVisualTreeDescendants().OfType<ActivityIndicator>().Any(progress => progress.IsRunning && progress.IsVisible),
    "pending login immediately disables submit and displays progress");
Check(Field<Label>(page, "_signInFeedback").IsVisible && Field<Label>(page, "_signInFeedback").Text.Contains("Conectando"),
    "pending login has visible feedback");
await SignIn(page);
Check(fake.SignInCalls == 1, "duplicate taps do not send another login");
pending.SetResult(new(true, true, "user@example.test", "synthetic-id", DateTimeOffset.UtcNow.AddHours(1)));
await attempt;
Check(unlocked == 1 && fake.StateReads == 0, "successful session navigates once without redundant secure storage reads");
Check(Field<Button>(page, "_signInButton").IsEnabled && !Field<ActivityIndicator>(page, "_signInProgress").IsRunning,
    "success restores controls");

fake = new FakeAuth { SignIn = () => throw new AuthFailureException(new(AuthStage.Response, AuthFailureCategory.Credentials, new TaliConfig())), FailStateReads = true };
page = Page(fake);
var originalContent = page.Content;
await SignIn(page);
Check(Field<Label>(page, "_signInFeedback").Text.Contains("no son correctos") && fake.StateReads == 0,
    "credential error is visible even when session storage cannot be read");
Check(ReferenceEquals(originalContent, page.Content) && Field<Button>(page, "_signInButton").IsEnabled,
    "failed login preserves the form and allows retry");
fake.SignIn = () => Task.FromResult(SupabaseAuthSessionState.SignedOut);
await SignIn(page);
Check(fake.SignInCalls == 2, "retry is accepted after failure");

var savePending = new TaskCompletionSource();
var store = new TaliStore { Save = () => savePending.Task };
store.Data.Config.SupabaseUrl = "";
fake = new FakeAuth();
page = Page(fake, store);
attempt = SignIn(page);
Check(!attempt.IsCompleted && !Field<Button>(page, "_signInButton").IsEnabled && fake.SignInCalls == 0,
    "configuration preparation is inside busy guard");
savePending.SetException(new IOException("Synthetic configuration write failure"));
await attempt;
Check(Field<Label>(page, "_signInFeedback").IsVisible && Field<Button>(page, "_signInButton").IsEnabled && fake.SignInCalls == 0,
    "configuration save failure is caught and shown before auth");

fake = new FakeAuth();
page = Page(fake);
await SignIn(page, "", "");
Check(fake.SignInCalls == 0 && Field<Label>(page, "_signInFeedback").Text.Contains("correo y contraseña"),
    "missing credentials show actionable feedback without network");

var config = new TaliConfig { SupabaseUrl = "https://offline.example.test", SupabaseAnonKey = "synthetic-publishable-key" };
var header = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\"}")).TrimEnd('=');
var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"role\":\"authenticated\",\"email\":\"user@example.test\",\"sub\":\"synthetic-id\"}")).TrimEnd('=');
var jwt = header + "." + payload + ".synthetic-signature";
var sessionJson = JsonSerializer.Serialize(new { access_token = jwt, refresh_token = "synthetic-refresh", expires_in = 3600, user = new { email = "user@example.test", id = "synthetic-id" } });
var requests = new List<string>();
using var http = new HttpClient(new Handler(async (request, token) =>
{
    requests.Add(request.RequestUri!.PathAndQuery);
    if (request.RequestUri.AbsolutePath == "/rest/v1/rpc/tali_current_access")
        return new(HttpStatusCode.OK) { Content = new StringContent("{\"role\":\"admin\"}") };
    Check(request.Headers.GetValues("apikey").Single() == "synthetic-publishable-key", "auth request uses publishable key");
    if (request.RequestUri.Query.Contains("password"))
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        Check(body.RootElement.GetProperty("email").GetString() == "user@example.test" && body.RootElement.GetProperty("password").GetString() == "synthetic-password", "password grant body preserves credentials");
    }
    return new(HttpStatusCode.OK) { Content = new StringContent(sessionJson) };
}));
var service = new SupabaseAuthSessionService(http);
var state = await service.SignInAsync(config, " user@example.test ", "synthetic-password");
Check(state.IsSignedIn && state.HasRefreshToken && state.Email == "user@example.test", "successful password grant persists session");
Check(await service.GetValidAccessTokenAsync(config) == jwt && requests.Count == 3 && service.AccessRole == "admin", "valid persisted session avoids token refresh but revalidates membership");
await service.RefreshSessionAsync(config);
Check(requests[^2] == "/auth/v1/token?grant_type=refresh_token" && requests.Last() == "/rest/v1/rpc/tali_current_access", "refresh uses expected grant and revalidates membership");

using var rejectedHttp = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
    { Content = new StringContent("{\"error_code\":\"invalid_credentials\",\"msg\":\"synthetic-private-detail\"}") })));
page = Page(new SupabaseAuthSessionService(rejectedHttp));
await SignIn(page);
Check(Field<Label>(page, "_signInFeedback").Text.Contains("no son correctos") && !Field<Label>(page, "_signInFeedback").Text.Contains("synthetic-private-detail"),
    "real auth transport rejection becomes safe visible credential feedback");

SecureStorage.Default.FailWrites = true;
page = Page(service);
await SignIn(page);
Check(Field<Label>(page, "_signInFeedback").IsVisible && Field<Button>(page, "_signInButton").IsEnabled,
    "secure session persistence failure surfaces and releases submit");
SecureStorage.Default.FailWrites = false;

using var stalledHttp = new HttpClient(new Handler(async (request, token) =>
{
    await Task.Delay(Timeout.InfiniteTimeSpan, token);
    return new(HttpStatusCode.OK);
})) { Timeout = Timeout.InfiniteTimeSpan };
var stalledService = new SupabaseAuthSessionService(stalledHttp);
using (var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
{
    try { await stalledService.SignInAsync(config, "user@example.test", "synthetic-password", cancel.Token); throw new Exception("Caller cancellation ignored"); }
    catch (OperationCanceledException) { Check(cancel.IsCancellationRequested, "auth propagates caller cancellation"); }
}
page = Page(stalledService);
var timer = Stopwatch.StartNew();
await SignIn(page);
Check(timer.Elapsed > TimeSpan.FromSeconds(43) && timer.Elapsed < TimeSpan.FromSeconds(60), "stalled auth has a forty-five-second request deadline");
Check(Field<Label>(page, "_signInFeedback").Text.Contains("tiempo de espera") && Field<Button>(page, "_signInButton").IsEnabled,
    "timeout displays connection feedback and allows retry");
Check(CustomerMessages.Error(new InvalidOperationException("email_not_confirmed")).Contains("Confirma tu correo"), "unconfirmed email has actionable message");
await AuthDiagnosticsRegression.RunAsync(Check);
foreach (var role in new string?[] { "admin", "operator", "viewer", null, "owner" })
{
    using var membershipHttp = new HttpClient(new Handler((request, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    { Content = new StringContent(request.RequestUri!.AbsolutePath.Contains("tali_current_access") ? JsonSerializer.Serialize(new { role }) : sessionJson) })));
    var memberService = new SupabaseAuthSessionService(membershipHttp);
    var allowed = role is "admin" or "operator" or "viewer";
    var entered = false;
    try { entered = (await memberService.SignInAsync(config, "user@example.test", "synthetic-password")).IsSignedIn; }
    catch (InvalidOperationException) { }
    Check(entered == allowed && memberService.AccessRole == (allowed ? role : ""), "membership gate allows only active known roles: " + (role ?? "missing"));
    if (!allowed) Check(!(await memberService.GetSessionStateAsync()).IsSignedIn, "denied membership clears persisted credentials");
}
Check(TaliConfig.IsBlockedSupabaseSecret("sb_secret_fake"), "new administrative secret key is rejected by clients");
var servicePayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"role\":\"service_role\"}")).TrimEnd('=');
Check(TaliConfig.IsBlockedSupabaseSecret("eyJhbGciOiJIUzI1NiJ9." + servicePayload + ".signature"), "encoded service role JWT is rejected by clients");
Console.WriteLine($"{checks} checks passed. Headless production view/state and isolated transport; Android rendering, keystore and live account login are not verified.");

sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
}

sealed class FakeAuth : ISupabaseAuthSessionService
{
    public Func<Task<SupabaseAuthSessionState>> SignIn { get; set; } = () => Task.FromResult(SupabaseAuthSessionState.SignedOut);
    public bool FailStateReads { get; init; }
    public int StateReads { get; private set; }
    public int SignInCalls { get; private set; }
    public Task<SupabaseAuthSessionState> GetSessionStateAsync()
    {
        StateReads++;
        if (FailStateReads) throw new InvalidOperationException("Synthetic storage read failure");
        return Task.FromResult(SupabaseAuthSessionState.SignedOut);
    }
    public Task<SupabaseAuthSessionState> SignInAsync(TaliConfig config, string email, string password, CancellationToken cancellationToken = default)
    { SignInCalls++; return SignIn(); }
    public Task<SupabaseAuthSessionState> RefreshSessionAsync(TaliConfig config, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SignOutAsync(TaliConfig config, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Func<Task<AuthDiagnostic>> Probe { get; set; } = () => Task.FromResult(new AuthDiagnostic(AuthStage.ConnectionCheck, AuthFailureCategory.Ready, new TaliConfig()));
    public Task<AuthDiagnostic> CheckConnectionAsync(TaliConfig config, CancellationToken cancellationToken = default) => Probe();
}
