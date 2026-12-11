import { handleUserAdmin } from '../_shared/user-admin.mjs';
Deno.serve((request: Request) => handleUserAdmin(request, Deno.env.toObject()));
