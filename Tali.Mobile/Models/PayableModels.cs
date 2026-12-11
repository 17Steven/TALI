namespace Tali.Mobile.Models;

// Versioned snapshots travel with the owning record, keeping payment links unchanged.
public sealed class FinanceDetails
{
    public string Kind { get; set; } = "";
    public string Bank { get; set; } = "";
    public string Category { get; set; } = "Gastos fijos";
    public List<DirectSaleLine> Lines { get; set; } = [];
    public string Customer { get; set; } = "";
    public string PaymentMethod { get; set; } = "";
    public decimal? CreditLimit { get; set; }
    public int? CutDay { get; set; }
    public int? PayDay { get; set; }
    public decimal MonthlyRate { get; set; }
    public decimal Principal { get; set; }
    public decimal Interest { get; set; }
    public int Installment { get; set; }
    public int Installments { get; set; }
    public string PurchaseId { get; set; } = "";
    public DateTime Start { get; set; }
    public int EveryMonths { get; set; } = 1;
    public decimal? Amount { get; set; }
    public bool Enabled { get; set; } = true;
    public static FinanceDetails Read(string json) => string.IsNullOrEmpty(json) ? new() :
        System.Text.Json.JsonSerializer.Deserialize<FinanceDetails>(json) ?? new();
    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this);
}
public sealed record DirectSaleLine(string ProductId, string Name, int Quantity, decimal UnitPrice);

public sealed class Proveedor : SyncTrackedModel
{
    public string ExtraJson { get; set; } = "";

    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Notas { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public sealed class CuentaPorPagar : SyncTrackedModel
{
    public string ExtraJson { get; set; } = "";

    public int Id { get; set; }
    public int ProveedorId { get; set; }
    public string Referencia { get; set; } = "";
    public string Concepto { get; set; } = "";
    public string Categoria { get; set; } = "Insumos";
    public DateTime Fecha { get; set; } = DateTime.Today;
    public DateTime FechaVencimiento { get; set; } = DateTime.Today;
    public decimal Total { get; set; }
    public string Estado { get; set; } = "Activa";
    public string Notas { get; set; } = "";
}
