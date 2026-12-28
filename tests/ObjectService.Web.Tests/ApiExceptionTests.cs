using System.Net;
using System.Text;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class ApiExceptionTests
{
	[Test]
	public async Task FromResponseAsync_ReadsProblemDetailsTitleDetailAndErrors()
	{
		using var response = RecordingHandler.Problem(
			"{\"title\":\"Bad Request\",\"detail\":\"The name is invalid.\",\"errors\":{\"Name\":[\"Required\",\"Too long\"]}}",
			HttpStatusCode.BadRequest);

		var exception = await ApiException.FromResponseAsync(response);

		Assert.That(exception.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(exception.Message, Is.EqualTo("The name is invalid."));
		Assert.That(exception.Title, Is.EqualTo("Bad Request"));
		Assert.That(exception.Detail, Is.EqualTo("The name is invalid."));
		Assert.That(exception.Errors["name"], Is.EqualTo(new[] { "Required", "Too long" }));
	}

	[Test]
	public async Task FromResponseAsync_FallsBackToTitleThenStatusMessage()
	{
		using var titleOnly = RecordingHandler.Problem("{\"title\":\"Forbidden\"}", HttpStatusCode.Forbidden);
		Assert.That((await ApiException.FromResponseAsync(titleOnly)).Message, Is.EqualTo("Forbidden"));

		using var empty = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent(string.Empty) };
		var notFound = await ApiException.FromResponseAsync(empty);
		Assert.That(notFound.Message, Is.EqualTo("The requested resource was not found."));
		Assert.That(notFound.Title, Is.Null);
		Assert.That(notFound.Errors, Is.Empty);
	}

	[Test]
	public async Task FromResponseAsync_HandlesNonJsonAndStringBodies()
	{
		using var html = new HttpResponseMessage(HttpStatusCode.InternalServerError)
		{
			Content = new StringContent("<html>boom</html>", Encoding.UTF8, "text/html"),
		};
		var htmlException = await ApiException.FromResponseAsync(html);
		Assert.That(htmlException.Message, Is.EqualTo("The server returned an error (500)."));

		using var quoted = new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent("\"Already exists\"") };
		var stringException = await ApiException.FromResponseAsync(quoted);
		Assert.That(stringException.Message, Is.EqualTo("Already exists"));
	}

	[Test]
	public void DefaultMessage_CoversCommonStatusCodes()
	{
		Assert.That(ApiException.DefaultMessage(HttpStatusCode.Unauthorized), Is.EqualTo("You must be signed in to perform this action."));
		Assert.That(ApiException.DefaultMessage(HttpStatusCode.Forbidden), Is.EqualTo("You do not have permission to perform this action."));
		Assert.That(ApiException.DefaultMessage(HttpStatusCode.TooManyRequests), Is.EqualTo("Too many requests. Please try again later."));
		Assert.That(ApiException.DefaultMessage(HttpStatusCode.BadGateway), Is.EqualTo("The server returned an error (502)."));
	}
}