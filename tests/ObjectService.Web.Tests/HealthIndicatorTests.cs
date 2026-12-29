using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService.Web.Components.Shared;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class HealthIndicatorTests
{
	[TestCase(HealthIndicator.HealthState.Healthy, "API healthy", "health-pill--healthy")]
	[TestCase(HealthIndicator.HealthState.Degraded, "API degraded", "health-pill--degraded")]
	[TestCase(HealthIndicator.HealthState.Unhealthy, "API unavailable", "health-pill--unhealthy")]
	public async Task Render_WithHref_RendersLinkToStatus(HealthIndicator.HealthState state, string label, string cssClass)
	{
		var html = await RenderAsync(state, href: "/status");

		Assert.That(html, Does.Contain("<a "));
		Assert.That(html, Does.Contain("href=\"/status\""));
		Assert.That(html, Does.Contain(cssClass));
		Assert.That(html, Does.Contain(label));
		Assert.That(html, Does.Contain("title=\"Object Service API health\""));
	}

	[Test]
	public async Task Render_WithoutHref_RendersSpan()
	{
		var html = await RenderAsync(HealthIndicator.HealthState.Healthy, href: null);

		Assert.That(html, Does.StartWith("<span "));
		Assert.That(html, Does.Not.Contain("<a "));
	}

	[Test]
	public async Task Render_WithNullState_RendersNothing()
	{
		var html = await RenderAsync(null, href: "/status");

		Assert.That(html, Is.Empty);
	}

	private static async Task<string> RenderAsync(HealthIndicator.HealthState? state, string? href)
	{
		await using var services = new ServiceCollection().BuildServiceProvider();
		await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
		var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
		{
			[nameof(HealthIndicator.State)] = state,
			[nameof(HealthIndicator.Title)] = "Object Service API health",
			[nameof(HealthIndicator.Href)] = href,
		});

		return await renderer.Dispatcher.InvokeAsync(async () =>
		{
			var output = await renderer.RenderComponentAsync<HealthIndicator>(parameters);
			return output.ToHtmlString();
		});
	}
}
