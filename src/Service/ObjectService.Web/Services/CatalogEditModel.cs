using System.ComponentModel.DataAnnotations;
using Definitions.ObjectModels.Types;

namespace ObjectService.Web.Services;

/// <summary>Form model shared by the catalogue metadata edit pages (packs, scenarios and game data).</summary>
public sealed class CatalogEditModel
{
	[Required(ErrorMessage = "Name is required.")]
	public string? Name { get; set; }

	public string? Description { get; set; }
	public DateOnly? CreatedDate { get; set; }
	public DateOnly? ModifiedDate { get; set; }
	public DateOnly UploadedDate { get; set; }
	public ObjectSource ObjectSource { get; set; }
	public string? LicenceId { get; set; }
	public ulong[]? AuthorIds { get; set; }
	public ulong[]? TagIds { get; set; }
	public ulong[]? ObjectIds { get; set; }
	public ulong[]? ScenarioIds { get; set; }
	public ulong[]? PackIds { get; set; }
}