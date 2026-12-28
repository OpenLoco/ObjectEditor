using ObjectService.Web;
using ObjectService.Web.Components;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
	.AddInteractiveServerComponents();

builder.Services.AddOutputCache();

builder.Services.AddHttpClient<ObjectServiceApiClient>(client =>
{
	// "https+http://" prefers HTTPS and falls back to HTTP; the host is resolved via service discovery.
	client.BaseAddress = new("https+http://objectservice-api");
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
	app.UseExceptionHandler("/Error", createScopeForErrors: true);
	app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();
app.UseOutputCache();
app.MapStaticAssets();
app.MapRazorComponents<App>()
	.AddInteractiveServerRenderMode();
app.MapDefaultEndpoints();
app.Run();