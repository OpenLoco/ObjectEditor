using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Web;
using ObjectService.Web.Bff;

namespace ObjectService.Web;

/// <summary>
/// Typed client for every Object Service <c>/v2</c> endpoint the frontend uses. Requests are made on
/// behalf of the server-side BFF session: the bearer token never leaves the server and is refreshed
/// transparently once when the API rejects it with 401.
/// </summary>
public sealed class ObjectServiceApiClient(
	HttpClient httpClient,
	BffSessionAccessor sessionAccessor,
	BffAccountService accounts)
{
	private const string V2 = Routes.Prefix;

	// ---- system ----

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
		catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}

	public Task<DtoServerStatus> GetServerStatusAsync(CancellationToken cancellationToken = default)
		=> GetRequiredAsync<DtoServerStatus>(Routes.Prefix + Routes.Server + Routes.Status, cancellationToken);

	public Task<DtoServerDiagnostics> GetServerDiagnosticsAsync(CancellationToken cancellationToken = default)
		=> GetRequiredAsync<DtoServerDiagnostics>(Routes.Prefix + Routes.ServerDiagnostics, cancellationToken);

	// ---- admin server settings (read-only mode, maintenance message) ----

	public Task<DtoServerSettings> GetServerSettingsAsync(CancellationToken cancellationToken = default)
		=> GetRequiredWithSessionAsync<DtoServerSettings>(V2 + Routes.ServerSettings, cancellationToken);

	public Task<DtoServerSettings> UpdateServerSettingsAsync(DtoServerSettingsUpdate request, CancellationToken cancellationToken = default)
		=> PutRequiredAsync<DtoServerSettings>(V2 + Routes.ServerSettings, request, cancellationToken);

	// ---- objects ----

	public Task<IReadOnlyList<DtoObjectEntry>> ListObjectsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoObjectEntry>(V2 + Routes.Objects, cancellationToken);

	public async Task<IReadOnlyList<DtoObjectEntry>> ListMineObjectsAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, $"{V2}{Routes.Objects}{Routes.Mine}"),
			requiresSession: true,
			cancellationToken);
		return await ReadListAsync<DtoObjectEntry>(response, cancellationToken);
	}

	public Task<DtoObjectPostResponse?> GetObjectAsync(UniqueObjectId id, bool includeDatBytes = false, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoObjectPostResponse>(
			$"{V2}{Routes.Objects}/{id}?includeDatBytes={(includeDatBytes ? "true" : "false")}",
			cancellationToken);

	public Task<DtoObjectPostResponse> CreateObjectAsync(DtoObjectPost request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoObjectPostResponse>(V2 + Routes.Objects, request, cancellationToken);

	public Task<DtoObjectPostResponse?> UpdateObjectAsync(UniqueObjectId id, DtoObjectPostResponse request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoObjectPostResponse>($"{V2}{Routes.Objects}/{id}", request, cancellationToken);

	public Task<bool> DeleteObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Objects}/{id}", cancellationToken);

	public Task<DtoObjectImageMetadata?> GetObjectImageMetadataAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoObjectImageMetadata>($"{V2}{Routes.Objects}/{id}{Routes.Images}{Routes.ImageMetadata}", cancellationToken);

	// ---- admin object availability overrides ----

	public Task<IReadOnlyList<DtoObjectAvailability>> ListObjectAvailabilityAsync(CancellationToken cancellationToken = default)
		=> GetAllWithSessionAsync<DtoObjectAvailability>(V2 + Routes.Objects + Routes.Availability, cancellationToken);

	public Task<DtoObjectAvailability?> GetObjectAvailabilityAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalWithSessionAsync<DtoObjectAvailability>($"{V2}{Routes.Objects}{Routes.Availability}/{id}", cancellationToken);

	public Task<DtoObjectAvailability?> SetObjectAvailabilityAsync(UniqueObjectId id, bool? availableOverride, CancellationToken cancellationToken = default)
		=> PutOptionalAsync<DtoObjectAvailability>(
			$"{V2}{Routes.Objects}{Routes.Availability}/{id}",
			new DtoObjectAvailabilityUpdate(availableOverride),
			cancellationToken);

	public async Task<DtoObjectAvailabilityBulkResult> BulkSetObjectAvailabilityAsync(IReadOnlyList<UniqueObjectId> objectIds, bool? availableOverride, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Objects}{Routes.Availability}{Routes.Bulk}", new DtoObjectAvailabilityBulkUpdate(objectIds, availableOverride)),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoObjectAvailabilityBulkResult>(response, cancellationToken);
	}

	// ---- object packs ----

	public Task<IReadOnlyList<DtoObjectPackListEntry>> ListObjectPacksAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoObjectPackListEntry>(V2 + Routes.ObjectPacks, cancellationToken);

	public Task<DtoObjectPackDescriptor?> GetObjectPackDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoObjectPackDescriptor>($"{V2}{Routes.ObjectPacks}/{id}{Routes.Descriptor}", cancellationToken);

	public Task<DtoItemPackEntry> CreateObjectPackAsync(DtoItemPackDescriptor<DtoObjectEntry> request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoItemPackEntry>(V2 + Routes.ObjectPacks, request, cancellationToken);

	public Task<DtoObjectPackDescriptor?> UpdateObjectPackAsync(UniqueObjectId id, DtoObjectPackDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoObjectPackDescriptor>($"{V2}{Routes.ObjectPacks}/{id}", request, cancellationToken);

	public Task<bool> DeleteObjectPackAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.ObjectPacks}/{id}", cancellationToken);

	// ---- scenario packs ----

	public Task<IReadOnlyList<DtoScenarioPackListEntry>> ListScenarioPacksAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoScenarioPackListEntry>(V2 + Routes.ScenarioPacks, cancellationToken);

	public Task<DtoScenarioPackDescriptor?> GetScenarioPackDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoScenarioPackDescriptor>($"{V2}{Routes.ScenarioPacks}/{id}{Routes.Descriptor}", cancellationToken);

	public Task<DtoItemPackDescriptor<DtoScenarioEntry>> CreateScenarioPackAsync(DtoItemPackDescriptor<DtoScenarioEntry> request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoItemPackDescriptor<DtoScenarioEntry>>(V2 + Routes.ScenarioPacks, request, cancellationToken);

	public Task<DtoScenarioPackDescriptor?> UpdateScenarioPackAsync(UniqueObjectId id, DtoScenarioPackDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoScenarioPackDescriptor>($"{V2}{Routes.ScenarioPacks}/{id}", request, cancellationToken);

	public Task<bool> DeleteScenarioPackAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.ScenarioPacks}/{id}", cancellationToken);

	// ---- scenarios ----

	public Task<IReadOnlyList<DtoScenarioListEntry>> ListScenariosAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoScenarioListEntry>(V2 + Routes.Scenarios, cancellationToken);

	public Task<DtoScenarioDescriptor?> GetScenarioAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoScenarioDescriptor>($"{V2}{Routes.Scenarios}/{id}", cancellationToken);

	public Task<DtoScenarioDescriptor?> UpdateScenarioAsync(UniqueObjectId id, DtoScenarioDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoScenarioDescriptor>($"{V2}{Routes.Scenarios}/{id}", request, cancellationToken);

	public Task<bool> DeleteScenarioAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Scenarios}/{id}", cancellationToken);

	// ---- game data files (music, sound effects, tutorials, graphics) ----

	public Task<IReadOnlyList<DtoMusicListEntry>> ListMusicAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoMusicListEntry>(V2 + Routes.Music, cancellationToken);

	public Task<DtoMusicDescriptor?> GetMusicAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoMusicDescriptor>($"{V2}{Routes.Music}/{id}", cancellationToken);

	public Task<DtoMusicDescriptor?> UpdateMusicAsync(UniqueObjectId id, DtoMusicDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoMusicDescriptor>($"{V2}{Routes.Music}/{id}", request, cancellationToken);

	public Task<bool> DeleteMusicAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Music}/{id}", cancellationToken);

	public Task<IReadOnlyList<DtoSoundEffectListEntry>> ListSoundEffectsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoSoundEffectListEntry>(V2 + Routes.SoundEffects, cancellationToken);

	public Task<DtoSoundEffectDescriptor?> GetSoundEffectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoSoundEffectDescriptor>($"{V2}{Routes.SoundEffects}/{id}", cancellationToken);

	public Task<DtoSoundEffectDescriptor?> UpdateSoundEffectAsync(UniqueObjectId id, DtoSoundEffectDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoSoundEffectDescriptor>($"{V2}{Routes.SoundEffects}/{id}", request, cancellationToken);

	public Task<bool> DeleteSoundEffectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.SoundEffects}/{id}", cancellationToken);

	public Task<IReadOnlyList<DtoTutorialListEntry>> ListTutorialsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoTutorialListEntry>(V2 + Routes.Tutorials, cancellationToken);

	public Task<DtoTutorialDescriptor?> GetTutorialAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoTutorialDescriptor>($"{V2}{Routes.Tutorials}/{id}", cancellationToken);

	public Task<DtoTutorialDescriptor?> UpdateTutorialAsync(UniqueObjectId id, DtoTutorialDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoTutorialDescriptor>($"{V2}{Routes.Tutorials}/{id}", request, cancellationToken);

	public Task<bool> DeleteTutorialAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Tutorials}/{id}", cancellationToken);

	public Task<IReadOnlyList<DtoGraphicsListEntry>> ListGraphicsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoGraphicsListEntry>(V2 + Routes.Graphics, cancellationToken);

	public Task<DtoGraphicsDescriptor?> GetGraphicsAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoGraphicsDescriptor>($"{V2}{Routes.Graphics}/{id}", cancellationToken);

	public Task<DtoGraphicsDescriptor?> UpdateGraphicsAsync(UniqueObjectId id, DtoGraphicsDescriptor request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoGraphicsDescriptor>($"{V2}{Routes.Graphics}/{id}", request, cancellationToken);

	public Task<bool> DeleteGraphicsAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Graphics}/{id}", cancellationToken);

	// ---- authors, tags, licences ----

	public Task<IReadOnlyList<DtoAuthorEntry>> ListAuthorsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoAuthorEntry>(V2 + Routes.Authors, cancellationToken);

	public Task<DtoAuthorDescriptor?> GetAuthorDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoAuthorDescriptor>($"{V2}{Routes.Authors}/{id}{Routes.Descriptor}", cancellationToken);

	public Task<DtoAuthorEntry> CreateAuthorAsync(DtoAuthorEntry request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoAuthorEntry>(V2 + Routes.Authors, request, cancellationToken);

	public Task<DtoAuthorEntry?> UpdateAuthorAsync(UniqueObjectId id, DtoAuthorEntry request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoAuthorEntry>($"{V2}{Routes.Authors}/{id}", request, cancellationToken);

	public Task<bool> DeleteAuthorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Authors}/{id}", cancellationToken);

	public Task<IReadOnlyList<DtoTagEntry>> ListTagsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoTagEntry>(V2 + Routes.Tags, cancellationToken);

	public Task<DtoTagDescriptor?> GetTagDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoTagDescriptor>($"{V2}{Routes.Tags}/{id}{Routes.Descriptor}", cancellationToken);

	public Task<DtoTagEntry> CreateTagAsync(DtoTagEntry request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoTagEntry>(V2 + Routes.Tags, request, cancellationToken);

	public Task<DtoTagEntry?> UpdateTagAsync(UniqueObjectId id, DtoTagEntry request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoTagEntry>($"{V2}{Routes.Tags}/{id}", request, cancellationToken);

	public Task<bool> DeleteTagAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Tags}/{id}", cancellationToken);

	public Task<IReadOnlyList<DtoLicenceEntry>> ListLicencesAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoLicenceEntry>(V2 + Routes.Licences, cancellationToken);

	public Task<DtoLicenceDescriptor?> GetLicenceDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoLicenceDescriptor>($"{V2}{Routes.Licences}/{id}{Routes.Descriptor}", cancellationToken);

	public Task<DtoLicenceEntry> CreateLicenceAsync(DtoLicenceEntry request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoLicenceEntry>(V2 + Routes.Licences, request, cancellationToken);

	public Task<DtoLicenceEntry?> UpdateLicenceAsync(UniqueObjectId id, DtoLicenceEntry request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoLicenceEntry>($"{V2}{Routes.Licences}/{id}", request, cancellationToken);

	public Task<bool> DeleteLicenceAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Licences}/{id}", cancellationToken);

	// ---- missing objects ----

	public Task<IReadOnlyList<DtoObjectMissingEntry>> ListMissingObjectsAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoObjectMissingEntry>(V2 + Routes.Objects + Routes.Missing, cancellationToken);

	public Task<DtoObjectMissingEntry?> GetMissingObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoObjectMissingEntry>($"{V2}{Routes.Objects}{Routes.Missing}/{id}", cancellationToken);

	public Task<DtoObjectMissingEntry> CreateMissingObjectAsync(DtoObjectMissingEntry request, CancellationToken cancellationToken = default)
		=> PostAsync<DtoObjectMissingEntry>(V2 + Routes.Objects + Routes.Missing, request, cancellationToken);

	public Task<DtoObjectMissingEntry?> UpdateMissingObjectAsync(UniqueObjectId id, DtoObjectMissingEntry request, CancellationToken cancellationToken = default)
		=> PutAsync<DtoObjectMissingEntry>($"{V2}{Routes.Objects}{Routes.Missing}/{id}", request, cancellationToken);

	public Task<bool> DeleteMissingObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Objects}{Routes.Missing}/{id}", cancellationToken);

	// ---- users, roles and administration ----

	public Task<IReadOnlyList<DtoUserListEntry>> ListUsersAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoUserListEntry>(V2 + Routes.Users, cancellationToken);

	public Task<DtoUserDetailDescriptor?> GetUserDetailAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalAsync<DtoUserDetailDescriptor>($"{V2}{Routes.Users}/{id}{Routes.Detail}", cancellationToken);

	public async Task<DtoUserEntry?> UpdateUserDisplayNameAsync(UniqueObjectId id, string displayName, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Put, $"{V2}{Routes.Users}/{id}", new DtoUserEntry(id, displayName)),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoUserEntry>(response, cancellationToken);
	}

	public Task<bool> DeleteUserAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Users}/{id}", cancellationToken);

	public async Task<DtoUserDetailDescriptor?> ToggleUserRoleAsync(UniqueObjectId id, string role, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{id}{Routes.Roles}", new DtoUserRoleRequest(role)),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	public async Task<DtoUserDetailDescriptor?> ToggleUserClaimAsync(UniqueObjectId id, string claim, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{id}{Routes.ClaimsSubRoute}", new DtoUserClaimRequest(claim)),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	public async Task<DtoUserDetailDescriptor?> ToggleUserLockoutAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{id}{Routes.Lockout}"),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	public async Task<DtoUserDetailDescriptor?> ToggleUserEmailConfirmedAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{id}{Routes.EmailConfirmed}"),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	public async Task<DtoPasswordResetTokenResponse?> GeneratePasswordResetTokenAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{id}{Routes.PasswordReset}"),
			requiresSession: true,
			cancellationToken);
		return await ReadOptionalAsync<DtoPasswordResetTokenResponse>(response, cancellationToken);
	}

	public Task<IReadOnlyList<DtoRoleEntry>> ListRolesAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoRoleEntry>(V2 + Routes.Roles, cancellationToken);

	public Task<DtoRoleDetailDescriptor?> GetRoleDetailAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> GetOptionalWithSessionAsync<DtoRoleDetailDescriptor>($"{V2}{Routes.Roles}/{id}{Routes.Detail}", cancellationToken);

	public Task<DtoRoleDetailDescriptor> CreateRoleAsync(string name, CancellationToken cancellationToken = default)
		=> PostAsync<DtoRoleDetailDescriptor>(V2 + Routes.Roles, new DtoRoleCreateRequest(name), cancellationToken);

	public Task<DtoRoleDetailDescriptor?> RenameRoleAsync(UniqueObjectId id, string name, CancellationToken cancellationToken = default)
		=> PutOptionalAsync<DtoRoleDetailDescriptor>($"{V2}{Routes.Roles}/{id}", new DtoRoleUpdateRequest(name), cancellationToken);

	public Task<bool> DeleteRoleAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
		=> TryDeleteAsync($"{V2}{Routes.Roles}/{id}", cancellationToken);

	public Task<DtoRoleDetailDescriptor> ToggleRoleClaimAsync(UniqueObjectId id, string claim, CancellationToken cancellationToken = default)
		=> PostAsync<DtoRoleDetailDescriptor>($"{V2}{Routes.Roles}/{id}{Routes.ClaimsSubRoute}", new DtoRoleClaimRequest(claim), cancellationToken);

	// ---- external sign-in (OAuth2) and account management ----

	public Task<IReadOnlyList<DtoExternalProviderDescriptor>> GetExternalProvidersAsync(CancellationToken cancellationToken = default)
		=> GetListAsync<DtoExternalProviderDescriptor>(V2 + Routes.IdentityExternalProviders, cancellationToken);

	public async Task<DtoExternalLinkChallenge> CreateExternalLinkChallengeAsync(string provider, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.IdentityExternal}/{Uri.EscapeDataString(provider)}{Routes.Link}"),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoExternalLinkChallenge>(response, cancellationToken);
	}

	public async Task<DtoAccountProviders> GetAccountProvidersAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.IdentityManageProviders),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoAccountProviders>(response, cancellationToken);
	}

	public async Task<bool> UnlinkExternalProviderAsync(string provider, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Delete, $"{V2}{Routes.IdentityManageProviders}/{Uri.EscapeDataString(provider)}"),
			requiresSession: true,
			cancellationToken);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return false;
		}

		await EnsureSuccessAsync(response, cancellationToken);
		return true;
	}

	/// <summary>Downloads the signed-in user's GDPR export. The caller owns and must dispose the response.</summary>
	public Task<HttpResponseMessage> GetAccountExportAsync(CancellationToken cancellationToken = default)
		=> SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.IdentityManageExport),
			requiresSession: true,
			cancellationToken);

	public async Task<DtoCurrentUser> GetCurrentUserAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.IdentityManageMe),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoCurrentUser>(response, cancellationToken);
	}

	public async Task<DtoUserDetailDescriptor> LinkUserAuthorAsync(UniqueObjectId userId, UniqueObjectId authorId, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Post, $"{V2}{Routes.Users}/{userId}{Routes.Authors}/{authorId}"),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	public async Task<DtoUserDetailDescriptor> UnlinkUserAuthorAsync(UniqueObjectId userId, UniqueObjectId authorId, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Delete, $"{V2}{Routes.Users}/{userId}{Routes.Authors}/{authorId}"),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoUserDetailDescriptor>(response, cancellationToken);
	}

	// ---- likes and the signed-in user's own packs ----

	public async Task<DtoObjectLikeState> LikeObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Put, $"{V2}{Routes.Objects}/{id}{Routes.Like}"),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoObjectLikeState>(response, cancellationToken);
	}

	public async Task<DtoObjectLikeState> UnlikeObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Delete, $"{V2}{Routes.Objects}/{id}{Routes.Like}"),
			requiresSession: true,
			cancellationToken);
		return await ReadRequiredAsync<DtoObjectLikeState>(response, cancellationToken);
	}

	public async Task<IReadOnlyList<DtoObjectEntry>> ListLikedObjectsAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.MeLikes),
			requiresSession: true,
			cancellationToken);
		return await ReadListAsync<DtoObjectEntry>(response, cancellationToken);
	}

	public async Task<IReadOnlyList<DtoObjectPackListEntry>> ListMyObjectPacksAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.MeObjectPacks),
			requiresSession: true,
			cancellationToken);
		return await ReadListAsync<DtoObjectPackListEntry>(response, cancellationToken);
	}

	public async Task<IReadOnlyList<DtoScenarioPackListEntry>> ListMyScenarioPacksAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAsync(
			() => JsonRequest(HttpMethod.Get, V2 + Routes.MeScenarioPacks),
			requiresSession: true,
			cancellationToken);
		return await ReadListAsync<DtoScenarioPackListEntry>(response, cancellationToken);
	}

	// ---- raw downloads (used by the same-origin proxy endpoints) ----

	public Task<HttpResponseMessage> GetRawAsync(string pathAndQuery, string? ifNoneMatch, CancellationToken cancellationToken = default)
		=> SendAsync(
			() =>
			{
				var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
				if (!string.IsNullOrEmpty(ifNoneMatch))
				{
					request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
				}

				return request;
			},
			requiresSession: false,
			cancellationToken);

	// ---- transport helpers ----

	private async Task<T> GetRequiredAsync<T>(string uri, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: false, cancellationToken);
		return await ReadRequiredAsync<T>(response, cancellationToken);
	}

	private async Task<T?> GetOptionalAsync<T>(string uri, CancellationToken cancellationToken) where T : class
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: false, cancellationToken);
		return await ReadOptionalAsync<T>(response, cancellationToken);
	}

	private async Task<IReadOnlyList<T>> GetListAsync<T>(string uri, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: false, cancellationToken);
		return await ReadListAsync<T>(response, cancellationToken);
	}

	private async Task<T> PostAsync<T>(string uri, object body, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Post, uri, body), requiresSession: true, cancellationToken);
		return await ReadRequiredAsync<T>(response, cancellationToken);
	}

	private async Task<T?> PutAsync<T>(string uri, object body, CancellationToken cancellationToken) where T : class
		=> await PutOptionalAsync<T>(uri, body, cancellationToken);

	private async Task<T> PutRequiredAsync<T>(string uri, object body, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Put, uri, body), requiresSession: true, cancellationToken);
		return await ReadRequiredAsync<T>(response, cancellationToken);
	}

	private async Task<T?> PutOptionalAsync<T>(string uri, object body, CancellationToken cancellationToken) where T : class
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Put, uri, body), requiresSession: true, cancellationToken);
		return await ReadOptionalAsync<T>(response, cancellationToken);
	}

	private async Task<T> GetRequiredWithSessionAsync<T>(string uri, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: true, cancellationToken);
		return await ReadRequiredAsync<T>(response, cancellationToken);
	}

	private async Task<T?> GetOptionalWithSessionAsync<T>(string uri, CancellationToken cancellationToken) where T : class
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: true, cancellationToken);
		return await ReadOptionalAsync<T>(response, cancellationToken);
	}

	private async Task<IReadOnlyList<T>> GetAllWithSessionAsync<T>(string uri, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Get, uri), requiresSession: true, cancellationToken);
		return await ReadListAsync<T>(response, cancellationToken);
	}

	private async Task<bool> TryDeleteAsync(string uri, CancellationToken cancellationToken)
	{
		using var response = await SendAsync(() => JsonRequest(HttpMethod.Delete, uri), requiresSession: true, cancellationToken);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return false;
		}

		await EnsureSuccessAsync(response, cancellationToken);
		return true;
	}

	private async Task<HttpResponseMessage> SendAsync(
		Func<HttpRequestMessage> requestFactory,
		bool requiresSession,
		CancellationToken cancellationToken)
	{
		var session = await sessionAccessor.GetSessionAsync(cancellationToken);
		if (requiresSession && session is null)
		{
			throw new ApiException(HttpStatusCode.Unauthorized, ApiException.DefaultMessage(HttpStatusCode.Unauthorized));
		}

		var failedAccessToken = session?.AccessToken;
		var response = await SendOnceAsync(requestFactory, failedAccessToken, cancellationToken);
		if (response.StatusCode == HttpStatusCode.Unauthorized && session is not null && !string.IsNullOrEmpty(failedAccessToken))
		{
			response.Dispose();
			response = await accounts.TryRefreshAsync(session, failedAccessToken, cancellationToken)
				? await SendOnceAsync(requestFactory, session.AccessToken, cancellationToken)
				: await SendOnceAsync(requestFactory, failedAccessToken, cancellationToken);
		}

		return response;
	}

	private async Task<HttpResponseMessage> SendOnceAsync(
		Func<HttpRequestMessage> requestFactory,
		string? accessToken,
		CancellationToken cancellationToken)
	{
		var request = requestFactory();
		if (!string.IsNullOrEmpty(accessToken))
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
	}

	private static HttpRequestMessage JsonRequest(HttpMethod method, string uri, object? body = null)
	{
		var request = new HttpRequestMessage(method, uri);
		if (body is not null)
		{
			request.Content = JsonContent.Create(body, body.GetType(), options: JsonDefaults.Web);
		}

		return request;
	}

	private static async Task<T> ReadRequiredAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		await EnsureSuccessAsync(response, cancellationToken);
		return await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Web, cancellationToken)
			?? throw new ApiException(HttpStatusCode.BadGateway, "The API returned an empty or invalid response.");
	}

	private static async Task<T?> ReadOptionalAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) where T : class
	{
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		return await ReadRequiredAsync<T>(response, cancellationToken);
	}

	private static async Task<IReadOnlyList<T>> ReadListAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		await EnsureSuccessAsync(response, cancellationToken);
		return await response.Content.ReadFromJsonAsync<List<T>>(JsonDefaults.Web, cancellationToken) ?? [];
	}

	private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (!response.IsSuccessStatusCode)
		{
			throw await ApiException.FromResponseAsync(response, cancellationToken);
		}
	}
}