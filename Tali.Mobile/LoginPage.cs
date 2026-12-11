using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Tali.Mobile.Components;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

namespace Tali.Mobile;

public sealed class LoginPage : ContentPage
{
    private readonly ILocalAuthenticationService _authentication;
    private readonly ISupabaseAuthSessionService _authSession;
    private readonly TaliStore _store;
    private readonly Func<Task> _unlock;
    private readonly Color _primary = Color.FromArgb("#003C72");
    private readonly Color _text = Color.FromArgb("#15344F");
    private readonly Color _muted = Color.FromArgb("#526B82");
    private readonly Color _page = Color.FromArgb("#FAFAF6");
    private bool _loaded;
    private bool _busy;
    private Button? _signInButton;
    private ActivityIndicator? _signInProgress;
    private Label? _signInFeedback;
    private Button? _connectionButton;
    private Button? _copyDiagnosticButton;
    private AuthDiagnostic? _lastDiagnostic;
    private VerticalStackLayout? _supportPanel;
    private Label? _supportDetails;
    private Button? _helpButton;
    private SupabaseAuthSessionState _sessionState = SupabaseAuthSessionState.SignedOut;

    public LoginPage(
        ILocalAuthenticationService authentication,
        ISupabaseAuthSessionService authSession,
        TaliStore store,
        Func<Task> unlock)
    {
        _authentication = authentication;
        _authSession = authSession;
        _store = store;
        _unlock = unlock;
        Title = "TALI";
        BackgroundColor = _page;
        NavigationPage.SetHasNavigationBar(this, false);
        Content = new TaliLoadingView("Preparando acceso…");
        Loaded += OnLoaded;
    }

    protected override bool OnBackButtonPressed()
    {
        if (Content is Grid host && TaliOverlaySession.Dismiss(host)) return true;
        return base.OnBackButtonPressed();
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        if (_loaded) return;
        _loaded = true;
        Content = new TaliLoadingView("Preparando acceso…");

        try
        {
            await _store.LoadAsync();
            _sessionState = await _authSession.GetSessionStateAsync();
            Render();
        }
        catch (Exception)
        {
            _loaded = false;
            Content = TaliLoadingView.Error("No fue posible preparar el acceso de TALI.", InitializeAsync);
        }
    }


    private void Render()
    {
        var email = TextEntry(_sessionState.Email, "nombre@correo.com", Keyboard.Email);
        var password = TextEntry("", "Tu contraseña", Keyboard.Text, isPassword: true);
        SemanticProperties.SetDescription(email, "Correo electrónico");
        SemanticProperties.SetDescription(password, "Contraseña");
        email.ReturnType = ReturnType.Next;
        email.Completed += (_, _) => password.Focus();
        password.ReturnType = ReturnType.Go;
        password.Completed += async (_, _) => await SignInAsync(email.Text, password.Text);

        var header = new Grid { HeightRequest = 240, IsClippedToBounds = true };
        header.Add(new Image { Source = "tali_login_yarn.png", Aspect = Aspect.AspectFill, InputTransparent = true });
        var logo = new Image { Source = "tali_loader_logo.png", Aspect = Aspect.AspectFit,
            WidthRequest = 156, HeightRequest = 86, HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Start, Margin = new Thickness(24, 24, 0, 0) };
        SemanticProperties.SetDescription(logo, "TALI Sky Design");
        header.Add(logo);

        var form = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(24, 0, 24, 24) };
        form.Add(new Label { Text = "Bienvenido a TALI", TextColor = _primary, FontSize = 28,
            FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap });
        form.Add(new Label { Text = "Tu negocio, siempre contigo.", TextColor = _muted, FontSize = 16,
            Margin = new Thickness(0, 0, 0, 16) });
        form.Add(SectionTitle("Correo electrónico"));
        form.Add(FieldContainer("\uf0e0", email));
        var passwordLabel = SectionTitle("Contraseña");
        passwordLabel.Margin = new Thickness(0, 10, 0, 0);
        form.Add(passwordLabel);
        form.Add(FieldContainer("\uf023", password, "\uf06e"));
        _signInButton = PrimaryButton("Iniciar sesión  →", () => SignInAsync(email.Text, password.Text));
        _signInProgress = new ActivityIndicator
        {
            Color = _primary,
            HeightRequest = 24,
            IsVisible = false
        };
        _signInFeedback = new Label
        {
            FontSize = 13,
            TextColor = _muted,
            HorizontalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.WordWrap,
            IsVisible = false
        };
        form.Add(_signInButton);
        form.Add(_signInProgress);
        form.Add(_signInFeedback);
        _connectionButton = new Button
        {
            Text = "Comprobar conexión",
            BackgroundColor = Colors.Transparent,
            TextColor = _primary,
            FontSize = 13,
            MinimumHeightRequest = 44
        };
        _connectionButton.Clicked += async (_, _) => await CheckConnectionAsync();
        _copyDiagnosticButton = new Button
        {
            Text = "Copiar diagnóstico",
            BackgroundColor = Colors.Transparent,
            TextColor = _primary,
            FontSize = 13,
            MinimumHeightRequest = 44,
            IsVisible = false
        };
        _copyDiagnosticButton.Clicked += async (_, _) => await CopyDiagnosticAsync();
        _supportDetails = new Label
        {
            FontSize = 11,
            TextColor = _muted,
            LineBreakMode = LineBreakMode.WordWrap,
            IsVisible = false
        };
        _supportPanel = new VerticalStackLayout
        {
            Spacing = 4,
            IsVisible = false,
            Children = { _connectionButton, _supportDetails, _copyDiagnosticButton }
        };
        _helpButton = new Button
        {
            Text = "¿Necesitas ayuda para ingresar?",
            BackgroundColor = Colors.Transparent,
            TextColor = _muted,
            FontSize = 14,
            MinimumHeightRequest = 48
        };
        _helpButton.Clicked += (_, _) => ToggleHelp();
        if (_sessionState.HasRefreshToken) form.Add(BiometricOption());
        form.Add(_helpButton);
        form.Add(_supportPanel);
        form.Add(new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 8, 0, 0), Children = {
                LoginIcon("\uf023", 14),
                new Label { Text = "Acceso privado a tu negocio", TextColor = _muted, FontSize = 12, VerticalTextAlignment = TextAlignment.Center }
            } });
        var content = new VerticalStackLayout { Spacing = 0, MaximumWidthRequest = 520,
            HorizontalOptions = LayoutOptions.Fill, Children = { header, form } };
        Content = new Grid { BackgroundColor = _page, Children = {
            new ScrollView { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Never }
        } };
    }
    private async Task UnlockWithBiometricsAsync()
    {
        if (_busy) return;
        SetBusy(true);
        var stage = AuthStage.SecureStorage;

        try
        {
            var result = await _authentication.AuthenticateWithBiometricsAsync();
            if (result == BiometricAuthenticationResult.Unavailable)
            {
                await ShowTaliAlertAsync("Huella no disponible", "Este teléfono necesita bloqueo biométrico configurado. Podés ingresar con email y contraseña.", "OK");
                return;
            }

            if (result != BiometricAuthenticationResult.Succeeded)
            {
                await ShowTaliAlertAsync("No se desbloqueó", "Usá email y contraseña para iniciar sesión nuevamente.", "OK");
                return;
            }

            await _authSession.GetValidAccessTokenAsync(_store.Data.Config, CancellationToken.None);
            _sessionState = await _authSession.GetSessionStateAsync();
            stage = AuthStage.Navigation;
            await _unlock();
        }
        catch (Exception error)
        {
            ShowAuthDiagnostic(AuthDiagnostic.FromException(error, stage, _store.Data.Config));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SignInAsync(string? email, string? password)
    {
        if (_busy) return;
        SetBusy(true);
        var stage = AuthStage.Configuration;

        try
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ShowLoginFeedback("Escribe tu correo y contraseña.", isError: true);
                return;
            }

            if (!await EnsureInternalConnectionAsync()) return;
            stage = AuthStage.Request;
            _sessionState = await _authSession.SignInAsync(_store.Data.Config, email.Trim(), password, CancellationToken.None);
            ShowLoginFeedback("Sesión iniciada. Abriendo TALI…");
            stage = AuthStage.Navigation;
            await _unlock();
        }
        catch (Exception error)
        {
            ShowAuthDiagnostic(AuthDiagnostic.FromException(error, stage, _store.Data.Config));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task CheckConnectionAsync()
    {
        if (_busy) return;
        SetBusy(true);
        ShowLoginFeedback("Comprobando el acceso desde este teléfono…");
        var stage = AuthStage.Configuration;
        try
        {
            if (!await EnsureInternalConnectionAsync()) return;
            stage = AuthStage.ConnectionCheck;
            ShowAuthDiagnostic(await _authSession.CheckConnectionAsync(_store.Data.Config));
        }
        catch (Exception error) { ShowAuthDiagnostic(AuthDiagnostic.FromException(error, stage, _store.Data.Config)); }
        finally { SetBusy(false); }
    }

    private async Task CopyDiagnosticAsync()
    {
        if (_lastDiagnostic is null) return;
        try
        {
            await Clipboard.Default.SetTextAsync(_lastDiagnostic.ToSupportText());
            if (_copyDiagnosticButton is not null) _copyDiagnosticButton.Text = "Diagnóstico copiado";
        }
        catch (Exception)
        {
            if (_copyDiagnosticButton is not null) _copyDiagnosticButton.Text = "No se pudo copiar; conserva la referencia";
        }
    }

    private void ToggleHelp()
    {
        if (_supportPanel is null || _helpButton is null) return;
        _supportPanel.IsVisible = !_supportPanel.IsVisible;
        _helpButton.Text = _supportPanel.IsVisible ? "Ocultar ayuda" : "¿Necesitas ayuda para ingresar?";
    }

    private void ShowAuthDiagnostic(AuthDiagnostic diagnostic)
    {
        string build;
        try { build = $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"; }
        catch (Exception) { build = "unknown"; }
        _lastDiagnostic = diagnostic with { Build = build };
        ShowLoginFeedback(_lastDiagnostic.UserMessage, isError: diagnostic.Category != AuthFailureCategory.Ready);
        if (_supportDetails is not null)
        {
            _supportDetails.Text = _lastDiagnostic.DisplayMessage;
            _supportDetails.IsVisible = true;
        }
        if (_copyDiagnosticButton is not null)
        {
            _copyDiagnosticButton.Text = "Copiar diagnóstico";
            _copyDiagnosticButton.IsVisible = true;
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_helpButton is not null) _helpButton.IsEnabled = !busy;
        if (_connectionButton is not null) _connectionButton.IsEnabled = !busy;
        if (_copyDiagnosticButton is not null) _copyDiagnosticButton.IsEnabled = !busy;
        if (busy)
        {
            _lastDiagnostic = null;
            if (_supportDetails is not null) _supportDetails.IsVisible = false;
            if (_copyDiagnosticButton is not null) _copyDiagnosticButton.IsVisible = false;
        }
        if (_signInButton is not null)
        {
            _signInButton.IsEnabled = !busy;
            _signInButton.Text = busy ? "Iniciando sesión…" : "Iniciar sesión  →";
        }
        if (_signInProgress is not null)
        {
            _signInProgress.IsVisible = busy;
            _signInProgress.IsRunning = busy;
        }
        if (busy) ShowLoginFeedback("Conectando de forma segura…");
    }

    private void ShowLoginFeedback(string message, bool isError = false)
    {
        if (_signInFeedback is null) return;
        _signInFeedback.Text = message;
        _signInFeedback.TextColor = isError ? Color.FromArgb("#B94A48") : _muted;
        _signInFeedback.IsVisible = true;
    }

    private async Task<bool> EnsureInternalConnectionAsync()
    {
        var config = _store.Data.Config;
        var url = string.IsNullOrWhiteSpace(config.SupabaseUrl)
            ? TaliConfig.DefaultSupabaseUrl
            : config.SupabaseUrl.Trim().TrimEnd('/');
        var key = string.IsNullOrWhiteSpace(config.SupabaseAnonKey)
            ? TaliConfig.DefaultSupabasePublishableKey
            : config.SupabaseAnonKey.Trim();
        var businessId = string.IsNullOrWhiteSpace(config.NegocioSyncId)
            ? TaliConfig.DefaultNegocioSyncId
            : config.NegocioSyncId.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsedUrl) || parsedUrl.Scheme != Uri.UriSchemeHttps)
        {
            throw new AuthFailureException(new(AuthStage.Configuration, AuthFailureCategory.Configuration, config));
        }

        if (string.IsNullOrWhiteSpace(key) || TaliConfig.IsBlockedSupabaseSecret(key) || !Guid.TryParse(businessId, out _))
        {
            throw new AuthFailureException(new(AuthStage.Configuration, AuthFailureCategory.Configuration, config));
        }

        if (config.SupabaseUrl != url || config.SupabaseAnonKey != key || config.NegocioSyncId != businessId)
        {
            _store.ConfigureCloudSync(url, key, businessId);
            await _store.SaveAsync();
        }

        return true;
    }

    private Task ShowTaliAlertAsync(string title, string message, string cancel)
        => CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ShowAsync(this, title, content, cancel, TaliAlertTone.Warning));

    private Label SectionTitle(string text) => new()
    {
        Text = text,
        TextColor = _text,
        FontSize = 17,
        FontAttributes = FontAttributes.Bold,
        Margin = new Thickness(0, 2, 0, 0)
    };

    private Entry TextEntry(string initialValue, string placeholder, Keyboard keyboard, bool isPassword = false) => new()
    {
        Text = initialValue,
        Placeholder = placeholder,
        Keyboard = keyboard,
        IsPassword = isPassword,
        TextColor = _text,
        PlaceholderColor = _muted,
        BackgroundColor = Colors.Transparent,
        MinimumHeightRequest = 56,
        FontSize = 16
    };

    private Border FieldContainer(string icon, Entry entry, string? trailingIcon = null)
    {
        var layout = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(36),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(trailingIcon is null ? 0 : 48)
            }
        };

        layout.Add(LoginIcon(icon, 20), 0, 0);
        layout.Add(entry, 1, 0);
        if (trailingIcon is not null)
        {
            var reveal = new ImageButton { Source = Glyph(trailingIcon, 22), BackgroundColor = Colors.Transparent,
                WidthRequest = 48, MinimumHeightRequest = 48, Padding = 12 };
            SemanticProperties.SetDescription(reveal, "Mostrar contraseña");
            reveal.Clicked += (_, _) => {
                entry.IsPassword = !entry.IsPassword;
                reveal.Source = Glyph(entry.IsPassword ? "\uf06e" : "\uf070", 22);
                SemanticProperties.SetDescription(reveal, entry.IsPassword ? "Mostrar contraseña" : "Ocultar contraseña");
            };
            layout.Add(reveal, 2, 0);
        }
        return new Border
        {
            BackgroundColor = Color.FromArgb("#E4EFF8"),
            Stroke = _primary,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(12, 2),
            Content = layout
        };
    }

    private Button PrimaryButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = _primary,
            TextColor = Colors.White,
            FontAttributes = FontAttributes.Bold,
            FontSize = 16,
            CornerRadius = 16,
            MinimumHeightRequest = 56,
            Margin = new Thickness(0, 12, 0, 0),

        };
        button.Clicked += async (_, _) => await action();
        return button;
    }


    private ImageSource Glyph(string glyph, double size) => new FontImageSource {
        Glyph = glyph, FontFamily = "FontAwesomeSolid", Size = size, Color = _primary };

    private Image LoginIcon(string glyph, double size) => new() { Source = Glyph(glyph, size),
        WidthRequest = size + 2, HeightRequest = size + 2, VerticalOptions = LayoutOptions.Center };

    private View BiometricOption()
    {
        var button = new Button { Text = "Usar biometría", ImageSource = Glyph("\uf577", 26),
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 12),
            BackgroundColor = Colors.Transparent, TextColor = _primary, FontSize = 16,
            MinimumHeightRequest = 56, Margin = new Thickness(0, 6, 0, 0) };
        SemanticProperties.SetDescription(button, "Iniciar sesión con biometría");
        button.Clicked += async (_, _) => await UnlockWithBiometricsAsync();
        return button;
    }
}
