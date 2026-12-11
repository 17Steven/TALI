using System.Text.Json;

namespace Tali.Mobile.Services;

public sealed partial class TaliStore
{
    private readonly SemaphoreSlim _deviceSyncLock = new(1, 1);
    private DeviceSyncState _deviceSync = new();
    private string DeviceSyncPath => Path.Combine(FileSystem.AppDataDirectory, "sync-mode.json");
    public bool CloudSyncPaused => _deviceSync.Paused;
    public bool LocalDataReviewed => _deviceSync.LocalDataReviewed;

    // Normal app startup is authenticated; the pause API remains for isolated backup operations.
    public async Task ActivateAuthenticatedSyncAsync(ISupabaseAuthSessionService auth, CancellationToken cancellationToken = default)
    {
        await auth.GetValidAccessTokenAsync(Data.Config, cancellationToken);
        if (auth.AccessRole is not ("admin" or "operator" or "viewer"))
            throw new UnauthorizedAccessException("Esta cuenta no tiene acceso al negocio.");
        if (!CloudSyncPaused) return;
        await ConfirmLocalDataReviewAsync();
        await EnableCloudSyncAsync();
    }

    private async Task LoadDeviceSyncStateAsync()
    {
        await _deviceSyncLock.WaitAsync();
        try
        {
            _deviceSync = new();
            if (File.Exists(DeviceSyncPath))
            {
                try
                {
                    using var document = JsonDocument.Parse(await File.ReadAllTextAsync(DeviceSyncPath));
                    if (document.RootElement.TryGetProperty("Paused", out var paused)
                        && paused.ValueKind is JsonValueKind.True or JsonValueKind.False
                        && document.RootElement.TryGetProperty("LocalDataReviewed", out var reviewed)
                        && reviewed.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        _deviceSync = new() { Paused = paused.GetBoolean() || !reviewed.GetBoolean(), LocalDataReviewed = reviewed.GetBoolean() };
                }
                catch { /* Missing/corrupt/unreadable consent always leaves sync paused. */ }
            }
        }
        finally { _deviceSyncLock.Release(); }
    }

    public Task PauseCloudSyncAsync() => SaveDeviceSyncStateAsync(new());

    public Task ConfirmLocalDataReviewAsync()
    {
        if (!CloudSyncPaused) throw new InvalidOperationException("Pausa la sincronización antes de revisar la migración.");
        return SaveDeviceSyncStateAsync(new() { Paused = true, LocalDataReviewed = true });
    }

    public Task EnableCloudSyncAsync()
    {
        if (!LocalDataReviewed) throw new InvalidOperationException("Revisa los datos locales antes de activar la sincronización.");
        return SaveDeviceSyncStateAsync(new() { Paused = false, LocalDataReviewed = true });
    }

    private async Task SaveDeviceSyncStateAsync(DeviceSyncState next)
    {
        await _deviceSyncLock.WaitAsync();
        try
        {
            if (!next.Paused && !_deviceSync.LocalDataReviewed)
                throw new InvalidOperationException("Los datos locales cambiaron; revísalos antes de activar.");
            if (next.Paused && !next.LocalDataReviewed) _deviceSync = new();
            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            var temporary = DeviceSyncPath + ".new";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(next));
            File.Move(temporary, DeviceSyncPath, true);
            _deviceSync = next;
        }
        finally { _deviceSyncLock.Release(); }
    }

    private sealed class DeviceSyncState
    {
        public bool Paused { get; set; } = true;
        public bool LocalDataReviewed { get; set; }
    }
}
