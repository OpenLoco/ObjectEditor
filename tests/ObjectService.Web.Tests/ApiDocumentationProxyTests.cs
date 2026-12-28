using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using ObjectService.Web.Endpoints;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class ApiDocumentationProxyTests
{
	[Test]
	public async Task ApiDocumentationRoot_RedirectsToTrailingSlashAndProxiesDirectoryUrl()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.OK)
		{
			Content = new StringContent("<html>scalar</html>", Encoding.UTF8, "text/html"),
		});

		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Services.AddSingleton(harness.Api);
		await using var app = builder.Build();
		ProxyEndpoints.MapApiDocumentationProxy(app);
		await app.StartAsync();

		using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
		{
			BaseAddress = new Uri(app.Urls.First()),
		};

		using var redirect = await client.GetAsync("/api?document=v1");
		Assert.That(redirect.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(redirect.Headers.Location?.ToString(), Is.EqualTo("/api/?document=v1"));

		using var page = await client.GetAsync("/api/");
		Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		Assert.That(await page.Content.ReadAsStringAsync(), Is.EqualTo("<html>scalar</html>"));
		Assert.That(harness.Handler.Requests.Last().RequestUri!.PathAndQuery, Is.EqualTo("/api/"));
	}
}
