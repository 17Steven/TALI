using System.Net;
using Tali.Mobile;

var inner = new CountingHandler();
var http = new HttpClient(new AuthOnlyHandler(inner, "synthetic.supabase.co"));
foreach (var path in new[] { "/auth/v1/token?grant_type=password", "/auth/v1/token?grant_type=refresh_token", "/auth/v1/logout" })
    await http.PostAsync("https://synthetic.supabase.co" + path, new StringContent("{}"));
await http.GetAsync("https://synthetic.supabase.co/auth/v1/settings");
if (inner.Calls != 4) throw new Exception("Auth allowlist failed");
var rejected = 0;
foreach (var url in new[] { "https://synthetic.supabase.co/rest/v1/productos", "https://synthetic.supabase.co/functions/v1/wompi-checkout",
    "https://other.supabase.co/auth/v1/token", "http://synthetic.supabase.co/auth/v1/token", "https://synthetic.supabase.co:444/auth/v1/token" })
{
    try { await http.PostAsync(url, new StringContent("{}")); throw new Exception("Unsafe request allowed"); }
    catch (HttpRequestException) { rejected++; }
}
if (inner.Calls != 4 || rejected != 5) throw new Exception("Unexpected network request");
Console.WriteLine("PASS: four allowed auth requests and five blocked business/foreign/unsafe requests; fake transport only.");

sealed class CountingHandler : HttpMessageHandler
{
    public int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    { Calls++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") }); }
}
