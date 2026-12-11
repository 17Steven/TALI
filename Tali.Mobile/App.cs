using Microsoft.Maui.Controls;
using Tali.Mobile.Services;

namespace Tali.Mobile;

public sealed class App : Application
{
    private readonly MainPage _mainPage;
    private readonly ILocalAuthenticationService _authentication;
    private readonly ISupabaseAuthSessionService _authSession;
    private readonly TaliStore _store;

    public App(
        MainPage mainPage,
        ILocalAuthenticationService authentication,
        ISupabaseAuthSessionService authSession,
        TaliStore store)
    {
        _mainPage = mainPage;
        _authentication = authentication;
        _authSession = authSession;
        _store = store;
        UserAppTheme = AppTheme.Light;
    }

    protected override void OnResume()
    {
        base.OnResume();
        _mainPage.ResumeAutomaticSync();
    }

    protected override void OnSleep()
    {
        _mainPage.SuspendAutomaticSync();
        base.OnSleep();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        NavigationPage? navigation = null;
        LoginPage? login = null;

        LoginPage CreateLoginPage()
        {
            login = new LoginPage(_authentication, _authSession, _store, async () =>
            {
                await navigation!.PushAsync(_mainPage);
                await _mainPage.ActivateAfterLoginAsync();
                navigation.Navigation.RemovePage(login!);
            });

            return login;
        }

        login = CreateLoginPage();
        _mainPage.ReturnToLoginAsync = async () =>
        {
            var nextLogin = CreateLoginPage();
            await navigation!.PushAsync(nextLogin);
            if (navigation.Navigation.NavigationStack.Contains(_mainPage))
                navigation.Navigation.RemovePage(_mainPage);
        };

        navigation = new NavigationPage(login)
        {
            BarBackgroundColor = Color.FromArgb("#F5F9FD"),
            BarTextColor = Color.FromArgb("#15344F")
        };

        return new Window(navigation);
    }
}
