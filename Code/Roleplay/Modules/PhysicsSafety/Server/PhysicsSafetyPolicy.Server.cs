using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Reads <c>darkrp/physics-safety.json</c> into <see cref="DrnPhysicsSafetyRules"/>. Every field is optional; a missing
/// file or <c>{}</c> means the defaults (everything on). An unreadable or invalid file never turns protection off: the
/// first load keeps the defaults, a later reload keeps the last good rules. See Docs/Configuration/PhysicsSafety.md.
/// </summary>
internal static class PhysicsSafetyPolicy
{
	internal const string Path = "darkrp/physics-safety.json";

	internal static DrnPhysicsSafetyRules Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a physics safety object." );

		var r = DrnPhysicsSafetyRules.Defaults;
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Duplicate field {field.Name}." );
			r = field.Name switch
			{
				nameof( r.Enabled ) => r with { Enabled = Bool( field ) },
				nameof( r.BlockPropDamage ) => r with { BlockPropDamage = Bool( field ) },
				nameof( r.BlockSpawnedDamage ) => r with { BlockSpawnedDamage = Bool( field ) },
				nameof( r.AllowVehicleDamage ) => r with { AllowVehicleDamage = Bool( field ) },
				nameof( r.ThrowLimit ) => r with { ThrowLimit = Bool( field ) },
				nameof( r.MaxThrowSpeed ) => r with { MaxThrowSpeed = PolicyValidation.Integer( field, 50, 10000 ) },
				nameof( r.FreezeThrowAbove ) => r with { FreezeThrowAbove = PolicyValidation.Integer( field, 0, 50000 ) },
				nameof( r.Ghosting ) => r with { Ghosting = Bool( field ) },
				nameof( r.GhostOnSpawn ) => r with { GhostOnSpawn = Bool( field ) },
				nameof( r.GhostHeld ) => r with { GhostHeld = Bool( field ) },
				nameof( r.GhostHeldRadius ) => r with { GhostHeldRadius = PolicyValidation.Integer( field, 0, 5000 ) },
				nameof( r.AntiPush ) => r with { AntiPush = Bool( field ) },
				nameof( r.PushSpeed ) => r with { PushSpeed = PolicyValidation.Integer( field, 0, 5000 ) },
				nameof( r.AntiSurf ) => r with { AntiSurf = Bool( field ) },
				nameof( r.SurfSpeed ) => r with { SurfSpeed = PolicyValidation.Integer( field, 0, 5000 ) },
				nameof( r.AntiClimb ) => r with { AntiClimb = Bool( field ) },
				nameof( r.ProtectFixtures ) => r with { ProtectFixtures = Bool( field ) },
				nameof( r.Guards ) => r with { Guards = Bool( field ) },
				nameof( r.MaxUnfrozenPerPlayer ) => r with { MaxUnfrozenPerPlayer = PolicyValidation.Integer( field, 0, 10000 ) },
				nameof( r.MaxUnfrozenTotal ) => r with { MaxUnfrozenTotal = PolicyValidation.Integer( field, 0, 100000 ) },
				nameof( r.LagFrameMs ) => r with { LagFrameMs = PolicyValidation.Integer( field, 0, 10000 ) },
				nameof( r.LagFrames ) => r with { LagFrames = PolicyValidation.Integer( field, 1, 600 ) },
				nameof( r.LagAction ) => r with { LagAction = LagAction( field ) },
				nameof( r.CollisionSpamPerSecond ) => r with { CollisionSpamPerSecond = PolicyValidation.Integer( field, 0, 100000 ) },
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
		if ( r.FreezeThrowAbove > 0 && r.FreezeThrowAbove < r.MaxThrowSpeed )
			throw new JsonException( "FreezeThrowAbove must be 0 or at least MaxThrowSpeed." );
		return r;
	}

	private static bool Bool( JsonProperty field ) => field.Value.ValueKind switch
	{
		JsonValueKind.True => true,
		JsonValueKind.False => false,
		_ => throw new JsonException( $"{field.Name} must be true or false." ),
	};

	private static DrnLagAction LagAction( JsonProperty field ) => field.Value.ValueKind == JsonValueKind.String
		? field.Value.GetString() switch
		{
			"Freeze" => DrnLagAction.Freeze,
			"Remove" => DrnLagAction.Remove,
			_ => throw new JsonException( "LagAction must be \"Freeze\" or \"Remove\"." ),
		}
		: throw new JsonException( "LagAction must be \"Freeze\" or \"Remove\"." );

	/// <summary>Read the file. True with the rules on success (missing file = defaults); false with a reason otherwise.</summary>
	internal static bool TryRead( out DrnPhysicsSafetyRules rules, out string error )
	{
		rules = null;
		error = null;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				rules = DrnPhysicsSafetyRules.Defaults;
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
			message = $"{error} Keeping the active rules ({DrnPhysicsSafety.RulesSource}).";
			return false;
		}
		DrnPhysicsSafety.Apply( next );
		DrnPhysicsSafety.RulesSource = FileSystem.Data.FileExists( Path ) ? Path : "defaults (no file)";
		message = $"Prop safety rules loaded from {DrnPhysicsSafety.RulesSource}.";
		return true;
	}

	[ConCmd( "rp_physics_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Validate and reload darkrp/physics-safety.json (prop safety). An invalid file keeps the active rules." )]
	internal static void ReloadCommand()
	{
		if ( !Networking.IsHost ) return;
		var ok = Reload( out var message );
		if ( ok ) Log.Info( $"[drn.physics] {message}" );
		else Log.Warning( $"[drn.physics] {message}" );
	}
}

/// <summary>Loads the prop safety rules when the dedicated host builds its scene.</summary>
internal sealed class PhysicsSafetyStartup : GameObjectSystem<PhysicsSafetyStartup>, ISceneStartup
{
	public PhysicsSafetyStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( Game.IsOnMenu ) return;
		var ok = PhysicsSafetyPolicy.Reload( out var message );
		if ( ok ) Log.Info( $"[drn.physics] {message}" );
		else Log.Warning( $"[drn.physics] {message}" );
	}
}
