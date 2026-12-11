const roles = new Set(['admin', 'operator', 'viewer']);
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;
export async function handleUserAdmin(request, env, fetcher = fetch) {
  const reply = (status, message) => Response.json(message, { status, headers: { 'Cache-Control': 'no-store' } });
  if (request.method !== 'POST') return reply(405, { error: 'POST requerido' });
  const base = env.SUPABASE_URL;
  const adminKey = env.SUPABASE_SERVICE_ROLE_KEY;
  const authorization = request.headers.get('authorization') ?? '';
  if (!base || !adminKey) return reply(503, { error: 'Servicio no configurado' });
  if (!/^Bearer \S+$/.test(authorization)) return reply(401, { error: 'Sesión requerida' });
  const api = async (path, method = 'GET', body, asUser = false) => {
    const response = await fetcher(base + path, { method, redirect: 'error', headers: { apikey: adminKey, authorization: asUser ? authorization : `Bearer ${adminKey}`, 'Content-Type': 'application/json' }, ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
    return response;
  };
  try {
    if (Number(request.headers.get('content-length') ?? 0) > 8192) return reply(413, { error: 'Solicitud demasiado grande' });
    const raw = await request.text();
    if (raw.length > 8192) return reply(413, { error: 'Solicitud demasiado grande' });
    let input; try { input = JSON.parse(raw); } catch { return reply(400, { error: 'Solicitud inválida' }); }
    if (!uuid.test(input.business ?? '')) return reply(400, { error: 'Negocio inválido' });
    const identity = await api('/auth/v1/user', 'GET', undefined, true);
    if (!identity.ok) return reply(401, { error: 'Sesión inválida' });
    const actor = (await identity.json()).id;
    const permission = await api('/rest/v1/rpc/tali_current_access', 'POST', { business: input.business }, true);
    if (!permission.ok || (await permission.json()).role !== 'admin') return reply(403, { error: 'Solo administradores' });
    const list = await api(`/rest/v1/app_memberships?negocio_id=eq.${input.business}&select=id,auth_user_id,nombre,email,role,active&order=created_at.asc`);
    if (!list.ok) return reply(503, { error: 'No se pudo consultar el equipo' });
    const members = await list.json();
    if (input.action === 'list') return reply(200, members);
    if (!roles.has(input.role) || typeof input.active !== 'boolean') return reply(400, { error: 'Rol o estado inválido' });
    let target, name, email, created = false;
    if (input.action === 'create') {
      name = String(input.name ?? '').trim(); email = String(input.email ?? '').trim().toLowerCase();
      if (!name || name.length > 120 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) || typeof input.password !== 'string' || input.password.length < 16 || input.password.length > 128 || !input.active) return reply(400, { error: 'Nombre, correo y contraseña de 16 a 128 caracteres requeridos' });
      const existing = members.find(m => m.email === email);
      if (existing) return existing.nombre === name && existing.role === input.role && existing.active ? reply(200, { id: existing.auth_user_id }) : reply(409, { error: 'El correo ya está registrado' });
      const result = await api('/auth/v1/admin/users', 'POST', { email, password: input.password, email_confirm: true });
      if (!result.ok) return reply(409, { error: 'No se pudo crear la cuenta. Revisa si el correo ya existe.' });
      target = (await result.json()).id; created = true;
    } else if (input.action === 'update') {
      const member = members.find(m => m.auth_user_id === input.target);
      if (!member) return reply(404, { error: 'Usuario no encontrado en este negocio' });
      target = member.auth_user_id; name = member.nombre; email = member.email;
    } else return reply(400, { error: 'Acción inválida' });
    const saved = await api('/rest/v1/rpc/tali_manage_access', 'POST', { business: input.business, actor, target, display_name: name, user_email: email, new_role: input.role, enabled: input.active });
    if (!saved.ok) {
      if (created) {
        const removed = await api(`/auth/v1/admin/users/${target}`, 'DELETE');
        if (!removed.ok) return reply(503, { error: 'Cuenta sin acceso creada; requiere revisión administrativa' });
      }
      return reply(409, { error: 'No se pudo asignar acceso. No puedes quitar tu propio acceso ni el último administrador.' });
    }
    return reply(200, { id: target });
  } catch { return reply(503, { error: 'No se pudo completar. Reintenta; si persiste, revisa el equipo antes de crear otra cuenta.' }); }
}
