// Sandbox only until a complete provider/database pilot has passed.
export async function sha256(value) {
  return [...new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value)))].map(x => x.toString(16).padStart(2, "0")).join("");
}

async function jsonBody(request) {
  const reader = request.body?.getReader();
  if (!reader) throw new Error("Invalid request");
  const chunks = []; let size = 0;
  try {
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      size += value.length;
      if (size > 65536) { await reader.cancel(); throw new Error("Request too large"); }
      chunks.push(value);
    }
  } finally { reader.releaseLock(); }
  const body = new Uint8Array(size); let offset = 0;
  for (const chunk of chunks) { body.set(chunk, offset); offset += chunk.length; }
  return JSON.parse(new TextDecoder().decode(body));
}

function response(body, status = 200, origin) {
  return new Response(JSON.stringify(body), { status, headers: {
    "content-type": "application/json", "cache-control": "no-store",
    ...(origin ? { "access-control-allow-origin": origin, "vary": "Origin",
      "access-control-allow-headers": "apikey,content-type,authorization,x-client-info", "access-control-allow-methods": "POST,OPTIONS" } : {})
  }});
}

function configured(env) {
  return /^https:\/\/[a-z0-9-]+\.supabase\.co$/.test(env.SUPABASE_URL ?? "")
    && env.SUPABASE_SERVICE_ROLE_KEY && env.TALI_PUBLIC_KEY
    && env.WOMPI_PUBLIC_KEY?.startsWith("pub_test_") && env.WOMPI_INTEGRITY_SECRET
    && env.WOMPI_EVENTS_SECRET && env.WOMPI_PRIVATE_KEY?.startsWith("prv_test_");
}

async function rpc(env, name, body, transport) {
  const result = await transport(`${env.SUPABASE_URL}/rest/v1/rpc/${name}`, {
    method: "POST", headers: { "apikey": env.SUPABASE_SERVICE_ROLE_KEY,
      "authorization": `Bearer ${env.SUPABASE_SERVICE_ROLE_KEY}`, "content-type": "application/json" },
    body: JSON.stringify(body), signal: AbortSignal.timeout(20000)
  });
  if (!result.ok) throw new Error("Database rejected operation");
  const text = await result.text();
  return text ? JSON.parse(text) : null;
}

export async function handleCheckout(request, env, transport = fetch) {
  const origin = request.headers.get("origin");
  if (!env.CHECKOUT_ORIGIN || origin !== env.CHECKOUT_ORIGIN) return response({ error: "Origin not allowed" }, 403);
  if (request.method === "OPTIONS") return response({}, 200, origin);
  if (request.method !== "POST") return response({ error: "Method not allowed" }, 405, origin);
  if (!configured(env)) return response({ error: "Sandbox payment configuration required" }, 503, origin);
  if (request.headers.get("apikey") !== env.TALI_PUBLIC_KEY) return response({ error: "Invalid public key" }, 403, origin);
  try {
    const body = await jsonBody(request);
    const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    if (!uuid.test(body.request_id) || !uuid.test(body.token)) return response({ error: "Invalid request identity" }, 400, origin);
    const payment = await rpc(env, "tali_prepare_web_payment", { p_request: body.request_id, p_token: body.token }, transport);
    if (payment.status === "APPROVED") return response({ status: "APPROVED" }, 200, origin);
    if (payment.status !== "PENDING" || payment.currency !== "COP" || !Number.isSafeInteger(payment.amount_in_cents)
      || payment.amount_in_cents <= 0 || !/^TALI-[0-9a-f-]{36}$/i.test(payment.reference)) throw new Error("Invalid payment state");
    const signature = await sha256(`${payment.reference}${payment.amount_in_cents}COP${env.WOMPI_INTEGRITY_SECRET}`);
    const redirect = new URL(env.PAYMENT_REDIRECT_URL);
    if (redirect.origin !== env.CHECKOUT_ORIGIN) throw new Error("Invalid redirect");
    const checkout = new URL("https://checkout.wompi.co/p/");
    for (const [key, value] of Object.entries({ "public-key": env.WOMPI_PUBLIC_KEY, currency: "COP",
      "amount-in-cents": String(payment.amount_in_cents), reference: payment.reference,
      "signature:integrity": signature, "redirect-url": redirect.toString() })) checkout.searchParams.set(key, value);
    return response({ status: "PENDING", checkout_url: checkout.toString() }, 200, origin);
  } catch { return response({ error: "Payment could not be prepared; retry with the same request" }, 502, origin); }
}

export async function validEvent(event, secret) {
  if (event?.event !== "transaction.updated" || event.environment !== "test" || !Number.isSafeInteger(event.timestamp)
    || !Array.isArray(event.signature?.properties) || !event.signature.properties.includes("transaction.id")
    || !/^[0-9a-f]{64}$/i.test(event.signature.checksum ?? "")) return false;
  try {
    let values = "";
    for (const path of event.signature.properties) {
      if (typeof path !== "string" || !/^[a-zA-Z0-9_.]+$/.test(path)) return false;
      let value = event.data;
      for (const part of path.split(".")) {
        if (!value || !Object.hasOwn(value, part)) return false;
        value = value[part];
      }
      if (typeof value !== "string" && typeof value !== "number") return false;
      values += value;
    }
    const expected = await sha256(`${values}${event.timestamp}${secret}`);
    const supplied = event.signature.checksum.toLowerCase(); let difference = 0;
    for (let i = 0; i < expected.length; i++) difference |= expected.charCodeAt(i) ^ supplied.charCodeAt(i);
    return difference === 0;
  } catch { return false; }
}

export async function handleWebhook(request, env, transport = fetch) {
  if (request.method !== "POST") return response({ error: "Method not allowed" }, 405);
  if (!configured(env)) return response({ error: "Sandbox payment configuration required" }, 503);
  try {
    const event = await jsonBody(request);
    if (!await validEvent(event, env.WOMPI_EVENTS_SECRET)) return response({ error: "Invalid event signature" }, 403);
    const id = event.data.transaction.id;
    if (typeof id !== "string" || !/^[a-zA-Z0-9-]{1,100}$/.test(id)) return response({ error: "Invalid transaction" }, 400);
    // Fetch authoritative values: event reference/currency might not be among the signed properties.
    const result = await transport(`https://sandbox.wompi.co/v1/transactions/${id}`, {
      headers: { authorization: `Bearer ${env.WOMPI_PRIVATE_KEY}` }, signal: AbortSignal.timeout(20000)
    });
    if (!result.ok) throw new Error("Provider verification unavailable");
    const transaction = (await result.json()).data;
    if (transaction?.id !== id || !Number.isSafeInteger(transaction.amount_in_cents) || transaction.currency !== "COP"
      || !["PENDING", "APPROVED", "DECLINED", "ERROR", "VOIDED"].includes(transaction.status)) throw new Error("Invalid provider transaction");
    await rpc(env, "tali_apply_wompi_payment", { p_reference: transaction.reference, p_transaction: id,
      p_amount: transaction.amount_in_cents, p_currency: transaction.currency, p_status: transaction.status }, transport);
    return response({ received: true });
  } catch { return response({ error: "Payment not confirmed; webhook must retry" }, 502); }
}
