using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Tali.Mobile.Models;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private readonly Dictionary<string, RecordListState> _recordLists = new(StringComparer.Ordinal);
    private string? _selectedOrderPayments;
    private bool _listFilterFocused;
    private bool _listFilterDirty;

    private RecordListState ListState(string key)
    {
        if (!_recordLists.TryGetValue(key, out var state)) _recordLists[key] = state = new();
        return state;
    }

    private IReadOnlyList<T> PagedRecords<T>(VerticalStackLayout root, string key, IEnumerable<T> source,
        Func<T, string> text, Func<T, string>? status = null, Func<T, string>? category = null,
        Func<T, DateTime>? date = null, string categoryLabel = "Categoría", string dateLabel = "Fecha", string statusLabel = "Estado")
    {
        var state = ListState(key);
        var all = source.ToList();
        var page = state.Select(all, text, status, category, date);
        var filters = new VerticalStackLayout { Spacing = 10 };
        var pending = new Label { Text = "Cambios sin aplicar", FontSize = 12, TextColor = _primary, IsVisible = state.HasDraftChanges };
        void DraftChanged() { _listFilterDirty = true; pending.IsVisible = state.HasDraftChanges; }
        var search = new SearchBar { Placeholder = "Buscar registros", Text = state.Draft.Search, TextColor = _text, PlaceholderColor = _muted, MinimumHeightRequest = 48 };
        SemanticProperties.SetDescription(search, "Buscar por nombre, número, descripción o referencia");
        search.TextChanged += (_, _) => { state.Draft.Search = search.Text ?? ""; DraftChanged(); };
        search.Focused += (_, _) => _listFilterFocused = true;
        search.Unfocused += (_, _) => _listFilterFocused = false;
        filters.Add(new Border { Stroke = _border, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 }, BackgroundColor = _card, Content = search });

        async Task ApplyAsync()
        {
            var error = state.ApplyDraft();
            if (error is not null) { await ShowTaliAlertAsync("Revisa las fechas", error, "OK"); return; }
            state.FiltersExpanded = false;
            _listFilterFocused = false; _listFilterDirty = false;
            await RefreshContentAsync(resetScroll: true);
        }
        async Task ResetAsync()
        {
            state.Clear(); state.FiltersExpanded = false;
            _listFilterFocused = false; _listFilterDirty = false;
            await RefreshContentAsync(resetScroll: true);
        }
        search.SearchButtonPressed += async (_, _) => await CustomerActionAsync(ApplyAsync);
        var panel = new VerticalStackLayout { Spacing = 12, IsVisible = state.FiltersExpanded };
        var hasFacets = status is not null || category is not null || date is not null;
        var toggle = OutlineButton("", () => Task.CompletedTask);
        toggle.MinimumHeightRequest = 48; toggle.CornerRadius = 12;
        void SetToggleText() => toggle.Text = state.FiltersExpanded ? "Ocultar filtros ▴" : state.ActiveFilterCount > 0 ? $"Filtros ({state.ActiveFilterCount}) ▾" : "Filtros ▾";
        SetToggleText();
        SemanticProperties.SetDescription(toggle, "Mostrar u ocultar filtros. Los cambios se guardan al aplicar.");
        var searchAction = PrimaryButton("Buscar", ApplyAsync);
        searchAction.MinimumHeightRequest = 48; searchAction.CornerRadius = 12;
        searchAction.IsVisible = !state.FiltersExpanded;
        var reset = FilterTextButton("Restablecer", ResetAsync);
        reset.IsVisible = state.FiltersExpanded || state.Search.Length > 0 || state.ActiveFilterCount > 0;
        void UpdateDisclosureLayout()
        {
            panel.IsVisible = state.FiltersExpanded; searchAction.IsVisible = !state.FiltersExpanded;
            reset.IsVisible = state.FiltersExpanded || state.Search.Length > 0 || state.ActiveFilterCount > 0;
            Grid.SetColumn(toggle, state.FiltersExpanded ? 0 : 1); Grid.SetColumnSpan(toggle, state.FiltersExpanded ? 2 : 1);
            SetToggleText();
        }
        toggle.Clicked += (_, _) => { state.FiltersExpanded = !state.FiltersExpanded; UpdateDisclosureLayout(); };
        var searchActions = new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto), ColumnSpacing = 8, Children = { searchAction } };
        if (hasFacets) searchActions.Add(toggle.Column(1));
        UpdateDisclosureLayout();
        filters.Add(searchActions);

        Picker FilterPicker(string title, IEnumerable<string> options, string value, Action<string> update)
        {
            var picker = new Picker { Title = $"Seleccionar {title.ToLowerInvariant()}", TextColor = _text, MinimumHeightRequest = 48,
                ItemsSource = new List<string> { "Todos" }.Concat(options.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x)).ToList() };
            picker.SelectedItem = value.Length == 0 ? "Todos" : value;
            picker.SelectedIndexChanged += (_, _) => { update(picker.SelectedItem?.ToString() is { } selected && selected != "Todos" ? selected : ""); DraftChanged(); };
            picker.Focused += (_, _) => _listFilterFocused = true;
            picker.Unfocused += (_, _) => _listFilterFocused = false;
            panel.Add(FilterField(title, picker));
            return picker;
        }
        if (status is not null) FilterPicker(statusLabel, all.Select(status), state.Draft.Status, value => state.Draft.Status = value);
        if (category is not null) FilterPicker(categoryLabel, all.Select(category), state.Draft.Category, value => state.Draft.Category = value);
        if (date is not null)
        {
            var useDates = new CheckBox { IsChecked = state.Draft.UseDates, Color = _primary, MinimumHeightRequest = 48, MinimumWidthRequest = 48 };
            var from = new DatePicker { Date = state.Draft.From, Format = "dd/MM/yyyy", TextColor = _text, MinimumHeightRequest = 48 };
            var to = new DatePicker { Date = state.Draft.To, Format = "dd/MM/yyyy", TextColor = _text, MinimumHeightRequest = 48 };
            var dates = new VerticalStackLayout { Spacing = 10, IsVisible = useDates.IsChecked, Children = { FilterField("Desde", from), FilterField("Hasta", to) } };
            useDates.CheckedChanged += (_, e) => { state.Draft.UseDates = e.Value; dates.IsVisible = e.Value; DraftChanged(); };
            from.DateSelected += (_, _) => { state.Draft.From = from.Date; DraftChanged(); };
            to.DateSelected += (_, _) => { state.Draft.To = to.Date; DraftChanged(); };
            panel.Add(new HorizontalStackLayout { Spacing = 4, Children = { useDates, new Label { Text = $"{dateLabel}: elegir período", FontSize = 14, TextColor = _text, VerticalOptions = LayoutOptions.Center } } });
            panel.Add(dates);
        }
        panel.Add(new Label { Text = "Aplica los cambios para actualizar la lista. Al ocultar este panel se conservan sin aplicar.", FontSize = 12, TextColor = _muted });
        var apply = PrimaryButton("Aplicar filtros", ApplyAsync); apply.CornerRadius = 12; apply.MinimumHeightRequest = 48;
        panel.Add(apply);
        if (hasFacets) filters.Add(panel);
        var summary = state.AppliedSummary(statusLabel, categoryLabel, dateLabel);
        if (summary.Length > 0) filters.Add(new Label { Text = summary, FontSize = 12, TextColor = _primary, LineBreakMode = LineBreakMode.WordWrap });
        filters.Add(reset);
        filters.Add(pending);
        root.Add(filters);
        var first = state.ResultCount == 0 ? 0 : (state.Page - 1) * RecordListState.PageSize + 1;
        root.Add(new Label { Text = state.ResultCount == 0 ? "0 registros" : $"{first}–{Math.Min(state.Page * RecordListState.PageSize, state.ResultCount)} de {state.ResultCount} registros", FontSize = 12, TextColor = _muted });
        if (state.PageCount > 1) root.Add(RecordPager(state));
        if (page.Count == 0) root.Add(P("No hay registros que coincidan. Restablece los filtros o cambia la búsqueda."));
        return page;
    }

    private View FilterField(string label, View control)
    {
        SemanticProperties.SetDescription(control, label);
        return new VerticalStackLayout { Spacing = 4, Children = {
            new Label { Text = label, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = _text },
            new Border { Stroke = _border, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 }, BackgroundColor = _card, Padding = new Thickness(10, 0), Content = control }
        } };
    }

    private Button FilterTextButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, TextColor = _primary, BackgroundColor = Colors.Transparent, FontSize = 13, MinimumHeightRequest = 48, Padding = new Thickness(12, 8), CornerRadius = 10 };
        button.Clicked += async (_, _) => await CustomerActionAsync(action);
        return button;
    }

    private View RecordPager(RecordListState state)
    {
        var previous = FilterTextButton("Anterior", async () => { state.Previous(); await RefreshContentAsync(resetScroll: true); });
        var next = FilterTextButton("Siguiente", async () => { state.Next(); await RefreshContentAsync(resetScroll: true); });
        previous.IsEnabled = state.HasPrevious; next.IsEnabled = state.HasNext;
        previous.Opacity = state.HasPrevious ? 1 : 0.45; next.Opacity = state.HasNext ? 1 : 0.45;
        return new Grid { ColumnDefinitions = Columns(GridLength.Star, GridLength.Auto, GridLength.Star), ColumnSpacing = 4, Children = {
            previous, new Label { Text = $"{state.Page} / {state.PageCount}", FontSize = 13, TextColor = _muted, VerticalOptions = LayoutOptions.Center }.Column(1), next.Column(2)
        } };
    }

    private View FinishRecordList(VerticalStackLayout root, string key)
    {
        var state = ListState(key);
        if (state.PageCount > 1) root.Add(RecordPager(state));
        return root;
    }

    private async Task CustomerActionAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) { await ShowTaliAlertAsync("No se pudo completar", CustomerMessages.Error(error), "OK"); }
    }

    private View UsersView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        if (_authSession.AccessRole != "admin")
        { root.Add(SectionIntro("Usuarios", "Solo un administrador puede gestionar el acceso al negocio.")); return root; }
        root.Add(SectionIntro("Acceso al negocio", "Administrador: equipo y negocio. Operador: ventas y finanzas. Consulta: solo lectura."));
        root.Add(PrimaryButton("Crear usuario", CreateTeamUserAsync));
        root.Add(SoftButton("Actualizar equipo", RefreshTeamAsync));
        if (_teamMembers.Count == 0) root.Add(P("Pulsa Actualizar equipo para consultar las cuentas del servidor. Esta operación requiere conexión."));
        foreach (var member in PagedRecords(root, "users", _teamMembers.OrderBy(x => x.Name),
            x => x.Name + " " + x.Email, category: x => RoleName(x.Role), categoryLabel: "Rol"))
            root.Add(Card(new VerticalStackLayout { Spacing = 8, Children = { H2(member.Name), P(member.Email),
                StatusPill(RoleName(member.Role) + (member.Active ? " · Activo" : " · Desactivado")), OutlineButton("Cambiar acceso", () => EditTeamAccessAsync(member)) } }));
        return FinishRecordList(root, "users");

    }

    private View OrderPaymentsView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        root.Add(OutlineButton("Volver a pedidos", async () => await RefreshContentAsync("Pedidos", resetScroll: true)));
        var order = Data.Pedidos.FirstOrDefault(x => x.SyncId == _selectedOrderPayments);
        if (order is null) { root.Add(P("El pedido ya no está disponible.")); return root; }
        root.Add(SectionIntro($"Pagos del pedido #{order.Id}", $"{ClienteNombre(order.ClienteId)} · Revisa anticipos, abonos y registros cancelados."));
        foreach (var payment in PagedRecords(root, $"order-payments:{order.SyncId}", Data.Movimientos.Where(x => x.PedidoId == order.Id).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id),
            x => $"{x.Id} {x.Descripcion} {x.Categoria}", status: x => x.DeletedAtUtc.HasValue ? "Eliminado" : x.Estado, category: x => x.Categoria, date: x => x.Fecha, dateLabel: "Fecha del pago"))
        {
            var card = new VerticalStackLayout { Spacing = 5, Children = { H2(Money(payment.Monto)), P($"{payment.Fecha:dd/MM/yyyy} · {payment.Descripcion}"), StatusPill(payment.DeletedAtUtc.HasValue ? "Eliminado" : payment.Estado) } };
            if (!payment.DeletedAtUtc.HasValue && payment.Estado != "Cancelado") card.Add(Actions(("Más", async () => await MovementActionsAsync(payment))));
            root.Add(Card(card));
        }
        return FinishRecordList(root, $"order-payments:{order.SyncId}");
    }
}
