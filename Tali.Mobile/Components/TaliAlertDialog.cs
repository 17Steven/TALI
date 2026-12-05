using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Tali.Mobile.Components;

internal enum TaliAlertTone
{
    Info,
    Success,
    Warning,
    Danger
}

internal static class TaliAlertDialog
{
    private static readonly Color Primary = Color.FromArgb("#003C72");
    private static readonly Color Success = Color.FromArgb("#237A50");
    private static readonly Color Soft = Color.FromArgb("#EDF4FB");
    private static readonly Color Text = Color.FromArgb("#15344F");
    private static readonly Color Muted = Color.FromArgb("#526B82");
    private static readonly Color BorderColor = Color.FromArgb("#CADCEA");
    private static readonly Color Danger = Color.FromArgb("#B94A48");
    private static readonly Color Warning = Color.FromArgb("#8A5700");

    public static Task ShowAsync(ContentPage page, string title, string message, string cancel, TaliAlertTone tone = TaliAlertTone.Info)
        => ShowInternalAsync(page, title, message, cancel, null, tone);

    public static async Task<bool> ConfirmAsync(ContentPage page, string title, string message, string accept, string cancel, TaliAlertTone tone = TaliAlertTone.Warning)
        => await ShowInternalAsync(page, title, message, cancel, accept, tone) == accept;

    public static async Task<string?> ActionSheetAsync(ContentPage page, string title, string cancel, params string[] actions)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = GetHost(page);
        using var session = TaliOverlaySession.TryCreate(host);
        if (session is null) return null;
        var overlay = CreateOverlay(host);

        Border? card = null;
        var actionStack = new VerticalStackLayout { Spacing = 9, Padding = new Thickness(18, 10, 18, 8) };
        foreach (var action in actions.Where(action => !string.IsNullOrWhiteSpace(action)))
        {
            var button = CreateActionButton(action, Primary, Colors.White, true);
            button.Clicked += async (_, _) => await CloseAsync(action);
            actionStack.Add(button);
        }

        var cancelButton = CreateActionButton(cancel, Colors.Transparent, Muted, false);
        cancelButton.Clicked += async (_, _) => await CloseAsync(null);
        actionStack.Add(cancelButton);

        card = CreateCard(
            CreateHeader(title, "Elige cómo quieres continuar", FontAwesomeGlyphs.LayerGroup, Primary),
            actionStack,
            null);

        overlay.Add(card);
        await session.OpenAsync(overlay, card, () => CloseAsync(null));
        return await completion.Task;

        async Task CloseAsync(string? result)
        {
            try
            {
                if (await session.CloseAsync()) completion.TrySetResult(result);
            }
            catch (Exception error) { completion.TrySetException(error); }
        }
    }

    private static async Task<string?> ShowInternalAsync(ContentPage page, string title, string message, string cancel, string? accept, TaliAlertTone tone)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = GetHost(page);
        using var session = TaliOverlaySession.TryCreate(host);
        if (session is null) return null;
        var overlay = CreateOverlay(host);
        var toneColor = ToneColor(tone);
        Border? card = null;

        var body = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(18, 14, 18, 6),
            Children =
            {
                new Label
                {
                    Text = message,
                    TextColor = Muted,
                    FontSize = 14,
                    LineBreakMode = LineBreakMode.WordWrap
                }
            }
        };

        var footer = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            Padding = new Thickness(14, 10, 14, 14)
        };

        var cancelButton = CreateActionButton(cancel, Colors.Transparent, accept is null ? toneColor : Muted, false);
        cancelButton.Clicked += async (_, _) => await CloseAsync(cancel);
        footer.Add(cancelButton.Column(accept is null ? 2 : 1));

        if (accept is not null)
        {
            var acceptButton = CreateActionButton(accept, toneColor, Colors.White, true);
            acceptButton.Clicked += async (_, _) => await CloseAsync(accept);
            footer.Add(acceptButton.Column(2));
        }

        card = CreateCard(
            CreateHeader(title, HeaderSubtitle(tone), ToneGlyph(tone), toneColor),
            body,
            footer);

        overlay.Add(card);
        await session.OpenAsync(overlay, card, () => CloseAsync(null));
        return await completion.Task;

        async Task CloseAsync(string? result)
        {
            try
            {
                if (await session.CloseAsync()) completion.TrySetResult(result);
            }
            catch (Exception error) { completion.TrySetException(error); }
        }
    }

    private static Grid GetHost(ContentPage page)
    {
        if (page.Content is Grid grid) return grid;

        var original = page.Content;
        var host = new Grid();
        if (original is not null) host.Add(original);
        page.Content = host;
        return host;
    }

    private static Grid CreateOverlay(Grid host)
    {
        var overlay = new Grid
        {
            BackgroundColor = Color.FromArgb("A615344F"),
            Padding = new Thickness(18, 30)
        };
        Grid.SetRowSpan(overlay, Math.Max(1, host.RowDefinitions.Count));
        return overlay;
    }

    private static Border CreateCard(View header, View body, View? footer)
    {
        var content = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(1)),
                new RowDefinition(GridLength.Auto)
            },
            Children =
            {
                header.Row(0),
                new BoxView { BackgroundColor = BorderColor }.Row(1),
                body.Row(2)
            }
        };

        if (footer is not null)
        {
            content.RowDefinitions.Add(new RowDefinition(new GridLength(1)));
            content.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            content.Add(new BoxView { BackgroundColor = BorderColor }.Row(3));
            content.Add(footer.Row(4));
        }

        return new Border
        {
            BackgroundColor = Colors.White,
            Stroke = BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 30 },
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 560,
            Opacity = 1,
            Scale = 1,
            TranslationY = 0,
            Shadow = new Shadow
            {
                Brush = Colors.Black,
                Offset = new Point(0, 12),
                Radius = 28,
                Opacity = 0.24f
            },
            Content = content
        };
    }

    private static View CreateHeader(string title, string subtitle, string glyph, Color toneColor)
        => new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(50)),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 12,
            Padding = new Thickness(18, 17, 18, 15),
            Children =
            {
                new Border
                {
                    BackgroundColor = Soft,
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 25 },
                    WidthRequest = 48,
                    HeightRequest = 48,
                    Content = new Image
                    {
                        Source = IconSource(glyph, toneColor, 21),
                        HorizontalOptions = LayoutOptions.Center,
                        VerticalOptions = LayoutOptions.Center
                    }
                }.Column(0).CenterVertical(),
                new VerticalStackLayout
                {
                    Spacing = 2,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = title, TextColor = Text, FontSize = 20, FontAttributes = FontAttributes.Bold },
                        new Label { Text = subtitle, TextColor = Muted, FontSize = 11, LineBreakMode = LineBreakMode.WordWrap }
                    }
                }.Column(1)
            }
        };

    private static Button CreateActionButton(string text, Color background, Color textColor, bool filled)
        => new()
        {
            Text = text,
            BackgroundColor = background,
            BorderColor = filled ? Colors.Transparent : BorderColor,
            BorderWidth = filled ? 0 : 1,
            TextColor = textColor,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold,
            FontSize = 13,
            Padding = new Thickness(16, 11),
            MinimumHeightRequest = 44
        };

    private static Color ToneColor(TaliAlertTone tone)
        => tone switch
        {
            TaliAlertTone.Success => Success,
            TaliAlertTone.Warning => Warning,
            TaliAlertTone.Danger => Danger,
            _ => Primary
        };

    private static string ToneGlyph(TaliAlertTone tone)
        => tone switch
        {
            TaliAlertTone.Success => FontAwesomeGlyphs.Check,
            TaliAlertTone.Warning => FontAwesomeGlyphs.TriangleExclamation,
            TaliAlertTone.Danger => FontAwesomeGlyphs.Trash,
            _ => FontAwesomeGlyphs.Info
        };

    private static string HeaderSubtitle(TaliAlertTone tone)
        => tone switch
        {
            TaliAlertTone.Success => "Todo quedó actualizado",
            TaliAlertTone.Warning => "Revisa antes de continuar",
            TaliAlertTone.Danger => "Esta acción necesita confirmación",
            _ => "Información importante"
        };

    private static FontImageSource IconSource(string glyph, Color color, double size)
        => new() { Glyph = glyph, FontFamily = "FontAwesomeSolid", Color = color, Size = size };
}


