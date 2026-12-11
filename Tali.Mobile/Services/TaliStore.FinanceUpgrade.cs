using System.Security.Cryptography;
using System.Text;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliStore
{
    public string? SaveFinanceAccount(Proveedor supplier, string name, FinanceDetails details)
    {
        lock (_payableMutationLock)
        {
            if (details.Kind is not "Card" and not "Recurring" || details.CreditLimit is <= 0 ||
                details.CutDay is < 1 or > 31 || details.PayDay is < 1 or > 31 || details.MonthlyRate < 0 || details.MonthlyRate > 100 ||
                details.EveryMonths < 1 || details.EveryMonths > 12 || details.Amount is <= 0 ||
                (details.Kind == "Recurring" && (details.Start.Year < 2000 || details.Start.Year > 2100)))
                return "Revisa los importes, días (1 a 31), tasa mensual y fechas.";
            var previous = FinanceDetails.Read(supplier.ExtraJson);
            if (details.Kind == "Recurring" && supplier.Id != 0 && Data.CuentasPorPagar.Any(x => x.ProveedorId == supplier.Id) &&
                (previous.Start.Date != details.Start.Date || previous.EveryMonths != details.EveryMonths))
                return "Conserva fecha inicial y frecuencia del historial. Para otra frecuencia, pausa esta programación y crea una nueva.";
            var error = SaveSupplier(supplier, name, supplier.Telefono, supplier.Notas, true);
            if (error is not null) return error;
            supplier.ExtraJson = details.ToJson(); MarkChanged(supplier);
            if (details.Kind == "Recurring")
            {
                foreach (var future in Data.CuentasPorPagar.Where(x => x.ProveedorId == supplier.Id && !x.DeletedAtUtc.HasValue &&
                    x.Estado != "Cancelada" && x.FechaVencimiento.Date > DateTime.Today && !PayablePayments(x).Any()))
                {
                    future.Total = details.Amount ?? 0; future.Concepto = name.Trim(); future.Categoria = details.Category;
                    future.ExtraJson = new FinanceDetails { Kind = "RecurringPeriod", Amount = details.Amount }.ToJson(); MarkChanged(future);
                }
                GenerateRecurringExpenses(DateTime.Today);
            }
            return null;
        }
    }

    public decimal CardPrincipalOutstanding(Proveedor card) => Data.CuentasPorPagar.Where(x => x.ProveedorId == card.Id &&
        !x.DeletedAtUtc.HasValue && x.Estado != "Cancelada").Sum(x => {
            var info = FinanceDetails.Read(x.ExtraJson);
            return info.Kind == "Installment" ? Math.Max(0, info.Principal - Math.Max(0, PayablePaid(x) - info.Interest)) : PayableBalance(x);
        });

    public static DateTime CardFirstDue(DateTime purchase, int? cutDay, int? payDay)
    {
        DateTime OnDay(DateTime month, int day) => new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
        if (!cutDay.HasValue || !payDay.HasValue) return purchase.Date.AddMonths(1);
        var cut = OnDay(purchase, cutDay.Value);
        if (purchase.Date >= cut) cut = OnDay(purchase.AddMonths(1), cutDay.Value);
        var due = OnDay(cut, payDay.Value);
        return due > cut ? due : OnDay(cut.AddMonths(1), payDay.Value);
    }

    public static List<(decimal Principal, decimal Interest)> CalculateInstallments(decimal amount, int count, decimal monthlyRate)
    {
        if (amount <= 0 || amount > 9999999999.99m || count < 1 || count > 120 || monthlyRate < 0 || monthlyRate > 100)
            throw new ArgumentException("Revisa monto, cuotas (1 a 120) y tasa mensual (0 a 100%).");
        amount = RoundMoney(amount);
        if (amount <= 0) throw new ArgumentException("El monto debe ser al menos un centavo.");
        var rate = monthlyRate / 100m;
        var discount = 1m; var factor = 0m;
        for (var n = 0; n < count; n++) { discount /= 1 + rate; factor += discount; }
        var payment = RoundMoney(amount / factor);
        var balance = amount;
        var result = new List<(decimal, decimal)>();
        for (var n = 1; n <= count; n++)
        {
            var interest = RoundMoney(balance * rate);
            var principal = n == count ? balance : Math.Min(balance, Math.Max(0, RoundMoney(payment - interest)));
            result.Add((principal, interest)); balance = RoundMoney(balance - principal);
        }
        if (result.Any(x => x.Item1 + x.Item2 <= 0)) throw new ArgumentException("El monto es muy pequeño para tantas cuotas; reduce su cantidad.");
        return result;
    }

    public string? RegisterCardPurchase(Proveedor card, string concept, decimal amount, int count, decimal rate, DateTime date, DateTime firstDue, string operationId, bool charge = false)
    {
        lock (_payableMutationLock)
        {
            if (!Data.Proveedores.Contains(card) || card.DeletedAtUtc.HasValue || FinanceDetails.Read(card.ExtraJson).Kind != "Card") return "La tarjeta no está disponible.";
            if (!Guid.TryParse(operationId, out _) || string.IsNullOrWhiteSpace(concept) || date.Date > DateTime.Today || firstDue.Date < date.Date)
                return "Revisa el concepto y las fechas de compra y vencimiento.";
            List<(decimal Principal, decimal Interest)> schedule;
            try { schedule = CalculateInstallments(amount, charge ? 1 : count, charge ? 0 : rate); }
            catch (ArgumentException error) { return error.Message; }
            if (Data.CuentasPorPagar.Any(x => FinanceDetails.Read(x.ExtraJson).PurchaseId == operationId)) return "Esta compra ya fue registrada. Consulta sus cuotas.";
            var limit = FinanceDetails.Read(card.ExtraJson).CreditLimit;
            if (!charge && limit.HasValue && CardPrincipalOutstanding(card) + RoundMoney(amount) > limit) return "La compra supera el cupo disponible calculado.";
            for (var i = 0; i < schedule.Count; i++)
            {
                var part = schedule[i];
                var info = new FinanceDetails { Kind = "Installment", Principal = charge ? 0 : part.Principal,
                    Interest = charge ? part.Principal : part.Interest, PurchaseId = operationId, Installment = i + 1, Installments = schedule.Count, MonthlyRate = rate };
                Data.CuentasPorPagar.Add(new CuentaPorPagar { Id = NextId(Data.CuentasPorPagar, x => x.Id), ProveedorId = card.Id,
                    SyncId = FinanceIdentity(operationId, i), Referencia = $"TC-{operationId[..8]}-{i + 1}", Concepto = $"{concept.Trim()} · {i + 1}/{schedule.Count}",
                    Categoria = charge ? "Cargos tarjeta" : "Compras tarjeta", Total = part.Principal + part.Interest, Fecha = date.Date,
                    FechaVencimiento = firstDue.Date.AddMonths(i), ExtraJson = info.ToJson() });
            }
            return null;
        }
    }

    private static string FinanceIdentity(string parent, int period) => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"TALI-Finance-v1:{parent}:{period}"))[..16]).ToString();

    public int GenerateRecurringExpenses(DateTime today)
    {
        lock (_payableMutationLock)
        {
            var created = 0;
            foreach (var supplier in Data.Proveedores.Where(x => !x.DeletedAtUtc.HasValue && x.Activo))
            {
                var info = FinanceDetails.Read(supplier.ExtraJson);
                if (info.Kind != "Recurring" || !info.Enabled || info.Start.Year < 2000 || info.EveryMonths < 1 || info.EveryMonths > 12) continue;
                for (var i = 0; i < 1300; i += info.EveryMonths)
                {
                    var due = info.Start.Date.AddMonths(i);
                    if (due > today.Date.AddMonths(1)) break;
                    var identity = FinanceIdentity(supplier.SyncId, due.Year * 12 + due.Month);
                    if (Data.CuentasPorPagar.Any(x => x.SyncId == identity)) continue; // Includes deleted/cancelled periods.
                    Data.CuentasPorPagar.Add(new CuentaPorPagar { Id = NextId(Data.CuentasPorPagar, x => x.Id), SyncId = identity,
                        ProveedorId = supplier.Id, Referencia = $"REC-{due:yyyy-MM}", Concepto = supplier.Nombre, Categoria = info.Category,
                        Fecha = new DateTime(due.Year, due.Month, 1), FechaVencimiento = due, Total = info.Amount ?? 0,
                        ExtraJson = new FinanceDetails { Kind = "RecurringPeriod", Amount = info.Amount }.ToJson() });
                    created++;
                }
            }
            return created;
        }
    }

    public string? RegisterDirectSale(List<DirectSaleLine> lines, DateTime date, string customer, string method, string operationId)
    {
        lock (_payableMutationLock)
        {
            if (!Guid.TryParse(operationId, out _) || lines.Count == 0 || date.Date > DateTime.Today)
                return "Selecciona productos y una fecha que no sea futura.";
            if (lines.Any(x => x.Quantity < 1 || x.Quantity > 100000 || x.UnitPrice <= 0 || x.UnitPrice > 9999999999.99m ||
                !Data.Productos.Any(p => p.SyncId == x.ProductId && !p.DeletedAtUtc.HasValue)))
                return "Revisa el producto, la cantidad y el precio de venta.";
            var details = new FinanceDetails { Kind = "Sale", Lines = lines.Select(x => x with { UnitPrice = RoundMoney(x.UnitPrice) }).ToList(),
                Customer = customer.Trim(), PaymentMethod = method.Trim() };
            if (details.Lines.Any(x => x.UnitPrice <= 0)) return "El precio debe ser al menos un centavo.";
            var json = details.ToJson();
            var existing = Data.Movimientos.FirstOrDefault(x => x.SyncId == operationId);
            if (existing is not null) return existing.ExtraJson == json && existing.Fecha.Date == date.Date ? null : "Identificación de venta ya utilizada.";
            var total = RoundMoney(details.Lines.Sum(x => x.Quantity * x.UnitPrice));
            if (total > 9999999999.99m) return "El total excede el límite permitido.";
            Data.Movimientos.Add(new MovimientoFinanciero { Id = NextId(Data.Movimientos, x => x.Id), SyncId = operationId,
                Tipo = "Ingreso", Categoria = "Venta directa", Fecha = date.Date, Monto = total, ExtraJson = json,
                Descripcion = string.Join(" · ", details.Lines.Select(x => $"{x.Name} × {x.Quantity} @ {x.UnitPrice:N2}")) +
                    $" · {(customer.Length == 0 ? "Venta de mostrador" : customer)} · {method}" });
            return null;
        }
    }
}
