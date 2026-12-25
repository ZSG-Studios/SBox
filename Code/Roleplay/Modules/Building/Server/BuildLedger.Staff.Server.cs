namespace DarkRPNext;

/// <summary>What kind of object something is to prop protection (Plan.md "Prop protection"). Group ownership is a grant, not a class.</summary>
internal enum DrnPropClass
{
	/// <summary>No owner record.</summary>
	Unowned,
	/// <summary>Map geometry or terrain.</summary>
	World,
	/// <summary>A player pawn or something a player carries.</summary>
	Player,
	/// <summary>A property record object: a door marker or a map instance. Never cleaned up with a player's builds.</summary>
	Property,
	/// <summary>A city fixture locked to the server: staff only.</summary>
	Server,
	/// <summary>A player's build that nobody else here has a saved grant for.</summary>
	Individual,
	/// <summary>A player's build whose owner has a saved grant (player, friends or party) for someone connected.</summary>
	Shared,
	/// <summary>A player's build whose owner has left; frozen, then cleaned up after the grace time.</summary>
	Disconnected,
	/// <summary>Has an owner the ledger does not track: Sandbox's rules only.</summary>
	Untracked
}

internal sealed partial class BuildLedger
{
	/// <summary>Set by BuildAccess (DrnPropStaff): true for a city-locked fixture.</summary>
	internal static Func<GameObject, bool> IsCity { get; set; }

	/// <summary>Set by BuildAccess (DrnPropStaff): true when this account has a grant for someone connected.</summary>
	internal static Func<long, bool> SharesWithSomeone { get; set; }

	/// <summary>Host: the class of <paramref name="target"/>; its root decides.</summary>
	internal DrnPropClass Classify( GameObject target )
	{
		if ( !target.IsValid() || target.IsDestroyed ) return DrnPropClass.Unowned;
		var root = target.Root.IsValid() ? target.Root : target;
		if ( root.Tags.Has( "world" ) || root.GetComponent<Terrain>( true ).IsValid() ) return DrnPropClass.World;
		if ( root.Tags.Has( "player" ) || root.GetComponent<Player>( true ).IsValid() || target.FindPlayer().IsValid() ) return DrnPropClass.Player;
		if ( root.GetComponent<MapInstance>( true ).IsValid() || root.GetComponent<PropertyDoorMarker>( true ).IsValid() ) return DrnPropClass.Property;
		if ( IsCity?.Invoke( root ) == true ) return DrnPropClass.Server;
		if ( Policy( root ) is { } policy )
		{
			if ( departed.Offline( policy.Owner ) ) return DrnPropClass.Disconnected;
			return SharesWithSomeone?.Invoke( policy.Owner ) == true ? DrnPropClass.Shared : DrnPropClass.Individual;
		}
		return root.GetComponent<Ownable>( true ).IsValid() ? DrnPropClass.Untracked : DrnPropClass.Unowned;
	}

	/// <summary>
	/// Host, staff only (the caller checks): give <paramref name="target"/>'s whole root to a connected player. The paid mark
	/// is kept and the previous owner's undo and grants no longer reach it. City, world, player and untracked objects are
	/// never reassigned. Returns the number of objects moved.
	/// </summary>
	internal int Reassign( GameObject target, Connection recipient, out long previous )
	{
		previous = 0;
		if ( !Enabled || !Active( recipient ) || !target.IsValid() || target.IsDestroyed || target.Scene != Scene ) return 0;
		var root = target.Root;
		if ( !root.IsValid() || Protected( root ) || IsCity?.Invoke( root ) == true || OwnerAccount( root ) is not { } owner ) return 0;
		var id = (long)recipient.SteamId;
		if ( owner == id ) return 0;
		previous = owner;

		var moved = 0;
		foreach ( var go in root.GetAllObjects( false ).Append( root ).Distinct().ToArray() )
		{
			if ( Protected( go ) ) continue;
			var changed = false;
			var item = go.GetComponent<Ownable>( true );
			if ( item.IsValid() && policies.TryGetValue( item, out var old ) && old.Owner != id )
			{
				var next = new BuildRecord( id );
				if ( old.Paid ) next.MarkPaid();
				policies[item] = next;
				item.Owner = recipient;
				changed = true;
			}
			if ( spawned.TryGetValue( go, out var creator ) && creator != id )
			{
				spawned[go] = id;
				changed = true;
			}
			if ( changed ) moved++;
		}
		// Bodies frozen for the departed owner come back to life for the new one.
		foreach ( var (body, saved) in frozen.ToArray() )
		{
			if ( saved.Root != root ) continue;
			frozen.Remove( body );
			if ( StillFrozen( body, saved ) ) body.MotionEnabled = true;
		}
		CountsChanged();
		return moved;
	}
}
