using System.Net.Http.Json;
using Definitions.DTO;

namespace ObjectService.Web;

// Minimal typed client used by the Blazor shell to prove connectivity to the Object Service API.
// The full frontend client covering the /v2 endpoints is planned for phase 2.
public class ObjectServiceApiClient(HttpClient httpClient)
{
	public async Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			using var response = await httpClient.GetAsync("/health", cancellationToken);
			return response.IsSuccessStatusCode;
		}
		catch (HttpRequestException)
		{
			return false;
		}
	}

	public Task<DtoServerStatus?> GetServerStatusAsync(CancellationToken cancellationToken = default)
		=> httpClient.GetFromJsonAsync<DtoServerStatus>("/v2/server/status", cancellationToken);
}