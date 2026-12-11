import { handleWebhook } from "../_shared/wompi.mjs";
Deno.serve((request: Request) => handleWebhook(request, Deno.env.toObject()));
