using Microsoft.Maui.Controls;
namespace Tali.Mobile;

public sealed class App : Application
{
    private readonly MainPage _mainPage;

    public App(MainPage mainPage)
    {
        _mainPage = mainPage;
        UserAppTheme = AppTheme.Light;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var navigation = new NavigationPage(_mainPage)
        {
            BarBackgroundColor = Color.FromArgb("#F4FBFA"),
            BarTextColor = Color.FromArgb("#173E45")
        };

        return new Window(navigation);
    }
}
