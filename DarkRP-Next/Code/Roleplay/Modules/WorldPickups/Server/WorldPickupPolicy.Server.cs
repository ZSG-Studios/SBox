using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Reads <c>darkrp/physics-safety.json</c> into <see cref="WorldPickupRules"/>. Every field is optional; a missing
/// file or <c>{}</c> means the defaults (pickup handling on). An unreadable or invalid file never turns protection off: the
/// first load keeps the defaults, a later reload keeps the last good rules. See Docs/Configuration/PhysicsSafety.md.
/// </summary>
internal static class WorldPickupPolicy
{
	internal const string Path = "darkrp/physics-safety.json";

	internal static WorldPickupRules Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a physics safety object." );

		var r = WorldPickupRules.Defaults;
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Duplicate field {field.Name}." );
			// Read old operator files without applying Safeguard options or changing pickup settings.
			if ( field.Name is "BlockPropDamage" or "BlockSpawnedDamage" or "AllowVehicleDamage" or "ThrowLimit" or
				"MaxThrowSpeed" or "FreezeThrowAbove" or "Ghosting" or "GhostOnSpawn" or
				"GhostHeld" or "GhostHeldRadius" or "AntiPush" or "PushSpeed" or
				"AntiSurf" or "SurfSpeed" or "AntiClimb" or "ProtectFixtures" or
				"Guards" or "MaxUnfrozenPerPlayer" or "MaxUnfrozenTotal" or "LagFrameMs" or
				"LagFrames" or "LagAction" or "CollisionSpamPerSecond" ) continue;
			r = field.Name switch
			{
				nameof( r.Enabled ) => r with { Enabled = Bool( field ) },
				nameof( r.Pickups ) => r with { Pickups = Bool( field ) },
				nameof( r.PickupLifetime ) => r with { PickupLifetime = PolicyValidation.Integer( field, 0, 86400 ) },
				nameof( r.PickupMergeRadius ) => r with { PickupMergeRadius = PolicyValidation.Integer( field, 0, 2000 ) },
				nameof( r.PickupAreaRadius ) => r with { PickupAreaRadius = PolicyValidation.Integer( field, 0, 10000 ) },
				nameof( r.PickupsPerArea ) => r with { PickupsPerArea = PolicyValidation.Integer( field, 0, 1000 ) },
				nameof( r.MaxPickupsTotal ) => r with { MaxPickupsTotal = PolicyValidation.Integer( field, 0, 10000 ) },
				nameof( r.PickupMaxSpeed ) => r with { PickupMaxSpeed = PolicyValidation.Integer( field, 0, 10000 ) },
				_ => throw new JsonException( $"Unknown field {field.Name}." ),
			};
		}
		return r;
	}

	private static bool Bool( JsonProperty field ) => field.Value.ValueKind switch
	{
		JsonValueKind.True => true,
		JsonValueKind.False => false,
		_ => throw new JsonException( $"{field.Name} must be true or false." ),
	};

	/// <summary>Read the file. True with the rules on success (missing file = defaults); false with a reason otherwise.</summary>
	internal static bool TryRead( out WorldPickupRules rules, out string error )
	{
		rules = null;
		error = null;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				rules = WorldPickupRules.Defaults;
				return true;
			}
			var json = data.ReadAllText( Path );
			if ( json is null ) { error = $"Cannot read {Path}."; return false; }
			rules = Parse( json );
			return true;
		}
		catch ( JsonException e )
		{
			error = $"Invalid {Path}: {e.Message} See Docs/Configuration/PhysicsSafety.md.";
			return false;
		}
		catch ( Exception )
		{
			error = $"Cannot read {Path}.";
			return false;
		}
	}

	/// <summary>Host: read and publish. A failure keeps the rules already active (the defaults on first load).</summary>
	internal static bool Reload( out string message )
	{
		if ( !TryRead( out var next, out var error ) )
		{
			message = $"{error} Keeping the active rules ({DrnWorldPickups.RulesSource}).";
			return false;
		}
		DrnWorldPickups.Apply( next );
		DrnWorldPickups.RulesSource = FileSystem.Data.FileExists( Path ) ? Path : "defaults (no file)";
		message = $"Pickup rules loaded from {DrnWorldPickups.RulesSource}.";
		return true;
	}

	[ConCmd( "rp_pickups_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Validate and reload darkrp/physics-safety.json (pickup handling). An invalid file keeps the active rules." )]
	internal static void ReloadCommand()
	{
		if ( !Networking.IsHost ) return;
		var ok = Reload( out var message );
		if ( ok ) Log.Info( $"[drn.pickups] {message}" );
		else Log.Warning( $"[drn.pickups] {message}" );
	}
}

/// <summary>Loads the world pickup rules when the dedicated host builds its scene.</summary>
internal sealed class WorldPickupStartup : GameObjectSystem<WorldPickupStartup>, ISceneStartup
{
	public WorldPickupStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( Game.IsOnMenu ) return;
		var ok = WorldPickupPolicy.Reload( out var message );
		if ( ok ) Log.Info( $"[drn.pickups] {message}" );
		else Log.Warning( $"[drn.pickups] {message}" );
	}
}
