using System.Globalization;
using Microsoft.Maui.Controls;
using Tali.Mobile.Components;
using Tali.Mobile.Models;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private const string PayableVoidMessage = "Solo para corregir un registro erróneo: se conservará el historial, el egreso dejará de contar en caja y se restaurará el saldo si la cuenta sigue vigente. No representa una devolución real de dinero.";
    private bool _payableWorkflowBusy;
    private string? _selectedPayableSyncId;
    private string PayableMoney(decimal value) => $"{value.ToString("N2", _co)} {Data.Config.Moneda}";
    private string SupplierName(int id) => Data.Proveedores.FirstOrDefault(x => x.Id == id)?.Nombre ?? "Proveedor no disponible";

    private View PayablesView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        root.Add(SectionIntro("Cuentas por pagar", "Registra la obligación sin afectar caja. Los pagos reales se registran una sola vez como egresos."));
        root.Add(Kpi("Saldo por pagar", PayableMoney(_store.PayablesOutstanding), "Total del negocio"));
        root.Add(P($"Vencido (todas las cuentas): {PayableMoney(Data.CuentasPorPagar.Where(x => !x.DeletedAtUtc.HasValue && _store.PayableStatus(x) == "Vencida").Sum(_store.PayableBalance))}"));
        root.Add(Actions(("+ Nueva cuenta", async () => await PayableWorkflowAsync(() => EditPayableAsync(null))),
            ("Proveedores", async () => await RefreshContentAsync("Proveedores", resetScroll: true))));
        root.Add(PayablesList());
        root.Insert(3, Actions(("Tarjetas de crédito", async () => await RefreshContentAsync("Tarjetas", resetScroll: true)),
            ("Gastos recurrentes", async () => await RefreshContentAsync("Gastos recurrentes", resetScroll: true))));
        return root;
    }

    private View PayablesList()
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        var accounts = PagedRecords(list, "payables", Data.CuentasPorPagar.Where(x => !x.DeletedAtUtc.HasValue).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id),
            x => $"{x.Id} {SupplierName(x.ProveedorId)} {x.Referencia} {x.Concepto} {x.Notas}", status: x => _store.PayableStatus(x), category: x => SupplierName(x.ProveedorId), categoryLabel: "Proveedor", date: x => x.FechaVencimiento, dateLabel: "Vencimiento");
        foreach (var account in accounts)
        {
            var card = new VerticalStackLayout { Spacing = 7 };
            card.Add(H2($"{SupplierName(account.ProveedorId)} · {account.Referencia}"));
            card.Add(P(account.Concepto)); card.Add(StatusPill(_store.PayableStatus(account)));
            card.Add(P($"Vence {account.FechaVencimiento:dd/MM/yyyy} · Pagado {PayableMoney(_store.PayablePaid(account))}"));
            card.Add(SummaryValue("Saldo", PayableMoney(_store.PayableBalance(account)), _primary));
            card.Add(Actions(("Ver / pagar", async () =>
            {
                _selectedPayableSyncId = account.SyncId;
                await RefreshContentAsync("Cuenta por pagar", resetScroll: true);
            })));
            list.Add(Card(card));
        }
        return FinishRecordList(list, "payables");
    }

    private View PayableDetailsView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        root.Add(OutlineButton("Volver a cuentas", async () => await RefreshContentAsync("Cuentas por pagar", resetScroll: true)));
        var account = Data.CuentasPorPagar.FirstOrDefault(x => x.SyncId == _selectedPayableSyncId && !x.DeletedAtUtc.HasValue);
        if (account is null) { root.Add(P("La cuenta ya no está disponible.")); return root; }
        root.Add(H2(SupplierName(account.ProveedorId))); root.Add(P($"{account.Referencia} · {account.Concepto}"));
        root.Add(StatusPill(_store.PayableStatus(account)));
        root.Add(P($"Documento {account.Fecha:dd/MM/yyyy} · Vencimiento {account.FechaVencimiento:dd/MM/yyyy}"));
        root.Add(P($"Total {PayableMoney(account.Total)} · Pagado {PayableMoney(_store.PayablePaid(account))} · Saldo {PayableMoney(_store.PayableBalance(account))}"));
        if (!string.IsNullOrWhiteSpace(account.Notas)) root.Add(P(account.Notas));
        var finance = FinanceDetails.Read(account.ExtraJson);
        if (finance.Kind == "Installment") root.Add(P($"Cuota {finance.Installment}/{finance.Installments} · Capital {PayableMoney(finance.Principal)} · Intereses/cargos {PayableMoney(finance.Interest)}. Proyección; verifica tu extracto."));
        if (account.Estado != "Cancelada" && _store.PayableBalance(account) > 0)
            root.Add(PrimaryButton("Registrar pago", async () => await PayableWorkflowAsync(() => PayPayableAsync(account))));
        root.Add(Actions(("Editar", async () => await PayableWorkflowAsync(() => EditPayableAsync(account))),
            ("Más", async () => await PayableWorkflowAsync(() => PayableActionsAsync(account)))));
        root.Add(H2("Historial de pagos"));
        var payments = PagedRecords(root, $"payable-payments:{account.SyncId}", _store.PayablePayments(account).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id), x => $"{x.Id} {x.Descripcion}", status: x => x.DeletedAtUtc.HasValue ? "Eliminado" : x.Estado, date: x => x.Fecha, dateLabel: "Fecha del pago");
        if (!_store.PayablePayments(account).Any()) root.Add(P("Todavía no se han registrado pagos. La obligación por sí sola no modifica la caja."));
        foreach (var payment in payments)
        {
            var card = new VerticalStackLayout { Spacing = 6 };
            card.Add(H2(PayableMoney(payment.Monto))); card.Add(P($"{payment.Fecha:dd/MM/yyyy} · {payment.Descripcion}"));
            card.Add(StatusPill(payment.DeletedAtUtc.HasValue ? "Eliminado" : payment.Estado));
            card.Add(P(!payment.LastSyncedAtUtc.HasValue || payment.UpdatedAtUtc > payment.LastSyncedAtUtc.Value ? "Pendiente de envío" : "Actualizado"));
            if (!payment.DeletedAtUtc.HasValue && payment.Estado != "Cancelado")
                card.Add(Actions(("Cancelar registro erróneo", async () => await PayableWorkflowAsync(async () =>
                {
                    if (!await ShowTaliAlertAsync("Cancelar pago", PayableVoidMessage, "Cancelar pago", "Volver")) return;
                    await CompleteRemovalAsync(() => _store.RemoveMovement(payment, true), "Pago cancelado");
                }))));
            root.Add(Card(card));
        }
        return FinishRecordList(root, $"payable-payments:{account.SyncId}");
    }

    private View SuppliersView()
    {
        var root = new VerticalStackLayout { Spacing = 10 };
        root.Add(SectionIntro("Proveedores", "Conserva los datos y el historial de tus cuentas por pagar."));
        root.Add(OutlineButton("Volver a cuentas", async () => await RefreshContentAsync("Cuentas por pagar", resetScroll: true)));
        root.Add(PrimaryButton("+ Agregar proveedor", async () => await PayableWorkflowAsync(() => EditSupplierAsync(null))));
        var suppliers = PagedRecords(root, "suppliers", Data.Proveedores.Where(x => !x.DeletedAtUtc.HasValue).OrderBy(x => x.Nombre).ThenBy(x => x.Id), x => $"{x.Id} {x.Nombre} {x.Telefono} {x.Notas}", status: x => x.Activo ? "Activo" : "Inactivo");
        if (!Data.Proveedores.Any(x => !x.DeletedAtUtc.HasValue)) root.Add(P("Agrega un proveedor antes de registrar la primera cuenta."));
        foreach (var supplier in suppliers)
        {
            var card = new VerticalStackLayout { Spacing = 6 };
            card.Add(H2(supplier.Nombre)); card.Add(P(supplier.Telefono)); card.Add(StatusPill(supplier.Activo ? "Activo" : "Inactivo"));
            card.Add(P($"Por pagar {PayableMoney(Data.CuentasPorPagar.Where(x => x.ProveedorId == supplier.Id).Sum(_store.PayableBalance))}"));
            card.Add(Actions(("Editar", async () => await PayableWorkflowAsync(() => EditSupplierAsync(supplier))),
                ("Eliminar", async () => await PayableWorkflowAsync(async () =>
                {
                    if (!await ShowTaliAlertAsync("Eliminar proveedor", "Solo se permite si no tiene cuentas registradas. Su eliminación se sincronizará sin borrar otros registros.", "Eliminar", "Volver")) return;
                    await CompleteRemovalAsync(() => _store.DeleteSupplier(supplier), "Proveedor eliminado");
                }))));
            root.Add(Card(card));
        }
        return FinishRecordList(root, "suppliers");
    }

    private async Task PayableWorkflowAsync(Func<Task> action)
    {
        if (_payableWorkflowBusy || _workflowBusy) return;
        _payableWorkflowBusy = true;
        try { await action(); }
        catch (Exception error) { await ShowTaliAlertAsync("No se pudo completar", CustomerMessages.Error(error), "OK"); }
        finally { _payableWorkflowBusy = false; }
    }

    private async Task EditSupplierAsync(Proveedor? supplier)
    {
        supplier ??= new Proveedor();
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = supplier.Id == 0 ? "Nuevo proveedor" : "Editar proveedor", Subtitle = "Datos de contacto e historial", IconGlyph = FontAwesomeGlyphs.UserPlus, SubmitText = "Guardar proveedor",
            Fields = [new("name", "Nombre", InitialValue: supplier.Nombre, Required: true), new("phone", "Teléfono", InitialValue: supplier.Telefono),
                new("notes", "Notas", TaliFieldKind.Multiline, supplier.Notas), new("active", "Estado", TaliFieldKind.Choice, supplier.Activo ? "Activo" : "Inactivo", Required: true, Options: [new("Activo", "Activo"), new("Inactivo", "Inactivo")])]
        });
        if (values is null) return;
        await CompleteRemovalAsync(() => _store.SaveSupplier(supplier, values["name"], values["phone"], values["notes"], values["active"] == "Activo"), "Proveedor guardado");
    }

    private async Task EditPayableAsync(CuentaPorPagar? account)
    {
        account ??= new CuentaPorPagar();
        if (account.Estado == "Cancelada") { await ShowTaliAlertAsync("Cuenta cancelada", "Una cuenta cancelada no puede modificarse ni recibir nuevos pagos.", "OK"); return; }
        var suppliers = Data.Proveedores.Where(x => !x.DeletedAtUtc.HasValue && (x.Activo || x.Id == account.ProveedorId)).ToList();
        if (suppliers.Count == 0) { await ShowTaliAlertAsync("Falta proveedor", "Agrega un proveedor activo antes de registrar una cuenta.", "OK"); return; }
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = account.Id == 0 ? "Nueva cuenta por pagar" : "Editar cuenta", Subtitle = "Registrar la obligación no genera ningún egreso ni pago.", IconGlyph = FontAwesomeGlyphs.DollarSign, SubmitText = "Guardar obligación",
            Fields = [new("supplier", "Proveedor", TaliFieldKind.Choice, (account.Id == 0 ? suppliers[0].Id : account.ProveedorId).ToString(), Required: true,
                    Options: suppliers.Select(x => new TaliFormOption(x.Id.ToString(), x.Nombre)).ToList()),
                new("reference", "Referencia / factura", InitialValue: account.Referencia), new("concept", "Concepto", InitialValue: account.Concepto, Required: true),
                new("category", "Categoría", InitialValue: account.Categoria, Required: true), new("total", "Total de la obligación", TaliFieldKind.Number, account.Total.ToString("0.##", _co), Required: true),
                new("date", "Fecha del documento", TaliFieldKind.Date, account.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true),
                new("due", "Vencimiento", TaliFieldKind.Date, account.FechaVencimiento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true),
                new("notes", "Notas", TaliFieldKind.Multiline, account.Notas)]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["total"], out var total);
        await CompleteRemovalAsync(() => _store.SavePayable(account, int.Parse(values["supplier"], CultureInfo.InvariantCulture), values["reference"], values["concept"], values["category"],
            DateTime.Parse(values["date"], CultureInfo.InvariantCulture), DateTime.Parse(values["due"], CultureInfo.InvariantCulture), total, values["notes"]), "Cuenta por pagar guardada");
    }

    private async Task PayPayableAsync(CuentaPorPagar account)
    {
        var operationId = Guid.NewGuid().ToString("D");
        var values = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Registrar pago a proveedor", Subtitle = $"Saldo {PayableMoney(_store.PayableBalance(account))}. Registra solo dinero efectivamente pagado.", IconGlyph = FontAwesomeGlyphs.DollarSign, SubmitText = "Revisar pago",
            Fields = [new("amount", "Monto pagado", TaliFieldKind.Number, _store.PayableBalance(account).ToString("0.##", _co), Required: true),
                new("date", "Fecha del pago", TaliFieldKind.Date, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Required: true),
                new("description", "Concepto / comprobante", TaliFieldKind.Multiline, $"Pago {account.Referencia}" )]
        });
        if (values is null) return;
        TaliFormDialog.TryParseDecimal(values["amount"], out var amount);
        if (!await ShowTaliAlertAsync("Confirmar pago", $"Se registrará un egreso de {PayableMoney(Tali.Mobile.Services.TaliStore.RoundMoney(amount))} y disminuirá el saldo de esta cuenta. No vuelvas a registrar el mismo pago en movimientos.", "Registrar pago", "Volver")) return;
        await CompleteRemovalAsync(() => _store.RegisterPayablePayment(account, amount, DateTime.Parse(values["date"], CultureInfo.InvariantCulture), values["description"], operationId), "Pago registrado una sola vez");
    }

    private async Task PayableActionsAsync(CuentaPorPagar account)
    {
        var action = await ShowTaliActionSheetAsync("Gestionar cuenta", "Volver", null, "Cancelar saldo restante", "Eliminar cuenta");
        if (action is not "Cancelar saldo restante" and not "Eliminar cuenta") return;
        var cancel = action == "Cancelar saldo restante";
        if (!await ShowTaliAlertAsync(action, cancel ? "Solo si la obligación fue anulada o condonada: el saldo restante dejará de estar pendiente. Los pagos reales y sus egresos se conservarán; NO se devolverá dinero automáticamente." : "Solo puedes eliminar una cuenta sin historial de pagos. Los demás registros se conservarán.", cancel ? "Cancelar saldo" : "Eliminar", "Volver")) return;
        await CompleteRemovalAsync(() => _store.RemovePayable(account, cancel), cancel ? "Saldo restante cancelado; pagos conservados" : "Cuenta eliminada");
    }
}
