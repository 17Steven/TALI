using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

namespace Tali.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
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
        builder.Services.AddSingleton<ISupabaseAuthSessionService>(_ => new SupabaseAuthSessionService(
            new HttpClient(new AuthOnlyHandler(new HttpClientHandler { AllowAutoRedirect = false }, new Uri(TaliConfig.DefaultSupabaseUrl).Host))));
        builder.Services.AddSingleton<ITaliCloudSyncService, DisabledBusinessSync>();
        builder.Services.AddSingleton<ILocalAuthenticationService, LocalAuthenticationService>();
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }
}

public sealed class DisabledBusinessSync : ITaliCloudSyncService
{
    private static Task<TaliCloudSyncResult> Blocked() => Task.FromResult(new TaliCloudSyncResult
    {
        Success = false, Message = "Ensayo de migración: sincronización del negocio bloqueada. Solo datos locales."
    });
    public Task<TaliCloudSyncResult> SyncAsync(TaliStore store, CancellationToken cancellationToken = default) => Blocked();
    public Task<TaliCloudSyncResult> SyncSolicitudesAsync(TaliStore store, CancellationToken cancellationToken = default) => Blocked();
    public Task<TaliCloudSyncResult> UploadPackagedBackupMovementsAsync(TaliStore store, CancellationToken cancellationToken = default) => Blocked();
}
