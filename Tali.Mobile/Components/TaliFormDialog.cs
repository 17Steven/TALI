using System.Globalization;
using Microsoft.Maui.Controls.Shapes;

namespace Tali.Mobile.Components;

internal enum TaliFieldKind
{
    Text,
    Number,
    Choice,
    Segmented,
    Date,
    Password,
    Multiline
}

internal sealed record TaliFormOption(string Value, string Label);

internal sealed record TaliFormField(
    string Key,
    string Label,
    TaliFieldKind Kind = TaliFieldKind.Text,
    string InitialValue = "",
    string Placeholder = "",
    bool Required = false,
    IReadOnlyList<TaliFormOption>? Options = null,
    string HelperText = "");

internal sealed class TaliFormRequest
{
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string IconGlyph { get; init; }
    public required string SubmitText { get; init; }
    public required IReadOnlyList<TaliFormField> Fields { get; init; }
    public Action<IReadOnlyDictionary<string, View>>? ConfigureControls { get; init; }
}

internal static class TaliFormDialog
{
    private static readonly Color Primary = Color.FromArgb("#003C72");
    private static readonly Color Secondary = Color.FromArgb("#24649A");
    private static readonly Color Soft = Color.FromArgb("#EDF4FB");
    private static readonly Color FieldBackground = Color.FromArgb("#F5F9FD");
    private static readonly Color Text = Color.FromArgb("#15344F");
    private static readonly Color Muted = Color.FromArgb("#526B82");
    private static readonly Color BorderColor = Color.FromArgb("#CADCEA");
    private static readonly Color Error = Color.FromArgb("#B94A48");
    private static readonly CultureInfo ColombianCulture = new("es-CO");

    public static async Task<IReadOnlyDictionary<string, string>?> ShowAsync(Grid host, TaliFormRequest request)
    {
        using var session = TaliOverlaySession.TryCreate(host);
        if (session is null) return null;
        var completion = new TaskCompletionSource<IReadOnlyDictionary<string, string>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var controls = new Dictionary<string, View>();
        var valueReaders = new Dictionary<string, Func<string>>();
        var errorLabel = new Label
        {
            TextColor = Error,
            FontSize = 11,
            IsVisible = false,
            LineBreakMode = LineBreakMode.WordWrap
        };

        var overlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#A615344F"),
            Padding = new Thickness(16, 28)
        };
        Grid.SetRowSpan(overlay, Math.Max(1, host.RowDefinitions.Count));

        var fields = new VerticalStackLayout { Spacing = 13, Padding = new Thickness(0, 2, 0, 4) };
        foreach (var definition in request.Fields)
            fields.Add(BuildField(definition, controls, valueReaders));
        fields.Add(errorLabel);

        var closeButton = new ImageButton
        {
            Source = IconSource(FontAwesomeGlyphs.Xmark, Muted, 17),
            BackgroundColor = Colors.Transparent,
            WidthRequest = 38,
            HeightRequest = 38,
            Padding = 10
        };

        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(46)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(40))
            },
            ColumnSpacing = 10,
            Padding = new Thickness(18, 16, 12, 13),
            Children =
            {
                new Border
                {
                    BackgroundColor = Soft,
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 23 },
                    WidthRequest = 44,
                    HeightRequest = 44,
                    Content = new Image
                    {
                        Source = IconSource(request.IconGlyph, Primary, 20),
                        HorizontalOptions = LayoutOptions.Center,
                        VerticalOptions = LayoutOptions.Center
                    }
                }.Column(0).CenterVertical(),
                new VerticalStackLayout
                {
                    Spacing = 1,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = request.Title, TextColor = Text, FontSize = 19, FontAttributes = FontAttributes.Bold },
                        new Label { Text = request.Subtitle, TextColor = Muted, FontSize = 11, LineBreakMode = LineBreakMode.WordWrap }
                    }
                }.Column(1),
                closeButton.Column(2).CenterVertical()
            }
        };

        var cancelButton = new Button
        {
            Text = "Cancelar",
            BackgroundColor = Colors.Transparent,
            TextColor = Muted,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold,
            FontSize = 13,
            Padding = new Thickness(14, 10)
        };
        var submitButton = new Button
        {
            Text = request.SubmitText,
            BackgroundColor = Primary,
            TextColor = Colors.White,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold,
            FontSize = 13,
            Padding = new Thickness(18, 11)
        };
        var footer = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 6,
            Padding = new Thickness(14, 12, 14, 14),
            Children =
            {
                cancelButton.Column(1),
                submitButton.Column(2)
            }
        };

        var card = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 28 },
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 560,
            HeightRequest = CalculateCardHeight(request.Fields),
            MaximumHeightRequest = 720,
            Shadow = new Shadow
            {
                Brush = Colors.Black,
                Offset = new Point(0, 10),
                Radius = 24,
                Opacity = 0.24f
            },
            Content = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(new GridLength(1)),
                    new RowDefinition(GridLength.Star),
                    new RowDefinition(new GridLength(1)),
                    new RowDefinition(GridLength.Auto)
                },
                Children =
                {
                    header.Row(0),
                    new BoxView { BackgroundColor = BorderColor }.Row(1),
                    new ScrollView
                    {
                        Content = fields,
                        Padding = new Thickness(18, 14, 18, 12)
                    }.Row(2),
                    new BoxView { BackgroundColor = BorderColor }.Row(3),
                    footer.Row(4)
                }
            }
        };
        overlay.Add(card);

        async Task CloseAsync(IReadOnlyDictionary<string, string>? result)
        {
            try
            {
                if (await session.CloseAsync()) completion.TrySetResult(result);
            }
            catch (Exception error) { completion.TrySetException(error); }
        }
        closeButton.Clicked += async (_, _) => await CloseAsync(null);
        cancelButton.Clicked += async (_, _) => await CloseAsync(null);
        submitButton.Clicked += async (_, _) =>
        {
            var values = valueReaders.ToDictionary(pair => pair.Key, pair => pair.Value());
            var missing = request.Fields.FirstOrDefault(field => field.Required && string.IsNullOrWhiteSpace(values[field.Key]));
            if (missing is not null)
            {
                errorLabel.Text = $"Completa el campo “{missing.Label.Replace(" *", "")}”.";
                errorLabel.IsVisible = true;
                controls[missing.Key].Focus();
                return;
            }

            var invalidNumber = request.Fields.FirstOrDefault(field => field.Kind == TaliFieldKind.Number &&
                !string.IsNullOrWhiteSpace(values[field.Key]) &&
                (!TryParseDecimal(values[field.Key], out var parsedValue) || parsedValue < 0));
            if (invalidNumber is not null)
            {
                errorLabel.Text = $"Revisa el valor de “{invalidNumber.Label.Replace(" *", "")}”.";
                errorLabel.IsVisible = true;
                controls[invalidNumber.Key].Focus();
                return;
            }

            await CloseAsync(values);
        };

        request.ConfigureControls?.Invoke(controls);
        await session.OpenAsync(overlay, card, () => CloseAsync(null));
        return await completion.Task;
    }
    private static double CalculateCardHeight(IReadOnlyList<TaliFormField> fields)
    {
        const double chromeHeight = 190;
        var fieldsHeight = fields.Sum(field => field.Kind == TaliFieldKind.Multiline ? 125d : 85d);
        var helperHeight = fields.Count(field => !string.IsNullOrWhiteSpace(field.HelperText)) * 16d;
        return Math.Min(720d, chromeHeight + fieldsHeight + helperHeight);
    }

    public static bool TryParseDecimal(string text, out decimal value)
        => decimal.TryParse(text, NumberStyles.Number, ColombianCulture, out value)
           || decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    private static View BuildField(
        TaliFormField definition,
        IDictionary<string, View> controls,
        IDictionary<string, Func<string>> valueReaders)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Add(new Label
        {
            Text = definition.Required ? $"{definition.Label} *" : definition.Label,
            TextColor = Text,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold
        });

        View control;
        switch (definition.Kind)
        {
            case TaliFieldKind.Choice:
            {
                var options = definition.Options ?? [];
                var picker = new Picker
                {
                    Title = definition.Placeholder,
                    TextColor = Text,
                    TitleColor = Muted,
                    FontSize = 14,
                    ItemsSource = options.Select(option => option.Label).ToList(),
                    HorizontalOptions = LayoutOptions.Fill
                };
                var selectedIndex = options.ToList().FindIndex(option => option.Value == definition.InitialValue);
                picker.SelectedIndex = selectedIndex;
                control = picker;
                valueReaders[definition.Key] = () => picker.SelectedIndex >= 0 && picker.SelectedIndex < options.Count
                    ? options[picker.SelectedIndex].Value
                    : "";
                break;
            }
            case TaliFieldKind.Segmented:
            {
                var options = definition.Options ?? [];
                var selectedValue = string.IsNullOrWhiteSpace(definition.InitialValue) ? options.FirstOrDefault()?.Value ?? "" : definition.InitialValue;
                var grid = new Grid { ColumnSpacing = 4, Padding = 3 };
                var buttons = new List<(Button Button, TaliFormOption Option)>();
                foreach (var option in options)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    var button = new Button
                    {
                        Text = option.Label,
                        CornerRadius = 15,
                        FontSize = 12,
                        FontAttributes = FontAttributes.Bold,
                        Padding = new Thickness(10, 9)
                    };
                    buttons.Add((button, option));
                    grid.Add(button, buttons.Count - 1);
                }

                void RefreshSegment()
                {
                    foreach (var item in buttons)
                    {
                        var selected = item.Option.Value == selectedValue;
                        item.Button.BackgroundColor = selected ? Primary : Colors.Transparent;
                        item.Button.TextColor = selected ? Colors.White : Muted;
                    }
                }

                foreach (var item in buttons)
                {
                    item.Button.Clicked += (_, _) =>
                    {
                        selectedValue = item.Option.Value;
                        RefreshSegment();
                    };
                }
                RefreshSegment();
                control = grid;
                valueReaders[definition.Key] = () => selectedValue;
                break;
            }
            case TaliFieldKind.Date:
            {
                var date = DateTime.TryParse(definition.InitialValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                    ? parsed
                    : DateTime.Today;
                var datePicker = new DatePicker
                {
                    Date = date,
                    Format = "dd/MM/yyyy",
                    TextColor = Text,
                    FontSize = 14,
                    HorizontalOptions = LayoutOptions.Fill
                };
                control = datePicker;
                valueReaders[definition.Key] = () => datePicker.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    ?? DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                break;
            }
            case TaliFieldKind.Multiline:
            {
                var editor = new Editor
                {
                    Text = definition.InitialValue,
                    Placeholder = definition.Placeholder,
                    PlaceholderColor = Muted,
                    TextColor = Text,
                    BackgroundColor = Colors.Transparent,
                    FontSize = 14,
                    AutoSize = EditorAutoSizeOption.TextChanges,
                    MinimumHeightRequest = 82,
                    MaximumHeightRequest = 130
                };
                control = editor;
                valueReaders[definition.Key] = () => editor.Text ?? "";
                break;
            }
            case TaliFieldKind.Password:
            {
                var entry = new Entry
                {
                    Text = definition.InitialValue,
                    Placeholder = definition.Placeholder,
                    PlaceholderColor = Muted,
                    TextColor = Text,
                    BackgroundColor = Colors.Transparent,
                    FontSize = 14,
                    Keyboard = Keyboard.Default,
                    ReturnType = ReturnType.Done,
                    IsPassword = true,
                    ClearButtonVisibility = ClearButtonVisibility.WhileEditing
                };
                control = entry;
                valueReaders[definition.Key] = () => entry.Text ?? "";
                break;
            }
            default:
            {
                var entry = new Entry
                {
                    Text = definition.InitialValue,
                    Placeholder = definition.Placeholder,
                    PlaceholderColor = Muted,
                    TextColor = Text,
                    BackgroundColor = Colors.Transparent,
                    FontSize = 14,
                    Keyboard = definition.Kind == TaliFieldKind.Number ? Keyboard.Numeric : Keyboard.Default,
                    ReturnType = ReturnType.Next,
                    ClearButtonVisibility = ClearButtonVisibility.WhileEditing
                };
                control = entry;
                valueReaders[definition.Key] = () => entry.Text ?? "";
                break;
            }
        }

        controls[definition.Key] = control;
        stack.Add(new Border
        {
            BackgroundColor = definition.Kind == TaliFieldKind.Segmented ? Soft : FieldBackground,
            Stroke = BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 17 },
            Padding = definition.Kind == TaliFieldKind.Segmented ? 0 : new Thickness(12, 3),
            MinimumHeightRequest = definition.Kind == TaliFieldKind.Multiline ? 92 : 50,
            Content = control
        });
        if (!string.IsNullOrWhiteSpace(definition.HelperText))
            stack.Add(new Label { Text = definition.HelperText, TextColor = Muted, FontSize = 10 });
        return stack;
    }

    private static FontImageSource IconSource(string glyph, Color color, double size)
        => new() { Glyph = glyph, FontFamily = "FontAwesomeSolid", Color = color, Size = size };
}
