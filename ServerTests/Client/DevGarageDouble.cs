// Double for GameManager.Garage.Dev.cs (editor dev session only), which needs the mounted vehicle catalog
// (ResourceLibrary, VehicleModelResource) and, since Settings 6f22dcb, clones a car prefab for take out, park and
// locate. The suite never runs an editor dev session against the garage, so every garage request goes to the host
// path, as it does outside the editor. Calls are counted so a check can see the dev path was asked first.
public sealed partial class GameManager
{
	internal static int DevGarageAsked, DevLocationAsked;
	private bool TryAnswerDevGarage( string action, string id, Guid request ) { DevGarageAsked++; return false; }
	private bool TryAnswerDevLocation( string id, Guid request ) { DevLocationAsked++; return false; }
}
