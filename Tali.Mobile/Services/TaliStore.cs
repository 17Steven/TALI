using System.Text.Json;
using SQLite;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliStore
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
    public string StorageDescription => "SQLite local en este dispositivo, listo para sincronización futura";
    public bool CloudSyncConfigured =>
        !string.IsNullOrWhiteSpace(Data.Config.SupabaseUrl) &&
        !string.IsNullOrWhiteSpace(Data.Config.SupabaseAnonKey) &&
        !string.IsNullOrWhiteSpace(Data.Config.NegocioSyncId);
    public string CloudSyncStatus => CloudSyncConfigured
        ? "Configuración Supabase lista. Inicia sesión con email y contraseña para activar la sincronización privada."
        : "Preparado para Supabase/Postgres; pendiente configurar URL, llave publishable/anon e ID del negocio.";

    public TaliSyncOverview GetSyncOverview()
    {
        EnsureMinimumData();
        EnsureSyncMetadata();

        var records = SyncTrackedRecords(Data).ToList();
        var lastSyncedAtUtc = records
            .Select(x => x.LastSyncedAtUtc)
            .Where(x => x.HasValue)
            .DefaultIfEmpty()
            .Max();

        return new TaliSyncOverview
        {
            CloudSyncConfigured = CloudSyncConfigured,
            LocalRecordCount = records.Count,
            PendingUploadCount = records.Count(x => !x.LastSyncedAtUtc.HasValue || x.UpdatedAtUtc > x.LastSyncedAtUtc.Value),
            PendingWebRequestCount = Data.Solicitudes.Count(x => x.Estado == "Pendiente"),
            LastSyncedAtUtc = lastSyncedAtUtc,
            StatusText = CloudSyncStatus
        };
    }

    public async Task LoadAsync()
    {
        await LoadDeviceSyncStateAsync();
        await InitializeAsync();
        var db = Database;

        if (await db.Table<ConfigEntity>().CountAsync() == 0)
        {
            var migrated = await TryLoadLegacyJsonAsync();
            Data = migrated ?? CreateInitialState();
            EnsureMinimumData();
            EnsureSyncMetadata();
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
        var solicitudes = await db.Table<SolicitudPedidoEntity>().ToListAsync();
        var solicitudItems = await db.Table<SolicitudPedidoItemEntity>().ToListAsync();
        var usuarios = await db.Table<UsuarioEntity>().ToListAsync();
        await LoadPayablesAsync();

        Data = new TaliState
        {
            Proveedores = Data.Proveedores,
            CuentasPorPagar = Data.CuentasPorPagar,
            Config = CopySync(config, new TaliConfig
            {
                Negocio = config.Negocio,
                Duena = config.Duena,
                Moneda = config.Moneda,
                NegocioId = config.NegocioId,
                SupabaseUrl = config.SupabaseUrl,
                SupabaseAnonKey = config.SupabaseAnonKey,
                SupabaseSessionJwt = "",
                NegocioSyncId = config.NegocioSyncId
            }),
            Productos = productos.Select(x => CopySync(x, new Producto
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Categoria = x.Categoria,
                CostoProduccion = x.CostoProduccion,
                PrecioSugerido = x.PrecioSugerido,
                PrecioMayorista = x.PrecioMayorista <= 0 ? x.PrecioSugerido : x.PrecioMayorista,
                FotoUrl = x.FotoUrl,
                Activo = x.Activo
            })).ToList(),
            Clientes = clientes.Select(x => CopySync(x, new Cliente
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Telefono = x.Telefono,
                Notas = x.Notas,
                FechaAlta = x.FechaAlta
            })).ToList(),
            Presupuestos = presupuestos.Select(x => CopySync(x, new Presupuesto
            {
                Id = x.Id,
                ClienteId = x.ClienteId,
                Fecha = x.Fecha,
                Estado = x.Estado,
                TipoVenta = string.IsNullOrWhiteSpace(x.TipoVenta) ? "Detal" : x.TipoVenta,
                Total = x.Total,
                MargenEstimado = x.MargenEstimado,
                                Descuento = x.Descuento,
                Notas = x.Notas,
                Items = presupuestoItems.Where(i => i.PresupuestoId == x.Id).Select(i => CopySync(i, new PresupuestoItem
                {
                    ProductoId = i.ProductoId,
                    Cantidad = i.Cantidad,
                    Personalizacion = i.Personalizacion,
                    PrecioUnitario = i.PrecioUnitario
                })).ToList()
            })).ToList(),
            Pedidos = pedidos.Select(x => CopySync(x, new Pedido
            {
                Id = x.Id,
                PresupuestoId = x.PresupuestoId,
                ClienteId = x.ClienteId,
                FechaCreacion = x.FechaCreacion,
                FechaCompromiso = x.FechaCompromiso,
                Estado = x.Estado,
                TipoVenta = string.IsNullOrWhiteSpace(x.TipoVenta) ? "Detal" : x.TipoVenta,
                Total = x.Total,
                Anticipo = x.Anticipo,
                SaldoPendiente = x.SaldoPendiente,
                                Descuento = x.Descuento,
                Items = pedidoItems.Where(i => i.PedidoId == x.Id).Select(i => CopySync(i, new PedidoItem
                {
                    ProductoId = i.ProductoId,
                    Cantidad = i.Cantidad,
                    Personalizacion = i.Personalizacion,
                    PrecioUnitario = i.PrecioUnitario,
                    CostoUnitario = i.CostoUnitario
                })).ToList()
            })).ToList(),
            Solicitudes = solicitudes.Select(x => CopySync(x, new SolicitudPedido
            {
                Id = x.Id,
                PublicRequestToken = x.PublicRequestToken,
                ClienteNombre = x.ClienteNombre,
                ClienteTelefono = x.ClienteTelefono,
                ClienteEmail = x.ClienteEmail,
                ProductoSolicitado = x.ProductoSolicitado,
                Personalizacion = x.Personalizacion,
                Cantidad = x.Cantidad,
                Estado = x.Estado,
                NotasCliente = x.NotasCliente,
                NotasGestion = x.NotasGestion,
                PedidoConvertidoId = x.PedidoConvertidoId,
                FechaSolicitud = x.FechaSolicitud,
                Items = solicitudItems.Where(i => i.SolicitudPedidoId == x.Id).Select(i => CopySync(i, new SolicitudPedidoItem
                {
                    ProductoId = i.ProductoId,
                    Cantidad = i.Cantidad,
                    Personalizacion = i.Personalizacion,
                    PrecioUnitario = i.PrecioUnitario
                })).ToList()
            })).ToList(),
            Movimientos = movimientos.Select(x => CopySync(x, new MovimientoFinanciero
            {
                Id = x.Id,
                Tipo = x.Tipo,
                Estado = string.IsNullOrWhiteSpace(x.Estado) ? "Activo" : x.Estado,
                Categoria = x.Categoria,
                Monto = x.Monto,
                Fecha = x.Fecha,
                PedidoId = x.PedidoId,
                Descripcion = x.Descripcion, ExtraJson = x.ExtraJson,
                CuentaPorPagarId = x.CuentaPorPagarId
            })).ToList(),
            Usuarios = usuarios.Select(x => CopySync(x, new Usuario
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Rol = x.Rol,
                Email = x.Email
            })).ToList()
        };

        EnsureMinimumData();
        EnsureSyncMetadata();
    }

    public async Task SaveAsync()
    {
        if (CloudSyncPaused && LocalDataReviewed) await PauseCloudSyncAsync();
        await InitializeAsync();
        EnsureMinimumData();
        EnsureSyncMetadata();

        var presupuestoItems = Data.Presupuestos.SelectMany(p => p.Items.Select(i => CopySync(i, new PresupuestoItemEntity
        {
            PresupuestoId = p.Id,
            ProductoId = i.ProductoId,
            Cantidad = i.Cantidad,
            Personalizacion = i.Personalizacion,
            PrecioUnitario = i.PrecioUnitario
        }))).ToList();

        var pedidoItems = Data.Pedidos.SelectMany(p => p.Items.Select(i => CopySync(i, new PedidoItemEntity
        {
            PedidoId = p.Id,
            ProductoId = i.ProductoId,
            Cantidad = i.Cantidad,
            Personalizacion = i.Personalizacion,
                    PrecioUnitario = i.PrecioUnitario,
                    CostoUnitario = i.CostoUnitario
        }))).ToList();

        var solicitudItems = Data.Solicitudes.SelectMany(p => p.Items.Select(i => CopySync(i, new SolicitudPedidoItemEntity
        {
            SolicitudPedidoId = p.Id,
            ProductoId = i.ProductoId,
            Cantidad = i.Cantidad,
            Personalizacion = i.Personalizacion,
            PrecioUnitario = i.PrecioUnitario
        }))).ToList();

        await Database.RunInTransactionAsync(connection =>
        {
            SavePayables(connection);
            connection.DeleteAll<PresupuestoItemEntity>();
            connection.DeleteAll<PedidoItemEntity>();
            connection.DeleteAll<MovimientoEntity>();
            connection.DeleteAll<SolicitudPedidoItemEntity>();
            connection.DeleteAll<SolicitudPedidoEntity>();
            connection.DeleteAll<PresupuestoEntity>();
            connection.DeleteAll<PedidoEntity>();
            connection.DeleteAll<ProductoEntity>();
            connection.DeleteAll<ClienteEntity>();
            connection.DeleteAll<UsuarioEntity>();
            connection.DeleteAll<ConfigEntity>();

            connection.Insert(CopySync(Data.Config, new ConfigEntity
            {
                Id = 1,
                Negocio = Data.Config.Negocio,
                Duena = Data.Config.Duena,
                Moneda = Data.Config.Moneda,
                NegocioId = Data.Config.NegocioId,
                SupabaseUrl = Data.Config.SupabaseUrl,
                SupabaseAnonKey = Data.Config.SupabaseAnonKey,
                SupabaseSessionJwt = "",
                NegocioSyncId = Data.Config.NegocioSyncId
            }));
            connection.InsertAll(Data.Productos.Select(x => CopySync(x, new ProductoEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Categoria = x.Categoria,
                CostoProduccion = x.CostoProduccion,
                PrecioSugerido = x.PrecioSugerido,
                PrecioMayorista = x.PrecioMayorista <= 0 ? x.PrecioSugerido : x.PrecioMayorista,
                FotoUrl = x.FotoUrl,
                Activo = x.Activo
            })));
            connection.InsertAll(Data.Clientes.Select(x => CopySync(x, new ClienteEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Telefono = x.Telefono,
                Notas = x.Notas,
                FechaAlta = x.FechaAlta
            })));
            connection.InsertAll(Data.Presupuestos.Select(x => CopySync(x, new PresupuestoEntity
            {
                Id = x.Id,
                ClienteId = x.ClienteId,
                Fecha = x.Fecha,
                Estado = x.Estado,
                TipoVenta = string.IsNullOrWhiteSpace(x.TipoVenta) ? "Detal" : x.TipoVenta,
                Total = x.Total,
                MargenEstimado = x.MargenEstimado,
                                Descuento = x.Descuento,
                Notas = x.Notas
            })));
            connection.InsertAll(presupuestoItems);
            connection.InsertAll(Data.Pedidos.Select(x => CopySync(x, new PedidoEntity
            {
                Id = x.Id,
                PresupuestoId = x.PresupuestoId,
                ClienteId = x.ClienteId,
                FechaCreacion = x.FechaCreacion,
                FechaCompromiso = x.FechaCompromiso,
                Estado = x.Estado,
                TipoVenta = string.IsNullOrWhiteSpace(x.TipoVenta) ? "Detal" : x.TipoVenta,
                Total = x.Total,
                Anticipo = x.Anticipo,
                SaldoPendiente = x.SaldoPendiente
            ,
                Descuento = x.Descuento
            })));
            connection.InsertAll(pedidoItems);
            connection.InsertAll(Data.Solicitudes.Select(x => CopySync(x, new SolicitudPedidoEntity
            {
                Id = x.Id,
                PublicRequestToken = x.PublicRequestToken,
                ClienteNombre = x.ClienteNombre,
                ClienteTelefono = x.ClienteTelefono,
                ClienteEmail = x.ClienteEmail,
                ProductoSolicitado = x.ProductoSolicitado,
                Personalizacion = x.Personalizacion,
                Cantidad = x.Cantidad,
                Estado = x.Estado,
                NotasCliente = x.NotasCliente,
                NotasGestion = x.NotasGestion,
                PedidoConvertidoId = x.PedidoConvertidoId,
                FechaSolicitud = x.FechaSolicitud
            })));
            connection.InsertAll(solicitudItems);
            connection.InsertAll(Data.Movimientos.Select(x => CopySync(x, new MovimientoEntity
            {
                Id = x.Id,
                Tipo = x.Tipo,
                Estado = string.IsNullOrWhiteSpace(x.Estado) ? "Activo" : x.Estado,
                Categoria = x.Categoria,
                Monto = x.Monto,
                Fecha = x.Fecha,
                PedidoId = x.PedidoId,
                Descripcion = x.Descripcion, ExtraJson = x.ExtraJson,
                CuentaPorPagarId = x.CuentaPorPagarId
            })));
            connection.InsertAll(Data.Usuarios.Select(x => CopySync(x, new UsuarioEntity
            {
                Id = x.Id,
                Nombre = x.Nombre,
                Rol = x.Rol,
                Email = x.Email
            })));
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
        await PauseCloudSyncAsync();
        Data = CreateInitialState();
        await SaveAsync();
    }

    public int NextId<T>(IEnumerable<T> items, Func<T, int> selector)
        => items.Any() ? items.Max(selector) + 1 : 1;

    public void MarkChanged(SyncTrackedModel model)
    {
        EnsureSyncMetadata(model);
        model.UpdatedAtUtc = DateTime.UtcNow;
    }

    public (decimal Income, decimal Expenses) GetFinancialTotals()
    {
        var active = Data.Movimientos.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado").ToList();
        return (active.Where(x => x.Tipo == "Ingreso").Sum(x => x.Monto),
            active.Where(x => x.Tipo == "Egreso").Sum(x => x.Monto));
    }

    public decimal OutstandingBalance => Data.Pedidos.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado").Sum(x => x.SaldoPendiente);

    public string? DeleteProduct(Producto product)
    {
        if (!Data.Productos.Contains(product) || product.DeletedAtUtc.HasValue) return "El producto ya no está disponible.";
        product.Activo = false;
        MarkDeleted(product);
        return null;
    }

    public string? RemoveQuote(Presupuesto quote, bool cancel)
    {
        if (!Data.Presupuestos.Contains(quote) || quote.DeletedAtUtc.HasValue) return "La cotización ya no está disponible.";
        if (Data.Pedidos.Any(x => x.PresupuestoId == quote.Id))
            return "Esta cotización está vinculada a un pedido. Conserva la cotización y gestiona el pedido para mantener su historial.";
        if (cancel) quote.Estado = "Cancelado";
        else
        {
            MarkDeleted(quote);
            foreach (var item in quote.Items) MarkDeleted(item);
        }
        MarkChanged(quote);
        return null;
    }

    public string? RemoveOrder(Pedido order, bool cancel)
    {
        if (!Data.Pedidos.Contains(order) || order.DeletedAtUtc.HasValue) return "El pedido ya no está disponible.";
        if (!cancel && (order.Anticipo > 0 || Data.Movimientos.Any(x => x.PedidoId == order.Id) ||
            Data.Solicitudes.Any(x => x.PedidoConvertidoId == order.Id)))
            return "Este pedido tiene pagos, movimientos o una solicitud vinculada. Puedes cancelarlo, pero no eliminar su historial.";
        if (cancel)
        {
            order.Estado = "Cancelado";
            order.SaldoPendiente = 0;
        }
        else
        {
            MarkDeleted(order);
            foreach (var item in order.Items) MarkDeleted(item);
        }
        MarkChanged(order);
        return null;
    }

    public string? RemoveMovement(MovimientoFinanciero movement, bool cancel)
    {
        if (!Data.Movimientos.Contains(movement) || movement.DeletedAtUtc.HasValue) return "El movimiento ya no está disponible.";
        if (movement.CuentaPorPagarId.HasValue) return VoidPayablePayment(movement, cancel);
        var wasActive = movement.Estado != "Cancelado";
        if (cancel && !wasActive) return "El movimiento ya está cancelado.";
        var order = movement.PedidoId.HasValue ? Data.Pedidos.FirstOrDefault(x => x.Id == movement.PedidoId.Value) : null;
        if (movement.PedidoId.HasValue && order is null)
            return "No se encontró el pedido vinculado. Sincroniza antes de modificar este movimiento.";
        if (!cancel && movement.PedidoId.HasValue)
            return "Este movimiento pertenece a un pedido. Cancélalo para corregir el saldo y conservar el historial del pago.";
        var receivedBefore = order is null ? 0 : Math.Max(order.Total - order.SaldoPendiente,
            Data.Movimientos.Where(x => x.PedidoId == order.Id && !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Tipo == "Ingreso").Sum(x => x.Monto));
        if (cancel) movement.Estado = "Cancelado";
        else MarkDeleted(movement);
        MarkChanged(movement);
        if (wasActive && order is not null && movement.Tipo == "Ingreso")
        {
            if (movement.Categoria == "Anticipo") order.Anticipo = Math.Max(0, order.Anticipo - movement.Monto);
            if (order.Estado != "Cancelado" && !order.DeletedAtUtc.HasValue)
                order.SaldoPendiente = Math.Max(0, order.Total - Math.Max(0, receivedBefore - movement.Monto));
            MarkChanged(order);
        }
        return null;
    }

    private void MarkDeleted(SyncTrackedModel model)
    {
        model.DeletedAtUtc = DateTime.UtcNow;
        MarkChanged(model);
    }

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

    public void ConfigureCloudSync(string supabaseUrl, string supabaseAnonKey, string negocioSyncId)
    {
        Data.Config.SupabaseUrl = (supabaseUrl ?? string.Empty).Trim().TrimEnd('/');
        Data.Config.SupabaseAnonKey = (supabaseAnonKey ?? string.Empty).Trim();
        Data.Config.SupabaseSessionJwt = string.Empty;
        Data.Config.NegocioSyncId = (negocioSyncId ?? string.Empty).Trim();
        MarkChanged(Data.Config);
    }

    public IReadOnlyList<SolicitudPedido> PendingSolicitudUpdatesForCloud()
    {
        EnsureMinimumData();
        EnsureSyncMetadata();

        return Data.Solicitudes
            .Where(x => x.LastSyncedAtUtc.HasValue && x.UpdatedAtUtc > x.LastSyncedAtUtc.Value && !string.IsNullOrWhiteSpace(x.SyncId))
            .ToList();
    }

    public int MergeCloudSolicitudes(IEnumerable<SolicitudPedido> remoteRequests, DateTime syncedAtUtc)
    {
        EnsureMinimumData();
        EnsureSyncMetadata();

        var changed = 0;
        foreach (var remote in remoteRequests)
        {
            var current = Data.Solicitudes.FirstOrDefault(x => x.SyncId == remote.SyncId)
                ?? Data.Solicitudes.FirstOrDefault(x => x.PublicRequestToken == remote.PublicRequestToken);

            if (current is null)
            {
                remote.Id = NextId(Data.Solicitudes, x => x.Id);
                remote.LastSyncedAtUtc = syncedAtUtc;
                Data.Solicitudes.Add(remote);
                changed++;
                continue;
            }

            if (current.UpdatedAtUtc > remote.UpdatedAtUtc)
                continue;

            current.SyncId = remote.SyncId;
            current.PublicRequestToken = remote.PublicRequestToken;
            current.ClienteNombre = remote.ClienteNombre;
            current.ClienteTelefono = remote.ClienteTelefono;
            current.ClienteEmail = remote.ClienteEmail;
            current.ProductoSolicitado = remote.ProductoSolicitado;
            current.Personalizacion = remote.Personalizacion;
            current.Cantidad = remote.Cantidad;
            current.Estado = remote.Estado;
            current.NotasCliente = remote.NotasCliente;
            current.NotasGestion = remote.NotasGestion;
            current.PedidoConvertidoId = remote.PedidoConvertidoId;
            current.FechaSolicitud = remote.FechaSolicitud;
            current.UpdatedAtUtc = remote.UpdatedAtUtc;
            current.DeletedAtUtc = remote.DeletedAtUtc;
            current.LastSyncedAtUtc = syncedAtUtc;
            changed++;
        }

        return changed;
    }

    public void MarkSolicitudesSynced(IEnumerable<string> syncIds, DateTime syncedAtUtc)
    {
        var idSet = syncIds.Where(x => !string.IsNullOrWhiteSpace(x)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var request in Data.Solicitudes.Where(x => idSet.Contains(x.SyncId)))
            request.LastSyncedAtUtc = syncedAtUtc;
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

            await _database.CreateTableAsync<ProveedorEntity>();
            await _database.CreateTableAsync<CuentaPorPagarEntity>();
            await _database.CreateTableAsync<ConfigEntity>();
            await _database.CreateTableAsync<ProductoEntity>();
            await _database.CreateTableAsync<ClienteEntity>();
            await _database.CreateTableAsync<PresupuestoEntity>();
            await _database.CreateTableAsync<PresupuestoItemEntity>();
            await _database.CreateTableAsync<PedidoEntity>();
            await _database.CreateTableAsync<PedidoItemEntity>();
            await _database.CreateTableAsync<MovimientoEntity>();
            await _database.CreateTableAsync<SolicitudPedidoEntity>();
            await _database.CreateTableAsync<SolicitudPedidoItemEntity>();
            await _database.CreateTableAsync<UsuarioEntity>();
            await EnsureSchemaColumnsAsync();
            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }


    private async Task EnsureSchemaColumnsAsync()
    {
        await EnsureColumnAsync("movimientos", nameof(MovimientoEntity.CuentaPorPagarId), "integer null");
        await EnsureColumnAsync("movimientos", "ExtraJson", "varchar not null default ''");
        await EnsureColumnAsync("proveedores", "ExtraJson", "varchar not null default ''");
        await EnsureColumnAsync("cuentas_por_pagar", "ExtraJson", "varchar not null default ''");
        await EnsureColumnAsync("movimientos", nameof(MovimientoEntity.Estado), "varchar not null default 'Activo'");
        await EnsureColumnAsync("productos", nameof(ProductoEntity.PrecioMayorista), "decimal not null default 0");
        await EnsureColumnAsync("presupuestos", nameof(PresupuestoEntity.TipoVenta), "varchar not null default ''Detal''");
        await EnsureColumnAsync("presupuestos", nameof(PresupuestoEntity.Descuento), "decimal not null default 0");
        await EnsureColumnAsync("pedidos", nameof(PedidoEntity.TipoVenta), "varchar not null default ''Detal''");
        await EnsureColumnAsync("pedidos", nameof(PedidoEntity.Descuento), "decimal not null default 0");
        await EnsureColumnAsync("pedido_items", nameof(PedidoItemEntity.Personalizacion), "varchar not null default ''''");
        await EnsureColumnAsync("config", nameof(ConfigEntity.SupabaseUrl), "varchar not null default ''");
        await EnsureColumnAsync("config", nameof(ConfigEntity.SupabaseAnonKey), "varchar not null default ''");
        await EnsureColumnAsync("config", nameof(ConfigEntity.SupabaseSessionJwt), "varchar not null default ''");
        await EnsureColumnAsync("config", nameof(ConfigEntity.NegocioSyncId), "varchar not null default ''");
    }

    private async Task EnsureColumnAsync(string tableName, string columnName, string definition)
    {
        var exists = await Database.ExecuteScalarAsync<int>($"select count(*) from pragma_table_info('{tableName}') where name = ?", columnName);
        if (exists == 0)
            await Database.ExecuteAsync($"alter table {tableName} add column {columnName} {definition}");
    }    private async Task<TaliState?> TryLoadLegacyJsonAsync()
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
        Data.Solicitudes ??= [];
        Data.Usuarios ??= [];
        Data.Proveedores ??= [];
        Data.CuentasPorPagar ??= [];

        foreach (var request in Data.Solicitudes)
        {
            request.Items ??= [];
        }

        if (string.IsNullOrWhiteSpace(Data.Config.SupabaseUrl)) Data.Config.SupabaseUrl = TaliConfig.DefaultSupabaseUrl;
        if (string.IsNullOrWhiteSpace(Data.Config.SupabaseAnonKey)) Data.Config.SupabaseAnonKey = TaliConfig.DefaultSupabasePublishableKey;
        if (string.IsNullOrWhiteSpace(Data.Config.NegocioSyncId)) Data.Config.NegocioSyncId = TaliConfig.DefaultNegocioSyncId;

        foreach (var product in Data.Productos)
        {
            if (product.PrecioMayorista <= 0) product.PrecioMayorista = product.PrecioSugerido;
        }

        foreach (var quote in Data.Presupuestos)
        {
            quote.Items ??= [];
            if (string.IsNullOrWhiteSpace(quote.TipoVenta)) quote.TipoVenta = "Detal";
                    if (quote.Descuento < 0) quote.Descuento = 0;
    }

        foreach (var order in Data.Pedidos)
        {
            order.Items ??= [];
            if (string.IsNullOrWhiteSpace(order.TipoVenta)) order.TipoVenta = "Detal";
                    if (order.Descuento < 0) order.Descuento = 0;
    }
    }

    private void EnsureSyncMetadata()
    {
        foreach (var item in SyncTrackedRecords(Data))
        {
            EnsureSyncMetadata(item);
        }
    }

    private static IEnumerable<SyncTrackedModel> SyncTrackedRecords(TaliState data)
    {
        yield return data.Config;

        foreach (var item in data.Productos) yield return item;
        foreach (var item in data.Clientes) yield return item;
        foreach (var quote in data.Presupuestos)
        {
            yield return quote;
            foreach (var item in quote.Items) yield return item;
        }
        foreach (var order in data.Pedidos)
        {
            yield return order;
            foreach (var item in order.Items) yield return item;
        }
        foreach (var item in data.Movimientos) yield return item;
        foreach (var request in data.Solicitudes)
        {
            yield return request;
            foreach (var item in request.Items) yield return item;
        }
        foreach (var item in data.Usuarios) yield return item;
        foreach (var item in data.Proveedores) yield return item;
        foreach (var item in data.CuentasPorPagar) yield return item;
    }

    private static void EnsureSyncMetadata(SyncTrackedModel model)
    {
        if (string.IsNullOrWhiteSpace(model.SyncId)) model.SyncId = Guid.NewGuid().ToString("D");
        if (model.UpdatedAtUtc == default) model.UpdatedAtUtc = DateTime.UtcNow;
    }

    private static TModel CopySync<TModel>(SyncTrackedEntity source, TModel target)
        where TModel : SyncTrackedModel
    {
        target.SyncId = string.IsNullOrWhiteSpace(source.SyncId) ? Guid.NewGuid().ToString("D") : source.SyncId;
        target.UpdatedAtUtc = source.UpdatedAtUtc == default ? DateTime.UtcNow : source.UpdatedAtUtc;
        target.DeletedAtUtc = source.DeletedAtUtc;
        target.LastSyncedAtUtc = source.LastSyncedAtUtc;
        return target;
    }

    private static TEntity CopySync<TEntity>(SyncTrackedModel source, TEntity target)
        where TEntity : SyncTrackedEntity
    {
        EnsureSyncMetadata(source);
        target.SyncId = source.SyncId;
        target.UpdatedAtUtc = source.UpdatedAtUtc;
        target.DeletedAtUtc = source.DeletedAtUtc;
        target.LastSyncedAtUtc = source.LastSyncedAtUtc;
        return target;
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

    private abstract class SyncTrackedEntity
    {
        [Indexed] public string SyncId { get; set; } = Guid.NewGuid().ToString("D");
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? DeletedAtUtc { get; set; }
        public DateTime? LastSyncedAtUtc { get; set; }
    }

    [Table("config")]
    private sealed class ConfigEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Negocio { get; set; } = "TALI";
        public string Duena { get; set; } = "Tali";
        public string Moneda { get; set; } = "COP";
        public int NegocioId { get; set; }
        public string SupabaseUrl { get; set; } = TaliConfig.DefaultSupabaseUrl;
        public string SupabaseAnonKey { get; set; } = TaliConfig.DefaultSupabasePublishableKey;
        public string SupabaseSessionJwt { get; set; } = "";
        public string NegocioSyncId { get; set; } = TaliConfig.DefaultNegocioSyncId;
    }

    [Table("productos")]
    private sealed class ProductoEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Categoria { get; set; } = "mediana";
        public decimal CostoProduccion { get; set; }
        public decimal PrecioSugerido { get; set; }
        public decimal PrecioMayorista { get; set; }
        public string FotoUrl { get; set; } = "";
        public bool Activo { get; set; }
    }

    [Table("clientes")]
    private sealed class ClienteEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Notas { get; set; } = "";
        public DateTime FechaAlta { get; set; }
    }

    [Table("presupuestos")]
    private sealed class PresupuestoEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public int ClienteId { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; } = "Borrador";
        public string TipoVenta { get; set; } = "Detal";
        public decimal Total { get; set; }
        public decimal MargenEstimado { get; set; }
                public decimal Descuento { get; set; }
        public string Notas { get; set; } = "";
    }

    [Table("presupuesto_items")]
    private sealed class PresupuestoItemEntity : SyncTrackedEntity
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public int PresupuestoId { get; set; }
        public int ProductoId { get; set; }
        public int Cantidad { get; set; }
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
    }

    [Table("pedidos")]
    private sealed class PedidoEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public int? PresupuestoId { get; set; }
        public int ClienteId { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaCompromiso { get; set; }
        public string Estado { get; set; } = "Confirmado";
        public string TipoVenta { get; set; } = "Detal";
        public decimal Total { get; set; }
        public decimal Anticipo { get; set; }
        public decimal SaldoPendiente { get; set; }
            public decimal Descuento { get; set; }
    }

    [Table("pedido_items")]
    private sealed class PedidoItemEntity : SyncTrackedEntity
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public int PedidoId { get; set; }
        public int ProductoId { get; set; }
        public int Cantidad { get; set; }
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
        public decimal CostoUnitario { get; set; }
    }

    [Table("solicitudes_pedido")]
    private sealed class SolicitudPedidoEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        [Indexed] public string PublicRequestToken { get; set; } = Guid.NewGuid().ToString("N");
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
        public DateTime FechaSolicitud { get; set; }
    }
    [Table("solicitud_pedido_items")]
    private sealed class SolicitudPedidoItemEntity : SyncTrackedEntity
    {
        [PrimaryKey, AutoIncrement] public int Id { get; set; }
        [Indexed] public int SolicitudPedidoId { get; set; }
        public int ProductoId { get; set; }
        public int Cantidad { get; set; }
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
    }

    [Table("movimientos")]
    private sealed class MovimientoEntity : SyncTrackedEntity
    {
    public string ExtraJson { get; set; } = "";

        public int? CuentaPorPagarId { get; set; }
        public string Estado { get; set; } = "Activo";
        [PrimaryKey] public int Id { get; set; }
        public string Tipo { get; set; } = "Ingreso";
        public string Categoria { get; set; } = "Venta";
        public decimal Monto { get; set; }
        public DateTime Fecha { get; set; }
        public int? PedidoId { get; set; }
        public string Descripcion { get; set; } = "";
    }

    [Table("usuarios")]
    private sealed class UsuarioEntity : SyncTrackedEntity
    {
        [PrimaryKey] public int Id { get; set; }
        public string Nombre { get; set; } = "Tali";
        public string Rol { get; set; } = "Dueña";
        public string Email { get; set; } = "";
    }
}
