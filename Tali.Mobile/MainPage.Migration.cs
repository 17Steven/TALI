namespace Tali.Mobile;

public sealed partial class MainPage
{
    private View MigrationModeCard()
    {
        var stack = new VerticalStackLayout { Spacing = 10 };
        stack.Add(H2("Modo de migración"));
        stack.Add(StatusPill(_store.CloudSyncPaused ? "Nube en pausa" : "Sincronización activada"));
        stack.Add(P(_store.CloudSyncPaused
            ? "Puedes recuperar y comprobar tu respaldo sin enviar ni recibir datos del negocio. Iniciar sesión no activa la sincronización."
            : "Este celular puede recibir y enviar cambios del negocio."));
        if (_store.CloudSyncPaused)
        {
            stack.Add(P(_store.LocalDataReviewed ? "Datos locales revisados. Falta revisar la nube y confirmar la activación." : "Primero recupera tu respaldo y revisa los datos locales."));
            stack.Add(SoftButton("Revisar datos locales", ReviewLocalDataAsync));
            if (_store.LocalDataReviewed) stack.Add(PrimaryButton("Revisar nube y activar", ReviewCloudAndEnableAsync));
        }
        else stack.Add(OutlineButton("Pausar sincronización", PauseSyncForMigrationAsync));
        return Card(stack);
    }

    private string LocalMigrationSummary()
    {
        var totals = _store.GetFinancialTotals();
        return $"Registros guardados, incluido el historial:\nProductos: {Data.Productos.Count} · Clientes: {Data.Clientes.Count}\n"
            + $"Cotizaciones: {Data.Presupuestos.Count} · Pedidos: {Data.Pedidos.Count}\nMovimientos: {Data.Movimientos.Count}\n"
            + $"Proveedores: {Data.Proveedores.Count} · Cuentas por pagar: {Data.CuentasPorPagar.Count}\n"
            + $"Ingresos: {Money(totals.Income)} · Egresos: {Money(totals.Expenses)}\nPor cobrar: {Money(_store.OutstandingBalance)}\n"
            + $"Por pagar: {Money(_store.PayablesOutstanding)}\n"
            + "Compara con tu respaldo y revisa la configuración del negocio. Esta confirmación no activa la nube.";
    }

    private async Task ReviewLocalDataAsync()
    {
        if (_workflowBusy) return;
        _workflowBusy = true;
        try
        {
            if (await ShowTaliAlertAsync("Revisar datos locales", LocalMigrationSummary(), "Los datos coinciden", "Cancelar"))
            {
                await _store.ConfirmLocalDataReviewAsync();
                await RefreshContentAsync();
            }
        }
        catch { await ShowTaliAlertAsync("No se guardó la revisión", "La nube continúa en pausa. Revisa el almacenamiento e inténtalo nuevamente.", "OK"); }
        finally { _workflowBusy = false; }
    }

    private async Task ReviewCloudAndEnableAsync()
    {
        if (_workflowBusy || !_store.CloudSyncPaused || !_store.LocalDataReviewed) return;
        _workflowBusy = true;
        var locked = false;
        var enabled = false;
        try
        {
            IsEnabled = false;
            await _autoSyncLock.WaitAsync(); locked = true;
            var result = await _sync.ReviewCloudAsync(_store);
            IsEnabled = true;
            if (!result.CanEnable)
            {
                await ShowTaliAlertAsync("La nube continúa en pausa", result.Message, "OK");
                return;
            }
            var totals = _store.GetFinancialTotals();
            var localTotals = $"\nEn este celular: ingresos {Money(totals.Income)}, egresos {Money(totals.Expenses)}, por cobrar {Money(_store.OutstandingBalance)}, por pagar {Money(_store.PayablesOutstanding)}.";
            if (!await ShowTaliAlertAsync("Activar sincronización", result.Message + localTotals + "\n¿Confirmas activar la sincronización de este celular?", "Activar", "Mantener en pausa")) return;
            await _store.EnableCloudSyncAsync();
            enabled = true;
            await RefreshContentAsync();
        }
        catch
        {
            IsEnabled = true;
            await ShowTaliAlertAsync(enabled ? "Activación guardada" : "Revisión no completada",
                enabled ? "La activación se guardó, pero no se pudo actualizar la pantalla. Revisa el estado antes de continuar."
                    : "No se activó la nube. Comprueba la conexión y el almacenamiento antes de volver a intentarlo.", "OK");
        }
        finally
        {
            IsEnabled = true;
            if (locked) _autoSyncLock.Release();
            _workflowBusy = false;
        }
        if (enabled) { StartAutomaticSync(); QueueAutomaticSync("activación confirmada", force: true); }
    }

    private async Task PauseSyncForMigrationAsync()
    {
        if (_workflowBusy) return;
        _workflowBusy = true;
        var locked = false;
        try
        {
            IsEnabled = false;
            await _autoSyncLock.WaitAsync(); locked = true;
            await _store.PauseCloudSyncAsync();
            StopAutomaticSync();
            await RefreshContentAsync();
        }
        catch { IsEnabled = true; await ShowTaliAlertAsync("No se guardó la pausa", "No continúes con la recuperación hasta resolver el almacenamiento y comprobar la pausa.", "OK"); }
        finally { IsEnabled = true; if (locked) _autoSyncLock.Release(); _workflowBusy = false; }
    }
}
