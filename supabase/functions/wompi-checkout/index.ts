import { handleCheckout } from "../_shared/wompi.mjs";
Deno.serve((request: Request) => handleCheckout(request, Deno.env.toObject()));
