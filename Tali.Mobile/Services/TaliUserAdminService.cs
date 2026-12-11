using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed record TeamMember(
    [property: JsonPropertyName("auth_user_id")] string AuthUserId,
    [property: JsonPropertyName("nombre")] string Name,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("active")] bool Active);

public sealed class TaliUserAdminService(ISupabaseAuthSessionService auth)
{
    public async Task<List<TeamMember>> ExecuteAsync(TaliConfig config, object body, bool list = false)
    {
        var token = await auth.GetValidAccessTokenAsync(config);
        if (auth.AccessRole != "admin") throw new InvalidOperationException("Solo un administrador puede gestionar usuarios.");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(45) };
        using var request = new HttpRequestMessage(HttpMethod.Post, config.SupabaseUrl.TrimEnd('/') + "/functions/v1/user-admin");
        request.Headers.Add("apikey", config.SupabaseAnonKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("No se pudo completar la gestión de usuarios. Revisa la conexión, tus permisos y que no estés quitando el último administrador. Actualiza el equipo antes de reintentar.");
        return list ? await response.Content.ReadFromJsonAsync<List<TeamMember>>() ?? [] : [];
    }
}
