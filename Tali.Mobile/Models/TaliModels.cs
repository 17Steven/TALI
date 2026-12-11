using System.Text;
using System.Text.Json;

namespace Tali.Mobile.Models;

public sealed class TaliState
{
    public TaliConfig Config { get; set; } = new();
    public List<Producto> Productos { get; set; } = [];
    public List<Cliente> Clientes { get; set; } = [];
    public List<Presupuesto> Presupuestos { get; set; } = [];
    public List<Pedido> Pedidos { get; set; } = [];
    public List<SolicitudPedido> Solicitudes { get; set; } = [];
    public List<MovimientoFinanciero> Movimientos { get; set; } = [];
    public List<Usuario> Usuarios { get; set; } = [];
    public List<Proveedor> Proveedores { get; set; } = [];
    public List<CuentaPorPagar> CuentasPorPagar { get; set; } = [];
}

public abstract class SyncTrackedModel
{
    public string SyncId { get; set; } = Guid.NewGuid().ToString("D");
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAtUtc { get; set; }
    public DateTime? LastSyncedAtUtc { get; set; }
}

public sealed class TaliSyncOverview
{
    public bool CloudSyncConfigured { get; set; }
    public int LocalRecordCount { get; set; }
    public int PendingUploadCount { get; set; }
    public int PendingWebRequestCount { get; set; }
    public DateTime? LastSyncedAtUtc { get; set; }
    public string StatusText { get; set; } = "Sincronización preparada; falta URL Supabase, publishable/anon key, negocio y sesión Auth.";
}

public sealed class TaliCloudSyncResult
{
    public bool Success { get; set; }
    public int DownloadedRequests { get; set; }
    public int UploadedRequests { get; set; }
    public int DownloadedRecords { get; set; }
    public int UploadedRecords { get; set; }
    public int SkippedLocalNewerRecords { get; set; }
    public string Message { get; set; } = "";
}

public sealed record TaliCloudReviewResult(bool CanEnable, int RemoteRecords, int Conflicts, string Message,
    decimal Income = 0, decimal Expenses = 0, decimal Receivable = 0, decimal Payable = 0);

public sealed class TaliConfig : SyncTrackedModel
{
    public const string DefaultSupabaseUrl = "https://xmuzcghlzbzdvhfvsncr.supabase.co";
    public const string DefaultSupabasePublishableKey = "sb_publishable_fz1UvvUDlX_1wAEMFpJcog_w0na3FWO";
    public const string DefaultNegocioSyncId = "123966e7-dfb6-471e-9f75-308d5bdae073";
    public string Negocio { get; set; } = "TALI";
    public string Duena { get; set; } = "Tali";
    public string Moneda { get; set; } = "COP";
    public int NegocioId { get; set; } = 1;
    public string SupabaseUrl { get; set; } = DefaultSupabaseUrl;
    public string SupabaseAnonKey { get; set; } = DefaultSupabasePublishableKey;
    public string SupabaseSessionJwt { get; set; } = "";
    public string NegocioSyncId { get; set; } = DefaultNegocioSyncId;

    public static bool IsBlockedSupabaseSecret(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (value.StartsWith("sb_secret_", StringComparison.OrdinalIgnoreCase) || value.Contains("service_role", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            var parts = value.Split('.');
            if (parts.Length != 3) return false;
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            using var json = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
            return json.RootElement.TryGetProperty("role", out var role) && role.GetString() == "service_role";
        }
        catch { return false; }
    }

    public static bool LooksLikeSupabaseAuthUserJwt(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;

        var parts = value.Trim().Split('.');
        if (parts.Length < 2 || !parts[0].StartsWith("eyJ", StringComparison.Ordinal)) return false;

        try
        {
            var payload = Encoding.UTF8.GetString(Base64UrlDecode(parts[1]));
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var role = GetStringClaim(root, "role");
            var email = GetStringClaim(root, "email");
            var subject = GetStringClaim(root, "sub");

            return string.Equals(role, "authenticated", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(email)
                && !string.IsNullOrWhiteSpace(subject);
        }
        catch
        {
            return false;
        }
    }

    private static string? GetStringClaim(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + ((4 - padded.Length % 4) % 4), '=');
        return Convert.FromBase64String(padded);
    }
}

public sealed class Producto : SyncTrackedModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Categoria { get; set; } = "mediana";
    public decimal CostoProduccion { get; set; }
    public decimal PrecioSugerido { get; set; }
    public decimal PrecioMayorista { get; set; }
    public string FotoUrl { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public sealed class Cliente : SyncTrackedModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Notas { get; set; } = "";
    public DateTime FechaAlta { get; set; } = DateTime.Today;
}

public sealed class Presupuesto : SyncTrackedModel
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string Estado { get; set; } = "Borrador";
    public string TipoVenta { get; set; } = "Detal";
    public decimal Total { get; set; }
    public decimal MargenEstimado { get; set; }
        public decimal Descuento { get; set; }
    public string Notas { get; set; } = "";
    public List<PresupuestoItem> Items { get; set; } = [];
}

public sealed class PresupuestoItem : SyncTrackedModel
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
    public string Personalizacion { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
}

public sealed class Pedido : SyncTrackedModel
{
    public int Id { get; set; }
    public int? PresupuestoId { get; set; }
    public int ClienteId { get; set; }
    public DateTime FechaCreacion { get; set; } = DateTime.Today;
    public DateTime FechaCompromiso { get; set; } = DateTime.Today;
    public string Estado { get; set; } = "Confirmado";
    public string TipoVenta { get; set; } = "Detal";
    public decimal Total { get; set; }
    public decimal Anticipo { get; set; }
    public decimal SaldoPendiente { get; set; }
        public decimal Descuento { get; set; }
    public List<PedidoItem> Items { get; set; } = [];
}

public sealed class PedidoItem : SyncTrackedModel
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
    public string Personalizacion { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
    public decimal CostoUnitario { get; set; }
}

public sealed class SolicitudPedido : SyncTrackedModel
{
    public int Id { get; set; }
    public string PublicRequestToken { get; set; } = Guid.NewGuid().ToString("N");
    public string ClienteNombre { get; set; } = "";
    public string ClienteTelefono { get; set; } = "";
    public string ClienteEmail { get; set; } = "";
    public string ProductoSolicitado { get; set; } = "";
    public string Personalizacion { get; set; } = "";
    public int Cantidad { get; set; } = 1;
    public string Estado { get; set; } = "Pendiente";
    public string NotasCliente { get; set; } = "";
    public string NotasGestion { get; set; } = "";
    public int? PedidoConvertidoId { get; set; }
    public DateTime FechaSolicitud { get; set; } = DateTime.Today;
    public List<SolicitudPedidoItem> Items { get; set; } = [];
}

public sealed class SolicitudPedidoItem : SyncTrackedModel
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
    public string Personalizacion { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
}

public sealed class MovimientoFinanciero : SyncTrackedModel
{
    public string ExtraJson { get; set; } = "";

    public string Estado { get; set; } = "Activo";
    public int Id { get; set; }
    public string Tipo { get; set; } = "Ingreso";
    public string Categoria { get; set; } = "Venta";
    public decimal Monto { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public int? PedidoId { get; set; }
    public string Descripcion { get; set; } = "";
    public int? CuentaPorPagarId { get; set; }
}

public sealed class Usuario : SyncTrackedModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "Tali";
    public string Rol { get; set; } = "Dueña";
    public string Email { get; set; } = "";
}
