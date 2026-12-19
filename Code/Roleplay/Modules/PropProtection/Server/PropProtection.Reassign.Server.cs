namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>
	/// Set by BuildAccess: told when an admin acts on a player's prop through the admin override (not their own,
	/// not paid). BuildAccess writes it to Staff Admin's audit log, throttled. Unset in the isolated suites.
	/// </summary>
	internal static Action<Connection, GameObject, PropAction, long> AdminOverride { get; set; }

	/// <summary>
	/// Host, staff only (the caller checks): give <paramref name="target"/>'s whole root, and every tracked part under
	/// it, to <paramref name="recipient"/>, a connected player. Per-prop shares are dropped; the paid mark is kept, so a
	/// bought object stays undeletable. The previous owner's undo stack no longer reaches it (foreign objects are
	/// pruned). Returns the number of owner records moved, 0 when nothing changed. City fixtures, world, players and
	/// untracked objects are never reassigned.
	/// </summary>
	internal int Reassign( GameObject target, Connection recipient, out long previous )
	{
		previous = 0;
		if ( !Networking.IsHost || !Enabled || !Active( recipient ) || !target.IsValid() || target.IsDestroyed
			|| target.Scene != Scene ) return 0;
		var root = target.Root;
		if ( !root.IsValid() || Protected( root ) || OwnerAccount( root ) is not long owner || owner <= 0 ) return 0;
		var id = (long)recipient.SteamId;
		if ( owner == id ) return 0;
		previous = owner;

		var moved = 0;
		foreach ( var go in root.GetAllObjects( false ) )
		{
			if ( Protected( go ) ) continue;
			var item = go.GetComponent<Ownable>( true );
			if ( item.IsValid() && policies.TryGetValue( item, out var old ) && old.Owner != id )
			{
				var next = new PropPolicy( id );
				if ( old.Paid ) next.MarkPaid();
				policies[item] = next;
				item.Owner = recipient;
				moved++;
			}
			if ( spawned.ContainsKey( go ) ) spawned[go] = id;
		}
		if ( moved > 0 ) CountsChanged();
		return moved;
	}
}
