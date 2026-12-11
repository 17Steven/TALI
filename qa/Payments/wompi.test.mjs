import test from "node:test";
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { handleCheckout, handleWebhook, validEvent, sha256 } from "../../supabase/functions/_shared/wompi.mjs";

const env = { SUPABASE_URL: "https://synthetic.supabase.co", SUPABASE_SERVICE_ROLE_KEY: "synthetic-server-only",
  TALI_PUBLIC_KEY: "synthetic-public", WOMPI_PUBLIC_KEY: "pub_test_synthetic", WOMPI_PRIVATE_KEY: "prv_test_synthetic",
  WOMPI_INTEGRITY_SECRET: "synthetic-integrity", WOMPI_EVENTS_SECRET: "synthetic-events",
  CHECKOUT_ORIGIN: "https://shop.example", PAYMENT_REDIRECT_URL: "https://shop.example/?payment_return=1" };
const identity = "11111111-1111-4111-8111-111111111111";
const payment = { status: "PENDING", reference: `TALI-${identity}`, amount_in_cents: 100000, currency: "COP" };
const reply = data => new Response(JSON.stringify(data), { status: 200 });
const checkoutRequest = (body = { request_id: identity, token: identity }, headers = {}) => new Request("https://backend.example/wompi-checkout", {
  method: "POST", headers: { origin: env.CHECKOUT_ORIGIN, apikey: env.TALI_PUBLIC_KEY, ...headers }, body: JSON.stringify(body)
});
async function event() {
  const data = { event: "transaction.updated", environment: "test", timestamp: 1700000000,
    data: { transaction: { id: "synthetic-123", status: "APPROVED", amount_in_cents: 100000, reference: "unsigned-reference" } },
    signature: { properties: ["transaction.id", "transaction.status", "transaction.amount_in_cents"], checksum: "" } };
  data.signature.checksum = await sha256(`synthetic-123APPROVED1000001700000000${env.WOMPI_EVENTS_SECRET}`);
  return data;
}
const webhookRequest = data => new Request("https://backend.example/wompi-webhook", { method: "POST", body: JSON.stringify(data) });

test("checkout signs the database amount and never uses a client-supplied price", async () => {
  let calls = 0;
  const result = await handleCheckout(checkoutRequest({ request_id: identity, token: identity, amount: 1 }), env, async (url, options) => {
    calls++; assert.equal(url, `${env.SUPABASE_URL}/rest/v1/rpc/tali_prepare_web_payment`);
    assert.deepEqual(JSON.parse(options.body), { p_request: identity, p_token: identity });
    return reply(payment);
  });
  assert.equal(result.status, 200); assert.equal(calls, 1);
  const url = new URL((await result.json()).checkout_url);
  assert.equal(url.hostname, "checkout.wompi.co"); assert.equal(url.searchParams.get("amount-in-cents"), "100000");
  assert.equal(url.searchParams.get("signature:integrity"), createHash("sha256").update(`${payment.reference}100000COP${env.WOMPI_INTEGRITY_SECRET}`).digest("hex"));
});
test("missing configuration, production keys and foreign origins fail closed", async () => {
  const forbidden = () => { throw new Error("No transport allowed"); };
  assert.equal((await handleCheckout(checkoutRequest(), {}, forbidden)).status, 403);
  assert.equal((await handleCheckout(checkoutRequest(), { ...env, WOMPI_PUBLIC_KEY: "pub_prod_synthetic" }, forbidden)).status, 503);
  assert.equal((await handleCheckout(checkoutRequest({}, { origin: "https://other.example" }), env, forbidden)).status, 403);
});
test("invalid identities and oversized bodies are not sent to the database", async () => {
  let calls = 0; const transport = () => { calls++; throw new Error("Unexpected transport"); };
  assert.equal((await handleCheckout(checkoutRequest({ request_id: "invalid", token: identity }), env, transport)).status, 400);
  assert.equal((await handleCheckout(checkoutRequest({ notes: "x".repeat(70000) }), env, transport)).status, 502);
  assert.equal(calls, 0);
});
test("an approved payment does not issue another checkout link", async () => {
  const result = await handleCheckout(checkoutRequest(), env, async () => reply({ ...payment, status: "APPROVED" }));
  assert.deepEqual(await result.json(), { status: "APPROVED" });
});
test("event validation uses declared properties and rejects tampering", async () => {
  const data = await event(); assert.equal(await validEvent(data, env.WOMPI_EVENTS_SECRET), true);
  data.data.transaction.status = "DECLINED"; assert.equal(await validEvent(data, env.WOMPI_EVENTS_SECRET), false);
  data.signature.properties = ["transaction.amount_in_cents"]; assert.equal(await validEvent(data, env.WOMPI_EVENTS_SECRET), false);
});
test("webhook rechecks the provider and only books authoritative values", async () => {
  const data = await event(); const calls = [];
  const result = await handleWebhook(webhookRequest(data), env, async (url, options) => {
    calls.push(url);
    if (url.startsWith("https://sandbox.wompi.co/")) {
      assert.equal(options.headers.authorization, `Bearer ${env.WOMPI_PRIVATE_KEY}`);
      return reply({ data: { id: "synthetic-123", reference: payment.reference, status: "APPROVED", amount_in_cents: 100000, currency: "COP" } });
    }
    assert.equal(url, `${env.SUPABASE_URL}/rest/v1/rpc/tali_apply_wompi_payment`);
    assert.deepEqual(JSON.parse(options.body), { p_reference: payment.reference, p_transaction: "synthetic-123", p_amount: 100000, p_currency: "COP", p_status: "APPROVED" });
    return new Response(null, { status: 204 });
  });
  assert.equal(result.status, 200); assert.equal(calls.length, 2);
});
test("forged events never call the provider or database", async () => {
  const data = await event(); data.signature.checksum = "0".repeat(64);
  let calls = 0;
  const result = await handleWebhook(webhookRequest(data), env, () => { calls++; throw new Error("Unexpected transport"); });
  assert.equal(result.status, 403); assert.equal(calls, 0);
});
test("provider or database failure requires a webhook retry, never a false success", async () => {
  const data = await event();
  const providerFailure = await handleWebhook(webhookRequest(data), env, async () => new Response(null, { status: 503 }));
  assert.equal(providerFailure.status, 502);
  const databaseFailure = await handleWebhook(webhookRequest(data), env, async url => url.startsWith("https://sandbox.wompi.co/")
    ? reply({ data: { id: "synthetic-123", reference: payment.reference, status: "APPROVED", amount_in_cents: 100000, currency: "COP" } })
    : new Response(null, { status: 500 }));
  assert.equal(databaseFailure.status, 502);
});
