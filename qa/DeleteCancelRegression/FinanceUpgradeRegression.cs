using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class FinanceUpgradeRegression
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var store = new TaliStore(); await store.LoadAsync();
        var product = new Producto { Id = store.NextId(store.Data.Productos, x => x.Id), Nombre = "Bolso prueba", PrecioSugerido = 100 };
        store.Data.Productos.Add(product);
        var id = Guid.NewGuid().ToString();
        var lines = new List<DirectSaleLine> { new(product.SyncId, product.Nombre, 2, 90) };
        check(store.RegisterDirectSale(lines, DateTime.Today, "", "Efectivo", id) is null, "Venta directa admite precio negociado");
        var movement = store.Data.Movimientos.Single(x => x.SyncId == id);
        check(movement.Monto == 180 && movement.Tipo == "Ingreso" && movement.PedidoId is null && product.PrecioSugerido == 100, "Venta registra ingreso sin pedido ni cambios al catálogo");
        check(store.RegisterDirectSale(lines, DateTime.Today, "", "Efectivo", id) is null && store.Data.Movimientos.Count(x => x.SyncId == id) == 1, "Reintento de venta no duplica ingreso");
        check(store.RegisterDirectSale([new(product.SyncId, product.Nombre, 0, 90)], DateTime.Today, "", "", Guid.NewGuid().ToString()) is not null, "Venta rechaza cantidad inválida");
        await store.SaveAsync();
        var reload = new TaliStore(); await reload.LoadAsync();
        check(FinanceDetails.Read(reload.Data.Movimientos.Single(x => x.SyncId == id).ExtraJson).Lines.Single().Quantity == 2, "SQLite conserva detalle de venta");
        check(store.RemoveMovement(movement, true) is null && movement.Estado == "Cancelado", "Anulación de venta conserva historial");
        var card = new Proveedor();
        check(store.SaveFinanceAccount(card, "Visa prueba", new FinanceDetails { Kind = "Card" }) is null, "Tarjeta se crea solo con nombre");
        var plan = TaliStore.CalculateInstallments(300, 3, 0);
        check(plan.Count == 3 && plan.All(x => x.Principal == 100 && x.Interest == 0), "Cuotas sin intereses distribuyen capital");
        var interestPlan = TaliStore.CalculateInstallments(1000, 12, 2);
        check(interestPlan.Sum(x => x.Principal) == 1000 && interestPlan[0].Interest == 20 && interestPlan.Last().Interest < 20, "Amortización conserva capital e interés sobre saldo");
        check(interestPlan[0].Principal + interestPlan[0].Interest == 94.56m, "Cuota fija de 1000 al 2% mensual durante 12 meses es 94.56");
        check(TaliStore.CalculateInstallments(100, 3, 0).Sum(x => x.Principal) == 100, "Última cuota ajusta centavos");
        check(TaliStore.CardFirstDue(new DateTime(2026, 1, 20), 20, 5) == new DateTime(2026, 3, 5), "Compra en corte entra en ciclo siguiente");
        var purchase = Guid.NewGuid().ToString();
        check(store.RegisterCardPurchase(card, "Materiales", 300, 3, 0, DateTime.Today, DateTime.Today, purchase) is null, "Compra genera cuotas sin egreso");
        var cuota = store.Data.CuentasPorPagar.First(x => x.ProveedorId == card.Id);
        check(store.CardPrincipalOutstanding(card) == 300 && store.RegisterPayablePayment(cuota, 40, DateTime.Today, "Abono", Guid.NewGuid().ToString()) is null && store.CardPrincipalOutstanding(card) == 260, "Pago libera capital y cupo");
        check(store.RegisterCardPurchase(card, "Materiales", 300, 3, 0, DateTime.Today, DateTime.Today, purchase) is not null && store.Data.CuentasPorPagar.Count(x => x.ProveedorId == card.Id) == 3, "Reintento no duplica cuotas");
        check(store.SavePayable(cuota, card.Id, "", "Cambio", "", DateTime.Today, DateTime.Today, 50, "") is not null, "Cuotas conservan desglose financiero");
        var recurring = new Proveedor();
        var recurringInfo = new FinanceDetails { Kind = "Recurring", Start = DateTime.Today, Amount = 800, EveryMonths = 1 };
        check(store.SaveFinanceAccount(recurring, "Arriendo", recurringInfo) is null && store.Data.CuentasPorPagar.Count(x => x.ProveedorId == recurring.Id) == 2, "Recurrencia genera mes actual y próximo sin pagos");
        check(store.GenerateRecurringExpenses(DateTime.Today) == 0, "Recurrencia repetida no duplica períodos");
        var current = store.Data.CuentasPorPagar.First(x => x.ProveedorId == recurring.Id);
        store.RemovePayable(current, false);
        check(store.GenerateRecurringExpenses(DateTime.Today) == 0, "Período eliminado no reaparece");
        recurringInfo.Enabled = false; store.SaveFinanceAccount(recurring, "Arriendo", recurringInfo);
        check(store.GenerateRecurringExpenses(DateTime.Today.AddMonths(3)) == 0, "Recurrencia pausada no genera obligaciones");
        var variable = new Proveedor(); store.SaveFinanceAccount(variable, "Servicios", new FinanceDetails { Kind = "Recurring", Start = DateTime.Today });
        var variableAccount = store.Data.CuentasPorPagar.First(x => x.ProveedorId == variable.Id);
        check(store.PayableStatus(variableAccount) == "Completar importe" && store.RegisterPayablePayment(variableAccount, 1, DateTime.Today, "", Guid.NewGuid().ToString()) is not null, "Importe variable pendiente no admite pagos");
        await store.SaveAsync();
        var finalReload = new TaliStore(); await finalReload.LoadAsync();
        check(FinanceDetails.Read(finalReload.Data.Proveedores.Single(x => x.SyncId == card.SyncId).ExtraJson).Kind == "Card" &&
            FinanceDetails.Read(finalReload.Data.CuentasPorPagar.Single(x => x.SyncId == cuota.SyncId).ExtraJson).Principal == 100, "SQLite conserva tarjetas y desglose de cuotas");
        using var backup = new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(store.Data));
        var restored = await store.ReadBackupAsync(backup);
        check(restored.Proveedores.Single(x => x.SyncId == recurring.SyncId).ExtraJson == recurring.ExtraJson, "Respaldo incluye programación recurrente");
    }
}
