using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class AutomaticSyncRegression
{
    internal static async Task RunAsync(Action<bool, string> check, string root)
    {
        using var env = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/environment.json"));
        var config = new TaliConfig { SupabaseUrl = env.RootElement.GetProperty("ProjectUrl").GetString()!,
            SupabaseAnonKey = env.RootElement.GetProperty("PublishableKey").GetString()!, NegocioSyncId = SupabaseSandboxRegression.Business };
        check(new Uri(config.SupabaseUrl).Host == SupabaseSandboxRegression.Host, "automatic sync integration pins sandbox origin");
        using var loc = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/private-location.json"));
        using var secret = JsonDocument.Parse(await File.ReadAllTextAsync(loc.RootElement.GetProperty("CredentialsPath").GetString()!));
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        http.DefaultRequestHeaders.Add("apikey", config.SupabaseAnonKey);
        using var response = await http.PostAsJsonAsync(config.SupabaseUrl + "/auth/v1/token?grant_type=password", new {
            email = secret.RootElement.GetProperty("AuthorizedUserEmail").GetString(), password = secret.RootElement.GetProperty("AuthPassword").GetString() });
        response.EnsureSuccessStatusCode();
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = session.RootElement.GetProperty("access_token").GetString()!;
        var auth = new Auth(token);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        FileSystem.AppDataDirectory = root;
        var store = new TaliStore(); await store.LoadAsync();
        store.Data.Config.SupabaseUrl = config.SupabaseUrl;
        store.Data.Config.SupabaseAnonKey = config.SupabaseAnonKey;
        store.Data.Config.NegocioSyncId = config.NegocioSyncId;
        await store.SaveAsync();
        auth.Role = "";
        try { await store.ActivateAuthenticatedSyncAsync(auth); check(false, "missing membership must refuse activation"); }
        catch (UnauthorizedAccessException) { check(store.CloudSyncPaused, "missing membership refuses automatic activation"); }
        auth.Role = "admin";
        await store.ActivateAuthenticatedSyncAsync(auth);
        check(!store.CloudSyncPaused, "valid login activates fresh store with no manual review");
        var sync = new TaliSupabaseSyncService(http, auth);
        check((await sync.SyncAsync(store)).Success, "fresh installation downloads business automatically");
        check(store.Data.Config.Negocio == "TALI PRUEBAS", "fresh defaults adopt server business name without overwriting it");
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var realtime = new TaliRealtimeListener(auth);
        var listener = realtime.RunAsync(config, () => {
            if (Interlocked.Increment(ref calls) == 1) joined.TrySetResult(); else notified.TrySetResult();
            return Task.CompletedTask;
        }, lifetime.Token);
        try
        {
            await joined.Task.WaitAsync(TimeSpan.FromSeconds(30));
            check(true, "authenticated Realtime subscription joins sandbox");
            var id = Guid.NewGuid().ToString();
            using var insert = await http.PostAsJsonAsync(config.SupabaseUrl + "/rest/v1/clientes", new { id, negocio_id = config.NegocioSyncId,
                nombre = "PRUEBA realtime " + id[..8], telefono = "", notas = "Ficticio", fecha_alta = "2026-12-10", updated_at = DateTime.UtcNow });
            insert.EnsureSuccessStatusCode();
            await notified.Task.WaitAsync(TimeSpan.FromSeconds(30));
            check(true, "server insert notifies connected app through actual WebSocket");
            check((await sync.SyncAsync(store)).Success && store.Data.Clientes.Any(x => x.SyncId == id), "notification reconciliation downloads new remote client");
            var local = store.Data.Clientes.Single(x => x.SyncId == id);
            local.Notas = "PRUEBA cambio local sincronizado"; store.MarkChanged(local); await store.SaveAsync();
            check((await sync.SyncAsync(store)).Success, "new local edit uploads to sandbox");
            using var remote = await http.GetAsync(config.SupabaseUrl + "/rest/v1/clientes?id=eq." + id + "&select=notas");
            check((await remote.Content.ReadAsStringAsync()).Contains(local.Notas), "server confirms uploaded edit is visible to other devices");
            await store.PauseCloudSyncAsync();
            await store.ActivateAuthenticatedSyncAsync(auth);
            check(!store.CloudSyncPaused, "existing paused installation reactivates after validated login");
        }
        catch { Console.WriteLine("Realtime status: " + realtime.Status); throw; }
        finally { lifetime.Cancel(); await listener; }
        check(listener.IsCompletedSuccessfully, "Realtime listener cancels cleanly on app suspension");
    }
    private sealed class Auth(string token) : ISupabaseAuthSessionService
    {
        public string Role = "admin";
        public string AccessRole => Role;
        public Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default) => Task.FromResult(token);
    }
}
