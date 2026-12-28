namespace Dat.Types.Scores;

[Flags]
public enum ScenarioIndexFlags : uint
{
	None = 0,
	Flag0 = 1U << 0,
	Completed = 1U << 1,
	HasPreviewImage = 1U << 2,
}
