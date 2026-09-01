using System.Globalization;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Tali.Mobile.Components;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

namespace Tali.Mobile;

public sealed class MainPage : ContentPage
{
    private readonly TaliStore _store;
    private readonly CultureInfo _co = new("es-CO");
    private readonly Color _bg = Color.FromArgb("#F4FBFA");
    private readonly Color _card = Colors.White;
    private readonly Color _primary = Color.FromArgb("#0F8E93");
    private readonly Color _secondary = Color.FromArgb("#26B6B8");
    private readonly Color _soft = Color.FromArgb("#D7F2EF");
    private readonly Color _accent = Color.FromArgb("#79D4CE");
    private readonly Color _text = Color.FromArgb("#173E45");
    private readonly Color _muted = Color.FromArgb("#6E8589");
    private readonly Color _border = Color.FromArgb("#CFE7E4");
    private string _view = "Reportes";
    private bool _quickMenuOpen;
    private bool _loaded;

    public MainPage(TaliStore store)
    {
        _store = store;
        Title = "TALI";
        BackgroundColor = _bg;
        NavigationPage.SetHasNavigationBar(this, false);
        Loaded += OnLoaded;
    }

    private TaliState Data => _store.Data;

    private async void OnLoaded(object? sender, EventArgs e)
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            await _store.LoadAsync();
            Render();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("TALI", $"No fue posible abrir la base de datos local.\n\n{ex.Message}", "Cerrar");
        }
    }

    private void Render()
    {
        var content = new VerticalStackLayout
        {
            Spacing = 16,
            Padding = new Thickness(18, 18, 18, 112),
            Children = { Header(), CurrentView() }
        };

        var shell = new Grid
        {
            BackgroundColor = _bg,
            RowDefinitions = Rows(GridLength.Star, new GridLength(78)),
            Children =
            {
                new ScrollView { Content = content }.Row(0),
                BottomNavigation().Row(1)
            }
        };

        var quickMenu = QuickMenu();
        Grid.SetRowSpan(quickMenu, 2);
        shell.Add(quickMenu);
        Content = shell;
    }

    private View CurrentView() => _view switch
    {
        "Reportes" => ReportesView(),
        "Pedidos" => PedidosView(),
        "Cotizador" => PresupuestosView(),
        "Finanzas" => FinanzasView(),
        "Insumos" => ProductosView(),
        "Clientes" => ClientesView(),
        _ => ConfigView()
    };

    private View Header()
    {
        var settings = IconButton(FontAwesomeGlyphs.Gear, _primary, _soft, 42, async () => await OpenMoreAsync());
        var title = new Label
        {
            Text = _view == "Config." ? "Configuración" : _view,
            FontSize = 30,
            FontAttributes = FontAttributes.Bold,
            TextColor = _text
        };

        return new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label
                        {
                            Text = $"{Data.Config.Negocio} · {DateTime.Today.ToString("dddd, d 'de' MMMM", _co)}",
                            TextColor = _primary,
                            FontAttributes = FontAttributes.Bold,
                            FontSize = 12
                        },
                        title
                    }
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
            ("Pedidos", FontAwesomeGlyphs.Box),
            ("Cotizador", FontAwesomeGlyphs.Calculator),
            ("Finanzas", FontAwesomeGlyphs.Wallet),
            ("Insumos", FontAwesomeGlyphs.LayerGroup)
        };

        var grid = new Grid { ColumnSpacing = 0, Padding = new Thickness(4, 5, 4, 7) };
        foreach (var _ in items) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var selected = _view == item.Label;
            var color = selected ? _primary : _muted;
            var stack = new VerticalStackLayout
            {
                Spacing = 3,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    Icon(item.Icon, color, 20),
                    new Label
                    {
                        Text = item.Label,
                        TextColor = color,
                        FontSize = 11,
                        FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None,
                        HorizontalTextAlignment = TextAlignment.Center
                    }
                }
            };

            var tab = new Border
            {
                Padding = new Thickness(5, 5),
                Margin = new Thickness(2, 0),
                Stroke = selected ? _primary : Colors.Transparent,
                StrokeThickness = selected ? 2 : 0,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                BackgroundColor = selected ? Color.FromArgb("#ECF9F7") : Colors.Transparent,
                Content = stack
            };
            var target = item.Label;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                _view = target;
                _quickMenuOpen = false;
                Render();
            };
            tab.GestureRecognizers.Add(tap);

            if (item.Label == "Pedidos")
            {
                var active = Data.Pedidos.Count(p => p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado");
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

        return new Border
        {
            BackgroundColor = Colors.White,
            Stroke = _border,
            StrokeThickness = 1,
            Padding = 0,
            Content = grid
        };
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
            stack.Add(QuickAction("Nuevo cliente", FontAwesomeGlyphs.UserPlus, Color.FromArgb("#5EC9C4"), async () => await NewClientAsync()));
            stack.Add(QuickAction("Registrar gasto/ingreso", FontAwesomeGlyphs.DollarSign, Color.FromArgb("#3FB7B4"), async () => await NewMovementAsync()));
            stack.Add(QuickAction("Nueva cotización", FontAwesomeGlyphs.Calculator, Color.FromArgb("#269EA2"), async () => await NewQuoteAsync()));
            stack.Add(QuickAction("Nuevo pedido", FontAwesomeGlyphs.Receipt, _primary, async () => await NewOrderAsync()));
        }

        stack.Add(IconButton(
            _quickMenuOpen ? FontAwesomeGlyphs.Xmark : FontAwesomeGlyphs.Plus,
            Colors.White,
            _quickMenuOpen ? _text : _secondary,
            60,
            () =>
            {
                _quickMenuOpen = !_quickMenuOpen;
                Render();
                return Task.CompletedTask;
            }));

        return new Grid
        {
            Padding = 0,
            Margin = new Thickness(12, 12, 14, 92),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
            Children = { stack }
        };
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
        var health = metrics.Ingresos == 0 ? 0 : Math.Clamp((double)((metrics.Ingresos - metrics.Egresos) / metrics.Ingresos), 0, 1);
        var root = new VerticalStackLayout { Spacing = 14 };

        root.Add(Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children = { Icon(FontAwesomeGlyphs.ChartColumn, _primary, 20), H2("Termómetro de tu negocio") }
                },
                P("Cuánto dinero entra, cuánto sale y cuánto permanece disponible en tu negocio."),
                new Grid
                {
                    ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
                    ColumnSpacing = 10,
                    Children =
                    {
                        SummaryValue("Saldo actual", Money(metrics.Saldo), _primary).Column(0),
                        SummaryValue("Por cobrar", Money(metrics.PorCobrar), _secondary).Column(1)
                    }
                },
                new Label { Text = "Salud financiera", TextColor = _muted, FontSize = 12, FontAttributes = FontAttributes.Bold },
                new ProgressBar { Progress = health, ProgressColor = _secondary, BackgroundColor = _soft, HeightRequest = 8 }
            }
        }));

        root.Add(new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
            RowDefinitions = Rows(GridLength.Auto, GridLength.Auto),
            ColumnSpacing = 10,
            RowSpacing = 10,
            Children =
            {
                Kpi("Ingresos", Money(metrics.Ingresos), "Registrados").Column(0).Row(0),
                Kpi("Egresos", Money(metrics.Egresos), "Registrados").Column(1).Row(0),
                Kpi("Pedidos activos", metrics.PedidosActivos.ToString(), "En proceso").Column(0).Row(1),
                Kpi("Margen promedio", $"{metrics.MargenPromedio:0}%", "Entregados").Column(1).Row(1)
            }
        });

        var deliveries = new VerticalStackLayout { Spacing = 9 };
        deliveries.Add(H2("Próximas entregas"));
        var pending = Data.Pedidos
            .Where(p => p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado")
            .OrderBy(p => p.FechaCompromiso)
            .Take(4)
            .ToList();
        if (pending.Count == 0) deliveries.Add(P("No tienes entregas pendientes."));
        foreach (var order in pending)
        {
            var days = (order.FechaCompromiso.Date - DateTime.Today).Days;
            deliveries.Add(CardLine($"Pedido #{order.Id} · {ClienteNombre(order.ClienteId)}", $"{order.Estado} · {order.FechaCompromiso:dd/MM/yyyy} · {(days < 0 ? "Atrasado" : days + " días")}"));
        }
        root.Add(Card(deliveries));

        root.Add(Card(ProgressSection("Productos más vendidos", TopProducts().Select(x => (x.Key, (decimal)x.Value)).ToList())));
        return root;
    }

    private View ProductosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Insumos y productos", "Controla costos, precios sugeridos y el margen de cada referencia."));
        list.Add(PrimaryButton("+ Agregar producto", async () => await NewProductAsync()));
        if (Data.Productos.Count == 0) list.Add(P("Aún no hay productos. Agrega el primero para comenzar."));
        foreach (var product in Data.Productos)
        {
            var margin = product.PrecioSugerido - product.CostoProduccion;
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
                            SummaryValue("Precio sugerido", Money(product.PrecioSugerido), _primary).Column(0),
                            SummaryValue("Ganancia", Money(margin), _secondary).Column(1)
                        }
                    },
                    Actions(
                        ("Editar", async () => await EditProductAsync(product)),
                        (product.Activo ? "Desactivar" : "Activar", async () =>
                        {
                            product.Activo = !product.Activo;
                            await SaveAndRenderAsync("Producto actualizado");
                        }))
                }
            }));
        }
        return list;
    }

    private View ClientesView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Clientes", "Datos guardados únicamente en este celular."));
        list.Add(PrimaryButton("+ Agregar cliente", async () => await NewClientAsync()));
        if (Data.Clientes.Count == 0) list.Add(P("Aún no hay clientes. Agrega el primero para crear pedidos y cotizaciones."));
        foreach (var client in Data.Clientes)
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
        return list;
    }

    private View PresupuestosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Cotizador rápido", "Crea una cotización y conviértela en pedido cuando el cliente la acepte."));
        list.Add(PrimaryButton("+ Nueva cotización", async () => await NewQuoteAsync()));
        if (Data.Presupuestos.Count == 0) list.Add(P("Aún no hay cotizaciones."));
        foreach (var quote in Data.Presupuestos.OrderByDescending(x => x.Fecha))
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
                    P($"{ClienteNombre(quote.ClienteId)} · {quote.Fecha:dd/MM/yyyy}"),
                    P(string.Join("\n", quote.Items.Select(i => $"{ProductoNombre(i.ProductoId)} x{i.Cantidad} · {Money(i.PrecioUnitario * i.Cantidad)}"))),
                    SummaryValue("Total", Money(quote.Total), _primary),
                    Actions(
                        ("Aceptar → Pedido", async () => await AcceptQuoteAsync(quote)),
                        ("Ver texto", async () => await DisplayAlertAsync("Cotización TALI", QuoteText(quote), "Cerrar")),
                        ("Cambiar estado", async () => await ChangeQuoteStatusAsync(quote)))
                }
            }));
        }
        return list;
    }

    private View PedidosView()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Pedidos", "Revisa entregas, anticipos y saldos pendientes."));
        list.Add(PrimaryButton("+ Nuevo pedido", async () => await NewOrderAsync()));
        if (Data.Pedidos.Count == 0) list.Add(P("Aún no hay pedidos."));
        foreach (var order in Data.Pedidos.OrderBy(x => x.FechaCompromiso))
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
                    P($"{ClienteNombre(order.ClienteId)} · entrega {order.FechaCompromiso:dd/MM/yyyy}"),
                    P(string.Join("\n", order.Items.Select(i => $"{ProductoNombre(i.ProductoId)} x{i.Cantidad} · {Money(i.PrecioUnitario * i.Cantidad)}"))),
                    new Grid
                    {
                        ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
                        ColumnSpacing = 10,
                        Children =
                        {
                            SummaryValue("Total", Money(order.Total), _primary).Column(0),
                            SummaryValue("Saldo", Money(order.SaldoPendiente), _secondary).Column(1)
                        }
                    },
                    Actions(("Estado / pago", async () => await ChangeOrderStateAsync(order)))
                }
            }));
        }
        return list;
    }

    private View FinanzasView()
    {
        var metrics = Metrics();
        var list = new VerticalStackLayout { Spacing = 10 };
        list.Add(SectionIntro("Finanzas", "Cada ingreso y egreso se guarda en la base de datos local."));
        list.Add(new Grid
        {
            ColumnDefinitions = Columns(GridLength.Star, GridLength.Star),
            ColumnSpacing = 10,
            Children =
            {
                Kpi("Ingresos", Money(metrics.Ingresos), "Entradas").Column(0),
                Kpi("Egresos", Money(metrics.Egresos), "Salidas").Column(1)
            }
        });
        list.Add(Kpi("Saldo disponible", Money(metrics.Saldo), "Caja"));
        list.Add(PrimaryButton("+ Registrar movimiento", async () => await NewMovementAsync()));
        if (Data.Movimientos.Count == 0) list.Add(P("Aún no hay movimientos financieros."));
        foreach (var movement in Data.Movimientos.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id))
            list.Add(CardLine($"{movement.Tipo} · {movement.Categoria} · {Money(movement.Monto)}", $"{movement.Fecha:dd/MM/yyyy} · {movement.Descripcion}"));
        return list;
    }

    private View ConfigView()
    {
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
                        new HorizontalStackLayout { Spacing = 8, Children = { Icon(FontAwesomeGlyphs.Database, _primary, 20), H2("Almacenamiento local") } },
                        P(_store.StorageDescription),
                        P("No usa servidor ni genera costos mensuales. Al desinstalar la app se eliminan sus datos; crea respaldos periódicos."),
                        SoftButton("Crear y compartir respaldo", async () => await ShareBackupAsync()),
                        OutlineButton("Borrar todos los datos", async () =>
                        {
                            if (await DisplayAlertAsync("Confirmar", "Se eliminarán productos, clientes, cotizaciones, pedidos y movimientos de este celular. ¿Deseas continuar?", "Borrar", "Cancelar"))
                            {
                                await _store.ResetAllDataAsync();
                                await DisplayAlertAsync("TALI", "Todos los datos fueron eliminados.", "OK");
                                Render();
                            }
                        })
                    }
                })
            }
        };
    }

    private async Task OpenMoreAsync()
    {
        var action = await DisplayActionSheetAsync("Más opciones", "Cancelar", null, "Clientes", "Configuración", "Crear respaldo");
        if (action == "Clientes") { _view = "Clientes"; Render(); }
        if (action == "Configuración") { _view = "Config."; Render(); }
        if (action == "Crear respaldo") await ShareBackupAsync();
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
        if (_quickMenuOpen)
        {
            _quickMenuOpen = false;
            Render();
        }

        return Content is Grid host
            ? await TaliFormDialog.ShowAsync(host, request)
            : null;
    }

    private async Task NewProductAsync()
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar producto",
            Subtitle = "Costos, precio y categoría de la referencia",
            IconGlyph = FontAwesomeGlyphs.LayerGroup,
            SubmitText = "Guardar producto",
            Fields =
            [
                new("name", "Nombre del modelo", InitialValue: "", Placeholder: "Ej. Mochila Aurora", Required: true),
                new("category", "Categoría", TaliFieldKind.Choice, "mediana", "Selecciona una categoría", true,
                    [new("mini", "Mini"), new("mediana", "Mediana"), new("grande", "Grande"), new("especial", "Especial")]),
                new("cost", "Costo de producción", TaliFieldKind.Number, "0", "0", true),
                new("price", "Precio sugerido", TaliFieldKind.Number, "0", "0", true,
                    HelperText: "TALI calculará la ganancia con estos dos valores.")
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["cost"], out var cost);
        TaliFormDialog.TryParseDecimal(values["price"], out var price);
        Data.Productos.Add(new Producto
        {
            Id = _store.NextId(Data.Productos, x => x.Id),
            Nombre = values["name"].Trim(),
            Categoria = values["category"],
            CostoProduccion = cost,
            PrecioSugerido = price,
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
                new("price", "Precio sugerido", TaliFieldKind.Number, product.PrecioSugerido.ToString("0.##", _co), "0", true)
            ]
        });
        if (values is null) return;
        product.Nombre = values["name"].Trim();
        product.Categoria = values["category"];
        TaliFormDialog.TryParseDecimal(values["cost"], out var cost);
        TaliFormDialog.TryParseDecimal(values["price"], out var price);
        product.CostoProduccion = cost;
        product.PrecioSugerido = price;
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
        await SaveAndRenderAsync("Cliente actualizado");
    }

    private async Task NewQuoteAsync()
    {
        var products = Data.Productos.Where(p => p.Activo).ToList();
        if (Data.Clientes.Count == 0 || products.Count == 0)
        {
            await DisplayAlertAsync("TALI", "Primero crea al menos un cliente y un producto activo.", "OK");
            return;
        }

        var firstProduct = products[0];
        var request = new TaliFormRequest
        {
            Title = "Nueva cotización",
            Subtitle = "Calcula una propuesta clara para tu cliente",
            IconGlyph = FontAwesomeGlyphs.Calculator,
            SubmitText = "Guardar cotización",
            Fields =
            [
                new("client", "Cliente", TaliFieldKind.Choice, Data.Clientes[0].Id.ToString(), "Selecciona un cliente", true,
                    Data.Clientes.Select(x => new TaliFormOption(x.Id.ToString(), x.Nombre)).ToList()),
                new("product", "Producto", TaliFieldKind.Choice, firstProduct.Id.ToString(), "Selecciona un producto", true,
                    products.Select(x => new TaliFormOption(x.Id.ToString(), $"{x.Nombre} · {Money(x.PrecioSugerido)}")).ToList()),
                new("quantity", "Cantidad", TaliFieldKind.Number, "1", "1", true),
                new("price", "Precio unitario", TaliFieldKind.Number, firstProduct.PrecioSugerido.ToString("0.##", _co), "0", true),
                new("customization", "Personalización", TaliFieldKind.Multiline, "", "Color, medidas o detalle opcional")
            ],
            ConfigureControls = controls =>
            {
                var productPicker = (Picker)controls["product"];
                var priceEntry = (Entry)controls["price"];
                productPicker.SelectedIndexChanged += (_, _) =>
                {
                    if (productPicker.SelectedIndex >= 0 && productPicker.SelectedIndex < products.Count)
                        priceEntry.Text = products[productPicker.SelectedIndex].PrecioSugerido.ToString("0.##", _co);
                };
            }
        };
        var values = await ShowFormAsync(request);
        if (values is null) return;

        var client = Data.Clientes.First(x => x.Id == int.Parse(values["client"], CultureInfo.InvariantCulture));
        var product = products.First(x => x.Id == int.Parse(values["product"], CultureInfo.InvariantCulture));
        var quantity = int.TryParse(values["quantity"], NumberStyles.Integer, _co, out var parsedQuantity) && parsedQuantity > 0 ? parsedQuantity : 1;
        TaliFormDialog.TryParseDecimal(values["price"], out var price);
        var total = quantity * price;
        Data.Presupuestos.Add(new Presupuesto
        {
            Id = _store.NextId(Data.Presupuestos, x => x.Id),
            ClienteId = client.Id,
            Fecha = DateTime.Today,
            Estado = "Borrador",
            Total = total,
            MargenEstimado = quantity * (price - product.CostoProduccion),
            Items = [new PresupuestoItem { ProductoId = product.Id, Cantidad = quantity, PrecioUnitario = price, Personalizacion = values["customization"].Trim() }]
        });
        _view = "Cotizador";
        await SaveAndRenderAsync("Cotización creada");
    }

    private async Task ChangeQuoteStatusAsync(Presupuesto quote)
    {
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
        await SaveAndRenderAsync("Estado actualizado");
    }

    private async Task AcceptQuoteAsync(Presupuesto quote)
    {
        if (quote.Estado == "Aceptado" && Data.Pedidos.Any(p => p.PresupuestoId == quote.Id))
        {
            await DisplayAlertAsync("TALI", "Esta cotización ya fue convertida en pedido.", "OK");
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
        var order = new Pedido
        {
            Id = _store.NextId(Data.Pedidos, x => x.Id),
            PresupuestoId = quote.Id,
            ClienteId = quote.ClienteId,
            FechaCreacion = DateTime.Today,
            FechaCompromiso = delivery,
            Estado = "Confirmado",
            Total = quote.Total,
            Anticipo = deposit,
            SaldoPendiente = Math.Max(0, quote.Total - deposit),
            Items = quote.Items.Select(i => new PedidoItem
            {
                ProductoId = i.ProductoId,
                Cantidad = i.Cantidad,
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
        var products = Data.Productos.Where(p => p.Activo).ToList();
        if (Data.Clientes.Count == 0 || products.Count == 0)
        {
            await DisplayAlertAsync("TALI", "Primero crea al menos un cliente y un producto activo.", "OK");
            return;
        }

        var firstProduct = products[0];
        var request = new TaliFormRequest
        {
            Title = "Registrar nuevo pedido",
            Subtitle = "Agenda la entrega y registra el anticipo",
            IconGlyph = FontAwesomeGlyphs.Receipt,
            SubmitText = "Guardar pedido",
            Fields =
            [
                new("client", "Cliente", TaliFieldKind.Choice, Data.Clientes[0].Id.ToString(), "Selecciona un cliente", true,
                    Data.Clientes.Select(x => new TaliFormOption(x.Id.ToString(), x.Nombre)).ToList()),
                new("product", "Producto", TaliFieldKind.Choice, firstProduct.Id.ToString(), "Selecciona un producto", true,
                    products.Select(x => new TaliFormOption(x.Id.ToString(), $"{x.Nombre} · {Money(x.PrecioSugerido)}")).ToList()),
                new("quantity", "Cantidad", TaliFieldKind.Number, "1", "1", true),
                new("price", "Precio unitario", TaliFieldKind.Number, firstProduct.PrecioSugerido.ToString("0.##", _co), "0", true),
                new("deposit", "Anticipo recibido", TaliFieldKind.Number, "0", "0", true),
                new("delivery", "Fecha de entrega pactada", TaliFieldKind.Date, DateTime.Today.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true)
            ],
            ConfigureControls = controls =>
            {
                var productPicker = (Picker)controls["product"];
                var priceEntry = (Entry)controls["price"];
                productPicker.SelectedIndexChanged += (_, _) =>
                {
                    if (productPicker.SelectedIndex >= 0 && productPicker.SelectedIndex < products.Count)
                        priceEntry.Text = products[productPicker.SelectedIndex].PrecioSugerido.ToString("0.##", _co);
                };
            }
        };
        var values = await ShowFormAsync(request);
        if (values is null) return;

        var client = Data.Clientes.First(x => x.Id == int.Parse(values["client"], CultureInfo.InvariantCulture));
        var product = products.First(x => x.Id == int.Parse(values["product"], CultureInfo.InvariantCulture));
        var quantity = int.TryParse(values["quantity"], NumberStyles.Integer, _co, out var parsedQuantity) && parsedQuantity > 0 ? parsedQuantity : 1;
        TaliFormDialog.TryParseDecimal(values["price"], out var price);
        TaliFormDialog.TryParseDecimal(values["deposit"], out var deposit);
        var delivery = DateTime.Parse(values["delivery"], CultureInfo.InvariantCulture);
        var total = quantity * price;
        var order = new Pedido
        {
            Id = _store.NextId(Data.Pedidos, x => x.Id),
            ClienteId = client.Id,
            FechaCreacion = DateTime.Today,
            FechaCompromiso = delivery,
            Estado = "Confirmado",
            Total = total,
            Anticipo = deposit,
            SaldoPendiente = Math.Max(0, total - deposit),
            Items = [new PedidoItem { ProductoId = product.Id, Cantidad = quantity, PrecioUnitario = price, CostoUnitario = product.CostoProduccion }]
        };
        Data.Pedidos.Add(order);
        if (deposit > 0) _store.AddMovimiento("Ingreso", "Anticipo", deposit, order.Id, $"Anticipo pedido #{order.Id}");
        _view = "Pedidos";
        await SaveAndRenderAsync("Pedido creado");
    }

    private async Task ChangeOrderStateAsync(Pedido order)
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = $"Actualizar pedido #{order.Id}",
            Subtitle = $"Saldo pendiente {Money(order.SaldoPendiente)}",
            IconGlyph = FontAwesomeGlyphs.Box,
            SubmitText = "Guardar cambios",
            Fields =
            [
                new("state", "Estado", TaliFieldKind.Choice, order.Estado, "Selecciona un estado", true,
                    [new("Confirmado", "Confirmado"), new("EnProduccion", "En producción"), new("Terminado", "Terminado"), new("Entregado", "Entregado"), new("Cerrado", "Cerrado"), new("Cancelado", "Cancelado")]),
                new("payment", "Pago adicional", TaliFieldKind.Number, "0", "0", true,
                    HelperText: "Registra aquí cualquier abono recibido con este cambio.")
            ]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["payment"], out var payment);
        order.Estado = values["state"];
        if (payment > 0)
        {
            order.SaldoPendiente = Math.Max(0, order.SaldoPendiente - payment);
            _store.AddMovimiento("Ingreso", order.SaldoPendiente == 0 ? "Venta" : "Abono", payment, order.Id, $"Pago pedido #{order.Id}");
        }
        await SaveAndRenderAsync("Pedido actualizado");
    }

    private async Task NewMovementAsync()
    {
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar movimiento",
            Subtitle = "Ingreso o gasto guardado en tu caja local",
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
        await SaveAndRenderAsync("Configuración guardada");
    }

    private async Task SaveAndRenderAsync(string message)
    {
        _quickMenuOpen = false;
        await _store.SaveAsync();
        await DisplayAlertAsync("TALI", message, "OK");
        Render();
    }

    private MetricsDto Metrics()
    {
        var income = Data.Movimientos.Where(m => m.Tipo == "Ingreso").Sum(m => m.Monto);
        var expenses = Data.Movimientos.Where(m => m.Tipo == "Egreso").Sum(m => m.Monto);
        var completed = Data.Pedidos.Where(p => p.Estado is "Entregado" or "Cerrado").ToList();
        var sent = Data.Presupuestos.Count(p => p.Estado is "Enviado" or "Aceptado" or "Rechazado" or "Vencido");
        var accepted = Data.Presupuestos.Count(p => p.Estado == "Aceptado");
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
            PorCobrar = Data.Pedidos.Sum(p => p.SaldoPendiente),
            PedidosActivos = Data.Pedidos.Count(p => p.Estado is not "Entregado" and not "Cerrado" and not "Cancelado"),
            PedidosCompletados = completed.Count,
            TicketPromedio = completed.Count == 0 ? 0 : completed.Average(p => p.Total),
            Conversion = sent == 0 ? 0 : (decimal)accepted / sent * 100,
            MargenPromedio = (decimal)margin
        };
    }

    private Dictionary<string, int> TopProducts()
        => Data.Pedidos
            .Where(p => p.Estado is "Entregado" or "Cerrado")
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
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private Button PrimaryButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = _primary,
            TextColor = Colors.White,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(16, 12)
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private Button SoftButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = _secondary,
            TextColor = Colors.White,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private Button OutlineButton(string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = Colors.Transparent,
            BorderColor = _primary,
            BorderWidth = 1,
            TextColor = _primary,
            CornerRadius = 18,
            FontAttributes = FontAttributes.Bold
        };
        button.Clicked += async (_, _) => await action();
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
                BackgroundColor = _soft,
                TextColor = _primary,
                CornerRadius = 16,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(12, 8)
            };
            button.Clicked += async (_, _) => await action.Action();
            row.Add(button);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row };
    }

    private Producto? Producto(int id) => Data.Productos.FirstOrDefault(p => p.Id == id);
    private string ProductoNombre(int id) => Producto(id)?.Nombre ?? "Producto eliminado";
    private string ClienteNombre(int id) => Data.Clientes.FirstOrDefault(c => c.Id == id)?.Nombre ?? "Sin cliente";
    private string Money(decimal value) => string.Format(_co, "{0:C0}", value);

    private string QuoteText(Presupuesto quote)
        => $"Hola {ClienteNombre(quote.ClienteId)}, te comparto tu cotización TALI:\n"
         + string.Join("\n", quote.Items.Select(i => $"• {ProductoNombre(i.ProductoId)} x{i.Cantidad}: {Money(i.PrecioUnitario * i.Cantidad)}"))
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
