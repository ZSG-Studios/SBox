#if !SERVER
using Sandbox.UI;

namespace DarkRPNext;

// Client half of the host's building refusal reasons. The host picks the reason; this only words it.
public static partial class DrnBuildRefusals
{
	/// <summary>Short English reason for a refusal code, or null for an unknown code.</summary>
	public static string Text( DrnBuildRefusal reason ) => reason switch
	{
		DrnBuildRefusal.BuildingOff => "Building is turned off in this city right now.",
		DrnBuildRefusal.ToolNotApproved => "That tool isn't available in this city.",
		DrnBuildRefusal.SettingInvalid => "A tool setting is out of range. Reset the tool or pick another preset.",
		DrnBuildRefusal.ProhibitedPart => "Refused: it contains a part this city doesn't allow, such as machinery or a weapon.",
		DrnBuildRefusal.PrefabLink => "Refused: the saved creation links to a prefab. Save a plain copy and try again.",
		DrnBuildRefusal.BurstLimit => "You're placing too fast. Wait a moment and try again.",
		DrnBuildRefusal.ModelPolicy => "That model isn't allowed in this city.",
		DrnBuildRefusal.MaterialNotAllowed => "That material isn't allowed in this city. Pick one from the list.",
		DrnBuildRefusal.NotYours => "That belongs to another player.",
		DrnBuildRefusal.CityProperty => "That belongs to the city. Only staff can move or change it.",
		DrnBuildRefusal.Lockdown => "City lockdown: spawning is suspended.",
		DrnBuildRefusal.TooLarge => "That is too big for this city.",
		DrnBuildRefusal.NoFunds => "You can't afford that.",
		DrnBuildRefusal.PropLimit => "You've reached this city's prop limit. Remove something first.",
		DrnBuildRefusal.WireLimit => "Wiring is unavailable.",
		DrnBuildRefusal.ToolJob => "Your job can't use that tool.",
		DrnBuildRefusal.PlayerBuildsOnly => "That tool only works on things players built.",
		DrnBuildRefusal.TurretNotAllowed => "You can't place turrets in this city.",
		_ => null
	};

	static partial void Show( DrnBuildRefusal reason )
	{
		if ( Text( reason ) is not { } text ) return;
		DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Warning, text, key: "build-refusal", icon: "block", seconds: 4 );
	}
}
#endif
