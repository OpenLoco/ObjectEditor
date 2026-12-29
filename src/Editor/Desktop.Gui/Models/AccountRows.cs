using Definitions.Database;
using Definitions.DTO;
using System;

namespace Gui.Models;

public sealed class CloudObjectRow(DtoObjectEntry entry)
{
	public DtoObjectEntry Entry { get; } = entry;

	public UniqueObjectId Id => Entry.Id;

	public string Title => string.IsNullOrWhiteSpace(Entry.DisplayName) ? Entry.InternalName : Entry.DisplayName;

	public string ObjectTypeText => Entry.ObjectType.ToString();

	public string ObjectSourceText => Entry.ObjectSource.ToString();

	public string UploadedText => Entry.UploadedDate.ToString("yyyy-MM-dd");

	public string DetailsText => $"{ObjectTypeText}  -  {ObjectSourceText}  -  Uploaded {UploadedText}";
}

public sealed class ObjectPackRow(DtoObjectPackListEntry entry, bool isOwnedByMe, bool canModify)
{
	public DtoObjectPackListEntry Entry { get; } = entry;

	public UniqueObjectId Id => Entry.Id;

	public string Name => Entry.Name;

	public string DescriptionText => string.IsNullOrWhiteSpace(Entry.Description) ? "(no description)" : Entry.Description!;

	public string UploadedText => Entry.UploadedDate.ToString("yyyy-MM-dd");

	public string CountsText => $"{Entry.ObjectCount} objects  -  {Entry.AuthorCount} authors  -  {Entry.TagCount} tags";

	public bool IsOwnedByMe { get; } = isOwnedByMe;

	public bool CanModify { get; } = canModify;

	public string OwnershipText => IsOwnedByMe ? "Owned by you" : "Shared catalogue";
}

public sealed class ScenarioPackRow(DtoScenarioPackListEntry entry, bool isOwnedByMe, bool canModify)
{
	public DtoScenarioPackListEntry Entry { get; } = entry;

	public UniqueObjectId Id => Entry.Id;

	public string Name => Entry.Name;

	public string DescriptionText => string.IsNullOrWhiteSpace(Entry.Description) ? "(no description)" : Entry.Description!;

	public string UploadedText => Entry.UploadedDate.ToString("yyyy-MM-dd");

	public string CountsText => $"{Entry.FileCount} files  -  {Entry.AuthorCount} authors  -  {Entry.TagCount} tags";

	public bool IsOwnedByMe { get; } = isOwnedByMe;

	public bool CanModify { get; } = canModify;
}
