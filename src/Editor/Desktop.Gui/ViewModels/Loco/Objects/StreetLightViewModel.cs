using Definitions.ObjectModels.Objects.Streetlight;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.BindingList)]
public class StreetLightViewModel(StreetLightObject model)
	: BaseViewModel<StreetLightObject>(model)
{
	public BindingList<uint16_t> DesignedYears { get; init; } = [with(model.DesignedYears)];
}
