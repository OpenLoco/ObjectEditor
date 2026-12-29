using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using ObjectService.Web;
using ObjectService.Web.Bff;
using ObjectService.Web.Components;
using ObjectService.Web.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddObjectServiceForwardedHeaders();

builder.Services.AddRazorComponents()
	.AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<ServerAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<ServerAuthenticationStateProvider>());
builder.Services.AddScoped<IHostEnvironmentAuthenticationStateProvider>(sp => sp.GetRequiredService<ServerAuthenticationStateProvider>());

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<BffSessionStore>();
builder.Services.AddScoped<BffSessionAccessor>();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.Configure<BffClientOptions>(builder.Configuration.GetSection(BffClientOptions.SectionName));
builder.Services.Configure<BffPublicOptions>(builder.Configuration.GetSection(BffPublicOptions.SectionName));

builder.Services
	.AddAuthentication(BffAuthenticationDefaults.SchemeName)
	.AddScheme<AuthenticationSchemeOptions, BffSessionAuthenticationHandler>(BffAuthenticationDefaults.SchemeName, _ => { });

builder.Services.AddAuthorization(options =>
{
	options.AddPolicy("AdminOnly", policy => policy.RequireRole(WebPermissions.AdminRole));
	options.AddPolicy("Curator", policy => policy.RequireAssertion(context => context.User.CanCurate()));
	options.AddPolicy("CanEditObject", policy => policy.RequireAuthenticatedUser());
	options.AddPolicy("CanCreateObjectPacks", policy => policy.RequireAssertion(context => context.User.CanCreateObjectPacks()));
	options.AddPolicy("CanModifyObjectPacks", policy => policy.RequireAssertion(context => context.User.CanModifyObjectPacks()));
	options.AddPolicy("CanModifyScenarioPacks", policy => policy.RequireAssertion(context => context.User.CanModifyScenarioPacks()));
	options.AddPolicy("CanManageAuthors", policy => policy.RequireAssertion(context => context.User.CanManageAuthors()));
});

builder.Services.AddHttpClient<ObjectServiceApiClient>(client =>
{
	// "https+http://" prefers HTTPS and falls back to HTTP; the host is resolved via service discovery.
	client.BaseAddress = new("https+http://objectservice-api");
});

builder.Services.AddHttpClient<BffAccountService>(client =>
{
	client.BaseAddress = new("https+http://objectservice-api");
});

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
	app.UseExceptionHandler("/Error", createScopeForErrors: true);
	app.UseHsts();
}

// BFF endpoints are called from fetch/forms and must return their real status codes (401/403/400)
// rather than re-executing the HTML error page with the original request method.
app.UseWhen(
	context => !context.Request.Path.StartsWithSegments("/bff", StringComparison.OrdinalIgnoreCase),
	branch => branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
	.AddInteractiveServerRenderMode();

ProxyEndpoints.Map(app);
app.MapDefaultEndpoints();

app.Run();

public partial class Program;