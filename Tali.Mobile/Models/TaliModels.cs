namespace Tali.Mobile.Models;

public sealed class TaliState
{
    public TaliConfig Config { get; set; } = new();
    public List<Producto> Productos { get; set; } = [];
    public List<Cliente> Clientes { get; set; } = [];
    public List<Presupuesto> Presupuestos { get; set; } = [];
    public List<Pedido> Pedidos { get; set; } = [];
    public List<MovimientoFinanciero> Movimientos { get; set; } = [];
    public List<Usuario> Usuarios { get; set; } = [];
}

public sealed class TaliConfig
{
    public string Negocio { get; set; } = "TALI";
    public string Duena { get; set; } = "Tali";
    public string Moneda { get; set; } = "COP";
    public int NegocioId { get; set; } = 1;
}

public sealed class Producto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Categoria { get; set; } = "mediana";
    public decimal CostoProduccion { get; set; }
    public decimal PrecioSugerido { get; set; }
    public string FotoUrl { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public sealed class Cliente
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Notas { get; set; } = "";
    public DateTime FechaAlta { get; set; } = DateTime.Today;
}

public sealed class Presupuesto
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string Estado { get; set; } = "Borrador";
    public decimal Total { get; set; }
    public decimal MargenEstimado { get; set; }
    public string Notas { get; set; } = "";
    public List<PresupuestoItem> Items { get; set; } = [];
}

public sealed class PresupuestoItem
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
    public string Personalizacion { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
}

public sealed class Pedido
{
    public int Id { get; set; }
    public int? PresupuestoId { get; set; }
    public int ClienteId { get; set; }
    public DateTime FechaCreacion { get; set; } = DateTime.Today;
    public DateTime FechaCompromiso { get; set; } = DateTime.Today;
    public string Estado { get; set; } = "Confirmado";
    public decimal Total { get; set; }
    public decimal Anticipo { get; set; }
    public decimal SaldoPendiente { get; set; }
    public List<PedidoItem> Items { get; set; } = [];
}

public sealed class PedidoItem
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
    public decimal PrecioUnitario { get; set; }
    public decimal CostoUnitario { get; set; }
}

public sealed class MovimientoFinanciero
{
    public int Id { get; set; }
    public string Tipo { get; set; } = "Ingreso";
    public string Categoria { get; set; } = "Venta";
    public decimal Monto { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public int? PedidoId { get; set; }
    public string Descripcion { get; set; } = "";
}

public sealed class Usuario
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "Tali";
    public string Rol { get; set; } = "Dueña";
    public string Email { get; set; } = "";
}
