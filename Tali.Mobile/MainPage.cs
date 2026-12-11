using System.Globalization;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Tali.Mobile.Components;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

namespace Tali.Mobile;

    public sealed partial class MainPage : ContentPage
{
    private readonly TaliStore _store;
    private readonly ITaliCloudSyncService _sync;
    private readonly ISupabaseAuthSessionService _authSession;
    private readonly CultureInfo _co = new("es-CO");
    private readonly Color _bg = Color.FromArgb("#F5F9FD");
    private readonly Color _card = Colors.White;
    private readonly Color _primary = Color.FromArgb("#003C72");
    private readonly Color _secondary = Color.FromArgb("#24649A");
    private readonly Color _soft = Color.FromArgb("#E4EFF8");
    private readonly Color _accent = Color.FromArgb("#8FB7D9");
    private readonly Color _text = Color.FromArgb("#15344F");
    private readonly Color _muted = Color.FromArgb("#526B82");
    private readonly Color _border = Color.FromArgb("#CADCEA");
    private string _view = "Reportes";
    private bool _quickMenuOpen;
    private bool _loaded;
    private bool _workflowBusy;
    private readonly SemaphoreSlim _autoSyncLock = new(1, 1);
    private CancellationTokenSource? _autoSyncTimerCts;
    private DateTime? _lastAutoSyncAttemptUtc;
    private string _lastAutoSyncMessage = "Tus cambios se enviarán automáticamente cuando haya conexión.";
    private SupabaseAuthSessionState _cloudSession = SupabaseAuthSessionState.SignedOut;
    private static readonly TimeSpan AutoSyncInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AutoSyncThrottle = TimeSpan.FromSeconds(2);
    private readonly List<TabRegistration> _tabs = [];
    private Label _pageTitle = new();
    private Label _businessCaption = new();
    private ContentView _bodyHost = new();
    private Grid _quickMenuHost = new();
    private ScrollView _scrollView = new();
    private ScrollView _bottomNavScroll = new();
    private Border? _selectedNavTab;
    private bool _navRevealQueued;

    public MainPage(TaliStore store, ITaliCloudSyncService sync, ISupabaseAuthSessionService authSession)
    {
        _store = store;
        _sync = sync;
        _authSession = authSession;
        Title = "TALI";
        BackgroundColor = _bg;
        NavigationPage.SetHasNavigationBar(this, false);
        Content = new TaliLoadingView("Preparando tus pedidos y tejidos…");
        Loaded += OnLoaded;
    }

    private TaliState Data => _store.Data;
    public Func<Task>? ReturnToLoginAsync { get; set; }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        if (_loaded) return;
        _loaded = true;
        Content = new TaliLoadingView("Preparando tus pedidos y tejidos…");

        try
        {
            await _store.LoadAsync();
            await _store.ActivateAuthenticatedSyncAsync(_authSession);
            await RefreshCloudSessionStateAsync();
            BuildShell();
            StartAutomaticSync();
            QueueAutomaticSync("inicio", force: true);
        }
        catch (Exception)
        {
            _loaded = false;
            Content = TaliLoadingView.Error("No fue posible abrir tu información. Intenta nuevamente; si continúa, contacta a soporte.", InitializeAsync);
        }
    }

    private void BuildShell()
    {
        _tabs.Clear();
        _bodyHost = new ContentView { Content = CurrentView() };
        _scrollView = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 16,
                Padding = new Thickness(18, 18, 18, 112),
                Children = { Header(), _bodyHost }
            }
        };

        var shell = new Grid
        {
            BackgroundColor = _bg,
            RowDefinitions = Rows(GridLength.Star, GridLength.Auto),
            Children =
            {
                _scrollView.Row(0),
                BottomNavigation().Row(1)
            }
        };

        _quickMenuHost = new Grid
        {
            // Temporarily hidden; each module retains its creation actions.
            IsVisible = false,
            InputTransparent = true,
            Padding = 0,
            Margin = new Thickness(12, 12, 14, 92),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End
        };
        Grid.SetRowSpan(_quickMenuHost, 2);
        shell.Add(_quickMenuHost);
        _quickMenuHost.Add(QuickMenu());

        Content = shell;
        UpdateChrome();
    }

    private async Task RefreshContentAsync(string? target = null, bool resetScroll = false)
    {
        if (target is not null) { _view = target; _listFilterDirty = false; _listFilterFocused = false; }
        if (_view == "Usuarios" && _authSession.AccessRole != "admin") _view = "Reportes";
        _quickMenuOpen = false;
        UpdateChrome();
        await RefreshCloudSessionStateAsync();
        _quickMenuHost.Clear();
        _quickMenuHost.Add(QuickMenu());

        if (TaliMotion.Enabled && _bodyHost.Content is VisualElement current)
            await TaliMotion.HideAsync(current);

        _bodyHost.Content = CurrentView();

        if (resetScroll)
            await _scrollView.ScrollToAsync(0, 0, false);

        if (_bodyHost.Content is VisualElement next)
        {
            next.Opacity = TaliMotion.Enabled ? 0 : 1;
            next.TranslationY = TaliMotion.Enabled ? 6 : 0;
            await TaliMotion.ShowAsync(next);
        }
    }

    private async Task SetQuickMenuAsync(bool open)
    {
        if (_quickMenuOpen == open && _quickMenuHost.Children.Count > 0) return;
        _quickMenuOpen = open;

        if (TaliMotion.Enabled && _quickMenuHost.Children.FirstOrDefault() is VisualElement current)
            await TaliMotion.HideAsync(current);

        _quickMenuHost.Clear();
        var next = QuickMenu();
        _quickMenuHost.Add(next);
        if (next is VisualElement element)
        {
            element.Opacity = TaliMotion.Enabled ? 0 : 1;
            element.TranslationY = TaliMotion.Enabled ? 6 : 0;
            await TaliMotion.ShowAsync(element);
        }
    }

    private void UpdateChrome()
    {
        _pageTitle.Text = _view == "Config." ? "Configuración" : _view;
        _businessCaption.Text = $"{Data.Config.Negocio} · {DateTime.Today.ToString("dddd, d 'de' MMMM", _co)}";
        _selectedNavTab = null;
        foreach (var item in _tabs)
        {
            var selected = item.Target == _view ||
                (item.Target == "Cuentas por pagar" && (_view == "Cuenta por pagar" || _view == "Proveedores")) ||
                (item.Target == "Pedidos" && _view == "Pagos del pedido");
            var color = selected ? _primary : _muted;
            item.Container.Stroke = selected ? _primary : Colors.Transparent;
            item.Container.BackgroundColor = selected ? Color.FromArgb("#EDF4FB") : Colors.Transparent;
            item.Icon.Source = IconSource(item.Glyph, color, 20);
            item.Text.TextColor = color;
            if (selected) _selectedNavTab = item.Container;
        }
        QueueSelectedNavigationReveal();
    }
    private View CurrentView() => _view switch
    {
        "Reportes" => ReportesView(),
        "Termómetro" => FinancialReportView(),
        "Pedidos" => PedidosView(),
        "Cotizador" => PresupuestosView(),
        "Finanzas" => FinanzasView(),
        "Insumos" => ProductosView(),
        "Clientes" => ClientesView(),
        "Usuarios" => UsersView(),
        "Pagos del pedido" => OrderPaymentsView(),
        "Cuentas por pagar" => PayablesView(),
        "Cuenta por pagar" => PayableDetailsView(),
        "Proveedores" => SuppliersView(),
        "Tarjetas" => FinanceAccountsView("Card"),
        "Gastos recurrentes" => FinanceAccountsView("Recurring"),
        "Solicitudes" => SolicitudesView(),
        _ => ConfigView()
    };

    private View Header()
    {
        var brandLogo = new Image
        {
            Source = "tali_brand_logo_v2_ui.png",
            Aspect = Aspect.AspectFit,
            HeightRequest = 60,
            WidthRequest = 120,
            HorizontalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 0, 0, 4)
        };
        SemanticProperties.SetDescription(brandLogo, "Logo TALI Sky Design");

        var settings = IconButton(FontAwesomeGlyphs.Gear, _primary, _soft, 42, async () => await OpenMoreAsync());
        _pageTitle = new Label
        {
            Text = _view == "Config." ? "Configuración" : _view,
            FontSize = 30,
            FontAttributes = FontAttributes.Bold,
            TextColor = _text
        };
        _businessCaption = new Label
        {
            Text = $"{Data.Config.Negocio} · {DateTime.Today.ToString("dddd, d 'de' MMMM", _co)}",
            TextColor = _primary,
            FontAttributes = FontAttributes.Bold,
            FontSize = 12
        };

        return new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 2,
                    Children = { brandLogo, _businessCaption, _pageTitle }
                },
                settings.Column(1).CenterVertical()
            }
        };
    }
    private View BottomNavigation()
    {
        var items = new (string Label, string Icon)[]
        {
            ("Reportes", FontAwesomeGlyphs.ChartColumn),
            ("Termómetro", FontAwesomeGlyphs.TemperatureHalf),
            ("Cuentas por pagar", FontAwesomeGlyphs.Receipt),
            ("Pedidos", FontAwesomeGlyphs.Box),
            ("Cotizador", FontAwesomeGlyphs.Calculator),
            ("Finanzas", FontAwesomeGlyphs.Wallet),
            ("Insumos", FontAwesomeGlyphs.LayerGroup)
        };

        var grid = new Grid { ColumnSpacing = 0, Padding = new Thickness(4, 5, 4, 7) };
        foreach (var _ in items) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var selected = _view == item.Label;
            var color = selected ? _primary : _muted;
            var icon = Icon(item.Icon, color, 20);
            var label = new Label
            {
                Text = item.Label == "Cuentas por pagar" ? "Por pagar" : item.Label,
                TextColor = color,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                LineBreakMode = LineBreakMode.NoWrap,
                HorizontalTextAlignment = TextAlignment.Center
            };
            var stack = new VerticalStackLayout
            {
                Spacing = 3,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children = { icon, label }
            };

            var tab = new Border
            {
                Padding = new Thickness(10, 8),
                MinimumWidthRequest = 88,
                MinimumHeightRequest = 62,
                Margin = new Thickness(2, 0),
                Stroke = selected ? _primary : Colors.Transparent,
                StrokeThickness = 2,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                BackgroundColor = selected ? Color.FromArgb("#EDF4FB") : Colors.Transparent,
                Content = stack
            };
            SemanticProperties.SetDescription(tab, item.Label);
            var target = item.Label;
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await CustomerActionAsync(() => RefreshContentAsync(target, resetScroll: true));
            tab.GestureRecognizers.Add(tap);
            _tabs.Add(new TabRegistration(target, item.Icon, tab, icon, label));
            tab.SizeChanged += (_, _) => { if (tab == _selectedNavTab) QueueSelectedNavigationReveal(); };

            if (item.Label == "Pedidos")
            {
                var active = Data.Pedidos.Count(p => !p.DeletedAtUtc.HasValue && p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado");
                if (active > 0)
                {
                    var badge = new Border
                    {
                        BackgroundColor = _secondary,
                        StrokeThickness = 0,
                        StrokeShape = new RoundRectangle { CornerRadius = 10 },
                        Padding = new Thickness(5, 1),
                        HorizontalOptions = LayoutOptions.End,
                        VerticalOptions = LayoutOptions.Start,
                        Content = new Label { Text = active.ToString(), TextColor = Colors.White, FontSize = 10, FontAttributes = FontAttributes.Bold }
                    };
                    tab.Content = new Grid { Children = { stack, badge } };
                }
            }

            grid.Add(tab.Column(index));
        }

        _bottomNavScroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = grid };
        _bottomNavScroll.Loaded += (_, _) => QueueSelectedNavigationReveal();
        _bottomNavScroll.SizeChanged += (_, _) => QueueSelectedNavigationReveal();
        var navigation = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = _border,
            StrokeThickness = 1,
            Padding = 0,
            Content = new VerticalStackLayout { Spacing = 0, Children = { _bottomNavScroll, new Label { Text = "Desliza para ver más opciones ›", FontSize = 10, TextColor = _muted, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 4) } } }
        };
        navigation.SizeChanged += (_, _) => _quickMenuHost.Margin = new Thickness(12, 12, 14, Math.Max(92, navigation.Height + 14));
        return navigation;
    }

    private void QueueSelectedNavigationReveal()
    {
        if (_navRevealQueued) return;
        _navRevealQueued = true;
        Dispatcher.Dispatch(async () =>
        {
            _navRevealQueued = false;
            var tab = _selectedNavTab;
            if (tab is null || !tab.IsLoaded || tab.Width <= 0 || _bottomNavScroll.Width <= 0 || _bottomNavScroll.Content is not VisualElement content || content.Width <= 0) return;
            var offset = NavigationViewport.RevealOffset(_bottomNavScroll.ScrollX, _bottomNavScroll.Width, content.Width, tab.X - 2, tab.Width + 4);
            if (Math.Abs(offset - _bottomNavScroll.ScrollX) > 0.5) await _bottomNavScroll.ScrollToAsync(offset, 0, false);
        });
    }
    private View QuickMenu()
    {
        var stack = new VerticalStackLayout
        {
            Spacing = 10,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End
        };

        if (_quickMenuOpen)
        {
            stack.Add(QuickAction("Nuevo cliente", FontAwesomeGlyphs.UserPlus, Color.FromArgb("#24649A"), async () => await NewClientAsync()));
            stack.Add(QuickAction("Registrar gasto/ingreso", FontAwesomeGlyphs.DollarSign, Color.FromArgb("#1B5687"), async () => await NewMovementAsync()));
            stack.Add(QuickAction("Nueva cotización", FontAwesomeGlyphs.Calculator, Color.FromArgb("#124B7E"), async () => await NewQuoteAsync()));
            stack.Add(QuickAction("Nuevo pedido", FontAwesomeGlyphs.Receipt, _primary, async () => await NewOrderAsync()));
        }

        stack.Add(IconButton(
            _quickMenuOpen ? FontAwesomeGlyphs.Xmark : FontAwesomeGlyphs.Plus,
            Colors.White,
            _quickMenuOpen ? _text : _secondary,
            60,
            async () => await SetQuickMenuAsync(!_quickMenuOpen)));

        return stack;
    }

    private View QuickAction(string text, string glyph, Color color, Func<Task> action)
    {
        var label = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = _border,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = new Thickness(14, 9),
            Content = new Label { Text = text, TextColor = _text, FontSize = 13, FontAttributes = FontAttributes.Bold }
        };
        return new Grid
        {
            ColumnDefinitions = Columns(GridLength.Auto, GridLength.Auto),
            ColumnSpacing = 8,
            Children = { label.CenterVertical(), IconButton(glyph, Colors.White, color, 52, action).Column(1) }
        };
    }

    private View ReportesView()
    {
        var metrics = Metrics();

        var root = new VerticalStackLayout { Spacing = 14 };

        root.Add(MonthlyFinancialCards());
        root.Add(H2("Pendientes actuales"));
        root.Add(P("Estos saldos corresponden al estado actual del negocio, sin filtro de período."));
        root.Add(new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Star), ColumnSpacing = 10,
            Children = { Kpi("Por cobrar", Money(metrics.PorCobrar), "Pedidos pendientes").Column(0),
                Kpi("Por pagar", Money(_store.PayablesOutstanding), "Obligaciones con proveedores").Column(1) }
        });
        root.Add(new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
            RowDefinitions = Rows(GridLength.Auto),
            ColumnSpacing = 10,
            RowSpacing = 10,
            Children =
            {
                Kpi("Pedidos activos", metrics.PedidosActivos.ToString(), "En proceso").Column(0).Row(0),
                Kpi("Margen promedio", $"{metrics.MargenPromedio:0}%", "Entregados").Column(1).Row(0)
            }
        });

        var deliveries = new VerticalStackLayout { Spacing = 9 };
        deliveries.Add(H2("Próximas entregas"));
        var pending = Data.Pedidos
            .Where(p => !p.DeletedAtUtc.HasValue && p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado")
            .OrderBy(p => p.FechaCompromiso)
            .Take(4)
            .ToList();
        if (pending.Count == 0) deliveries.Add(P("No tienes entregas pendientes."));
        foreach (var order in pending)
        {
            var days = (order.FechaCompromiso.Date - DateTime.Today).Days;
            deliveries.Add(CardLine($"Pedido #{order.Id} · {ClienteNombre(order.ClienteId)}", $"{order.Estado} · {order.FechaCompromiso:dd/MM/yyyy} · {(days < 0 ? "Atrasado" : days + " días")}"));
        }
        deliveries.Add(OutlineButton("Ver todos los pedidos", async () => await RefreshContentAsync("Pedidos", resetScroll: true)));
        root.Add(Card(deliveries));

        root.Add(Card(ProgressSection("Productos más vendidos", TopProducts().Select(x => (x.Key, (decimal)x.Value)).ToList())));
        root.Add(OutlineButton("Ver catálogo completo", async () => await RefreshContentAsync("Insumos", resetScroll: true)));
        return root;
    }

    private View ProductosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Insumos y productos", "Controla costos, precio al detal, precio mayorista y margen por referencia."));
        list.Add(PrimaryButton("+ Agregar producto", async () => await NewProductAsync()));
        if (!Data.Productos.Any(x => !x.DeletedAtUtc.HasValue)) list.Add(P("Aún no hay productos. Agrega el primero para comenzar."));
        foreach (var product in PagedRecords(list, "products", Data.Productos.Where(x => !x.DeletedAtUtc.HasValue).OrderBy(x => x.Nombre).ThenBy(x => x.Id), x => $"{x.Id} {x.Nombre} {x.Categoria}", status: x => x.Activo ? "Activo" : "Inactivo", category: x => x.Categoria))
        {
            var wholesalePrice = WholesalePrice(product);
            var retailMargin = product.PrecioSugerido - product.CostoProduccion;
            var wholesaleMargin = wholesalePrice - product.CostoProduccion;
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto),
                        Children =
                        {
                            H2(product.Nombre),
                            StatusPill(product.Activo ? "Activo" : "Inactivo").Column(1)
                        }
                    },
                    P($"{product.Categoria} · Costo {Money(product.CostoProduccion)}"),
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
                        ColumnSpacing = 10,
                        Children =
                        {
                            SummaryValue("Detal", Money(product.PrecioSugerido), _primary).Column(0),
                            SummaryValue("Mayorista", Money(wholesalePrice), _secondary).Column(1)
                        }
                    },
                    P($"Ganancia: detal {Money(retailMargin)} · mayorista {Money(wholesaleMargin)}"),
                    Actions(
                        ("Editar", async () => await EditProductAsync(product)),
                        (product.Activo ? "Desactivar" : "Activar", async () =>
                        {
                            product.Activo = !product.Activo;
                            _store.MarkChanged(product);
                            await SaveAndRenderAsync("Producto actualizado");
                        }),
                        ("Eliminar", async () => await DeleteProductAsync(product)))
                }
            }));
        }
        return FinishRecordList(list, "products");
    }

    private View ClientesView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Clientes", "Consulta contactos e historial para atender a tus clientes."));
        list.Add(PrimaryButton("+ Agregar cliente", async () => await NewClientAsync()));
        if (Data.Clientes.Count == 0) list.Add(P("Aún no hay clientes. Agrega el primero para crear pedidos y cotizaciones."));
        foreach (var client in PagedRecords(list, "clients", Data.Clientes.Where(x => !x.DeletedAtUtc.HasValue).OrderBy(x => x.Nombre).ThenBy(x => x.Id), x => $"{x.Id} {x.Nombre} {x.Telefono} {x.Notas}", date: x => x.FechaAlta, dateLabel: "Fecha de registro"))
        {
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    H2(client.Nombre),
                    P($"WhatsApp: {(string.IsNullOrWhiteSpace(client.Telefono) ? "—" : client.Telefono)}"),
                    P($"Notas: {(string.IsNullOrWhiteSpace(client.Notas) ? "—" : client.Notas)}"),
                    Actions(("Editar", async () => await EditClientAsync(client)))
                }
            }));
        }
        return FinishRecordList(list, "clients");
    }

    private View PresupuestosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Cotizador rápido", "Crea una cotización y conviértela en pedido cuando el cliente la acepte."));
        list.Add(PrimaryButton("+ Nueva cotización", async () => await NewQuoteAsync()));
        if (!Data.Presupuestos.Any(x => !x.DeletedAtUtc.HasValue)) list.Add(P("Aún no hay cotizaciones."));
        foreach (var quote in PagedRecords(list, "quotes", Data.Presupuestos.Where(x => !x.DeletedAtUtc.HasValue).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id), x => $"{x.Id} {ClienteNombre(x.ClienteId)} {x.Notas} {string.Join(" ", x.Items.Select(i => ProductoNombre(i.ProductoId)))}", status: x => x.Estado, category: x => x.TipoVenta, categoryLabel: "Tipo de venta", date: x => x.Fecha))
        {
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto),
                        Children = { H2($"Cotización #{quote.Id}"), StatusPill(quote.Estado).Column(1) }
                    },
                    P($"{ClienteNombre(quote.ClienteId)} · {SaleTypeLabel(quote.TipoVenta)} · {quote.Fecha:dd/MM/yyyy}"),
                    P(string.Join("\n", quote.Items.Select(i => $"{ProductoNombre(i.ProductoId)} x{i.Cantidad} · {Money(i.PrecioUnitario * i.Cantidad)}{(string.IsNullOrWhiteSpace(i.Personalizacion) ? "" : $" · {i.Personalizacion}")}"))),
                    SummaryValue(quote.Descuento > 0 ? $"Total (-{Money(quote.Descuento)})" : "Total", Money(quote.Total), _primary),
                    Actions(
                        ("Aceptar → Pedido", async () => await AcceptQuoteAsync(quote)),
                        ("Ver texto", async () => await ShowTaliAlertAsync("Cotización TALI", QuoteText(quote), "Cerrar")),
                        ("Más", async () => await QuoteActionsAsync(quote)))
                }
            }));
        }
        return FinishRecordList(list, "quotes");
    }

    private View PedidosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Pedidos", "Revisa entregas, anticipos y saldos pendientes."));
        list.Add(PrimaryButton("+ Nuevo pedido", async () => await NewOrderAsync()));
        if (!Data.Pedidos.Any(x => !x.DeletedAtUtc.HasValue)) list.Add(P("Aún no hay pedidos."));
        foreach (var order in PagedRecords(list, "orders", Data.Pedidos.Where(x => !x.DeletedAtUtc.HasValue).OrderByDescending(x => x.FechaCreacion).ThenByDescending(x => x.Id), x => $"{x.Id} {ClienteNombre(x.ClienteId)} {string.Join(" ", x.Items.Select(i => ProductoNombre(i.ProductoId)))}", status: x => x.Estado, category: x => x.TipoVenta, categoryLabel: "Tipo de venta", date: x => x.FechaCreacion, dateLabel: "Fecha del pedido"))
        {
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto),
                        Children = { H2($"Pedido #{order.Id}"), StatusPill(order.Estado).Column(1) }
                    },
                    P($"{ClienteNombre(order.ClienteId)} · {SaleTypeLabel(order.TipoVenta)} · entrega {order.FechaCompromiso:dd/MM/yyyy}"),
                    P(string.Join("\n", order.Items.Select(i => $"{ProductoNombre(i.ProductoId)} x{i.Cantidad} · {Money(i.PrecioUnitario * i.Cantidad)}{(string.IsNullOrWhiteSpace(i.Personalizacion) ? "" : $" · {i.Personalizacion}")}"))),
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
                        ColumnSpacing = 10,
                        Children =
                        {
                            SummaryValue(order.Descuento > 0 ? $"Total (-{Money(order.Descuento)})" : "Total", Money(order.Total), _primary).Column(0),
                            SummaryValue("Saldo", Money(order.Estado == "Cancelado" ? 0 : order.SaldoPendiente), _secondary).Column(1)
                        }
                    },
                    Actions(("Estado / pago", async () => await ChangeOrderStateAsync(order)),
                        ("Más", async () => await OrderActionsAsync(order)),
                        ("Pagos", async () => { _selectedOrderPayments = order.SyncId; await RefreshContentAsync("Pagos del pedido", resetScroll: true); }))
                }
            }));
        }
        return FinishRecordList(list, "orders");
    }

    private View FinanzasView()
    {
        var metrics = Metrics();
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Finanzas", "Encuentra ingresos y gastos, revisa tu caja y controla los saldos."));
        list.Add(new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
            ColumnSpacing = 10,
            Children =
            {
                Kpi("Ingresos", Money(metrics.Ingresos), "Total del negocio").Column(0),
                Kpi("Egresos", Money(metrics.Egresos), "Total del negocio").Column(1)
            }
        });
        list.Add(Kpi("Saldo disponible", Money(metrics.Saldo), "Caja"));
        list.Add(Kpi("Por pagar", Money(_store.PayablesOutstanding), "Obligaciones pendientes"));
        list.Add(OutlineButton("Cuentas por pagar / proveedores", async () => await RefreshContentAsync("Cuentas por pagar", resetScroll: true)));
        list.Add(PrimaryButton("+ Registrar movimiento", async () => await NewMovementAsync()));
        if (!Data.Movimientos.Any(x => !x.DeletedAtUtc.HasValue)) list.Add(P("Aún no hay movimientos financieros."));
        foreach (var movement in PagedRecords(list, "movements", Data.Movimientos.Where(x => !x.DeletedAtUtc.HasValue).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id), x => $"{x.Id} {x.Descripcion} {x.Categoria} {x.PedidoId} {x.CuentaPorPagarId}", status: x => $"{x.Tipo} · {x.Estado}", category: x => x.Categoria, date: x => x.Fecha, statusLabel: "Tipo y estado"))
        {
            var card = new VerticalStackLayout { Spacing = 6 };
            card.Add(H2($"{movement.Tipo} · {movement.Categoria} · {Money(movement.Monto)}"));
            card.Add(P($"{movement.Fecha:dd/MM/yyyy} · {movement.Descripcion}"));
            card.Add(StatusPill(movement.Estado));
            card.Add(Actions(("Más", async () => await MovementActionsAsync(movement))));
            list.Add(Card(card));
        }
        return FinishRecordList(list, "movements");
    }

    private View ConfigView()
    {
        var sync = _store.GetSyncOverview();
        var pendingRequests = sync.PendingWebRequestCount;

        return new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                Card(new VerticalStackLayout
                {
                    Spacing = 10,
                    Children =
                    {
                        H2("Datos del negocio"),
                        P($"Negocio: {Data.Config.Negocio}"),
                        P($"Saludo: {Data.Config.Duena}"),
                        P($"Moneda: {Data.Config.Moneda}"),
                        PrimaryButton("Editar configuración", async () => await EditConfigAsync())
                    }
                }),
                Card(new VerticalStackLayout
                {
                    Spacing = 10,
                    Children =
                    {
                        new HorizontalStackLayout { Spacing = 8, Children = { Icon(FontAwesomeGlyphs.Database, _primary, 20), H2("Respaldo de tu negocio") } },
                        P("Guarda una copia de tus registros para proteger tu información."),
                        P("La app sigue funcionando sin internet. Al desinstalarla se eliminan sus datos; crea respaldos periódicos."),
                        SoftButton("Crear y compartir respaldo", async () => await ShareBackupAsync()),
                        SoftButton("Recuperar registros de un respaldo", async () => await RestoreBackupAsync()),
                        OutlineButton("Borrar todos los datos", async () =>
                        {
                            if (await ShowTaliAlertAsync("Confirmar", "Se eliminarán productos, clientes, cotizaciones, pedidos y movimientos de este celular. ¿Deseas continuar?", "Borrar", "Cancelar"))
                            {
                                await _store.ResetAllDataAsync();
                                await RefreshContentAsync();
                                await ShowTaliAlertAsync("TALI", "Todos los datos fueron eliminados.", "OK");
                            }
                        })
                    }
                }),
                CloudSyncCard(sync, pendingRequests),
                Card(new VerticalStackLayout
                {
                    Spacing = 10,
                    Children =
                    {
                        new HorizontalStackLayout { Spacing = 8, Children = { Icon(FontAwesomeGlyphs.Globe, _primary, 20), H2("Solicitudes web") } },
                        StatusPill(pendingRequests == 0 ? "Sin pendientes" : $"{pendingRequests} pendiente(s)"),
                        P("Atiende las solicitudes de tus clientes y organiza sus próximos pedidos."),
                        OutlineButton("Ver solicitudes", async () => await RefreshContentAsync("Solicitudes", resetScroll: true))
                    }
                })
            }
        };
    }

    private async Task OpenMoreAsync()
    {
        await SetQuickMenuAsync(false);
        string[] options = _authSession.AccessRole == "admin"
            ? ["Clientes", "Usuarios", "Solicitudes", "Configuración", "Crear respaldo"]
            : ["Clientes", "Solicitudes", "Configuración", "Crear respaldo"];
        var action = await ShowTaliActionSheetAsync("Más opciones", "Cancelar", null, options);
        if (action == "Clientes") await RefreshContentAsync("Clientes", resetScroll: true);
        if (action == "Usuarios" && _authSession.AccessRole == "admin") await RefreshContentAsync("Usuarios", resetScroll: true);
        if (action == "Solicitudes") await RefreshContentAsync("Solicitudes", resetScroll: true);
        if (action == "Configuración") await RefreshContentAsync("Config.", resetScroll: true);
        if (action == "Crear respaldo") await ShareBackupAsync();
    }



    private View CloudSyncCard(TaliSyncOverview sync, int pendingRequests)
    {
        var signedIn = _cloudSession.IsSignedIn && _cloudSession.HasRefreshToken;
        var stack = new VerticalStackLayout { Spacing = 10 };
        stack.Add(H2("Tu información"));
        stack.Add(StatusPill(signedIn ? "Sincronización automática" : "Inicia sesión para actualizar"));
        stack.Add(P(signedIn ? $"Cuenta: {_cloudSession.Email}" : "Ingresa nuevamente para mantener tu información actualizada."));
        if (_store.CloudSyncPaused)
        {
            stack.Add(P("Sincronización en pausa. Los datos se guardan solo en este celular; revisa el modo de migración antes de activar la nube."));
            stack.Add(signedIn
                ? OutlineButton("Cerrar sesión", async () => await SignOutCloudAsync())
                : PrimaryButton("Iniciar sesión", async () => await SignInCloudAsync()));
            return Card(stack);
        }
        stack.Add(P(sync.PendingUploadCount == 0 ? "No tienes cambios pendientes de envío." : $"{sync.PendingUploadCount} cambio(s) pendiente(s) de envío. Mantén la conexión para compartirlos con tu equipo."));
        if (sync.LastSyncedAtUtc.HasValue) stack.Add(P($"Última actualización: {sync.LastSyncedAtUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}"));
        stack.Add(P(_lastAutoSyncMessage));
        stack.Add(PrimaryButton("Actualizar información", async () => await SyncCloudNowAsync()));
        stack.Add(signedIn
            ? OutlineButton("Cerrar sesión", async () => await SignOutCloudAsync())
            : PrimaryButton("Iniciar sesión", async () => await SignInCloudAsync()));
        return Card(stack);
    }
    private async Task RefreshCloudSessionStateAsync()
    {
        try
        {
            _cloudSession = await _authSession.GetSessionStateAsync();
        }
        catch
        {
            _cloudSession = SupabaseAuthSessionState.SignedOut;
        }
    }

    private View SolicitudesView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        var pending = Data.Solicitudes.Count(x => x.Estado == "Pendiente");

        list.Add(SectionIntro("Solicitudes web", "Consulta los pedidos que tus clientes enviaron desde la tienda."));
        list.Add(Kpi("Solicitudes pendientes", pending.ToString(), "Por atender"));

        if (Data.Solicitudes.Count == 0)
        {
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    H2("Sin solicitudes todavía"),
                    P("Las nuevas solicitudes de tus clientes aparecerán aquí. Usa Actualizar información si esperas un pedido.")
                }
            }, _soft));
        }

        foreach (var request in PagedRecords(list, "requests", Data.Solicitudes.Where(x => !x.DeletedAtUtc.HasValue).OrderByDescending(x => x.FechaSolicitud).ThenByDescending(x => x.Id), x => $"{x.Id} {x.ClienteNombre} {x.ClienteTelefono} {x.ClienteEmail} {x.ProductoSolicitado} {x.NotasCliente} {x.Personalizacion}", status: x => x.Estado, date: x => x.FechaSolicitud))
        {
            list.Add(Card(new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            H2($"{request.ClienteNombre} · {request.ProductoSolicitado}"),
                            StatusPill(request.Estado)
                        }
                    },
                    P($"{request.FechaSolicitud:dd/MM/yyyy} · Cantidad: {request.Cantidad}"),
                    P($"Contacto: {ContactText(request)}"),
                    P($"Personalización: {(string.IsNullOrWhiteSpace(request.Personalizacion) ? "—" : request.Personalizacion)}"),
                    P($"Notas cliente: {(string.IsNullOrWhiteSpace(request.NotasCliente) ? "—" : request.NotasCliente)}"),
                    P($"Gestión: {(string.IsNullOrWhiteSpace(request.NotasGestion) ? "—" : request.NotasGestion)}")
                }
            }));
        }

        return FinishRecordList(list, "requests");
    }

    private async Task UploadBackupMovementsAsync()
    {
        if (!await ShowTaliAlertAsync("Enviar movimientos del respaldo",
            "Se enviarán solo los movimientos que falten en la nube. Los existentes no se cambiarán; productos, clientes y pedidos no se restaurarán.",
            "Enviar", "Cancelar"))
            return;

        try
        {
            var result = await _sync.UploadPackagedBackupMovementsAsync(_store);
            await RefreshContentAsync();
            await ShowTaliAlertAsync(result.Success ? "Movimientos revisados" : "No se enviaron movimientos", result.Success ? $"Se recuperaron {result.UploadedRecords} movimiento(s) pendientes del respaldo. Los registros existentes se conservaron; no se modificaron productos, clientes ni pedidos." : CustomerMessages.SyncResult(result), "OK");
        }
        catch (Exception error)
        {
            await ShowTaliAlertAsync("No fue posible enviar movimientos", CustomerMessages.Error(error), "OK");
        }
    }

    private async Task ShareBackupAsync()
    {
        var path = await _store.CreateBackupAsync();
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Guardar respaldo de TALI",
            File = new ShareFile(path)
        });
    }

    private async Task<IReadOnlyDictionary<string, string>?> ShowFormAsync(TaliFormRequest request)
    {
        if (_authSession.AccessRole == "viewer") return null;
        if (_quickMenuOpen)
            await SetQuickMenuAsync(false);

        return Content is Grid host
            ? await TaliFormDialog.ShowAsync(host, request)
            : null;
    }

    private async Task NewProductAsync()
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar producto",
            Subtitle = "Costos, precio al detal y precio mayorista de la referencia",
            IconGlyph = FontAwesomeGlyphs.LayerGroup,
            SubmitText = "Guardar producto",
            Fields =
            [
                new("name", "Nombre del modelo", InitialValue: "", Placeholder: "Ej. Mochila Aurora", Required: true),
                new("category", "Categoría", TaliFieldKind.Choice, "mediana", "Selecciona una categoría", true,
                    [new("mini", "Mini"), new("mediana", "Mediana"), new("grande", "Grande"), new("especial", "Especial")]),
                new("cost", "Costo de producción", TaliFieldKind.Number, "0", "0", true),
                new("retailPrice", "Precio al detal", TaliFieldKind.Number, "0", "0", true),
                new("wholesalePrice", "Precio al por mayor", TaliFieldKind.Number, "0", "0", true,
                    HelperText: "Si aún no tienes valor mayorista, usa el mismo precio al detal.")
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["cost"], out var cost);
        TaliFormDialog.TryParseDecimal(values["retailPrice"], out var retailPrice);
        TaliFormDialog.TryParseDecimal(values["wholesalePrice"], out var wholesalePrice);
        Data.Productos.Add(new Producto
        {
            Id = _store.NextId(Data.Productos, x => x.Id),
            Nombre = values["name"].Trim(),
            Categoria = values["category"],
            CostoProduccion = cost,
            PrecioSugerido = retailPrice,
            PrecioMayorista = wholesalePrice > 0 ? wholesalePrice : retailPrice,
            Activo = true
        });
        _view = "Insumos";
        await SaveAndRenderAsync("Producto creado");
    }

    private async Task EditProductAsync(Producto product)
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Editar producto",
            Subtitle = "Actualiza la ficha y los valores de venta",
            IconGlyph = FontAwesomeGlyphs.LayerGroup,
            SubmitText = "Guardar cambios",
            Fields =
            [
                new("name", "Nombre del modelo", InitialValue: product.Nombre, Required: true),
                new("category", "Categoría", TaliFieldKind.Choice, product.Categoria, "Selecciona una categoría", true,
                    [new("mini", "Mini"), new("mediana", "Mediana"), new("grande", "Grande"), new("especial", "Especial")]),
                new("cost", "Costo de producción", TaliFieldKind.Number, product.CostoProduccion.ToString("0.##", _co), "0", true),
                new("retailPrice", "Precio al detal", TaliFieldKind.Number, product.PrecioSugerido.ToString("0.##", _co), "0", true),
                new("wholesalePrice", "Precio al por mayor", TaliFieldKind.Number, WholesalePrice(product).ToString("0.##", _co), "0", true)
            ]
        });
        if (values is null) return;
        product.Nombre = values["name"].Trim();
        product.Categoria = values["category"];
        TaliFormDialog.TryParseDecimal(values["cost"], out var cost);
        TaliFormDialog.TryParseDecimal(values["retailPrice"], out var retailPrice);
        TaliFormDialog.TryParseDecimal(values["wholesalePrice"], out var wholesalePrice);
        product.CostoProduccion = cost;
        product.PrecioSugerido = retailPrice;
        product.PrecioMayorista = wholesalePrice > 0 ? wholesalePrice : retailPrice;
        _store.MarkChanged(product);
        await SaveAndRenderAsync("Producto actualizado");
    }
    private async Task NewClientAsync()
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar cliente",
            Subtitle = "Información guardada únicamente en este celular",
            IconGlyph = FontAwesomeGlyphs.UserPlus,
            SubmitText = "Guardar cliente",
            Fields =
            [
                new("name", "Nombre", InitialValue: "", Placeholder: "Ej. María Gómez", Required: true),
                new("phone", "WhatsApp / Teléfono", InitialValue: "", Placeholder: "Ej. 300 123 4567"),
                new("notes", "Notas", TaliFieldKind.Multiline, "", "Preferencias, colores o detalles")
            ]
        });
        if (values is null) return;
        Data.Clientes.Add(new Cliente
        {
            Id = _store.NextId(Data.Clientes, x => x.Id),
            Nombre = values["name"].Trim(),
            Telefono = values["phone"].Trim(),
            Notas = values["notes"].Trim(),
            FechaAlta = DateTime.Today
        });
        await SaveAndRenderAsync("Cliente creado");
    }

    private async Task EditClientAsync(Cliente client)
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Editar cliente",
            Subtitle = "Actualiza sus datos de contacto y preferencias",
            IconGlyph = FontAwesomeGlyphs.UserPlus,
            SubmitText = "Guardar cambios",
            Fields =
            [
                new("name", "Nombre", InitialValue: client.Nombre, Required: true),
                new("phone", "WhatsApp / Teléfono", InitialValue: client.Telefono),
                new("notes", "Notas", TaliFieldKind.Multiline, client.Notas, "Preferencias, colores o detalles")
            ]
        });
        if (values is null) return;
        client.Nombre = values["name"].Trim();
        client.Telefono = values["phone"].Trim();
        client.Notas = values["notes"].Trim();
        _store.MarkChanged(client);
        await SaveAndRenderAsync("Cliente actualizado");
    }

    private async Task NewQuoteAsync()
    {
        var products = Data.Productos.Where(p => p.Activo && !p.DeletedAtUtc.HasValue).ToList();
        if (Data.Clientes.Count == 0 || products.Count == 0)
        {
            await ShowTaliAlertAsync("TALI", "Primero crea al menos un cliente y un producto activo.", "OK");
            return;
        }

        var header = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Nueva cotización",
            Subtitle = "Define el cliente y si esta venta es al detal o mayorista",
            IconGlyph = FontAwesomeGlyphs.Calculator,
            SubmitText = "Agregar productos",
            Fields =
            [
                new("client", "Cliente", TaliFieldKind.Choice, Data.Clientes[0].Id.ToString(), "Selecciona un cliente", true,
                    Data.Clientes.Select(x => new TaliFormOption(x.Id.ToString(), x.Nombre)).ToList()),
                new("saleType", "Tipo de venta", TaliFieldKind.Segmented, "Detal", Required: true, Options: SaleTypeOptions),
                new("discount", "Descuento opcional", TaliFieldKind.Number, "0", "0", true),
                new("notes", "Notas para la cotización", TaliFieldKind.Multiline, "", "Condiciones, tiempos o detalle opcional")
            ]
        });
        if (header is null) return;

        var client = Data.Clientes.First(x => x.Id == int.Parse(header["client"], CultureInfo.InvariantCulture));
        var saleType = string.IsNullOrWhiteSpace(header["saleType"]) ? "Detal" : header["saleType"];
        var items = await CollectSaleItemsAsync(saleType, products, "Cotización", "Finalizar cotización");
        if (items is null || items.Count == 0) return;

        TaliFormDialog.TryParseDecimal(header["discount"], out var discount);
        var subtotal = items.Sum(i => i.Cantidad * i.PrecioUnitario);
        discount = Math.Clamp(discount, 0, subtotal);
        var total = subtotal - discount;
        Data.Presupuestos.Add(new Presupuesto
        {
            Id = _store.NextId(Data.Presupuestos, x => x.Id),
            ClienteId = client.Id,
            Fecha = DateTime.Today,
            Estado = "Borrador",
            TipoVenta = saleType,
            Total = total,
            MargenEstimado = items.Sum(i => i.Cantidad * (i.PrecioUnitario - i.CostoUnitario)) - discount,
            Descuento = discount,
            Notas = header["notes"].Trim(),
            Items = items.Select(i => new PresupuestoItem
            {
                ProductoId = i.ProductoId,
                Cantidad = i.Cantidad,
                PrecioUnitario = i.PrecioUnitario,
                Personalizacion = i.Personalizacion
            }).ToList()
        });
        _view = "Cotizador";
        await SaveAndRenderAsync("Cotización creada");
    }
    private async Task DeleteProductAsync(Producto product)
    {
        if (!await ShowTaliAlertAsync("Eliminar producto", $"¿Eliminar {product.Nombre} del catálogo? Se conservará su referencia en pedidos y cotizaciones anteriores.", "Eliminar", "Volver")) return;
        await CompleteRemovalAsync(() => _store.DeleteProduct(product), "Producto eliminado");
    }

    private async Task QuoteActionsAsync(Presupuesto quote)
    {
        var action = await ShowTaliActionSheetAsync($"Cotización #{quote.Id}", "Volver", null, "Cambiar estado", "Cancelar cotización", "Eliminar cotización");
        if (action == "Cambiar estado") { await ChangeQuoteStatusAsync(quote); return; }
        if (action is not "Cancelar cotización" and not "Eliminar cotización") return;
        var cancel = action == "Cancelar cotización";
        if (!await ShowTaliAlertAsync(action, cancel ? "La cotización quedará cancelada y se conservará en el historial." : "La cotización dejará de aparecer en la aplicación. Se conservará una marca de eliminación para sincronizarla.", cancel ? "Cancelar cotización" : "Eliminar", "Volver")) return;
        await CompleteRemovalAsync(() => _store.RemoveQuote(quote, cancel), cancel ? "Cotización cancelada" : "Cotización eliminada");
    }

    private async Task OrderActionsAsync(Pedido order)
    {
        var action = await ShowTaliActionSheetAsync($"Pedido #{order.Id}", "Volver", null, "Cancelar pedido", "Eliminar pedido");
        if (action is not "Cancelar pedido" and not "Eliminar pedido") return;
        var cancel = action == "Cancelar pedido";
        if (!await ShowTaliAlertAsync(action, cancel ? "El pedido dejará de contar como pendiente y su saldo por cobrar será cero. Los pagos recibidos NO se eliminarán ni se devolverán automáticamente. Registra cualquier devolución real como egreso." : "Se eliminará el pedido de las listas. Solo se permite si no tiene pagos, movimientos ni solicitudes vinculadas.", cancel ? "Cancelar pedido" : "Eliminar", "Volver")) return;
        await CompleteRemovalAsync(() => _store.RemoveOrder(order, cancel), cancel ? "Pedido cancelado" : "Pedido eliminado");
    }

    private async Task MovementActionsAsync(MovimientoFinanciero movement)
    {
        var action = await ShowTaliActionSheetAsync($"Movimiento #{movement.Id}", "Volver", null, "Cancelar movimiento", "Eliminar movimiento");
        if (action is not "Cancelar movimiento" and not "Eliminar movimiento") return;
        var cancel = action == "Cancelar movimiento";
        var effect = cancel
            ? movement.CuentaPorPagarId.HasValue ? PayableVoidMessage : "Úsalo solo para corregir un registro erróneo: dejará de contar en ingresos y egresos, y se conservará en el historial. Si era un pago, se ajustará el saldo del pedido. Una devolución real debe registrarse como egreso."
            : "El movimiento dejará de aparecer y de contar en los totales. Los pagos vinculados a pedidos o cuentas por pagar solo pueden cancelarse para conservar su historial.";
        if (!await ShowTaliAlertAsync(action, effect, cancel ? "Cancelar movimiento" : "Eliminar", "Volver")) return;
        await CompleteRemovalAsync(() => _store.RemoveMovement(movement, cancel), cancel ? "Movimiento cancelado" : "Movimiento eliminado");
    }

    private async Task CompleteRemovalAsync(Func<string?> remove, string successMessage)
    {
        var error = remove();
        if (error is not null) { await ShowTaliAlertAsync("No se puede continuar", error, "OK"); return; }
        await SaveAndRenderAsync(successMessage);
    }

    private async Task ChangeQuoteStatusAsync(Presupuesto quote)
    {
        if (quote.DeletedAtUtc.HasValue || quote.Estado == "Cancelado")
        {
            await ShowTaliAlertAsync("Cotización no disponible", "Una cotización cancelada o eliminada no puede modificarse.", "OK");
            return;
        }
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = $"Cotización #{quote.Id}",
            Subtitle = "Actualiza el estado comercial de la propuesta",
            IconGlyph = FontAwesomeGlyphs.Calculator,
            SubmitText = "Actualizar estado",
            Fields =
            [
                new("state", "Estado", TaliFieldKind.Choice, quote.Estado, "Selecciona un estado", true,
                    [new("Borrador", "Borrador"), new("Enviado", "Enviado"), new("Aceptado", "Aceptado"), new("Rechazado", "Rechazado"), new("Vencido", "Vencido")])
            ]
        });
        if (values is null) return;
        quote.Estado = values["state"];
        _store.MarkChanged(quote);
        await SaveAndRenderAsync("Estado actualizado");
    }

    private async Task AcceptQuoteAsync(Presupuesto quote)
    {
        if (quote.DeletedAtUtc.HasValue || quote.Estado == "Cancelado")
        {
            await ShowTaliAlertAsync("Cotización no disponible", "Una cotización cancelada o eliminada no puede convertirse en pedido.", "OK");
            return;
        }
        if (Data.Pedidos.Any(p => p.PresupuestoId == quote.Id))
        {
            await ShowTaliAlertAsync("TALI", "Esta cotización ya fue convertida en pedido.", "OK");
            return;
        }
        if (quote.Items.Any(i => Producto(i.ProductoId) is not { Activo: true, DeletedAtUtc: null }))
        {
            await ShowTaliAlertAsync("Cotización no disponible", "La cotización contiene productos inactivos o eliminados. Crea una nueva cotización con productos del catálogo actual.", "OK");
            return;
        }
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Convertir en pedido",
            Subtitle = $"Cotización #{quote.Id} · Total {Money(quote.Total)}",
            IconGlyph = FontAwesomeGlyphs.Receipt,
            SubmitText = "Crear pedido",
            Fields =
            [
                new("deposit", "Anticipo recibido", TaliFieldKind.Number, "0", "0", true),
                new("delivery", "Fecha de entrega pactada", TaliFieldKind.Date, DateTime.Today.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true)
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["deposit"], out var deposit);
        var delivery = DateTime.Parse(values["delivery"], CultureInfo.InvariantCulture);
        quote.Estado = "Aceptado";
        _store.MarkChanged(quote);
        var order = new Pedido
        {
            Id = _store.NextId(Data.Pedidos, x => x.Id),
            PresupuestoId = quote.Id,
            ClienteId = quote.ClienteId,
            FechaCreacion = DateTime.Today,
            FechaCompromiso = delivery,
            Estado = "Confirmado",
            TipoVenta = string.IsNullOrWhiteSpace(quote.TipoVenta) ? "Detal" : quote.TipoVenta,
            Total = quote.Total,
            Anticipo = deposit,
            SaldoPendiente = Math.Max(0, quote.Total - deposit),
                        Descuento = quote.Descuento,
            Items = quote.Items.Select(i => new PedidoItem
            {
                ProductoId = i.ProductoId,
                Cantidad = i.Cantidad,
                Personalizacion = i.Personalizacion,
                PrecioUnitario = i.PrecioUnitario,
                CostoUnitario = Producto(i.ProductoId)?.CostoProduccion ?? 0
            }).ToList()
        };
        Data.Pedidos.Add(order);
        if (deposit > 0) _store.AddMovimiento("Ingreso", "Anticipo", deposit, order.Id, $"Anticipo pedido #{order.Id}");
        _view = "Pedidos";
        await SaveAndRenderAsync("Cotización convertida en pedido");
    }
    private async Task NewOrderAsync()
    {
        var products = Data.Productos.Where(p => p.Activo && !p.DeletedAtUtc.HasValue).ToList();
        if (Data.Clientes.Count == 0 || products.Count == 0)
        {
            await ShowTaliAlertAsync("TALI", "Primero crea al menos un cliente y un producto activo.", "OK");
            return;
        }

        var header = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar nuevo pedido",
            Subtitle = "Define cliente, tipo de venta, entrega y anticipo",
            IconGlyph = FontAwesomeGlyphs.Receipt,
            SubmitText = "Agregar productos",
            Fields =
            [
                new("client", "Cliente", TaliFieldKind.Choice, Data.Clientes[0].Id.ToString(), "Selecciona un cliente", true,
                    Data.Clientes.Select(x => new TaliFormOption(x.Id.ToString(), x.Nombre)).ToList()),
                new("saleType", "Tipo de venta", TaliFieldKind.Segmented, "Detal", Required: true, Options: SaleTypeOptions),
                new("discount", "Descuento opcional", TaliFieldKind.Number, "0", "0", true),
                new("deposit", "Anticipo recibido", TaliFieldKind.Number, "0", "0", true),
                new("delivery", "Fecha de entrega pactada", TaliFieldKind.Date, DateTime.Today.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true)
            ]
        });
        if (header is null) return;

        var client = Data.Clientes.First(x => x.Id == int.Parse(header["client"], CultureInfo.InvariantCulture));
        var saleType = string.IsNullOrWhiteSpace(header["saleType"]) ? "Detal" : header["saleType"];
        TaliFormDialog.TryParseDecimal(header["deposit"], out var deposit);
        var delivery = DateTime.Parse(header["delivery"], CultureInfo.InvariantCulture);
        var items = await CollectSaleItemsAsync(saleType, products, "Pedido", "Finalizar pedido");
        if (items is null || items.Count == 0) return;

        TaliFormDialog.TryParseDecimal(header["discount"], out var discount);
        var subtotal = items.Sum(i => i.Cantidad * i.PrecioUnitario);
        discount = Math.Clamp(discount, 0, subtotal);
        var total = subtotal - discount;
        var order = new Pedido
        {
            Id = _store.NextId(Data.Pedidos, x => x.Id),
            ClienteId = client.Id,
            FechaCreacion = DateTime.Today,
            FechaCompromiso = delivery,
            Estado = "Confirmado",
            TipoVenta = saleType,
            Total = total,
            Anticipo = deposit,
            SaldoPendiente = Math.Max(0, total - deposit),
                        Descuento = discount,
            Items = items.Select(i => new PedidoItem
            {
                ProductoId = i.ProductoId,
                Cantidad = i.Cantidad,
                Personalizacion = i.Personalizacion,
                PrecioUnitario = i.PrecioUnitario,
                CostoUnitario = i.CostoUnitario
            }).ToList()
        };
        Data.Pedidos.Add(order);
        if (deposit > 0) _store.AddMovimiento("Ingreso", "Anticipo", deposit, order.Id, $"Anticipo pedido #{order.Id}");
        _view = "Pedidos";
        await SaveAndRenderAsync("Pedido creado");
    }
    private async Task ChangeOrderStateAsync(Pedido order)
    {
        if (order.DeletedAtUtc.HasValue || order.Estado == "Cancelado")
        {
            await ShowTaliAlertAsync("Pedido no disponible", "Un pedido cancelado o eliminado no admite cambios de estado ni pagos.", "OK");
            return;
        }
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = $"Actualizar pedido #{order.Id}",
            Subtitle = $"Saldo pendiente {Money(order.SaldoPendiente)}",
            IconGlyph = FontAwesomeGlyphs.Box,
            SubmitText = "Guardar cambios",
            Fields =
            [
                new("state", "Estado", TaliFieldKind.Choice, order.Estado, "Selecciona un estado", true,
                    [new("Confirmado", "Confirmado"), new("EnProduccion", "En producción"), new("Terminado", "Terminado"), new("Entregado", "Entregado"), new("Cerrado", "Cerrado")]),
                new("payment", "Pago adicional", TaliFieldKind.Number, "0", "0", true,
                    HelperText: "Registra aquí cualquier abono recibido con este cambio.")
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["payment"], out var payment);
        order.Estado = values["state"];
        _store.MarkChanged(order);
        if (payment > 0)
        {
            order.SaldoPendiente = Math.Max(0, order.SaldoPendiente - payment);
            _store.AddMovimiento("Ingreso", order.SaldoPendiente == 0 ? "Venta" : "Abono", payment, order.Id, $"Pago pedido #{order.Id}");
        }
        await SaveAndRenderAsync("Pedido actualizado");
    }

    private async Task NewMovementAsync()
    {
        var action = await ShowTaliActionSheetAsync("Registrar en Finanzas", "Volver", null, "Venta de producto", "Otro ingreso / egreso");
        if (action == "Venta de producto") { await PayableWorkflowAsync(DirectSaleAsync); return; }
        if (action != "Otro ingreso / egreso") return;
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar movimiento",
            Subtitle = "Registra una entrada o salida real de dinero",
            IconGlyph = FontAwesomeGlyphs.DollarSign,
            SubmitText = "Guardar movimiento",
            Fields =
            [
                new("type", "Tipo de movimiento", TaliFieldKind.Segmented, "Ingreso", Required: true,
                    Options: [new("Egreso", "Egreso (−)"), new("Ingreso", "Ingreso (+)")]),
                new("amount", "Monto", TaliFieldKind.Number, "0", "0", true),
                new("category", "Categoría", InitialValue: "Venta", Placeholder: "Ej. Venta, Insumos o Envío", Required: true),
                new("description", "Concepto / Descripción", TaliFieldKind.Multiline, "", "Detalle del movimiento", true),
                new("date", "Fecha", TaliFieldKind.Date, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true)
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["amount"], out var amount);
        var date = DateTime.Parse(values["date"], CultureInfo.InvariantCulture);
        _store.AddMovimiento(values["type"], values["category"].Trim(), amount, null, values["description"].Trim(), date);
        _view = "Finanzas";
        await SaveAndRenderAsync("Movimiento creado");
    }

    public async Task ActivateAfterLoginAsync()
    {
        if (!_loaded) return;
        _teamMembers.Clear();
        await _store.ActivateAuthenticatedSyncAsync(_authSession);
        await RefreshCloudSessionStateAsync();
        await RefreshContentAsync();
        StartAutomaticSync();
        QueueAutomaticSync("inicio de sesión", force: true);
    }

    public void SuspendAutomaticSync() => StopAutomaticSync();

    private void StopAutomaticSync()
    {
        if (_autoSyncTimerCts is null) return;
        _autoSyncTimerCts.Cancel();
        _autoSyncTimerCts.Dispose();
        _autoSyncTimerCts = null;
    }
    public async void ResumeAutomaticSync()
    {
        if (!_loaded || !IsVisible) return;
        Content = new TaliLoadingView("Comprobando acceso…");
        try
        {
            await _store.ActivateAuthenticatedSyncAsync(_authSession);
            BuildShell();
        }
        catch
        {
            StopAutomaticSync();
            _teamMembers.Clear();
            if (ReturnToLoginAsync is not null) await ReturnToLoginAsync();
            return;
        }
        StartAutomaticSync();
        QueueAutomaticSync("regreso a la app", force: true);
    }

    private void StartAutomaticSync()
    {
        if (_store.CloudSyncPaused) return;
        if (_autoSyncTimerCts is not null)
            return;

        _autoSyncTimerCts = new CancellationTokenSource();
        _ = RunAutomaticSyncLoopAsync(_autoSyncTimerCts.Token);
        _ = new TaliRealtimeListener(_authSession).RunAsync(_store.Data.Config,
            () => { QueueAutomaticSync("cambio en la nube", force: true); return Task.CompletedTask; }, _autoSyncTimerCts.Token);
    }

    private void QueueAutomaticSync(string reason, bool force = false)
    {
        if (_store.CloudSyncPaused) return;
        if (_autoSyncTimerCts is { } timer)
            _ = MainThread.InvokeOnMainThreadAsync(() => RunAutomaticSyncAsync(reason, force, timer.Token));
    }

    private async Task RunAutomaticSyncLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(AutoSyncInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken))
                await MainThread.InvokeOnMainThreadAsync(() => RunAutomaticSyncAsync("programada", force: false, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task RunAutomaticSyncAsync(string reason, bool force, CancellationToken cancellationToken)
    {
        if (!_loaded || !_store.CloudSyncConfigured || _store.CloudSyncPaused || _workflowBusy || _listFilterFocused || _listFilterDirty)
            return;

        var sessionState = await _authSession.GetSessionStateAsync();
        if (!sessionState.HasRefreshToken)
            return;

        var now = DateTime.UtcNow;
        if (!force && _lastAutoSyncAttemptUtc.HasValue && now - _lastAutoSyncAttemptUtc.Value < AutoSyncThrottle)
            return;

        if (!await _autoSyncLock.WaitAsync(0, cancellationToken))
            return;

        try
        {
            _lastAutoSyncAttemptUtc = now;
            if (_authSession.AccessRole is "owner" or "admin" or "operator" && _store.GenerateRecurringExpenses(DateTime.Today) > 0)
                await _store.SaveAsync();
            var result = await _sync.SyncSolicitudesAsync(_store, cancellationToken);
            _lastAutoSyncMessage = CustomerMessages.SyncResult(result);

            if (!_listFilterFocused && !_listFilterDirty && result.Success && (result.DownloadedRequests > 0 || result.UploadedRequests > 0 || result.DownloadedRecords > 0))
            {
                await MainThread.InvokeOnMainThreadAsync(async () => await RefreshContentAsync());
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            _lastAutoSyncMessage = CustomerMessages.Error(error);
            if (_view == "Config.")
                await MainThread.InvokeOnMainThreadAsync(async () => await RefreshContentAsync());
        }
        finally
        {
            _autoSyncLock.Release();
        }
    }
    private async Task SignInCloudAsync()
    {
        if (!_store.CloudSyncConfigured)
        {
            await ShowTaliAlertAsync("Falta configuración", "El acceso al negocio no está disponible. Contacta a soporte.", "OK");
            return;
        }

        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Iniciar sesión",
            Subtitle = "Ingresa con tu cuenta de TALI",
            IconGlyph = FontAwesomeGlyphs.Cloud,
            SubmitText = "Iniciar sesión",
            Fields =
            [
                new("email", "Email", InitialValue: _cloudSession.Email, Placeholder: "usuario@tali.com", Required: true),
                new("password", "Contraseña", TaliFieldKind.Password, Placeholder: "Contraseña", Required: true,
                    HelperText: "La contraseña no se guarda; la sesión se mantiene con SecureStorage.")
            ]
        });
        if (values is null) return;

        try
        {
            await _authSession.SignInAsync(Data.Config, values["email"].Trim(), values["password"], CancellationToken.None);
            await _store.ActivateAuthenticatedSyncAsync(_authSession);
            StartAutomaticSync();
            QueueAutomaticSync("inicio de sesión", force: true);
            await RefreshCloudSessionStateAsync();
            await RefreshContentAsync();
            await ShowTaliAlertAsync("Sesión activa", "Tu sesión está activa. Ya puedes actualizar la información de tu negocio.", "OK");
        }
        catch (Exception error)
        {
            await RefreshCloudSessionStateAsync();
            await RefreshContentAsync();
            await ShowTaliAlertAsync("No fue posible iniciar sesión", CustomerMessages.Error(error), "OK");
        }
    }

    private async Task SignOutCloudAsync()
    {
        try
        {
            await _authSession.SignOutAsync(Data.Config, CancellationToken.None);
            await RefreshCloudSessionStateAsync();
            await RefreshContentAsync();
            StopAutomaticSync();
            await ShowTaliAlertAsync("Sesión cerrada", "Tu sesión se cerró. Vuelve a ingresar cuando necesites continuar.", "OK");
        }
        catch (Exception error)
        {
            await RefreshCloudSessionStateAsync();
            await RefreshContentAsync();
            StopAutomaticSync();
            _ = CustomerMessages.Error(error);
            await ShowTaliAlertAsync("Sesión cerrada", "Tu sesión en este teléfono se cerró. No se pudo confirmar el cierre en otros dispositivos; revisa tu conexión.", "OK");
        }

        if (ReturnToLoginAsync is not null)
            await ReturnToLoginAsync();
    }

    private async Task SyncCloudNowAsync()
    {
        if (_workflowBusy) return;
        if (_store.CloudSyncPaused)
        {
            await ShowTaliAlertAsync("Sincronización en pausa", "Revisa los datos locales y la nube desde el modo de migración antes de activar.", "OK");
            return;
        }
        if (!Data.Config.SupabaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(Data.Config.SupabaseAnonKey) ||
            !Guid.TryParse(Data.Config.NegocioSyncId, out _))
        {
            await ShowTaliAlertAsync("Falta configuración", "El acceso al negocio no está disponible. Contacta a soporte.", "OK");
            return;
        }

        var sessionState = await _authSession.GetSessionStateAsync();
        if (!sessionState.HasRefreshToken)
        {
            await ShowTaliAlertAsync("Falta iniciar sesión", "Inicia sesión con tu correo y contraseña para actualizar la información.", "OK");
            return;
        }

        if (!await _autoSyncLock.WaitAsync(0)) return;
        try
        {
            var result = await _sync.SyncSolicitudesAsync(_store);
            await RefreshContentAsync();
            await ShowTaliAlertAsync(result.Success ? "Sincronización lista" : "Sincronización pendiente", CustomerMessages.SyncResult(result), "OK");
        }
        catch (Exception error)
        {
            await ShowTaliAlertAsync("No fue posible sincronizar", CustomerMessages.Error(error), "OK");
        }
        finally { _autoSyncLock.Release(); }
    }
    private async Task EditConfigAsync()
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Datos del negocio",
            Subtitle = "Personaliza cómo aparece TALI en tus reportes",
            IconGlyph = FontAwesomeGlyphs.Gear,
            SubmitText = "Guardar configuración",
            Fields =
            [
                new("business", "Nombre del negocio", InitialValue: Data.Config.Negocio, Required: true),
                new("owner", "Nombre para el saludo", InitialValue: Data.Config.Duena, Required: true),
                new("currency", "Moneda", InitialValue: Data.Config.Moneda, Placeholder: "COP", Required: true)
            ]
        });
        if (values is null) return;
        Data.Config.Negocio = values["business"].Trim();
        Data.Config.Duena = values["owner"].Trim();
        Data.Config.Moneda = values["currency"].Trim().ToUpperInvariant();
        _store.MarkChanged(Data.Config);
        await SaveAndRenderAsync("Configuración guardada");
    }

    private async Task SaveAndRenderAsync(string message)
    {
        if (_workflowBusy) return;
        _workflowBusy = true;
        try
        {
            await SetQuickMenuAsync(false);
            await _store.SaveAsync();
            await RefreshContentAsync();
            await ShowTaliAlertAsync("TALI", message, "OK");
        }
        catch (Exception error)
        {
            _ = CustomerMessages.Error(error);
            await ShowTaliAlertAsync("No se pudo confirmar el guardado", "Conserva la app abierta y revisa tus últimos cambios antes de volver a intentarlo. No repitas un pago sin comprobar su historial. Si continúa, contacta a soporte.", "OK");
        }
        finally
        {
            _workflowBusy = false;
            QueueAutomaticSync("cambios locales", force: true);
        }
    }

    private Task ShowTaliAlertAsync(string title, string message, string cancel)
        => CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ShowAsync(this, title, content, cancel, AlertToneFor(title, message, cancel)));

    private Task<bool> ShowTaliAlertAsync(string title, string message, string accept, string cancel)
        => CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ConfirmAsync(this, title, content, accept, cancel, TaliAlertTone.Danger));

    private Task<string?> ShowTaliActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons)
        => TaliAlertDialog.ActionSheetAsync(this, title, cancel, buttons);

    private static TaliAlertTone AlertToneFor(string title, string message, string cancel)
    {
        if (title.Contains("incorrect", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("inv", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("no disponible", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("no fue posible", StringComparison.OrdinalIgnoreCase))
            return TaliAlertTone.Warning;

        if (message.Contains("elimin", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("borrar", StringComparison.OrdinalIgnoreCase))
            return TaliAlertTone.Danger;

        if (message.Contains("cread", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("guardad", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("actualizad", StringComparison.OrdinalIgnoreCase))
            return TaliAlertTone.Success;

        return TaliAlertTone.Info;
    }
    private MetricsDto Metrics()
    {
        var (income, expenses) = _store.GetFinancialTotals();
        var completed = Data.Pedidos.Where(p => !p.DeletedAtUtc.HasValue && p.Estado is "Entregado" or "Cerrado").ToList();
        var sent = Data.Presupuestos.Count(p => !p.DeletedAtUtc.HasValue && p.Estado is "Enviado" or "Aceptado" or "Rechazado" or "Vencido");
        var accepted = Data.Presupuestos.Count(p => !p.DeletedAtUtc.HasValue && p.Estado == "Aceptado");
        var margin = completed.Count == 0 ? 0 : completed.Average(p =>
        {
            var cost = p.Items.Sum(i => i.CostoUnitario * i.Cantidad);
            return p.Total == 0 ? 0 : (double)((p.Total - cost) / p.Total * 100);
        });
        return new MetricsDto
        {
            Ingresos = income,
            Egresos = expenses,
            Saldo = income - expenses,
            PorCobrar = _store.OutstandingBalance,
            PedidosActivos = Data.Pedidos.Count(p => !p.DeletedAtUtc.HasValue && p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado"),
            PedidosCompletados = completed.Count,
            TicketPromedio = completed.Count == 0 ? 0 : completed.Average(p => p.Total),
            Conversion = sent == 0 ? 0 : (decimal)accepted / sent * 100,
            MargenPromedio = (decimal)margin
        };
    }

    private Dictionary<string, int> TopProducts()
        => Data.Pedidos
            .Where(p => !p.DeletedAtUtc.HasValue && p.Estado is "Entregado" or "Cerrado")
            .SelectMany(p => p.Items)
            .GroupBy(i => ProductoNombre(i.ProductoId))
            .OrderByDescending(g => g.Sum(i => i.Cantidad))
            .Take(5)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Cantidad));

    private VerticalStackLayout ProgressSection(string title, IList<(string Label, decimal Value)> rows)
    {
        var max = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(r => r.Value));
        var stack = new VerticalStackLayout { Spacing = 9 };
        stack.Add(H2(title));
        if (rows.Count == 0) stack.Add(P("Sin datos todavía."));
        foreach (var row in rows)
        {
            stack.Add(P($"{row.Label}: {row.Value:0}"));
            stack.Add(new ProgressBar { Progress = (double)(row.Value / max), ProgressColor = _secondary, BackgroundColor = _soft });
        }
        return stack;
    }

    private View SectionIntro(string title, string subtitle)
        => Card(new VerticalStackLayout { Spacing = 4, Children = { H2(title), P(subtitle) } }, _soft);

    private View Kpi(string title, string value, string tag)
        => Card(new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = title.ToUpperInvariant(), TextColor = _muted, FontAttributes = FontAttributes.Bold, FontSize = 10 },
                new Label { Text = value, TextColor = _text, FontAttributes = FontAttributes.Bold, FontSize = 21 },
                new Label { Text = tag, TextColor = _primary, FontSize = 11, IsVisible = !string.IsNullOrWhiteSpace(tag) }
            }
        });

    private View SummaryValue(string title, string value, Color color)
        => new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = title, TextColor = _muted, FontSize = 11 },
                new Label { Text = value, TextColor = color, FontSize = 18, FontAttributes = FontAttributes.Bold }
            }
        };

    private View StatusPill(string text)
        => new Border
        {
            BackgroundColor = _soft,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(9, 4),
            Content = new Label { Text = text, TextColor = _primary, FontSize = 11, FontAttributes = FontAttributes.Bold }
        };

    private View Card(View content, Color? background = null)
        => new Border
        {
            Content = content,
            BackgroundColor = background ?? _card,
            Stroke = _border,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 22 },
            Padding = 16
        };

    private View CardLine(string title, string subtitle)
        => Card(new VerticalStackLayout
        {
            Spacing = 3,
            Children = { new Label { Text = title, FontAttributes = FontAttributes.Bold, TextColor = _text, FontSize = 15 }, P(subtitle) }
        });

    private Label H2(string text) => new() { Text = text, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = _text };
    private Label P(string text) => new() { Text = text, FontSize = 13, TextColor = _muted, LineBreakMode = LineBreakMode.WordWrap };

    private Image Icon(string glyph, Color color, double size)
        => new()
        {
            Source = IconSource(glyph, color, size),
            WidthRequest = size + 3,
            HeightRequest = size + 3,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center
        };

    private static FontImageSource IconSource(string glyph, Color color, double size)
        => new() { Glyph = glyph, FontFamily = "FontAwesomeSolid", Color = color, Size = size };

    private ImageButton IconButton(string glyph, Color iconColor, Color background, double size, Func<Task> action)
    {
        var button = new ImageButton
        {
            Source = IconSource(glyph, iconColor, size * 0.38),
            BackgroundColor = background,
            CornerRadius = (int)(size / 2),
            WidthRequest = size,
            HeightRequest = size,
            Padding = size * 0.29
        };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private Button PrimaryButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            IsEnabled = CanUseAction(text),
            BackgroundColor = _primary,
            TextColor = Colors.White,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(16, 12)
        };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private Button SoftButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            IsEnabled = CanUseAction(text),
            BackgroundColor = _secondary,
            TextColor = Colors.White,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold
        };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private Button OutlineButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            IsEnabled = CanUseAction(text),
            BackgroundColor = Colors.Transparent,
            BorderColor = _primary,
            BorderWidth = 1,
            TextColor = _primary,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold
        };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private View Actions(params (string Label, Func<Task> Action)[] actions)
    {
        var row = new HorizontalStackLayout { Spacing = 8 };
        foreach (var action in actions)
        {
            var button = new Button
            {
                Text = action.Label,
                IsEnabled = CanUseAction(action.Label),
                BackgroundColor = _soft,
                TextColor = _primary,
                CornerRadius = 16,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(12, 8)
            };
            button.Clicked += async (_, _) => await CustomerActionAsync(action.Action);
            row.Add(button);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row };
    }

    private static IReadOnlyList<TaliFormOption> SaleTypeOptions { get; } =
    [
        new("Detal", "Al detal"),
        new("Mayorista", "Al por mayor")
    ];

    private decimal WholesalePrice(Producto product) => product.PrecioMayorista > 0 ? product.PrecioMayorista : product.PrecioSugerido;

    private decimal PriceFor(Producto product, string saleType)
        => string.Equals(saleType, "Mayorista", StringComparison.OrdinalIgnoreCase)
            ? WholesalePrice(product)
            : product.PrecioSugerido;

    private static string SaleTypeLabel(string saleType)
        => string.Equals(saleType, "Mayorista", StringComparison.OrdinalIgnoreCase) ? "Al por mayor" : "Al detal";

    private async Task<List<SaleItemDraft>?> CollectSaleItemsAsync(
        string saleType,
        IReadOnlyList<Producto> products,
        string flowTitle,
        string finishText)
    {
        var items = new List<SaleItemDraft>();
        while (true)
        {
            var firstProduct = products[0];
            var request = new TaliFormRequest
            {
                Title = items.Count == 0 ? $"{flowTitle}: primer producto" : $"{flowTitle}: otro producto",
                Subtitle = $"Precio sugerido para {SaleTypeLabel(saleType).ToLowerInvariant()}; puedes ajustarlo en esta línea.",
                IconGlyph = FontAwesomeGlyphs.LayerGroup,
                SubmitText = "Agregar producto",
                Fields =
                [
                    new("product", "Producto", TaliFieldKind.Choice, firstProduct.Id.ToString(), "Selecciona un producto", true,
                        products.Select(x => new TaliFormOption(x.Id.ToString(), $"{x.Nombre} · {Money(PriceFor(x, saleType))}")).ToList()),
                    new("quantity", "Cantidad", TaliFieldKind.Number, "1", "1", true),
                    new("price", "Precio unitario", TaliFieldKind.Number, PriceFor(firstProduct, saleType).ToString("0.##", _co), "0", true),
                    new("customization", "Personalización", TaliFieldKind.Multiline, "", "Color, medidas o detalle opcional")
                ],
                ConfigureControls = controls =>
                {
                    var productPicker = (Picker)controls["product"];
                    var priceEntry = (Entry)controls["price"];
                    productPicker.SelectedIndexChanged += (_, _) =>
                    {
                        if (productPicker.SelectedIndex >= 0 && productPicker.SelectedIndex < products.Count)
                            priceEntry.Text = PriceFor(products[productPicker.SelectedIndex], saleType).ToString("0.##", _co);
                    };
                }
            };

            var values = await ShowFormAsync(request);
            if (values is null) return null;

            var product = products.First(x => x.Id == int.Parse(values["product"], CultureInfo.InvariantCulture));
            var quantity = int.TryParse(values["quantity"], NumberStyles.Integer, _co, out var parsedQuantity) && parsedQuantity > 0
                ? parsedQuantity
                : 1;
            TaliFormDialog.TryParseDecimal(values["price"], out var price);
            price = price > 0 ? price : PriceFor(product, saleType);
            items.Add(new SaleItemDraft(product.Id, quantity, price, product.CostoProduccion, values["customization"].Trim()));

            var action = await ShowTaliActionSheetAsync("Producto agregado", "Cancelar", null, "Agregar otro producto", finishText);
            if (action == "Agregar otro producto") continue;
            return action == finishText ? items : null;
        }
    }
    private Producto? Producto(int id) => Data.Productos.FirstOrDefault(p => p.Id == id);
    private string ProductoNombre(int id) => Producto(id)?.Nombre ?? "Producto eliminado";
    private string ClienteNombre(int id) => Data.Clientes.FirstOrDefault(c => c.Id == id)?.Nombre ?? "Sin cliente";
    private static string ContactText(SolicitudPedido request)
        => string.Join(" · ", new[] { request.ClienteTelefono, request.ClienteEmail }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim() is { Length: > 0 } contact
            ? contact
            : "Sin contacto";

    private string Money(decimal value) => string.Format(_co, "{0:C0}", value);

    private string QuoteText(Presupuesto quote)
        => $"Hola {ClienteNombre(quote.ClienteId)}, te comparto tu cotización TALI ({SaleTypeLabel(quote.TipoVenta)}):\n"
         + string.Join("\n", quote.Items.Select(i => $"• {ProductoNombre(i.ProductoId)} x{i.Cantidad}: {Money(i.PrecioUnitario * i.Cantidad)}{(string.IsNullOrWhiteSpace(i.Personalizacion) ? "" : $" ({i.Personalizacion})")}"))
         + (quote.Descuento > 0 ? $"\nDescuento: {Money(quote.Descuento)}" : "")
         + (string.IsNullOrWhiteSpace(quote.Notas) ? "" : $"\nNotas: {quote.Notas}")
         + $"\nTotal: {Money(quote.Total)}\nGracias por elegir TALI";
    private static ColumnDefinitionCollection Columns(params GridLength[] widths)
    {
        var columns = new ColumnDefinitionCollection();
        foreach (var width in widths) columns.Add(new ColumnDefinition { Width = width });
        return columns;
    }

    private static RowDefinitionCollection Rows(params GridLength[] heights)
    {
        var rows = new RowDefinitionCollection();
        foreach (var height in heights) rows.Add(new RowDefinition { Height = height });
        return rows;
    }

    private sealed record TabRegistration(string Target, string Glyph, Border Container, Image Icon, Label Text);

    private sealed record SaleItemDraft(
        int ProductoId,
        int Cantidad,
        decimal PrecioUnitario,
        decimal CostoUnitario,
        string Personalizacion);
    private sealed class MetricsDto
    {
        public decimal Ingresos { get; set; }
        public decimal Egresos { get; set; }
        public decimal Saldo { get; set; }
        public decimal PorCobrar { get; set; }
        public int PedidosActivos { get; set; }
        public int PedidosCompletados { get; set; }
        public decimal TicketPromedio { get; set; }
        public decimal Conversion { get; set; }
        public decimal MargenPromedio { get; set; }
    }
    }
