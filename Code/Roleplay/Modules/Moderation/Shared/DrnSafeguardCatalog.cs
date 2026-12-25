using System.Linq;

namespace DarkRPNext;

/// <summary>One prop safety rule as the staff page shows it. A switch is 0 or 1; <c>Choice</c> names its two values.</summary>
public sealed record DrnSafeguardRule( string Key, string Group, string Label, string Hint, int Min = 0, int Max = 1, string[] Choice = null )
{
	public bool IsSwitch => Choice is null && Min == 0 && Max == 1;
}

/// <summary>
/// The prop safety rules staff may change in play, with Safeguard's own names and ranges. The host refuses anything not
/// listed here, and Safeguard checks the value again. Changes last until the server restarts.
/// </summary>
public static class DrnSafeguardCatalog
{
	public const string Physics = "Physics and movement", Damage = "Damage and throws", Guards = "Guards", Pickups = "Pickups", Sharing = "Sharing limits";

	public static readonly string[] Groups = [Physics, Damage, Guards, Pickups, Sharing];

	public static readonly DrnSafeguardRule[] Rules =
	[
		new( "Enabled", Physics, "All physics rules", "Off also turns off damage blocking, guards and pickup limits." ),
		new( "Ghosting", Physics, "Ghost props", "Lets the two rules below make a prop passable for a while." ),
		new( "GhostOnSpawn", Physics, "Ghost when spawned inside a player", "" ),
		new( "GhostHeld", Physics, "Ghost while held near a player", "" ),
		new( "GhostHeldRadius", Physics, "Held ghost distance (units)", "0 ghosts held props at any distance.", 0, 5000 ),
		new( "AntiPush", Physics, "Stop prop pushing", "Fast props pass through players." ),
		new( "PushSpeed", Physics, "Pushing speed (units/s)", "", 0, 5000 ),
		new( "AntiSurf", Physics, "Stop prop surfing", "A moving prop under a player becomes passable." ),
		new( "SurfSpeed", Physics, "Surfing speed (units/s)", "", 0, 5000 ),
		new( "AntiClimb", Physics, "Stop prop climbing", "A held prop under a player becomes passable." ),
		new( "BlockPropDamage", Damage, "Block prop impact damage", "" ),
		new( "BlockSpawnedDamage", Damage, "Block damage from spawned objects", "Includes explosions." ),
		new( "AllowVehicleDamage", Damage, "Allow crashes by driven vehicles", "" ),
		new( "ProtectFixtures", Damage, "Protect world fixtures", "No damage or physics gun grabs." ),
		new( "ThrowLimit", Damage, "Limit thrown props", "" ),
		new( "MaxThrowSpeed", Damage, "Throw speed cap (units/s)", "Can't be above the freeze speed.", 50, 10000 ),
		new( "FreezeThrowAbove", Damage, "Freeze thrown props above (units/s)", "0 only caps the speed. Otherwise at least the cap.", 0, 50000 ),
		new( "Guards", Guards, "Lag guards", "" ),
		new( "MaxUnfrozenPerPlayer", Guards, "Unfrozen props per player", "0 is no limit.", 0, 10000 ),
		new( "MaxUnfrozenTotal", Guards, "Unfrozen props on the server", "0 is no limit.", 0, 100000 ),
		new( "LagFrameMs", Guards, "Slow frame (ms)", "0 turns the slow frame guard off.", 0, 10000 ),
		new( "LagFrames", Guards, "Slow frames in a row", "", 1, 600 ),
		new( "LagAction", Guards, "When the server lags", "Applies to moving props nobody is holding.", 0, 1, ["Freeze them", "Remove them"] ),
		new( "CollisionSpamPerSecond", Guards, "Collisions a second before a freeze", "0 turns this guard off.", 0, 100000 ),
		new( "Pickups", Pickups, "Manage pickups", "" ),
		new( "PickupLifetime", Pickups, "Pickup lifetime (s)", "0 never expires.", 0, 86400 ),
		new( "PickupMaxSpeed", Pickups, "Pickup speed cap (units/s)", "0 is no cap.", 0, 10000 ),
		new( "PickupMergeRadius", Pickups, "Merge distance (units)", "0 never merges.", 0, 2000 ),
		new( "PickupAreaRadius", Pickups, "Area radius (units)", "0 turns the area limit off.", 0, 10000 ),
		new( "PickupsPerArea", Pickups, "Pickups per area", "0 is no limit.", 0, 1000 ),
		new( "MaxPickupsTotal", Pickups, "Pickups on the server", "0 is no limit.", 0, 10000 ),
		new( "Seconds", Sharing, "Grant duration (s)", "For new and renewed grants. Server settings replace it on reload.", 1, 86400 ),
		new( "Limit", Sharing, "Builders per prop or trust list", "Lowering it removes grants at once; 0 turns sharing off. Server settings replace it on reload.", 0, 64 ),
		new( "LockPicking", Sharing, "Others can pick locks", "With a lockpick or hackpad." )
	];

	public static DrnSafeguardRule Find( string key ) => Rules.FirstOrDefault( r => r.Key == key );
}
