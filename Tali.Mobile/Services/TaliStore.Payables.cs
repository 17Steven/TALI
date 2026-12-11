using SQLite;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliStore
{
    private readonly object _payableMutationLock = new();
    public static decimal RoundMoney(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    public IEnumerable<MovimientoFinanciero> PayablePayments(CuentaPorPagar account)
        => Data.Movimientos.Where(x => x.CuentaPorPagarId == account.Id);
    public decimal PayablePaid(CuentaPorPagar account)
        => RoundMoney(PayablePayments(account).Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Tipo == "Egreso").Sum(x => x.Monto));
    public decimal PayableBalance(CuentaPorPagar account)
        => account.DeletedAtUtc.HasValue || account.Estado == "Cancelada" ? 0 : Math.Max(0, RoundMoney(account.Total - PayablePaid(account)));
    public decimal PayablesOutstanding => Data.CuentasPorPagar.Sum(PayableBalance);
    public string PayableStatus(CuentaPorPagar account)
    {
        if (account.Estado == "Cancelada") return "Cancelada";
        if (FinanceDetails.Read(account.ExtraJson).Kind == "RecurringPeriod" && account.Total == 0) return "Completar importe";
        if (PayablePaid(account) > account.Total) return "Revisar sobrepago";
        if (PayableBalance(account) == 0) return "Pagada";
        if (account.FechaVencimiento.Date < DateTime.Today) return "Vencida";
        return PayablePaid(account) > 0 ? "Parcial" : "Pendiente";
    }

    public string? SaveSupplier(Proveedor supplier, string name, string phone, string notes, bool active)
    {
        lock (_payableMutationLock)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Escribe el nombre del proveedor.";
            if (supplier.DeletedAtUtc.HasValue || (supplier.Id != 0 && !Data.Proveedores.Contains(supplier))) return "El proveedor ya no está disponible.";
            if (supplier.Id == 0) { supplier.Id = NextId(Data.Proveedores, x => x.Id); Data.Proveedores.Add(supplier); }
            supplier.Nombre = name.Trim(); supplier.Telefono = phone.Trim(); supplier.Notas = notes.Trim(); supplier.Activo = active;
            MarkChanged(supplier);
            return null;
        }
    }

    public string? DeleteSupplier(Proveedor supplier)
    {
        lock (_payableMutationLock)
        {
            if (!Data.Proveedores.Contains(supplier) || supplier.DeletedAtUtc.HasValue) return "El proveedor ya no está disponible.";
            if (Data.CuentasPorPagar.Any(x => x.ProveedorId == supplier.Id)) return "El proveedor tiene cuentas registradas. Puedes desactivarlo, pero debes conservar su historial.";
            supplier.Activo = false; MarkDeleted(supplier); return null;
        }
    }

    public string? SavePayable(CuentaPorPagar account, int supplierId, string reference, string concept, string category,
        DateTime date, DateTime dueDate, decimal total, string notes)
    {
        lock (_payableMutationLock)
        {
            if (FinanceDetails.Read(account.ExtraJson).Kind == "Installment") return "Las cuotas calculadas conservan su desglose original. Cancela una cuota errónea y registra la corrección.";
            if (account.DeletedAtUtc.HasValue || account.Estado == "Cancelada" || (account.Id != 0 && !Data.CuentasPorPagar.Contains(account))) return "La cuenta ya no está disponible para cambios.";
            var supplier = Data.Proveedores.FirstOrDefault(x => x.Id == supplierId && !x.DeletedAtUtc.HasValue);
            if (supplier is null || (!supplier.Activo && (account.Id == 0 || supplierId != account.ProveedorId))) return "Selecciona un proveedor activo.";
            if (string.IsNullOrWhiteSpace(concept) || string.IsNullOrWhiteSpace(category)) return "Escribe el concepto y la categoría.";
            total = RoundMoney(total);
            if (total <= 0 || total > 9999999999.99m) return "El total debe ser mayor que cero y estar dentro del límite permitido.";
            if (dueDate.Date < date.Date) return "El vencimiento no puede ser anterior a la fecha del documento.";
            if (total < PayablePaid(account)) return "El total no puede ser menor que los pagos activos registrados.";
            if (PayablePayments(account).Any(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Fecha.Date < date.Date))
                return "La fecha del documento no puede ser posterior a un pago activo.";
            if (account.Id != 0 && supplierId != account.ProveedorId && PayablePayments(account).Any()) return "Una cuenta con historial de pagos no puede cambiar de proveedor.";
            reference = reference.Trim();
            if (reference.Length > 0 && Data.CuentasPorPagar.Any(x => x != account && x.ProveedorId == supplierId && !x.DeletedAtUtc.HasValue &&
                x.Estado != "Cancelada" && string.Equals(x.Referencia, reference, StringComparison.OrdinalIgnoreCase))) return "Ya existe una cuenta vigente con esa referencia para el proveedor.";
            if (account.Id == 0) { account.Id = NextId(Data.CuentasPorPagar, x => x.Id); Data.CuentasPorPagar.Add(account); }
            account.ProveedorId = supplierId; account.Referencia = reference; account.Concepto = concept.Trim(); account.Categoria = category.Trim();
            account.Fecha = date.Date; account.FechaVencimiento = dueDate.Date; account.Total = total; account.Notas = notes.Trim();
            MarkChanged(account);
            return null;
        }
    }

    public string? RegisterPayablePayment(CuentaPorPagar account, decimal amount, DateTime date, string description, string paymentSyncId)
    {
        lock (_payableMutationLock)
        {
            if (!Guid.TryParse(paymentSyncId, out _)) return "La identificación del pago no es válida.";
            amount = RoundMoney(amount);
            var existing = Data.Movimientos.FirstOrDefault(x => string.Equals(x.SyncId, paymentSyncId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                return existing.CuentaPorPagarId == account.Id && existing.Monto == amount && existing.Fecha.Date == date.Date
                    ? null : "La identificación de este pago ya fue utilizada por otro movimiento.";
            if (!Data.CuentasPorPagar.Contains(account) || account.DeletedAtUtc.HasValue || account.Estado == "Cancelada") return "La cuenta ya no admite pagos.";
            if (!Data.Proveedores.Any(x => x.Id == account.ProveedorId && !x.DeletedAtUtc.HasValue)) return "No se encontró el proveedor. Sincroniza antes de registrar el pago.";
            if (amount <= 0) return "El pago debe ser mayor que cero.";
            if (amount > PayableBalance(account)) return "El pago supera el saldo pendiente. Revisa el saldo actualizado.";
            if (date.Date < account.Fecha.Date || date.Date > DateTime.Today) return "La fecha del pago debe estar entre la fecha del documento y hoy.";
            Data.Movimientos.Add(new MovimientoFinanciero
            {
                Id = NextId(Data.Movimientos, x => x.Id), SyncId = paymentSyncId, Tipo = "Egreso", Categoria = account.Categoria,
                Monto = amount, Fecha = date.Date, CuentaPorPagarId = account.Id,
                Descripcion = string.IsNullOrWhiteSpace(description) ? $"Pago cuenta por pagar #{account.Id}" : description.Trim()
            });
            return null;
        }
    }

    public string? RemovePayable(CuentaPorPagar account, bool cancel)
    {
        lock (_payableMutationLock)
        {
            if (!Data.CuentasPorPagar.Contains(account) || account.DeletedAtUtc.HasValue) return "La cuenta ya no está disponible.";
            if (!cancel && PayablePayments(account).Any()) return "La cuenta tiene historial de pagos. Puedes cancelar el saldo restante, pero no eliminar su historial.";
            if (cancel) { account.Estado = "Cancelada"; MarkChanged(account); }
            else MarkDeleted(account);
            return null;
        }
    }

    private string? VoidPayablePayment(MovimientoFinanciero payment, bool cancel)
    {
        lock (_payableMutationLock)
        {
            if (!cancel) return "Este movimiento paga una cuenta por pagar. Cancélalo solo si es un registro erróneo para conservar su historial.";
            if (payment.Estado == "Cancelado") return "El pago ya está cancelado.";
            var account = Data.CuentasPorPagar.FirstOrDefault(x => x.Id == payment.CuentaPorPagarId);
            if (account is null) return "No se encontró la cuenta vinculada. Sincroniza antes de cancelar este pago.";
            payment.Estado = "Cancelado"; MarkChanged(payment);
            return null;
        }
    }

    private async Task LoadPayablesAsync()
    {
        Data.Proveedores = (await Database.Table<ProveedorEntity>().ToListAsync()).Select(x => CopySync(x, new Proveedor
        { ExtraJson = x.ExtraJson, Id = x.Id, Nombre = x.Nombre, Telefono = x.Telefono, Notas = x.Notas, Activo = x.Activo })).ToList();
        Data.CuentasPorPagar = (await Database.Table<CuentaPorPagarEntity>().ToListAsync()).Select(x => CopySync(x, new CuentaPorPagar
        { ExtraJson = x.ExtraJson, Id = x.Id, ProveedorId = x.ProveedorId, Referencia = x.Referencia, Concepto = x.Concepto, Categoria = x.Categoria,
            Fecha = x.Fecha, FechaVencimiento = x.FechaVencimiento, Total = x.Total, Estado = x.Estado, Notas = x.Notas })).ToList();
    }

    private void SavePayables(SQLiteConnection connection)
    {
        connection.DeleteAll<CuentaPorPagarEntity>(); connection.DeleteAll<ProveedorEntity>();
        connection.InsertAll(Data.Proveedores.Select(x => CopySync(x, new ProveedorEntity
        { ExtraJson = x.ExtraJson, Id = x.Id, Nombre = x.Nombre, Telefono = x.Telefono, Notas = x.Notas, Activo = x.Activo })));
        connection.InsertAll(Data.CuentasPorPagar.Select(x => CopySync(x, new CuentaPorPagarEntity
        { ExtraJson = x.ExtraJson, Id = x.Id, ProveedorId = x.ProveedorId, Referencia = x.Referencia, Concepto = x.Concepto, Categoria = x.Categoria,
            Fecha = x.Fecha, FechaVencimiento = x.FechaVencimiento, Total = x.Total, Estado = x.Estado, Notas = x.Notas })));
    }

    [Table("proveedores")]
    private sealed class ProveedorEntity : SyncTrackedEntity
    {
    public string ExtraJson { get; set; } = "";

        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Notas { get; set; } = "";
        public bool Activo { get; set; } = true;
    }
    [Table("cuentas_por_pagar")]
    private sealed class CuentaPorPagarEntity : SyncTrackedEntity
    {
    public string ExtraJson { get; set; } = "";

        [PrimaryKey] public int Id { get; set; }
        public int ProveedorId { get; set; }
        public string Referencia { get; set; } = "";
        public string Concepto { get; set; } = "";
        public string Categoria { get; set; } = "";
        public DateTime Fecha { get; set; }
        public DateTime FechaVencimiento { get; set; }
        public decimal Total { get; set; }
        public string Estado { get; set; } = "Activa";
        public string Notas { get; set; } = "";
    }
}
