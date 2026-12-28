using System.Net;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class IdentityRedirectManagerTests
{
	private const string StatusCookieName = "ObjectService.Identity.StatusMessage";

	private static DefaultHttpContext ContextWithStatusCookie(string value)
	{
		var context = new DefaultHttpContext();
		context.Request.Headers.Cookie = $"{StatusCookieName}={Uri.EscapeDataString(value)}";
		return context;
	}

	[TestCase(null, "/")]
	[TestCase("", "/")]
	[TestCase("/objects", "/objects")]
	[TestCase("/objects?page=2", "/objects?page=2")]
	[TestCase("//evil.example", "/")]
	[TestCase("/\\evil.example", "/")]
	[TestCase("https://evil.example/phish", "/")]
	[TestCase("http://evil.example", "/")]
	public void RedirectTo_BlocksOpenRedirects(string? input, string expected)
	{
		var navigation = new TestNavigationManager();
		var manager = new IdentityRedirectManager(navigation);

		manager.RedirectTo(input);

		Assert.That(navigation.LastNavigatedUri, Is.EqualTo(expected));
	}

	[Test]
	public void RedirectToWithStatus_WritesCookieAndRedirects()
	{
		var navigation = new TestNavigationManager();
		var manager = new IdentityRedirectManager(navigation);
		var context = new DefaultHttpContext();
		context.Request.Scheme = "https";

		manager.RedirectToWithStatus("/account/manage", "Saved ok", context);

		Assert.That(navigation.LastNavigatedUri, Is.EqualTo("/account/manage"));
		var setCookie = context.Response.Headers.SetCookie.ToString();
		Assert.That(setCookie, Does.Contain(StatusCookieName));
		Assert.That(setCookie, Does.Contain("httponly").IgnoreCase);
		Assert.That(setCookie, Does.Contain("secure").IgnoreCase);
		Assert.That(setCookie, Does.Contain(Uri.EscapeDataString("s:Saved ok")));
	}

	[Test]
	public void ReadStatus_ReturnsSuccessAndDeletesCookie()
	{
		var context = ContextWithStatusCookie("s:Saved ok");

		var status = IdentityRedirectManager.ReadStatus(context);

		Assert.That(status, Is.Not.Null);
		Assert.That(status!.Message, Is.EqualTo("Saved ok"));
		Assert.That(status.IsError, Is.False);
		Assert.That(context.Response.Headers.SetCookie.ToString(), Does.Contain(StatusCookieName));
	}

	[Test]
	public void ReadStatus_ReturnsErrorAndHandlesUnprefixedMessage()
	{
		var errorContext = ContextWithStatusCookie("e:Something failed");
		var error = IdentityRedirectManager.ReadStatus(errorContext);
		Assert.That(error, Is.Not.Null);
		Assert.That(error!.Message, Is.EqualTo("Something failed"));
		Assert.That(error.IsError, Is.True);

		var plain = IdentityRedirectManager.ReadStatus(ContextWithStatusCookie("plain message"));
		Assert.That(plain?.Message, Is.EqualTo("plain message"));
		Assert.That(plain?.IsError, Is.False);
	}

	[Test]
	public void ReadStatus_ReturnsNullWithoutCookieOrContext()
	{
		Assert.That(IdentityRedirectManager.ReadStatus(null), Is.Null);
		Assert.That(IdentityRedirectManager.ReadStatus(new DefaultHttpContext()), Is.Null);
		Assert.That(IdentityRedirectManager.ReadStatus(ContextWithStatusCookie("s:")), Is.Null);
	}

	[Test]
	public void RedirectToCurrentPageWithStatus_UpdatesNavigationAndCookie()
	{
		var navigation = new TestNavigationManager(uri: "http://localhost/manage/users");
		var manager = new IdentityRedirectManager(navigation);
		var context = new DefaultHttpContext();

		manager.RedirectToCurrentPageWithStatus("Done", context);

		Assert.That(navigation.LastNavigatedUri, Is.EqualTo("/manage/users"));
		Assert.That(context.Response.Headers.SetCookie.ToString(), Does.Contain(Uri.EscapeDataString("s:Done")));
	}
}