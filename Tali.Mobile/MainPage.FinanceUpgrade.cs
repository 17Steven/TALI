using System.Globalization;
using Tali.Mobile.Components;
using Tali.Mobile.Models;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private View FinanceAccountsView(string kind)
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        root.Add(OutlineButton("Volver a cuentas", async () => await RefreshContentAsync("Cuentas por pagar", resetScroll: true)));
        root.Add(SectionIntro(kind == "Card" ? "Tarjetas de crédito" : "Gastos recurrentes", kind == "Card" ?
            "Crea la tarjeta con su nombre. Completa las condiciones cuando las necesites. Los cálculos son una proyección de lo registrado en TALI." :
            "Programa obligaciones, no pagos. Los importes variables se completan al recibir la factura."));
        root.Add(PrimaryButton(kind == "Card" ? "+ Nueva tarjeta" : "+ Nuevo gasto recurrente", async () => await PayableWorkflowAsync(() => EditFinanceAccountAsync(null, kind))));
        foreach (var supplier in Data.Proveedores.Where(x => !x.DeletedAtUtc.HasValue && FinanceDetails.Read(x.ExtraJson).Kind == kind))
        {
            var info = FinanceDetails.Read(supplier.ExtraJson);
            var card = new VerticalStackLayout { Spacing = 8 };
            card.Add(H2(supplier.Nombre));
            card.Add(P($"Saldo pendiente: {PayableMoney(Data.CuentasPorPagar.Where(x => x.ProveedorId == supplier.Id).Sum(_store.PayableBalance))}"));
            if (kind == "Card")
            {
                var used = _store.CardPrincipalOutstanding(supplier);
                card.Add(P(info.CreditLimit.HasValue ? $"Cupo {PayableMoney(info.CreditLimit.Value)} · Disponible {PayableMoney(info.CreditLimit.Value - used)}" : "Cupo sin configurar"));
                card.Add(P($"Corte: {info.CutDay?.ToString() ?? "sin configurar"} · Pago: {info.PayDay?.ToString() ?? "sin configurar"} · Tasa mensual: {info.MonthlyRate}%"));
                card.Add(Actions(("Registrar compra", async () => await PayableWorkflowAsync(() => CardPurchaseAsync(supplier, false))),
                    ("Registrar cargo", async () => await PayableWorkflowAsync(() => CardPurchaseAsync(supplier, true)))));
            }
            else card.Add(P($"{(info.Enabled ? "Activo" : "Pausado")} · Cada {info.EveryMonths} mes(es) · {(info.Amount.HasValue ? PayableMoney(info.Amount.Value) : "Importe variable")}"));
            card.Add(OutlineButton("Editar", async () => await PayableWorkflowAsync(() => EditFinanceAccountAsync(supplier, kind))));
            root.Add(Card(card));
        }
        return root;
    }

    private async Task EditFinanceAccountAsync(Proveedor? supplier, string kind)
    {
        supplier ??= new Proveedor();
        var info = FinanceDetails.Read(supplier.ExtraJson); info.Kind = kind;
        var fields = new List<TaliFormField> { new("name", kind == "Card" ? "Nombre de tarjeta" : "Nombre del gasto", InitialValue: supplier.Nombre, Required: true) };
        if (kind == "Card") fields.AddRange([
            new("bank", "Banco (opcional)", InitialValue: info.Bank),
            new("limit", "Cupo (opcional)", TaliFieldKind.Number, info.CreditLimit?.ToString("0.##", _co) ?? ""),
            new("cut", "Día de corte (opcional)", TaliFieldKind.Number, info.CutDay?.ToString() ?? ""),
            new("pay", "Día de pago (opcional)", TaliFieldKind.Number, info.PayDay?.ToString() ?? ""),
            new("rate", "Tasa mensual % (opcional)", TaliFieldKind.Number, info.MonthlyRate.ToString("0.####", _co))]);
        else fields.AddRange([
            new("amount", "Importe (vacío = variable)", TaliFieldKind.Number, info.Amount?.ToString("0.##", _co) ?? ""),
            new("start", "Primer vencimiento", TaliFieldKind.Date, (info.Start.Year < 2000 ? DateTime.Today : info.Start).ToString("yyyy-MM-dd"), Required: true),
            new("months", "Repetir cada cuántos meses", TaliFieldKind.Number, info.EveryMonths.ToString(), Required: true),
            new("category", "Categoría", InitialValue: info.Category, Required: true),
            new("enabled", "Programación", TaliFieldKind.Choice, info.Enabled ? "yes" : "no", Options: [new("yes", "Activa"), new("no", "Pausada")])]);
        var values = await ShowFormAsync(new TaliFormRequest { IconGlyph = FontAwesomeGlyphs.DollarSign, Subtitle = "Completa los datos que necesites.", Title = kind == "Card" ? "Tarjeta de crédito" : "Gasto recurrente", SubmitText = "Guardar", Fields = fields });
        if (values is null) return;
        bool Money(string key, out decimal? amount) { amount = null; if (string.IsNullOrWhiteSpace(values[key])) return true;
            if (!TaliFormDialog.TryParseDecimal(values[key], out var n)) return false; amount = n; return true; }
        if (kind == "Card")
        {
            if (!Money("limit", out var limit) || !Money("rate", out var rate) ||
                (!string.IsNullOrWhiteSpace(values["cut"]) && !int.TryParse(values["cut"], out _)) ||
                (!string.IsNullOrWhiteSpace(values["pay"]) && !int.TryParse(values["pay"], out _)))
            { await ShowTaliAlertAsync("Revisa los datos", "Usa importes válidos y días enteros.", "OK"); return; }
            info.CreditLimit = limit; info.MonthlyRate = rate ?? 0; info.Bank = values["bank"];
            info.CutDay = int.TryParse(values["cut"], out var cut) ? cut : null;
            info.PayDay = int.TryParse(values["pay"], out var pay) ? pay : null;
        }
        else
        {
            if (!Money("amount", out var amount) || !int.TryParse(values["months"], out var months))
            { await ShowTaliAlertAsync("Revisa los datos", "Revisa el importe y la frecuencia.", "OK"); return; }
            info.Amount = amount; info.EveryMonths = months; info.Start = DateTime.Parse(values["start"], CultureInfo.InvariantCulture);
            info.Category = values["category"]; info.Enabled = values["enabled"] == "yes";
        }
        await CompleteRemovalAsync(() => _store.SaveFinanceAccount(supplier, values["name"], info), "Cuenta guardada");
    }

    private async Task CardPurchaseAsync(Proveedor card, bool charge)
    {
        var settings = FinanceDetails.Read(card.ExtraJson);
        var values = await ShowFormAsync(new TaliFormRequest { IconGlyph = FontAwesomeGlyphs.DollarSign, Subtitle = "Los cargos se registran aparte de los intereses ya calculados.", Title = charge ? "Cargo adicional de tarjeta" : "Compra con tarjeta", SubmitText = "Calcular y revisar",
            Fields = [new("concept", "Concepto / comercio", Required: true), new("amount", "Monto", TaliFieldKind.Number, "", Required: true),
                new("count", "Número de cuotas", TaliFieldKind.Number, "1", Required: true),
                new("rate", "Tasa mensual % (0 = sin intereses)", TaliFieldKind.Number, settings.MonthlyRate.ToString("0.####", _co)),
                new("date", "Fecha de compra", TaliFieldKind.Date, DateTime.Today.ToString("yyyy-MM-dd"), Required: true),
                new("due", "Primer vencimiento (editable)", TaliFieldKind.Date, Services.TaliStore.CardFirstDue(DateTime.Today, settings.CutDay, settings.PayDay).ToString("yyyy-MM-dd"), Required: true)] });
        if (values is null) return;
        if (!TaliFormDialog.TryParseDecimal(values["amount"], out var amount) || !int.TryParse(values["count"], out var count) ||
            (!string.IsNullOrWhiteSpace(values["rate"]) && !TaliFormDialog.TryParseDecimal(values["rate"], out _)))
        { await ShowTaliAlertAsync("Revisa los datos", "Revisa monto, cuotas y tasa.", "OK"); return; }
        TaliFormDialog.TryParseDecimal(values["rate"], out var rate);
        List<(decimal Principal, decimal Interest)> schedule;
        try { schedule = Services.TaliStore.CalculateInstallments(amount, charge ? 1 : count, charge ? 0 : rate); }
        catch (ArgumentException error) { await ShowTaliAlertAsync("Revisa los datos", error.Message, "OK"); return; }
        var due = DateTime.Parse(values["due"], CultureInfo.InvariantCulture);
        var preview = string.Join("\n", schedule.Select((x, i) => $"{i + 1}: {due.AddMonths(i):dd/MM/yyyy} · {PayableMoney(x.Principal + x.Interest)}"));
        if (!await ShowTaliAlertAsync("Revisar calendario", $"Proyección de cuotas fijas. Verifica las condiciones del banco.\n{preview}\nTotal: {PayableMoney(schedule.Sum(x => x.Principal + x.Interest))}\nNo genera un egreso hasta registrar el pago.", "Registrar", "Volver")) return;
        var operation = Guid.NewGuid().ToString();
        await CompleteRemovalAsync(() => _store.RegisterCardPurchase(card, values["concept"], amount, count, rate,
            DateTime.Parse(values["date"], CultureInfo.InvariantCulture), due, operation, charge), "Obligaciones de tarjeta registradas");
    }

    private async Task DirectSaleAsync()
    {
        var products = Data.Productos.Where(x => !x.DeletedAtUtc.HasValue).OrderBy(x => x.Nombre).ToList();
        if (products.Count == 0) { await ShowTaliAlertAsync("Catálogo vacío", "Agrega un producto al catálogo antes de registrar la venta.", "OK"); return; }
        var lines = new List<DirectSaleLine>();
        var operation = Guid.NewGuid().ToString();
        do
        {
            var choice = await ShowFormAsync(new TaliFormRequest { IconGlyph = FontAwesomeGlyphs.DollarSign, Subtitle = "Selecciona un producto del catálogo.", Title = "Venta de producto", SubmitText = "Seleccionar",
                Fields = [new("product", "Producto", TaliFieldKind.Choice, products[0].SyncId, Required: true,
                    Options: products.Select(x => new TaliFormOption(x.SyncId, x.Nombre)).ToList())] });
            if (choice is null) return;
            var product = products.Single(x => x.SyncId == choice["product"]);
            var item = await ShowFormAsync(new TaliFormRequest { IconGlyph = FontAwesomeGlyphs.DollarSign, Title = product.Nombre, Subtitle = "El precio se aplica solo a esta venta. No se modifica el catálogo.", SubmitText = "Agregar a venta",
                Fields = [new("quantity", "Cantidad", TaliFieldKind.Number, "1", Required: true),
                    new("price", "Precio unitario", TaliFieldKind.Number, product.PrecioSugerido.ToString("0.##", _co), Required: true)] });
            if (item is null) return;
            if (!int.TryParse(item["quantity"], out var quantity) || quantity <= 0 || !TaliFormDialog.TryParseDecimal(item["price"], out var price) || price <= 0)
            { await ShowTaliAlertAsync("Revisa la venta", "Cantidad entera y precio deben ser mayores que cero.", "OK"); return; }
            lines.Add(new(product.SyncId, product.Nombre, quantity, price));
        } while (await ShowTaliAlertAsync("Productos de la venta", string.Join("\n", lines.Select(x => $"{x.Name} × {x.Quantity}: {PayableMoney(x.Quantity * x.UnitPrice)}")), "Agregar otro", "Continuar"));
        var values = await ShowFormAsync(new TaliFormRequest { IconGlyph = FontAwesomeGlyphs.DollarSign, Title = "Confirmar venta", Subtitle = $"Ingreso total: {PayableMoney(lines.Sum(x => x.Quantity * x.UnitPrice))}. Confirma solo dinero recibido.", SubmitText = "Registrar venta e ingreso",
            Fields = [new("customer", "Cliente (opcional)", InitialValue: ""), new("method", "Medio de pago (opcional)", InitialValue: ""),
                new("date", "Fecha del cobro", TaliFieldKind.Date, DateTime.Today.ToString("yyyy-MM-dd"), Required: true)] });
        if (values is null) return;
        await CompleteRemovalAsync(() => _store.RegisterDirectSale(lines, DateTime.Parse(values["date"], CultureInfo.InvariantCulture), values["customer"], values["method"], operation), "Venta e ingreso registrados");
    }
}
