using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

namespace Tali.Mobile;

// Test-only app with separate package/SQLite/SecureStorage and an immutable network allowlist.
public static class MauiProgram
{
    private const string TestHost = "ovxmbocmwcogwodttgwk.supabase.co";
    private const string TestBusiness = "e0667021-d0a5-483a-b4a5-385c26f0b527";

    public static MauiApp CreateMauiApp()
    {
        using var resource = typeof(MauiProgram).Assembly.GetManifestResourceStream("Tali.SandboxEnvironment")!;
        using var environment = JsonDocument.Parse(resource);
        var cfg = environment.RootElement;
        if (cfg.GetProperty("ProjectUrl").GetString() != "https://" + TestHost
            || cfg.GetProperty("BusinessId").GetString() != TestBusiness)
            throw new InvalidOperationException("Only the isolated test project is permitted.");
        var folder = FileSystem.AppDataDirectory;
        if (!File.Exists(Path.Combine(folder, "tali.db3")) && !File.Exists(Path.Combine(folder, "tali-data.json")))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "tali-data.json"), JsonSerializer.Serialize(new TaliState
            {
                Config = new TaliConfig
                {
                    Negocio = "TALI PRUEBAS", Duena = "Pruebas", Moneda = "COP",
                    SupabaseUrl = "https://" + TestHost,
                    SupabaseAnonKey = cfg.GetProperty("PublishableKey").GetString()!,
                    NegocioSyncId = TestBusiness
                }
            }));
        }
        var builder = MauiApp.CreateBuilder();
        EntryHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        EditorHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        PickerHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        DatePickerHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        builder.UseMauiApp<App>().ConfigureFonts(fonts => fonts.AddFont("fa-solid-900.ttf", "FontAwesomeSolid"));
        builder.Services.AddSingleton<TaliStore>();
        builder.Services.AddSingleton<ISupabaseAuthSessionService>(_ => new SupabaseAuthSessionService(Client()));
        builder.Services.AddSingleton<ITaliCloudSyncService>(services => new TaliSupabaseSyncService(Client(), services.GetRequiredService<ISupabaseAuthSessionService>()));
        builder.Services.AddSingleton<ILocalAuthenticationService, LocalAuthenticationService>();
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }

    private static HttpClient Client() => new(new TestProjectOnlyHandler());

    private sealed class TestProjectOnlyHandler : DelegatingHandler
    {
        public TestProjectOnlyHandler() : base(new HttpClientHandler { AllowAutoRedirect = false }) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Scheme != "https" || uri.Host != TestHost || uri.Port != 443
                || !(uri.AbsolutePath.StartsWith("/rest/v1/", StringComparison.Ordinal)
                    || uri.AbsolutePath is "/auth/v1/token" or "/auth/v1/settings" or "/auth/v1/logout"))
                throw new InvalidOperationException("This test app blocks every connection outside its sandbox.");
            return base.SendAsync(request, cancellationToken);
        }
    }
}
