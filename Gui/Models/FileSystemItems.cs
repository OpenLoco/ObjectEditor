using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json.Serialization;
using FileLocationKind = Gui.Models.FileLocation;
using OnlineApiEndpointGroupKind = Gui.Models.OnlineApiEndpointGroup;

namespace Gui.Models;

public record FileSystemItem(
	string DisplayName,
	string? FileName, // only available in local mode
	UniqueObjectId? Id, // only available in online-mode
	DateOnly? CreatedDate = null,
	DateOnly? ModifiedDate = null,
	FileLocationKind? FileLocation = null,
	ObjectSource? ObjectSource = null,
	ObjectType? ObjectType = null,
	VehicleType? VehicleType = null,
	ObservableCollection<FileSystemItem>? SubNodes = null)
{
	public uint? DatChecksum { get; init; }

	public ulong? xxHash3 { get; init; }

	/// <summary>
	/// Returns a copy of this item that refers to <paramref name="fileName"/> on disk, refreshing the
	/// created/modified dates from that file. Used after "Save As" so the tab follows the file it wrote
	/// rather than the file it was originally opened from.
	/// </summary>
	public FileSystemItem WithFile(string fileName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

		return this with
		{
			FileName = fileName,
			CreatedDate = DateOnly.FromDateTime(File.GetCreationTimeUtc(fileName)),
			ModifiedDate = DateOnly.FromDateTime(File.GetLastWriteTimeUtc(fileName)),
		};
	}

	[JsonIgnore]
	public bool CanOpen
		=> FileLocation == FileLocationKind.Local
			|| (FileLocation == FileLocationKind.Online
				&& OnlineApiEndpointGroup == OnlineApiEndpointGroupKind.Objects
				&& Id != null
				&& ObjectType != null);

	[JsonIgnore]
	public bool CanDownload
		=> FileLocation == FileLocationKind.Online
			&& Id != null
			&& OnlineApiEndpointGroup is OnlineApiEndpointGroupKind.Objects or OnlineApiEndpointGroupKind.Scenarios;

	[JsonIgnore]
	public bool CanOpenFolder
		=> FileLocation == FileLocationKind.Local && IsLeafNode && !string.IsNullOrEmpty(FileName);

	[JsonIgnore]
	public bool HasContextActions
		=> CanOpenFolder || CanDownload;

	[JsonIgnore]
	public OnlineApiEndpointGroupKind? OnlineApiEndpointGroup { get; init; }

	[JsonIgnore]
	public bool HasChildren
		=> SubNodes != null && SubNodes.Count > 0;

	[JsonIgnore]
	public bool IsLeafNode
		=> !HasChildren;

	[JsonIgnore]
	public string? DisplayIcon
		=> HasChildren ? DisplayName : ObjectSource.ToString();

	[JsonIgnore]
	public string NameComputed
		=> $"{DisplayName}{(SubNodes == null ? string.Empty : $" ({SubNodes.Count})")}"; // nested interpolated string...what have i become

	[JsonIgnore]
	public string NiceObjectSource
		=> ObjectSource switch
		{
			Definitions.ObjectModels.Types.ObjectSource.Custom => "Custom",
			Definitions.ObjectModels.Types.ObjectSource.LocomotionSteam => "Steam",
			Definitions.ObjectModels.Types.ObjectSource.LocomotionGoG => "GoG",
			Definitions.ObjectModels.Types.ObjectSource.OpenLoco => "OpenLoco",
			null => string.Empty,
			_ => throw new NotImplementedException($"Unhandled {nameof(Definitions.ObjectModels.Types.ObjectSource)} value: {ObjectSource}"),
		};

}
