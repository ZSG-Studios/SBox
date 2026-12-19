namespace DarkRPNext;

internal sealed partial class PropProtection : Global.IUndoEvents
{
	/// <summary>
	/// Set by BuildAccess (DrnBuildHooks.Install): tells a player their undo skipped objects that are no longer theirs.
	/// Unset in the isolated checks, where the skip is silent.
	/// </summary>
	internal static Action<Connection> UndoKeptForeign { get; set; }

	// Sandbox's undo history is per player and only ever holds what that player created, so an undo can never
	// address someone else's entry. Two things can still go wrong, and both are handled before the stack pops:
	// - An object in the entry has since become someone else's in the ledger, or was bought or handed over (Paid).
	//   It is taken out of the entry and stays; the rest of the entry is undone and the player is told.
	// - A rope would remove someone else's child: the whole entry is vetoed (Entry.Run removes every sibling).
	// Shares never grant undo: a recipient's own undo history never holds the owner's objects.
	void Global.IUndoEvents.OnUndo( UndoEvent e )
	{
		if ( e.Cancelled ) return;
		var kept = KeepForeign( e.Client, e.Objects );
		var rest = kept.Count == 0 ? e.Objects : e.Objects.Where( go => !kept.Contains( go ) ).ToList();
		if ( !CanRemoveUndoGroup( e.Client, rest ) ) e.Cancelled = true;
		else if ( kept.Count > 0 && e.Client is { } client ) UndoKeptForeign?.Invoke( client );
	}

	/// <summary>
	/// The objects of an undo entry that must stay because the ledger no longer gives them to <paramref name="client"/>,
	/// already removed from that client's undo history. Untracked objects (welds, ropes and other tool parts Sandbox
	/// recorded for this player) stay in the entry.
	/// </summary>
	internal HashSet<GameObject> KeepForeign( Connection client, IEnumerable<GameObject> objects )
	{
		var kept = new HashSet<GameObject>();
		if ( !Networking.IsHost || client is null || !Enabled ) return kept;
		var account = (long)client.SteamId;
		foreach ( var go in objects )
		{
			if ( !go.IsValid() || OwnerAccount( go ) is not { } owner ) continue;
			if ( owner == account && !IsPaid( go ) ) continue;
			kept.Add( go );
		}
		if ( kept.Count > 0 && UndoSystem.Current is { } undo )
		{
			var stack = undo.For( account );
			foreach ( var go in kept ) stack.Remove( go );
		}
		return kept;
	}

	/// <summary>
	/// True when <paramref name="actor"/> may undo (remove) <paramref name="target"/> on their own: the ledger records them
	/// as both its creator and its owner, and it was not bought or handed over. Shares never grant this.
	/// </summary>
	internal bool CanUndo( Connection actor, GameObject target ) =>
		Active( actor ) && target.IsValid() && !target.IsDestroyed && target.Scene == Scene
		&& AttributedTo( target, (long)actor.SteamId );

	internal bool CanRemoveUndoGroup( Connection client, IEnumerable<GameObject> roots )
	{
		if ( !Networking.IsHost || ropeAnchors.Count == 0 ) return true;
		// Entry.Run removes every sibling, even if only one reaches the rope.
		// Discover indirect attachments first, then authorize the entire group.
		if ( !RemovalTargets( roots ).Any( go => go.IsValid() && ropeAnchors.ContainsKey( go ) ) ) return true;
		if ( !Scene.IsValid() || Scene.IsDestroyed || Game.ActiveScene != Scene || Get( Scene ) != this
			|| !RpConfig.EnsureLoaded() ) return false;

		return !Enabled || roots.All( root => !root.IsValid() || Can( client, root, PropAction.Delete ) );
	}
}
