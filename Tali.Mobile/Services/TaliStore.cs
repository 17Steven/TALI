using System.Text.Json;
using SQLite;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed class TaliStore
{
    private const string DatabaseFileName = "tali.db3";
    private const string LegacyJsonFileName = "tali-data.json";
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private SQLiteAsyncConnection? _database;
    private bool _initialized;

    private string DatabasePath => Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName);
    private string LegacyJsonPath => Path.Combine(FileSystem.AppDataDirectory, LegacyJsonFileName);

    public TaliState Data { get; private set; } = new();
    public string StorageDescription => "Base de datos SQLite privada en este dispositivo";

    public async Task LoadAsync()
    {
        await InitializeAsync();
        var db = Database;

        if (await db.Table<ConfigEntity>().CountAsync() == 0)
        {
            var migrated = await TryLoadLegacyJsonAsync();
            Data = migrated ?? CreateInitialState();
            EnsureMinimumData();
            if (IsUntouchedLegacyDemoData(Data))
            {
                var preservedConfig = Data.Config;
                Data = CreateInitialState();
                Data.Config = preservedConfig;
            }
            await SaveAsync();

            if (migrated is not null && File.Exists(LegacyJsonPath))
            {
                var migratedPath = Path.Combine(FileSystem.AppDataDirectory, "tali-data-migrated.json");
                File.Move(LegacyJsonPath, migratedPath, true);
            }

            return;
        }

        var config = (await db.Table<ConfigEntity>().ToListAsync()).First();
        var productos = await db.Table<ProductoEntity>().ToListAsync();
        var clientes = await db.Table<ClienteEntity>().ToListAsync();
        var presupuestos = await db.Table<PresupuestoEntity>().ToListAsync();
        var presupuestoItems = await db.Table<PresupuestoItemEntity>().ToListAsync();
        var pedidos = await db.Table<PedidoEntity>().ToListAsync();
        var pedidoItems = await db.Table<PedidoItemEntity>().ToListAsync();
        var movimientos = await db.Table<MovimientoEntity>().ToListAsync();
        var usuarios = await db.Table<UsuarioEntity>().ToListAsync();

        Data = new TaliState
        {
            Config = new TaliConfig
            {
                Negocio = config.Negocio,
                Duena = config.Duena,
                Moneda = config.Moneda,
                NegocioId = config.NegocioId
            },
            Productos = productos.Select(x => new Producto
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Categoria = x.Categoria,
                CostoProduccion = x.CostoProduccion,
                PrecioSugerido = x.PrecioSugerido,
                FotoUrl = x.FotoUrl,
                Activo = x.Activo
            }).ToList(),
            Clientes = clientes.Select(x => new Cliente
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Telefono = x.Telefono,
                Notas = x.Notas,
                FechaAlta = x.FechaAlta
            }).ToList(),
            Presupuestos = presupuestos.Select(x => new Presupuesto
            {
                Id = x.Id,
                ClienteId = x.ClienteId,
                Fecha = x.Fecha,
                Estado = x.Estado,
                Total = x.Total,
                MargenEstimado = x.MargenEstimado,
                Notas = x.Notas,
                Items = presupuestoItems.Where(i => i.PresupuestoId == x.Id).Select(i => new PresupuestoItem
                {
                    ProductoId = i.ProductoId,
                    Cantidad = i.Cantidad,
                    Personalizacion = i.Personalizacion,
                    PrecioUnitario = i.PrecioUnitario
                }).ToList()
            }).ToList(),
            Pedidos = pedidos.Select(x => new Pedido
            {
                Id = x.Id,
                PresupuestoId = x.PresupuestoId,
                ClienteId = x.ClienteId,
                FechaCreacion = x.FechaCreacion,
                FechaCompromiso = x.FechaCompromiso,
                Estado = x.Estado,
                Total = x.Total,
                Anticipo = x.Anticipo,
                SaldoPendiente = x.SaldoPendiente,
                Items = pedidoItems.Where(i => i.PedidoId == x.Id).Select(i => new PedidoItem
                {
                    ProductoId = i.ProductoId,
                    Cantidad = i.Cantidad,
                    PrecioUnitario = i.PrecioUnitario,
                    CostoUnitario = i.CostoUnitario
                }).ToList()
            }).ToList(),
            Movimientos = movimientos.Select(x => new MovimientoFinanciero
            {
                Id = x.Id,
                Tipo = x.Tipo,
                Categoria = x.Categoria,
                Monto = x.Monto,
                Fecha = x.Fecha,
                PedidoId = x.PedidoId,
                Descripcion = x.Descripcion
            }).ToList(),
            Usuarios = usuarios.Select(x => new Usuario
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Rol = x.Rol,
                Email = x.Email
            }).ToList()
        };

        EnsureMinimumData();
        if (IsUntouchedLegacyDemoData(Data))
        {
            var preservedConfig = Data.Config;
            Data = CreateInitialState();
            Data.Config = preservedConfig;
            await SaveAsync();
        }
    }

    public async Task SaveAsync()
    {
        await InitializeAsync();
        EnsureMinimumData();

        var presupuestoItems = Data.Presupuestos.SelectMany(p => p.Items.Select(i => new PresupuestoItemEntity
        {
            PresupuestoId = p.Id,
            ProductoId = i.ProductoId,
            Cantidad = i.Cantidad,
            Personalizacion = i.Personalizacion,
            PrecioUnitario = i.PrecioUnitario
        })).ToList();

        var pedidoItems = Data.Pedidos.SelectMany(p => p.Items.Select(i => new PedidoItemEntity
        {
            PedidoId = p.Id,
            ProductoId = i.ProductoId,
            Cantidad = i.Cantidad,
            PrecioUnitario = i.PrecioUnitario,
            CostoUnitario = i.CostoUnitario
        })).ToList();

        await Database.RunInTransactionAsync(connection =>
        {
            connection.DeleteAll<PresupuestoItemEntity>();
            connection.DeleteAll<PedidoItemEntity>();
            connection.DeleteAll<MovimientoEntity>();
            connection.DeleteAll<PresupuestoEntity>();
            connection.DeleteAll<PedidoEntity>();
            connection.DeleteAll<ProductoEntity>();
            connection.DeleteAll<ClienteEntity>();
            connection.DeleteAll<UsuarioEntity>();
            connection.DeleteAll<ConfigEntity>();

            connection.Insert(new ConfigEntity
            {
                Id = 1,
                Negocio = Data.Config.Negocio,
                Duena = Data.Config.Duena,
                Moneda = Data.Config.Moneda,
                NegocioId = Data.Config.NegocioId
            });
            connection.InsertAll(Data.Productos.Select(x => new ProductoEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Categoria = x.Categoria,
                CostoProduccion = x.CostoProduccion,
                PrecioSugerido = x.PrecioSugerido,
                FotoUrl = x.FotoUrl,
                Activo = x.Activo
            }));
            connection.InsertAll(Data.Clientes.Select(x => new ClienteEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Telefono = x.Telefono,
                Notas = x.Notas,
                FechaAlta = x.FechaAlta
            }));
            connection.InsertAll(Data.Presupuestos.Select(x => new PresupuestoEntity
            {
                Id = x.Id,
                ClienteId = x.ClienteId,
                Fecha = x.Fecha,
                Estado = x.Estado,
                Total = x.Total,
                MargenEstimado = x.MargenEstimado,
                Notas = x.Notas
            }));
            connection.InsertAll(presupuestoItems);
            connection.InsertAll(Data.Pedidos.Select(x => new PedidoEntity
            {
                Id = x.Id,
                PresupuestoId = x.PresupuestoId,
                ClienteId = x.ClienteId,
                FechaCreacion = x.FechaCreacion,
                FechaCompromiso = x.FechaCompromiso,
                Estado = x.Estado,
                Total = x.Total,
                Anticipo = x.Anticipo,
                SaldoPendiente = x.SaldoPendiente
            }));
            connection.InsertAll(pedidoItems);
            connection.InsertAll(Data.Movimientos.Select(x => new MovimientoEntity
            {
                Id = x.Id,
                Tipo = x.Tipo,
                Categoria = x.Categoria,
                Monto = x.Monto,
                Fecha = x.Fecha,
                PedidoId = x.PedidoId,
                Descripcion = x.Descripcion
            }));
            connection.InsertAll(Data.Usuarios.Select(x => new UsuarioEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Rol = x.Rol,
                Email = x.Email
            }));
        });
    }

    public async Task<string> CreateBackupAsync()
    {
        await SaveAsync();
        var fileName = $"tali-respaldo-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        var path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(Data, _jsonOptions));
        return path;
    }

    public async Task ResetAllDataAsync()
    {
        Data = CreateInitialState();
        await SaveAsync();
    }

    public int NextId<T>(IEnumerable<T> items, Func<T, int> selector)
        => items.Any() ? items.Max(selector) + 1 : 1;

    public void AddMovimiento(string tipo, string categoria, decimal monto, int? pedidoId, string descripcion, DateTime? fecha = null)
    {
        Data.Movimientos.Add(new MovimientoFinanciero
        {
            Id = NextId(Data.Movimientos, x => x.Id),
            Tipo = tipo,
            Categoria = categoria,
            Monto = monto,
            Fecha = fecha ?? DateTime.Today,
            PedidoId = pedidoId,
            Descripcion = descripcion
        });
    }

    private SQLiteAsyncConnection Database
        => _database ?? throw new InvalidOperationException("La base de datos aún no está inicializada.");

    private async Task InitializeAsync()
    {
        if (_initialized) return;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return;

            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            _database = new SQLiteAsyncConnection(
                DatabasePath,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

            await _database.CreateTableAsync<ConfigEntity>();
            await _database.CreateTableAsync<ProductoEntity>();
            await _database.CreateTableAsync<ClienteEntity>();
            await _database.CreateTableAsync<PresupuestoEntity>();
            await _database.CreateTableAsync<PresupuestoItemEntity>();
            await _database.CreateTableAsync<PedidoEntity>();
            await _database.CreateTableAsync<PedidoItemEntity>();
            await _database.CreateTableAsync<MovimientoEntity>();
            await _database.CreateTableAsync<UsuarioEntity>();
            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    private async Task<TaliState?> TryLoadLegacyJsonAsync()
    {
        if (!File.Exists(LegacyJsonPath)) return null;

        try
        {
            await using var stream = File.OpenRead(LegacyJsonPath);
            return await JsonSerializer.DeserializeAsync<TaliState>(stream, _jsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void EnsureMinimumData()
    {
        Data.Config ??= new TaliConfig();
        Data.Productos ??= [];
        Data.Clientes ??= [];
        Data.Presupuestos ??= [];
        Data.Pedidos ??= [];
        Data.Movimientos ??= [];
        Data.Usuarios ??= [];
    }

    private static bool IsUntouchedLegacyDemoData(TaliState data)
    {
        return data.Productos.Count == 3
            && data.Productos.Any(x => x.Id == 1 && x.Nombre == "Mochila Aurora" && x.CostoProduccion == 85000 && x.PrecioSugerido == 165000)
            && data.Productos.Any(x => x.Id == 2 && x.Nombre == "Mini Sol" && x.CostoProduccion == 52000 && x.PrecioSugerido == 105000)
            && data.Productos.Any(x => x.Id == 3 && x.Nombre == "Bolso Salvia" && x.CostoProduccion == 115000 && x.PrecioSugerido == 230000)
            && data.Clientes.Count == 2
            && data.Clientes.Any(x => x.Id == 1 && x.Nombre == "María Gómez" && x.Telefono == "573001112233")
            && data.Clientes.Any(x => x.Id == 2 && x.Nombre == "Laura Ríos" && x.Telefono == "573114445566")
            && data.Presupuestos.Count == 1
            && data.Presupuestos.Any(x => x.Id == 1 && x.Total == 230000 && x.MargenEstimado == 115000)
            && data.Pedidos.Count == 2
            && data.Pedidos.Any(x => x.Id == 1 && x.Total == 165000 && x.Anticipo == 80000 && x.SaldoPendiente == 85000)
            && data.Pedidos.Any(x => x.Id == 2 && x.Total == 210000 && x.Anticipo == 100000 && x.SaldoPendiente == 0)
            && data.Movimientos.Count == 3
            && data.Movimientos.Any(x => x.Id == 1 && x.Tipo == "Ingreso" && x.Monto == 80000)
            && data.Movimientos.Any(x => x.Id == 2 && x.Tipo == "Ingreso" && x.Monto == 210000)
            && data.Movimientos.Any(x => x.Id == 3 && x.Tipo == "Egreso" && x.Monto == 74000);
    }

    private static TaliState CreateInitialState()
        => new()
        {
            Config = new TaliConfig { Negocio = "TALI", Duena = "Tali", Moneda = "COP", NegocioId = 1 }
        };

    [Table("config")]
    private sealed class ConfigEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Negocio { get; set; } = "TALI";
        public string Duena { get; set; } = "Tali";
        public string Moneda { get; set; } = "COP";
        public int NegocioId { get; set; }
    }

    [Table("productos")]
    private sealed class ProductoEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Categoria { get; set; } = "mediana";
        public decimal CostoProduccion { get; set; }
        public decimal PrecioSugerido { get; set; }
        public string FotoUrl { get; set; } = "";
        public bool Activo { get; set; }
    }

    [Table("clientes")]
    private sealed class ClienteEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Notas { get; set; } = "";
        public DateTime FechaAlta { get; set; }
    }

    [Table("presupuestos")]
    private sealed class PresupuestoEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public int ClienteId { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; } = "Borrador";
        public decimal Total { get; set; }
        public decimal MargenEstimado { get; set; }
        public string Notas { get; set; } = "";
    }

    [Table("presupuesto_items")]
    private sealed class PresupuestoItemEntity
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public int PresupuestoId { get; set; }
        public int ProductoId { get; set; }
        public int Cantidad { get; set; }
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
    }

    [Table("pedidos")]
    private sealed class PedidoEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public int? PresupuestoId { get; set; }
        public int ClienteId { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaCompromiso { get; set; }
        public string Estado { get; set; } = "Confirmado";
        public decimal Total { get; set; }
        public decimal Anticipo { get; set; }
        public decimal SaldoPendiente { get; set; }
    }

    [Table("pedido_items")]
    private sealed class PedidoItemEntity
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public int PedidoId { get; set; }
        public int ProductoId { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal CostoUnitario { get; set; }
    }

    [Table("movimientos")]
    private sealed class MovimientoEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Tipo { get; set; } = "Ingreso";
        public string Categoria { get; set; } = "Venta";
        public decimal Monto { get; set; }
        public DateTime Fecha { get; set; }
        public int? PedidoId { get; set; }
        public string Descripcion { get; set; } = "";
    }

    [Table("usuarios")]
    private sealed class UsuarioEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "Tali";
        public string Rol { get; set; } = "Dueña";
        public string Email { get; set; } = "";
    }
}
