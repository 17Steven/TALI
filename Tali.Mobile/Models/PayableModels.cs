namespace Tali.Mobile.Models;

public sealed class Proveedor : SyncTrackedModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Notas { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public sealed class CuentaPorPagar : SyncTrackedModel
{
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
