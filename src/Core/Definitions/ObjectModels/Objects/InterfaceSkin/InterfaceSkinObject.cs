using Definitions.ObjectModels.Graphics;
using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.InterfaceSkin;

public class InterfaceSkinObject : ILocoStruct
{
	public Colour MapTooltipObjectColour { get; set; }
	public Colour MapTooltipCargoColour { get; set; }
	public Colour TooltipColour { get; set; }
	public Colour ErrorColour { get; set; }
	public Colour WindowPlayerColour { get; set; }
	public Colour WindowTitlebarColour { get; set; }
	public Colour WindowColour { get; set; }
	public Colour WindowConstructionColour { get; set; }
	public Colour WindowTerraFormColour { get; set; }
	public Colour WindowMapColour { get; set; }
	public Colour WindowOptionsColour { get; set; }
	public Colour Colour_11 { get; set; } // OpenLoco: colour_11 (upstream unnamed)
	public Colour TopToolbarPrimaryColour { get; set; }
	public Colour TopToolbarSecondaryColour { get; set; }
	public Colour TopToolbarTertiaryColour { get; set; }
	public Colour TopToolbarQuaternaryColour { get; set; }
	public Colour CompanyInfoPanelColour { get; set; }
	public Colour TimePanelColour { get; set; }

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		=> [];
}
