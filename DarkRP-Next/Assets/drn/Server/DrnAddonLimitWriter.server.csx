/// <summary>
/// Safeguard's rules as our staff pages and saved limits use them. Safeguard counts the collisions we report but has no
/// rule name of its own for how many a prop may have, so that one is read and set here.
/// </summary>
public static class DrnSafeguardRules
{
	const string Collisions = "CollisionSpamPerSecond";

	public static void Append( SafeguardHost ledger, List<string> lines )
	{
		ledger.AppendRuleValues( lines );
		lines.Add( Collisions + "=" + ledger.Physics.Rules.CollisionSpamPerSecond );
	}

	public static bool Set( SafeguardHost ledger, string key, int value )
	{
		if ( key != Collisions ) return ledger.SetSavedRule( key, value );
		if ( value < 0 || value > 100000 ) return false;
		ledger.Physics.Rules.CollisionSpamPerSecond = value;
		return true;
	}
}

/// <summary>Writes the server owner's saved limits into Stack's, Blueprint's and Safeguard's own policies.</summary>
public sealed class DrnAddonLimitWriter : GameObjectSystem
{
	System.IDisposable startup;

	// After DrnBuildkit (-90) and the bridge (-80), which give Safeguard the server's settings first.
	public DrnAddonLimitWriter( Scene scene ) : base( scene )
	{
		startup = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -70, Begin, "DarkRP", "Add-on limits" );
	}

	void Begin()
	{
		if ( !Networking.IsHost || Scene != Game.ActiveScene || Scene.IsEditor || Scene.IsDestroyed ) return;
		DrnAddonLimits.Begin();
		// Every frame: a script reload puts the addons' own limits back.
		Stack( StackServerHost.Policy() );
		Blueprint( BlueprintPolicy.Current() );
		if ( !DrnAddonLimits.SafeguardReady( Scene ) ) return;
		var ledger = SafeguardHost.For( Scene );
		if ( ledger.IsValid() && DrnAddonLimits.SafeguardDue( ledger.GameObject ) ) Safeguard( ledger );
	}

	public static void Stack( StackPolicy policy )
	{
		policy.MaxPerStack = DrnAddonLimits.Next( "stack.max_per_stack", policy.MaxPerStack );
		policy.MaxTotalProps = DrnAddonLimits.Next( "stack.max_total_per_player", policy.MaxTotalProps );
		policy.MaxTotalPropsServer = DrnAddonLimits.Next( "stack.max_total_server", policy.MaxTotalPropsServer );
		policy.MaxStacksPerMinute = DrnAddonLimits.Next( "stack.stacks_per_minute", policy.MaxStacksPerMinute );
	}

	public static void Blueprint( BlueprintPolicy policy )
	{
		policy.MaxObjects = DrnAddonLimits.Next( "blueprint.max_objects", policy.MaxObjects );
		policy.MaxTotalObjects = DrnAddonLimits.Next( "blueprint.max_total_objects", policy.MaxTotalObjects );
		policy.MaxChars = DrnAddonLimits.Next( "blueprint.max_chars", policy.MaxChars );
		policy.MaxAreaSize = DrnAddonLimits.Next( "blueprint.max_area_size", policy.MaxAreaSize );
		policy.MaxPasteDistance = DrnAddonLimits.Next( "blueprint.max_paste_distance", policy.MaxPasteDistance );
		policy.PasteCooldown = DrnAddonLimits.Next( "blueprint.paste_cooldown", policy.PasteCooldown );
		policy.CopyCooldown = DrnAddonLimits.Next( "blueprint.copy_cooldown", policy.CopyCooldown );
		policy.MaxRunningPastes = DrnAddonLimits.Next( "blueprint.max_running_pastes", policy.MaxRunningPastes );
		policy.MaxPackages = DrnAddonLimits.Next( "blueprint.max_packages", policy.MaxPackages );
		policy.AllowOriginalPosition = DrnAddonLimits.Next( "blueprint.original_position", policy.AllowOriginalPosition );
	}

	public static void Safeguard( SafeguardHost ledger )
	{
		var lines = new List<string>();
		DrnSafeguardRules.Append( ledger, lines );
		var left = DrnAddonLimits.Rules( lines );
		// Twice: the two throw speeds limit each other, so one may only fit after the other.
		for ( var pass = 0; pass < 2; pass++ )
			foreach ( var rule in left.ToArray() )
				if ( DrnSafeguardRules.Set( ledger, rule.Key, rule.Value ) )
				{
					DrnAddonLimits.Written( rule );
					left.Remove( rule );
				}
		DrnAddonLimits.Refused( left );
	}

	public override void Dispose()
	{
		startup?.Dispose();
		startup = null;
		base.Dispose();
	}
}
