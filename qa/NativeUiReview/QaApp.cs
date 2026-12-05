using Tali.Mobile.Models;
using Tali.Mobile.Services;
namespace Tali.Mobile;

// Separate unshipped host: actual production views, only synthetic offline records and fake transports.
public sealed class QaApp : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var boot = new ContentPage { Content = new Label { Text = "Preparando revisión visual sintética" } };
        var window = new Window(boot);
        boot.Loaded += async (_, _) =>
        {
            var store = new TaliStore(); await store.LoadAsync();
            store.Data.Productos.Clear(); store.Data.Clientes.Clear(); store.Data.Pedidos.Clear(); store.Data.Presupuestos.Clear(); store.Data.Movimientos.Clear(); store.Data.Solicitudes.Clear(); store.Data.Proveedores.Clear(); store.Data.CuentasPorPagar.Clear(); store.Data.Usuarios.Clear();
            store.Data.Config.Negocio = "TALI · Revisión sintética";
            store.Data.Config.SupabaseUrl = ""; store.Data.Config.SupabaseAnonKey = ""; store.Data.Config.SupabaseSessionJwt = ""; store.Data.Config.NegocioSyncId = Guid.NewGuid().ToString();
            store.Data.Clientes.Add(new Cliente { Id = 1, Nombre = "Cliente de prueba", Notas = "Datos sintéticos" });
            for (var id = 1; id <= 45; id++)
            {
                store.Data.Productos.Add(new Producto { Id = id, Nombre = $"Producto de prueba {id:00}", Categoria = id % 2 == 0 ? "Materiales" : "Tejidos", CostoProduccion = 12000, PrecioSugerido = 30000, Activo = id % 3 != 0 });
                store.Data.Movimientos.Add(new MovimientoFinanciero { Id = id, Tipo = id % 2 == 0 ? "Ingreso" : "Egreso", Descripcion = $"Movimiento sintético {id:00}", Categoria = "Prueba", Monto = 20000, Fecha = DateTime.Today.AddDays(-id) });
                store.Data.Pedidos.Add(new Pedido { Id = id, ClienteId = 1, Total = 30000, FechaCreacion = DateTime.Today.AddDays(-id), FechaCompromiso = DateTime.Today.AddDays(id), Estado = "Confirmado" });
            }
            await store.SaveAsync();
            var page = new MainPage(store, new OfflineSync(), new OfflineAuth()); page.QaInitialView();
            page.Loaded += async (_, _) => await page.QaVerifyHiddenOverlayAsync();
            window.Page = page;
        };
        return window;
    }
}
public sealed partial class MainPage
{
    public void QaInitialView() => _view = "Insumos";
    public async Task QaVerifyHiddenOverlayAsync()
    {
        for (var attempt = 0; attempt < 50 && _tabs.Count == 0; attempt++) await Task.Delay(100);
        if (_tabs.Count == 0) throw new InvalidOperationException("QA shell not ready");
        void Check(string stage)
        {
            if (_quickMenuHost.IsVisible || !_quickMenuHost.InputTransparent) throw new InvalidOperationException($"QA overlay re-enabled at {stage}");
            Android.Util.Log.Info("TALI_QA_Native", $"PASS hidden non-intercepting overlay: {stage}");
        }
        Check("initial shell");
        await RefreshContentAsync("Cuentas por pagar", resetScroll: true); Check("module refresh");
        await SetQuickMenuAsync(true); Check("menu open path");
        await SetQuickMenuAsync(false); Check("menu close path");
        await RefreshContentAsync(resetScroll: true); Check("repeated refresh");
    }
}
internal sealed class OfflineAuth : ISupabaseAuthSessionService
{
    public Task<SupabaseAuthSessionState> GetSessionStateAsync() => Task.FromResult(SupabaseAuthSessionState.SignedOut);
    public Task<SupabaseAuthSessionState> SignInAsync(TaliConfig c,string e,string p,CancellationToken t=default) => throw new NotSupportedException();
    public Task<SupabaseAuthSessionState> RefreshSessionAsync(TaliConfig c,CancellationToken t=default) => throw new NotSupportedException();
    public Task<string> GetValidAccessTokenAsync(TaliConfig c,CancellationToken t=default) => throw new NotSupportedException();
    public Task SignOutAsync(TaliConfig c,CancellationToken t=default) => Task.CompletedTask;
}
internal sealed class OfflineSync : ITaliCloudSyncService
{
    public Task<TaliCloudSyncResult> SyncAsync(TaliStore s,CancellationToken t=default) => throw new NotSupportedException();
    public Task<TaliCloudSyncResult> SyncSolicitudesAsync(TaliStore s,CancellationToken t=default) => throw new NotSupportedException();
    public Task<TaliCloudSyncResult> UploadPackagedBackupMovementsAsync(TaliStore s,CancellationToken t=default) => throw new NotSupportedException();
}
