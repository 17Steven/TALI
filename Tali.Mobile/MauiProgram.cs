using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Tali.Mobile.Services;
#if ANDROID
using Microsoft.Maui.Handlers;
#endif

namespace Tali.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

#if ANDROID
        EntryHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        EditorHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        PickerHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
        DatePickerHandler.Mapper.AppendToMapping("TaliRoundedFields", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
#endif

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("fa-solid-900.ttf", "FontAwesomeSolid");
            });

        builder.Services.AddSingleton<TaliStore>();
        builder.Services.AddSingleton<ISupabaseAuthSessionService>(_ => new SupabaseAuthSessionService(new HttpClient()));
        builder.Services.AddSingleton<ITaliCloudSyncService>(services => new TaliSupabaseSyncService(new HttpClient(), services.GetRequiredService<ISupabaseAuthSessionService>()));
        builder.Services.AddSingleton<ILocalAuthenticationService, LocalAuthenticationService>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
    }
}
