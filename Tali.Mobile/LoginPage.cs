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
    private readonly Color _border = Color.FromArgb("#D7E7F3");
    private readonly Color _surface = Colors.White;
    private readonly Color _page = Color.FromArgb("#F2F8FD");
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
        var email = TextEntry(_sessionState.Email, "usuario@tali.com", Keyboard.Email);
        var password = TextEntry("", "Contraseña", Keyboard.Text, isPassword: true);

        var logo = new Image
        {
            Source = "tali_loader_logo.png",
            Aspect = Aspect.AspectFit,
            HeightRequest = 92,
            MaximumWidthRequest = 236,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 0)
        };
        SemanticProperties.SetDescription(logo, "Logo original de TALI");

        var form = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                logo,
                Badge("✦", "TALI privado"),
                new Label
                {
                    Text = "Entrá a TALI",
                    TextColor = _primary,
                    FontSize = 28,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.WordWrap,
                    LineHeight = 0.95,
                    Margin = new Thickness(0, 2, 0, 0)
                },
                new Label
                {
                    Text = "Gestioná pedidos, ventas y movimientos con sincronización segura en la nube.",
                    TextColor = _muted,
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center,
                    LineHeight = 1.1,
                    Margin = new Thickness(8, 0, 8, 8)
                }
            }
        };

        form.Add(SectionTitle("Acceso a tu negocio"));
        form.Add(FieldContainer("✉", email));
        form.Add(FieldContainer("▣", password, "◉"));
        _signInButton = PrimaryButton("Entrar a TALI  →", () => SignInAsync(email.Text, password.Text));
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
            Text = "Ayuda para ingresar",
            BackgroundColor = Colors.Transparent,
            TextColor = _muted,
            FontSize = 12,
            MinimumHeightRequest = 44
        };
        _helpButton.Clicked += (_, _) => ToggleHelp();
        form.Add(_helpButton);
        form.Add(_supportPanel);
        if (_sessionState.HasRefreshToken)
            form.Add(BiometricOption());
        form.Add(TrustStrip());

        Content = new Grid
        {
            BackgroundColor = _page,
            Children =
            {
                new GraphicsView
                {
                    Drawable = new LoginBackgroundDrawable(),
                    InputTransparent = true
                },
                new ScrollView
                {
                    Padding = new Thickness(22, 44, 22, 88),
                    Content = new Grid
                    {
                        Children =
                        {
                        new Border
                        {
                            BackgroundColor = Color.FromArgb("#FCFEFF"),
                            Stroke = Color.FromArgb("#DCEAF4"),
                            StrokeThickness = 1,
                            StrokeShape = new RoundRectangle { CornerRadius = 34 },
                            Padding = new Thickness(24, 22, 24, 20),
                            MaximumWidthRequest = 560,
                            HorizontalOptions = LayoutOptions.Center,
                            VerticalOptions = LayoutOptions.Center,
                            Content = form,
                            Shadow = new Shadow
                            {
                                Brush = new SolidColorBrush(Color.FromArgb("#275D85")),
                                Offset = new Point(0, 12),
                                Radius = 34,
                                Opacity = 0.14f
                            }
                        }
                        }
                    }
                },
                BottomDetails()
            }
        };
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
        _helpButton.Text = _supportPanel.IsVisible ? "Ocultar ayuda" : "Ayuda para ingresar";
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
            _signInButton.Text = busy ? "Iniciando sesión…" : "Entrar a TALI  →";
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

    private Border Badge(string icon, string text) => new()
    {
        BackgroundColor = Color.FromArgb("#E6F1F9"),
        Stroke = Colors.Transparent,
        StrokeShape = new RoundRectangle { CornerRadius = 999 },
        Padding = new Thickness(12, 6),
        HorizontalOptions = LayoutOptions.Center,
        Content = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = icon, TextColor = _primary, FontSize = 15, VerticalTextAlignment = TextAlignment.Center },
                new Label { Text = text, TextColor = _primary, FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center }
            }
        }
    };

    private Label SectionTitle(string text) => new()
    {
        Text = text,
        TextColor = _text,
        FontSize = 17,
        FontAttributes = FontAttributes.Bold,
        Margin = new Thickness(0, 2, 0, 0)
    };

    private Label Helper(string text) => new()
    {
        Text = text,
        TextColor = _muted,
        FontSize = 12,
        LineHeight = 1.15
    };

    private Entry TextEntry(string initialValue, string placeholder, Keyboard keyboard, bool isPassword = false) => new()
    {
        Text = initialValue,
        Placeholder = placeholder,
        Keyboard = keyboard,
        IsPassword = isPassword,
        TextColor = _text,
        PlaceholderColor = Color.FromArgb("#9AAEC0"),
        BackgroundColor = Colors.Transparent,
        HeightRequest = 50,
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
                new ColumnDefinition(trailingIcon is null ? 0 : 34)
            }
        };

        layout.Add(new Label
        {
            Text = icon,
            TextColor = _text,
            FontSize = 22,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        }, 0, 0);
        layout.Add(entry, 1, 0);

        if (trailingIcon is not null)
        {
            layout.Add(new Label
            {
                Text = trailingIcon,
                TextColor = _text,
                FontSize = 20,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }, 2, 0);
        }

        return new Border
        {
            BackgroundColor = Color.FromArgb("#F8FCFF"),
            Stroke = _border,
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
            HeightRequest = 50,
            Margin = new Thickness(0, 12, 0, 0),
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(_primary),
                Offset = new Point(0, 8),
                Radius = 18,
                Opacity = 0.20f
            }
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }


    private View BiometricOption()
    {
        var option = new Border
        {
            BackgroundColor = Color.FromArgb("#F6FAFD"),
            Stroke = Color.FromArgb("#DCEAF4"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 999 },
            Padding = new Thickness(12, 6),
            Margin = new Thickness(0, 2, 0, 0),
            HorizontalOptions = LayoutOptions.Center,
            Content = new HorizontalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    new Label { Text = "◎", TextColor = Color.FromArgb("#24649A"), FontSize = 14, VerticalTextAlignment = TextAlignment.Center },
                    new Label { Text = "Usar biometría", TextColor = Color.FromArgb("#24649A"), FontSize = 12, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center }
                }
            }
        };
        SemanticProperties.SetDescription(option, "Iniciar sesión con biometría");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await UnlockWithBiometricsAsync();
        option.GestureRecognizers.Add(tap);
        return option;
    }
    private View TrustStrip()
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 14,
            Margin = new Thickness(12, 10, 12, 0)
        };

        grid.Add(TrustItem("▱", "Privado", "Sin guardar clave", Color.FromArgb("#0F6EE8")), 0, 0);
        grid.Add(TrustItem("▣", "Seguro", "Tu cuenta protegida", Color.FromArgb("#16A05D")), 1, 0);
        return grid;
    }

    private Border TrustItem(string icon, string title, string detail, Color iconColor) => new()
    {
        BackgroundColor = title == "Seguro" ? Color.FromArgb("#EDF8F1") : Color.FromArgb("#EEF6FF"),
        Stroke = Colors.Transparent,
        StrokeShape = new RoundRectangle { CornerRadius = 14 },
        Padding = new Thickness(12, 10),
        Content = new HorizontalStackLayout
        {
            Spacing = 10,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = icon, TextColor = iconColor, FontSize = 22, VerticalTextAlignment = TextAlignment.Center },
                new VerticalStackLayout
                {
                    Spacing = 0,
                    Children =
                    {
                        new Label { Text = title, TextColor = _text, FontSize = 14, FontAttributes = FontAttributes.Bold },
                        new Label { Text = detail, TextColor = _muted, FontSize = 12 }
                    }
                }
            }
        }
    };

    private View BottomDetails()
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 8,
            Padding = new Thickness(54, 0, 54, 18),
            VerticalOptions = LayoutOptions.End,
            InputTransparent = true
        };

        grid.Add(BottomItem("◎", "MÁS\nCREATIVIDAD"), 0, 0);
        grid.Add(BottomItem("⌁", "MÁS\nPROYECTOS"), 1, 0);
        grid.Add(BottomItem("♡", "UNA COMUNIDAD\nREAL"), 2, 0);
        return grid;
    }

    private VerticalStackLayout BottomItem(string icon, string text) => new()
    {
        Spacing = 4,
        HorizontalOptions = LayoutOptions.Center,
        Children =
        {
            new Label { Text = icon, TextColor = Color.FromArgb("#5D86A8"), FontSize = 18, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = text, TextColor = Color.FromArgb("#526B82"), FontSize = 9, CharacterSpacing = 1.6, HorizontalTextAlignment = TextAlignment.Center, LineHeight = 1.05 }
        }
    };

    private sealed class LoginBackgroundDrawable : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            canvas.SaveState();
            canvas.FillColor = Color.FromArgb("#EAF5FC");
            canvas.FillRectangle(dirtyRect);

            DrawCircle(canvas, -72, 120, 310, "#D3EAF8", 0.72f);
            DrawCircle(canvas, 300, 132, 125, "#BFE7D0", 0.55f);
            DrawCircle(canvas, dirtyRect.Width - 84, 360, 260, "#C8E5F7", 0.58f);
            DrawCircle(canvas, -58, dirtyRect.Height - 315, 255, "#BFE7D0", 0.48f);
            DrawCircle(canvas, 0, dirtyRect.Height - 135, 110, "#D3EAF8", 0.52f);

            DrawDecorativeText(canvas, 56, 98, "CREA\nTEJE\nEMPRENDE", 13, "#5D86A8", 0.60f, false);
            DrawDecorativeText(canvas, dirtyRect.Width - 178, 82, "Pequeños\nhilos, grandes\nhistorias", 18, "#5D86A8", 0.68f, true);
            DrawHeart(canvas, dirtyRect.Width - 90, 198, 18, "#5D86A8", 0.65f);
            DrawHeart(canvas, 68, 196, 12, "#5D86A8", 0.60f);

            DrawYarnBall(canvas, dirtyRect.Width - 122, dirtyRect.Height - 150, 94, "#C9E5F8", "#76A9CC", 0.86f);
            DrawYarnBall(canvas, dirtyRect.Width - 34, dirtyRect.Height - 110, 112, "#D5F0DF", "#78B990", 0.78f);
            DrawYarnBall(canvas, dirtyRect.Width - 182, dirtyRect.Height - 18, 136, "#BFDFF5", "#6EA2C8", 0.82f);
            DrawYarnBall(canvas, dirtyRect.Width - 306, dirtyRect.Height + 2, 98, "#D8F0E1", "#82BE99", 0.72f);
            DrawTag(canvas, dirtyRect.Width - 82, dirtyRect.Height - 156);
            canvas.RestoreState();
        }

        private static void DrawCircle(ICanvas canvas, float x, float y, float size, string color, float alpha)
        {
            canvas.Alpha = alpha;
            canvas.FillColor = Color.FromArgb(color);
            canvas.FillEllipse(x, y, size, size);
            canvas.Alpha = 1;
        }

        private static void DrawDecorativeText(ICanvas canvas, float x, float y, string text, float size, string color, float alpha, bool italic)
        {
            canvas.Alpha = alpha;
            canvas.FontColor = Color.FromArgb(color);
            canvas.FontSize = size;
            canvas.Font = Microsoft.Maui.Graphics.Font.Default;
            canvas.DrawString(text, x, y, 180, 92, HorizontalAlignment.Left, VerticalAlignment.Top);
            canvas.Alpha = 1;
        }

        private static void DrawHeart(ICanvas canvas, float x, float y, float size, string color, float alpha)
        {
            canvas.Alpha = alpha;
            canvas.StrokeColor = Color.FromArgb(color);
            canvas.StrokeSize = 1.7f;
            var path = new PathF();
            path.MoveTo(x + size / 2, y + size);
            path.CurveTo(x - size * 0.2f, y + size * 0.35f, x + size * 0.1f, y - size * 0.1f, x + size / 2, y + size * 0.28f);
            path.CurveTo(x + size * 0.9f, y - size * 0.1f, x + size * 1.2f, y + size * 0.35f, x + size / 2, y + size);
            canvas.DrawPath(path);
            canvas.Alpha = 1;
        }

        private static void DrawYarnBall(ICanvas canvas, float cx, float cy, float r, string fill, string line, float alpha)
        {
            canvas.Alpha = alpha;
            canvas.FillColor = Color.FromArgb(fill);
            canvas.FillEllipse(cx - r, cy - r, r * 2, r * 2);
            canvas.StrokeColor = Color.FromArgb(line);
            canvas.StrokeSize = 2.3f;
            canvas.DrawEllipse(cx - r, cy - r, r * 2, r * 2);

            for (var i = -5; i <= 5; i++)
            {
                var y = cy + i * (r / 6f);
                var path = new PathF();
                path.MoveTo(cx - r + 14, y);
                path.CurveTo(cx - r / 2, y - 22, cx + r / 2, y + 22, cx + r - 14, y);
                canvas.DrawPath(path);
            }

            for (var i = -3; i <= 3; i++)
            {
                var x = cx + i * (r / 5f);
                var path = new PathF();
                path.MoveTo(x, cy - r + 14);
                path.CurveTo(x - 25, cy - r / 3, x + 25, cy + r / 3, x, cy + r - 14);
                canvas.DrawPath(path);
            }

            canvas.Alpha = 1;
        }

        private static void DrawTag(ICanvas canvas, float x, float y)
        {
            canvas.Alpha = 0.86f;
            canvas.FillColor = Color.FromArgb("#F4F0E8");
            canvas.FillRoundedRectangle(x, y, 70, 112, 8);
            canvas.StrokeColor = Color.FromArgb("#B5AFA4");
            canvas.StrokeSize = 1;
            canvas.DrawRoundedRectangle(x, y, 70, 112, 8);
            canvas.FillColor = Color.FromArgb("#6E7A82");
            canvas.FillEllipse(x + 32, y + 10, 5, 5);
            canvas.FontColor = Color.FromArgb("#526B82");
            canvas.FontSize = 12;
            canvas.Font = Microsoft.Maui.Graphics.Font.Default;
            canvas.DrawString("Ideas\ntejen\nfuturo", x + 10, y + 34, 58, 64, HorizontalAlignment.Center, VerticalAlignment.Top);
            canvas.Alpha = 1;
        }
    }
}
