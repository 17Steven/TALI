using Microsoft.Maui.Controls.Shapes;

namespace Tali.Mobile.Components;

public sealed class TaliLoadingView : Grid
{
    public TaliLoadingView(string message)
    {
        BackgroundColor = Color.FromArgb("#F5F9FD");
        Padding = 32;
        var logo = new Image
        {
            Source = "tali_brand_logo_v2_ui.png",
            Aspect = Aspect.AspectFit,
            HeightRequest = 176,
            MaximumWidthRequest = 300,
            HorizontalOptions = LayoutOptions.Center
        };
        SemanticProperties.SetDescription(logo, "Logo TALI Sky Design");
        var progress = new StartupProgressBar
        {
            ProgressColor = Color.FromArgb("#003C72"),
            BackgroundColor = Color.FromArgb("#E4EFF8"),
            HeightRequest = 8,
            MaximumWidthRequest = 240,
            HorizontalOptions = LayoutOptions.Fill
        };
        SemanticProperties.SetDescription(progress, message);
        Children.Add(new VerticalStackLayout
        {
            Spacing = 22,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children =
            {
                logo,
                new Border
                {
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 4 },
                    MaximumWidthRequest = 240,
                    HorizontalOptions = LayoutOptions.Fill,
                    Content = progress
                },
                new Label
                {
                    Text = message,
                    TextColor = Color.FromArgb("#526B82"),
                    FontSize = 14,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            }
        });
    }

    public static View Error(string message, Func<Task> retry)
    {
        var button = new Button
        {
            Text = "Reintentar",
            BackgroundColor = Color.FromArgb("#003C72"),
            TextColor = Colors.White,
            CornerRadius = 18
        };
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            await retry();
        };
        return new VerticalStackLayout
        {
            Padding = 32,
            Spacing = 20,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Image { Source = "tali_brand_logo_v2_ui.png", Aspect = Aspect.AspectFit, HeightRequest = 150 },
                new Label { Text = message, TextColor = Color.FromArgb("#15344F"), HorizontalTextAlignment = TextAlignment.Center },
                button
            }
        };
    }

    private sealed class StartupProgressBar : ProgressBar
    {
        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
#if ANDROID
            if (Handler?.PlatformView is Android.Widget.ProgressBar progress)
            {
                // Initialization has no measurable percentage; never simulate progress.
                progress.Indeterminate = true;
                progress.IndeterminateTintList = Android.Content.Res.ColorStateList.ValueOf(
                    Android.Graphics.Color.ParseColor("#003C72"));
            }
#endif
        }
    }
}
