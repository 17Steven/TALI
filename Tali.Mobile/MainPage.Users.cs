using Tali.Mobile.Components;
using Tali.Mobile.Services;

namespace Tali.Mobile;

public sealed partial class MainPage
{
    private List<TeamMember> _teamMembers = [];
    private bool _teamBusy;
    private static string RoleName(string role) => role switch { "admin" => "Administrador", "operator" => "Operador", "viewer" => "Consulta", _ => "Sin acceso" };
    private static IReadOnlyList<TaliFormOption> TeamRoles { get; } = [new("admin", "Administrador"), new("operator", "Operador"), new("viewer", "Consulta")];

    private async Task RefreshTeamAsync()
    {
        if (_teamBusy) return;
        _teamBusy = true;
        try
        {
            _teamMembers = await new TaliUserAdminService(_authSession).ExecuteAsync(Data.Config, new { action = "list", business = Data.Config.NegocioSyncId }, true);
            await RefreshContentAsync("Usuarios");
        }
        finally { _teamBusy = false; }
    }

    private async Task CreateTeamUserAsync()
    {
        if (_teamBusy || _authSession.AccessRole != "admin") return;
        var fields = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Crear usuario", Subtitle = "La cuenta tendrá acceso solo a este negocio. Requiere conexión.",
            SubmitText = "Crear cuenta", IconGlyph = FontAwesomeGlyphs.UserPlus,
            Fields = [new("name", "Nombre", Required: true), new("email", "Correo", Required: true),
                new("password", "Contraseña (mínimo 16 caracteres)", TaliFieldKind.Password, Required: true),
                new("confirm", "Repetir contraseña", TaliFieldKind.Password, Required: true),
                new("role", "Permisos", TaliFieldKind.Choice, "operator", Options: TeamRoles)]
        });
        if (fields is null) return;
        if (fields["password"] != fields["confirm"] || fields["password"].Length < 16)
        { await ShowTaliAlertAsync("Revisa la contraseña", "Las contraseñas deben coincidir y tener al menos 16 caracteres.", "OK"); return; }
        _teamBusy = true;
        try
        {
            await new TaliUserAdminService(_authSession).ExecuteAsync(Data.Config, new { action = "create", business = Data.Config.NegocioSyncId,
                name = fields["name"], email = fields["email"], password = fields["password"], role = fields["role"], active = true });
        }
        finally { _teamBusy = false; }
        await RefreshTeamAsync();
    }

    private async Task EditTeamAccessAsync(TeamMember member)
    {
        if (_teamBusy || _authSession.AccessRole != "admin") return;
        var fields = await ShowFormAsync(new TaliFormRequest
        {
            Title = "Cambiar acceso", Subtitle = member.Name + " · " + member.Email, SubmitText = "Guardar acceso",
            IconGlyph = FontAwesomeGlyphs.UserPlus,
            Fields = [new("role", "Permisos", TaliFieldKind.Choice, member.Role, Options: TeamRoles),
                new("state", "Estado", TaliFieldKind.Choice, member.Active ? "active" : "disabled", Options: [new("active", "Activo"), new("disabled", "Desactivado")])]
        });
        if (fields is null) return;
        _teamBusy = true;
        try { await new TaliUserAdminService(_authSession).ExecuteAsync(Data.Config, new { action = "update", business = Data.Config.NegocioSyncId,
            target = member.AuthUserId, role = fields["role"], active = fields["state"] == "active" }); }
        finally { _teamBusy = false; }
        await RefreshTeamAsync();
    }

    private bool CanUseAction(string text)
    {
        if (_authSession.AccessRole == "admin") return true;
        if (text.Contains("usuario", StringComparison.OrdinalIgnoreCase) || text.Contains("configuración", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("Borrar todos", StringComparison.OrdinalIgnoreCase)
            || text.Contains("recuperar", StringComparison.OrdinalIgnoreCase) || text.Contains("restablecer datos", StringComparison.OrdinalIgnoreCase)) return false;
        if (_authSession.AccessRole == "operator") return true;
        return text.StartsWith("Ver ") || text.StartsWith("Volver") || text.Contains("sincroniz", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("Revisar ") || text.StartsWith("Buscar") || text.StartsWith("Filtros") || text.StartsWith("Cerrar sesión");
    }
}
