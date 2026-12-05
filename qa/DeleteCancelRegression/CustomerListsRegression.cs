using Tali.Mobile.Models;

internal static class CustomerListsRegression
{
    public static void Run(Action<bool, string> check)
    {
        var state = new RecordListState();
        var empty = state.Select(Array.Empty<int>(), x => x.ToString());
        check(empty.Count == 0 && state.Page == 1 && state.PageCount == 1 && !state.HasNext && !state.HasPrevious, "lists empty page has no navigation");
        check(state.Select([1], x => x.ToString()).SequenceEqual([1]) && state.ResultCount == 1 && state.PageCount == 1, "lists singleton page");
        state.Select(Enumerable.Range(1, 40), x => x.ToString());
        check(state.ResultCount == 40 && state.PageCount == 2, "lists exact page multiple has no extra empty page");
        state.Next();
        check(state.Select(Enumerable.Range(1, 40), x => x.ToString()).SequenceEqual(Enumerable.Range(21, 20)) && !state.HasNext && state.HasPrevious, "lists next page preserves identities");
        state.Next();
        check(state.Page == 2, "lists next stays at final page");
        state.Previous(); state.Previous();
        check(state.Page == 1, "lists previous stays at first page");
        var records = Enumerable.Range(1, 61).Select(id => new Record(id, id % 2 == 0 ? "Árbol azul" : "Flor roja", id % 3 == 0 ? "Cancelado" : "Activo", id % 2 == 0 ? "Insumos" : "Ventas", new DateTime(2026, 10, 1).AddDays(id % 7))).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).ToList();
        var page = state.Select(records, x => $"{x.Id} {x.Name}");
        check(page.SequenceEqual(records.Take(20)) && state.PageCount == 4, "lists many records use stable recent ordering and bounded page");
        state.Next(); state.Next(); state.Next();
        check(state.Select(records, x => x.Name).Single().Id == records[60].Id, "lists final partial page binds exact record");
        var retained = records.Take(60).ToList();
        check(state.Select(retained, x => x.Name).Count == 20 && state.Page == 3 && state.PageCount == 3, "lists delete final page clamps to existing page");
        state.Apply("ARBOL azul", "Activo", "Insumos");
        var expected = records.Where(x => x.Name == "Árbol azul" && x.Status == "Activo" && x.Category == "Insumos").ToList();
        page = state.Select(records, x => $"{x.Id} {x.Name}", x => x.Status, x => x.Category, x => x.Date);
        check(state.Page == 1 && state.ResultCount == expected.Count && page.SequenceEqual(expected.Take(20)), "lists accent-insensitive search plus status/category filter before slicing");
        state.Apply("61");
        check(state.Select(records, x => $"{x.Id} {x.Name}").Single().Id == 61, "lists record-number search finds records beyond initial page");
        var start = new DateTime(2026, 10, 2); var end = new DateTime(2026, 10, 4);
        state.Apply(from: start, to: end);
        expected = records.Where(x => x.Date.Date >= start && x.Date.Date <= end).ToList();
        page = state.Select(records, x => x.Name, date: x => x.Date.AddHours(23));
        check(state.ResultCount == expected.Count && page.SequenceEqual(expected.Take(20)), "lists date range includes both whole-day boundaries");
        state.Apply(from: start);
        state.Select(records, x => x.Name, date: x => x.Date);
        check(state.ResultCount == records.Count(x => x.Date >= start), "lists optional one-sided date boundary");
        state.Clear();
        state.Select(records, x => x.Name);
        check(state.Search == "" && state.Status == "" && state.Category == "" && state.From is null && state.To is null && state.Page == 1 && state.ResultCount == 61, "lists clear resets filters and page");
        state.Next(); state.Next();
        state.Apply("impossible record");
        check(state.Select(records, x => x.Name).Count == 0 && state.Page == 1 && state.PageCount == 1, "lists changing search resets page and empty filter clamps");
        var other = new RecordListState();
        other.Select(records, x => x.Name); other.Next();
        check(state.Search == "impossible record" && state.Page == 1 && other.Search == "" && other.Page == 2, "lists independent module states do not leak");
        other.Select(Array.Empty<Record>(), x => x.Name);
        check(other.Page == 1 && other.ResultCount == 0 && !other.HasNext && !other.HasPrevious, "lists refreshing to empty clears former page state");
        var draft = new RecordListState();
        draft.Select(records, x => x.Name); draft.Next();
        draft.FiltersExpanded = true; draft.Draft.Search = "árbol"; draft.Draft.Status = "Activo";
        check(draft.HasDraftChanges && draft.Search == "" && draft.Page == 2, "filter draft edits do not apply or reset current page");
        draft.FiltersExpanded = false;
        check(draft.Draft.Search == "árbol" && draft.Draft.Status == "Activo" && draft.Search == "", "filter closing retains unapplied draft without changing results");
        draft.FiltersExpanded = true;
        check(draft.ApplyDraft() is null && draft.Search == "árbol" && draft.Status == "Activo" && draft.Page == 1 && !draft.HasDraftChanges, "filter explicit apply commits draft and resets page");
        check(draft.ActiveFilterCount == 1 && draft.AppliedSummary("Estado", "Categoría", "Fecha") == "Búsqueda: árbol · Estado: Activo", "filter summary names applied search and facet independently of pending edits");
        draft.Draft.Status = "Cancelado";
        check(draft.AppliedSummary("Estado", "Categoría", "Fecha") == "Búsqueda: árbol · Estado: Activo", "filter summary never describes unapplied draft");
        draft.Draft.UseDates = true; draft.Draft.From = end; draft.Draft.To = start;
        check(draft.ApplyDraft() is not null && draft.Status == "Activo" && draft.From is null, "filter reversed draft dates leave applied filters intact");
        draft.Draft.From = null;
        check(draft.ApplyDraft() is not null && draft.Status == "Activo", "filter missing draft date cannot apply partial invalid range");
        draft.Draft.From = start; draft.Draft.To = end;
        check(draft.ApplyDraft() is null && draft.ActiveFilterCount == 2 && draft.AppliedSummary("Estado", "Categoría", "Fecha").Contains("02/10/2026 – 04/10/2026"), "filter valid dates apply inclusive named range");
        draft.Clear();
        check(!draft.HasDraftChanges && draft.Search == "" && draft.Draft.Status == "" && !draft.Draft.UseDates && draft.Page == 1, "filter reset clears applied and draft filters to defaults");
        check(state.Draft.Search == "impossible record" && other.Draft.Search == "", "filter draft state remains module isolated");
        check(NavigationViewport.RevealOffset(0, 320, 600, 300, 88) == 68, "nav reveals full right clipped target");
        check(NavigationViewport.RevealOffset(230, 320, 600, 88, 88) == 88, "nav reveals full left clipped target");
        check(NavigationViewport.RevealOffset(80, 320, 600, 100, 100) == 80, "nav preserves offset when selected item already fully visible");
        check(NavigationViewport.RevealOffset(0, 320, 600, 520, 88) == 280, "nav reveal clamps to content edge");
        check(NavigationViewport.RevealOffset(0, 0, 600, 300, 88) == 0, "nav defers reveal before valid measurement");
        check(NavigationViewport.RevealOffset(0, 320, 200, 0, 88) == 0, "nav short strip never scrolls beyond content");
        check(CustomerMessages.BusinessDialog("Entrega local para el cliente", text => text) == "Entrega local para el cliente", "copy preserves customer-authored business text");
        string[] unsafeMessages = ["Supabase response JWT=secret", "SQLite no such table", "base de datos local", "datos locales con SyncId", "ejecuta migration.sql", "PGRST102 details", "publishable key"];
        foreach (var raw in unsafeMessages) check(CustomerMessages.Diagnostic(raw) == CustomerMessages.Unexpected, "copy suppresses developer payload: " + raw.Split(' ')[0]);
        var quotation = "Hola Tablet Store, te comparto tu cotización TALI:\n• Porta tablet x2: $60.000 (Referencia https://cliente.example/referencia)\nNotas: entrega local y muestra del catálogo https://cliente.example/modelo\nTotal: $60.000";
        var displayed = CustomerMessages.BusinessDialog(quotation, text => text);
        check(displayed == quotation && displayed.Contains("Porta tablet") && displayed.Contains("https://cliente.example/modelo"), "copy dialog routing preserves complete real-world quotation content");
        var confirmation = "Se eliminará el producto Porta tablet. Sus referencias https://cliente.example/referencia y el historial de pedidos se conservarán.";
        check(CustomerMessages.BusinessDialog(confirmation, text => text) == confirmation, "copy confirmation routing preserves names links and consequences");
        check(CustomerMessages.BusinessDialog("Producto Porta tablet actualizado", text => text) == "Producto Porta tablet actualizado", "copy success dialog retains authored customer content");
        var diagnosticDisplay = CustomerMessages.BusinessDialog(CustomerMessages.Error(new InvalidOperationException("SQLite table movimientos_financieros JWT=secret https://private.example")), text => text);
        check(diagnosticDisplay == CustomerMessages.Unexpected && !diagnosticDisplay.Contains("secret"), "copy error source maps before dialog routing without exposing backend metadata");
        check(CustomerMessages.Diagnostic("unrecognized backend body private_value") == CustomerMessages.Unexpected, "copy diagnostic mapping never passes unknown backend text through");
        check(CustomerMessages.Error(new InvalidOperationException("response body secret")) == CustomerMessages.Unexpected, "copy unexpected exception never exposes raw body");
        check(CustomerMessages.Error(new HttpRequestException("https://private.host?secret=abc")).Contains("conexión") && !CustomerMessages.Error(new HttpRequestException("secret=abc")).Contains("abc"), "copy network error gives actionable safe message");
        check(CustomerMessages.Error(new InvalidOperationException("Supabase invalid login credentials")).Contains("contraseña"), "copy authentication failure keeps useful advice");
        check(CustomerMessages.Error(new InvalidOperationException("No hay una sesión Supabase para refrescar")).Contains("Inicia sesión"), "copy expired session requires sign in");
        check(CustomerMessages.SyncResult(new() { Success = true, Message = "upsert compatible datos locales" }) == "Tu información está actualizada.", "copy successful transport displays customer outcome");
        var partial = CustomerMessages.SyncResult(new() { Success = true, Message = "Sincronización parcial: movement-cancellation.sql Supabase" });
        check(partial.Contains("pendientes") && !partial.Contains("SQL", StringComparison.OrdinalIgnoreCase), "copy partial transport does not fabricate success or show migration");
        string[] codes = ["AP_PAYMENT_CONFLICT", "AP_TOTAL_BELOW_PAYMENTS", "AP_ACCOUNT_CLOSED", "AP_PAYMENT_HISTORY", "AP_SUPPLIER_HISTORY", "AP_SUPPLIER_INACTIVE", "AP_INVALID_PAYMENT_DATE"];
        foreach (var code in codes)
        {
            var message = CustomerMessages.SyncResult(new() { Success = false, Message = $"Pago pendiente Supabase: {code} raw_secret" });
            check(message != CustomerMessages.Unexpected && !message.Contains("AP_") && !message.Contains("raw_secret") && !message.Contains("Supabase"), "copy known business conflict retains safe next step: " + code);
        }

        // Structural integration evidence complements executable helper behavior, not device UI proof.
        var mobile = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Tali.Mobile"));
        var main = File.ReadAllText(Path.Combine(mobile, "MainPage.cs"));
        var ap = File.ReadAllText(Path.Combine(mobile, "MainPage.Payables.cs"));
        var lists = File.ReadAllText(Path.Combine(mobile, "MainPage.RecordLists.cs"));
        foreach (var key in new[] { "products", "clients", "quotes", "orders", "movements", "requests", "payables", "suppliers", "users" })
            check((main + ap + lists).Contains($"PagedRecords({(key is "users" or "suppliers" ? "root" : "list")}, \"{key}\""), "integration list module covered: " + key);
        check(ap.Contains("PagedRecords(root, $\"payable-payments:{account.SyncId}\"") && lists.Contains("PagedRecords(root, $\"order-payments:{order.SyncId}\""), "integration both growing payment histories have isolated paging");
        check(main.Contains("(\"Cuentas por pagar\", FontAwesomeGlyphs.Receipt)") && main.IndexOf("(\"Cuentas por pagar\"") < main.IndexOf("(\"Pedidos\"") && main.Contains("Desliza para ver más opciones") && main.Contains("SemanticProperties.SetDescription(tab, item.Label)"), "integration AP visible first bottom-nav group with accessible scroll cue");
        check(!main.Contains("EditCloudSyncAsync") && !main.Contains("P(_store.StorageDescription)") && !main.Contains("P(sync.StatusText)") && !main.Contains("error.Message") && !File.ReadAllText(Path.Combine(mobile, "LoginPage.cs")).Contains("error.Message"), "integration production presentation hides debug config and raw exception details");
        check(lists.Contains("search.SearchButtonPressed") && !lists.Contains("TextChanged += async") && lists.Contains("_listFilterDirty = true") && main.Contains("!_listFilterDirty"), "integration explicit search preserves editing against automatic refresh");
        check(lists.Contains("FilterPicker(statusLabel") && lists.Contains("FilterPicker(categoryLabel") && lists.Contains("panel.Add(FilterField(title, picker))") && lists.Contains("FilterField(\"Desde\"") && lists.Contains("FilterField(\"Hasta\"") && main.Contains("statusLabel: \"Tipo y estado\""), "integration persistent unambiguous native filter labels cover facets and dates");
        check(lists.Contains("state.FiltersExpanded") && lists.Contains("state.ApplyDraft()") && lists.Contains("Aplicar filtros") && lists.Contains("Restablecer") && !lists.Contains("Buscar / aplicar"), "integration progressive filter disclosure and clear action hierarchy");
        check(lists.Contains("if (state.PageCount > 1)") && !lists.Contains("root.Add(Card(filters") && lists.Contains("RecordPager(state)"), "integration lightweight pager absent on single pages");
        check(!main.Contains("new GridLength(78)") && !main.Contains("HeightRequest = 61") && !main.Contains("StrokeThickness = selected ?") && !main.Contains("FontAttributes = selected ?") && main.Contains("LineBreakMode = LineBreakMode.NoWrap") && main.Contains("ColumnDefinition(GridLength.Auto)"), "integration bottom nav selection keeps adaptive constant geometry");
        check(main.Contains("tab.IsLoaded") && main.Contains("tab.SizeChanged") && main.Contains("_bottomNavScroll.Loaded") && main.Contains("NavigationViewport.RevealOffset") && main.Contains("ScrollToAsync(offset, 0, false)"), "integration selected nav reveals after layout without resetting strip");
        var hostDeclaration = main[main.IndexOf("_quickMenuHost = new Grid", StringComparison.Ordinal)..];
        hostDeclaration = hostDeclaration[..hostDeclaration.IndexOf("};", StringComparison.Ordinal)];
        check(hostDeclaration.Contains("IsVisible = false") && hostDeclaration.Contains("InputTransparent = true"), "integration temporary global plus host is hidden and non-intercepting");
        check(!System.Text.RegularExpressions.Regex.IsMatch(main, @"_quickMenuHost\.(IsVisible|InputTransparent)\s*=") && main.Contains("_quickMenuHost.Clear();") && main.Contains("private async Task SetQuickMenuAsync"), "integration refresh and menu lifecycle cannot re-enable hidden host");
        foreach (var action in new[] { "+ Agregar cliente", "+ Registrar movimiento", "+ Nueva cotización", "+ Nuevo pedido" })
            check(main.Contains($"PrimaryButton(\"{action}\""), "integration temporary plus hide retains module creation: " + action);
        foreach (var destination in new[] { "Reportes", "Cuentas por pagar", "Pedidos", "Cotizador", "Finanzas", "Insumos" })
            check(main.Contains($"(\"{destination}\", FontAwesomeGlyphs."), "integration temporary plus hide retains bottom destination: " + destination);
        check(main.Contains("Total del negocio") && main.Contains("var metrics = Metrics();") && !main.Contains("metrics = PagedRecords"), "integration totals remain full-business values independently of page");
        var login = File.ReadAllText(Path.Combine(mobile, "LoginPage.cs"));
        check(main.Contains("CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ShowAsync") && main.Contains("CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ConfirmAsync") && login.Contains("CustomerMessages.BusinessDialog(message, content => TaliAlertDialog.ShowAsync") && !main.Contains("CustomerMessages.Diagnostic(message)") && !login.Contains("CustomerMessages.Diagnostic(message)"), "integration business dialogs never infer diagnostics from content");
    }

    private sealed record Record(int Id, string Name, string Status, string Category, DateTime Date);
}
