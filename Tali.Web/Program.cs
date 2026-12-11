using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Tali.Web;
using Tali.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Explicit startup selection: network failures never activate demo data.
var mode = builder.Configuration["Storefront:Mode"];
if (mode == "Demo")
{
    builder.Services.AddScoped<ICatalogService, DemoCatalogService>();
}
else if (mode == "Production")
{
    builder.Services.AddScoped<ICatalogService>(_ => new SupabaseCatalogService(
        new HttpClient { Timeout = TimeSpan.FromSeconds(45) },
        builder.Configuration["Storefront:SupabaseUrl"], builder.Configuration["Storefront:PublicKey"]));
}
else
{
    throw new InvalidOperationException("Set Storefront:Mode explicitly to Demo or Production.");
}
builder.Services.AddScoped<StorefrontState>();
await builder.Build().RunAsync();
