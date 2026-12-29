using Definitions;
using Definitions.DTO;
using Microsoft.Extensions.Logging;
using ObjectService;
using System;
using System.IO.Hashing;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Gui.Services;

public enum CloudVersionOutcome
{
	/// <summary>The editor is in guest mode; the edit was not published.</summary>
	NotSignedIn,

	/// <summary>The signed-in user may not edit the source cloud object.</summary>
	NotPermitted,

	/// <summary>Only metadata changed; the DAT content was unchanged so no new version was created.</summary>
	MetadataOnlyUpdated,

	/// <summary>A new object version was uploaded and adopted.</summary>
	NewVersionUploaded,

	/// <summary>The edited DAT content already exists on the server under a different object.</summary>
	ContentAlreadyExists,
}

public sealed record CloudVersionRequest(
	UniqueObjectId SourceObjectId,
	byte[] DatBytes,
	DateOnly CreatedDate,
	DateOnly ModifiedDate,
	ObjectAvailability Availability,
	ulong? SourceXxHash3,
	Func<UniqueObjectId, DtoObjectPostResponse?, DtoObjectPostResponse> BuildMetadata);

public sealed record CloudVersionResult(
	CloudVersionOutcome Outcome,
	UniqueObjectId TargetObjectId,
	DtoObjectPostResponse? Descriptor,
	bool MetadataSynced,
	ulong? XxHash3,
	string? MetadataError = null);

/// <summary>
/// Publishes an edited cloud object back to the Object Service. DAT content is the object identity,
/// so a real edit uploads a new object (owned by the signed-in account) and then copies the edited
/// metadata onto it; identical content reuses the source object so metadata-only edits still work.
/// </summary>
public sealed class CloudObjectVersionPublisher(ApiClient client, AccountSession session, ILogger logger)
{
	public async Task<CloudVersionResult> PublishAsync(CloudVersionRequest request, bool canEditSource, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.DatBytes);

		if (!session.IsSignedIn)
		{
			logger.LogInformation("Skipping cloud upload for object {SourceObjectId}: sign in to upload edited objects.", request.SourceObjectId);
			return new CloudVersionResult(CloudVersionOutcome.NotSignedIn, request.SourceObjectId, null, false, null);
		}

		if (!canEditSource)
		{
			logger.LogInformation("Skipping cloud upload for object {SourceObjectId}: the signed-in account does not have permission to edit this cloud object.", request.SourceObjectId);
			return new CloudVersionResult(CloudVersionOutcome.NotPermitted, request.SourceObjectId, null, false, null);
		}

		var xxHash3 = XxHash3.HashToUInt64(request.DatBytes);
		DtoObjectPostResponse? uploadedDescriptor = null;
		var targetObjectId = request.SourceObjectId;
		var outcome = CloudVersionOutcome.NewVersionUploaded;

		try
		{
			uploadedDescriptor = await client.UploadDatFileDetailedAsync(
				request.DatBytes,
				request.CreatedDate,
				request.ModifiedDate,
				request.Availability,
				cancellationToken).ConfigureAwait(false);
			targetObjectId = uploadedDescriptor.Id;
			logger.LogInformation("Uploaded edited object {SourceObjectId} as new cloud object {TargetObjectId}.", request.SourceObjectId, targetObjectId);
		}
		catch (ObjectServiceApiException ex) when (ex.StatusCode == HttpStatusCode.Accepted)
		{
			if (request.SourceXxHash3 is { } sourceHash && sourceHash != xxHash3)
			{
				logger.LogWarning("Edited object content for {SourceObjectId} already exists on the server as another object; no new version was uploaded.", request.SourceObjectId);
				return new CloudVersionResult(CloudVersionOutcome.ContentAlreadyExists, request.SourceObjectId, null, false, xxHash3);
			}

			logger.LogInformation("Edited DAT content for {SourceObjectId} is unchanged; syncing metadata onto the existing cloud object.", request.SourceObjectId);
			outcome = CloudVersionOutcome.MetadataOnlyUpdated;
			targetObjectId = request.SourceObjectId;
		}

		DtoObjectPostResponse? updatedDescriptor = null;
		string? metadataError = null;
		Exception? metadataException = null;
		try
		{
			var metadata = request.BuildMetadata(targetObjectId, uploadedDescriptor) with { Id = targetObjectId };
			updatedDescriptor = await client.UpdateObjectAsyncDetailed(targetObjectId, metadata, cancellationToken).ConfigureAwait(false);
			if (updatedDescriptor is null)
			{
				metadataError = "The cloud object was not found while syncing metadata.";
				logger.LogWarning("Metadata sync for cloud object {TargetObjectId} returned not found.", targetObjectId);
			}
		}
		catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
		{
			session.HandleUnauthorized();
			metadataError = ex.Message;
			metadataException = ex;
			logger.LogError("Could not sync metadata for cloud object {TargetObjectId}: {Message}", targetObjectId, ex.Message);
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			metadataError = ex.Message;
			metadataException = ex;
			logger.LogError(ex, "Failed to sync metadata for cloud object {TargetObjectId}.", targetObjectId);
		}

		var descriptor = updatedDescriptor ?? uploadedDescriptor;
		if (descriptor is null)
		{
			if (metadataException is not null)
			{
				throw metadataException;
			}

			// Metadata-only update failed with not-found and no upload occurred; surface it to the caller.
			throw new ObjectServiceApiException(HttpStatusCode.NotFound, metadataError ?? "The cloud object was not found.");
		}

		var descriptorXxHash3 = descriptor.DatObjects is { Count: > 0 } datObjects
			? datObjects.First().xxHash3
			: xxHash3;
		return new CloudVersionResult(
			outcome,
			targetObjectId,
			descriptor,
			updatedDescriptor is not null,
			descriptorXxHash3,
			metadataError);
	}
}
