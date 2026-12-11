using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private async Task RestoreBackupAsync()
    {
        if (_workflowBusy) return;
        _workflowBusy = true;
        var syncLocked = false;
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Selecciona un respaldo JSON de TALI" });
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            var backup = await _store.ReadBackupAsync(stream);
            if (!await ShowTaliAlertAsync("Recuperar registros faltantes",
                "Se agregarán solo los registros que falten. Los registros actuales, incluidos los eliminados, y la configuración no se reemplazarán. Se guardará una copia previa en este celular. ¿Deseas continuar?",
                "Recuperar", "Cancelar")) return;

            IsEnabled = false;
            await _autoSyncLock.WaitAsync();
            syncLocked = true;
            var result = await _store.RestoreMissingBackupAsync(backup);
            StopAutomaticSync();
            await RefreshContentAsync();
            IsEnabled = true;
            if (result.Restored == 0)
            {
                await ShowTaliAlertAsync("Sin cambios", "Todos los registros del respaldo ya existen en este celular.", "OK");
                return;
            }
            if (await ShowTaliAlertAsync("Registros recuperados",
                $"Se recuperaron {result.Restored} registro(s). Se conservó una copia previa. Puedes compartirla para guardarla fuera de este celular.",
                "Compartir copia previa", "Cerrar"))
                await Share.Default.RequestAsync(new ShareFileRequest
                {
                    Title = "Copia de TALI anterior a la recuperación",
                    File = new ShareFile(result.RecoveryPath)
                });
        }
        catch (InvalidDataException error)
        {
            IsEnabled = true;
            await ShowTaliAlertAsync("No se recuperaron registros", error.Message, "OK");
        }
        catch (Exception)
        {
            IsEnabled = true;
            await ShowTaliAlertAsync("No fue posible completar la operación",
                "Revisa el archivo y el espacio disponible. Si ya se confirmó la recuperación, los registros pueden estar guardados aunque no se haya podido compartir la copia previa.", "OK");
        }
        finally
        {
            IsEnabled = true;
            if (syncLocked) _autoSyncLock.Release();
            _workflowBusy = false;
            if (syncLocked)
            {
                try
                {
                    await _store.ActivateAuthenticatedSyncAsync(_authSession);
                    StartAutomaticSync();
                    QueueAutomaticSync("respaldo recuperado", force: true);
                }
                catch { /* Pending local data is retained; authenticated resume retries. */ }
            }
        }
    }
}
