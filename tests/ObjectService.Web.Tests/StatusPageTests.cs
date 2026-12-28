using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService.Web.Components.Pages;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class StatusPageTests
{
	[Test]
	public async Task Render_HealthyReadOnlyStatus_ShowsStatusDetails()
	{
		var harness = new BffHarness(request => request.RequestUri!.AbsolutePath switch
		{
			"/health" => new HttpResponseMessage(HttpStatusCode.OK),
			"/v2/server/status" => RecordingHandler.Json(new { frontendReadOnly = true, backendReadOnly = false }),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});

		var html = await RenderAsync(harness);

		Assert.That(html, Does.Contain("API healthy"));
		Assert.That(html, Does.Contain("Service status"));
		Assert.That(html, Does.Contain("Read-only mode"));
		Assert.That(html, Does.Contain("Enabled"));
		Assert.That(html, Does.Contain("The server is in read-only mode."));
		Assert.That(html, Does.Not.Contain("alert--error"));
	}

	[Test]
	public async Task Render_ApiUnavailable_ShowsAlertWithoutThrowing()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

		var html = await RenderAsync(harness);

		Assert.That(html, Does.Contain("API unavailable"));
		Assert.That(html, Does.Contain("alert--error"));
		Assert.That(html, Does.Contain("Unable to reach the Object Service API."));
		Assert.That(html, Does.Contain("Unknown"));
	}

	[Test]
	public async Task Render_MalformedStatusResponse_ShowsAlertWithoutThrowing()
	{
		var harness = new BffHarness(request => request.RequestUri!.AbsolutePath == "/health"
			? new HttpResponseMessage(HttpStatusCode.OK)
			: new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent("not json", Encoding.UTF8, "application/json"),
			});

		var html = await RenderAsync(harness);

		Assert.That(html, Does.Contain("alert--error"));
		Assert.That(html, Does.Contain("Unable to reach the Object Service API."));
	}

	private static async Task<string> RenderAsync(BffHarness harness)
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.Services.AddRazorComponents();
		builder.Services.AddSingleton(harness.Api);
		await using var app = builder.Build();
		await using var renderer = new HtmlRenderer(app.Services, NullLoggerFactory.Instance);

		return await renderer.Dispatcher.InvokeAsync(async () =>
		{
			var output = await renderer.RenderComponentAsync<Status>();
			return output.ToHtmlString();
		});
	}
}
