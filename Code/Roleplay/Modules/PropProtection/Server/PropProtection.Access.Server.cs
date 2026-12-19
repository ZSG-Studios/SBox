namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>
	/// Set by BuildAccess: true when a tool mode (type name) is refused on this server. A refused tool is never widened.
	/// Unset (isolated tests, BuildAccess absent) means no tool is widened at all.
	/// </summary>
	internal static Func<string, bool> ToolRefused { get; set; }

	/// <summary>True while <see cref="GrantsAccess"/> asks: grants rules see a tool or context action, not the physgun.</summary>
	[ThreadStatic] private static bool askingForTool;

	/// <summary>
	/// Host: Sandbox refused <paramref name="caller"/> a tool, context-menu or wiring action on <paramref name="target"/>
	/// (owner is someone else, caller is not admin). May the ledger widen it? Yes only for a tracked, unpaid-or-allowed
	/// player prop whose owner's per-prop share, trusted-builder grant, account grant rule (Parties) or Business interior
	/// rule allows it, with the same checks as <see cref="Can"/>. City fixtures are never in the ledger, so they
	/// are never widened; neither is a refused tool. Sandbox does not say which action asks (the same check guards tools,
	/// the C card and wiring), so the grant must cover the strongest: Edit and Delete always, plus Duplicate while the
	/// caller holds the duplicator. Per-prop shares and trusted builders (axis locks, collisions) therefore never widen
	/// Sandbox actions. <paramref name="toolMode"/> is the caller's held ToolMode type name, or null.
	/// </summary>
	internal bool GrantsAccess( Connection caller, GameObject target, string toolMode )
	{
		if ( !Networking.IsHost || caller is null || caller.IsHost || !target.IsValid() || target.IsDestroyed ) return false;
		if ( toolMode is not null && (ToolRefused is not { } refused || refused( toolMode )) ) return false;
		if ( target.FindPlayer().IsValid() || OwnerAccount( target.Root ) is not > 0 ) return false;

		bool granted;
		askingForTool = true;
		try
		{
			granted = Can( caller, target, PropAction.Edit ) && Can( caller, target, PropAction.Delete )
				&& (toolMode != "DuplicatorTool" || Can( caller, target, PropAction.Duplicate ));
		}
		finally { askingForTool = false; }

		if ( granted ) NoteGrant( caller, target.Root, toolMode ?? "edit" );
		return granted;
	}

	// Staff diagnostics: one line per caller, root and tool while the set has room (cleared when full), never per call.
	private static readonly HashSet<(long, GameObject, string)> notedGrants = new();

	private static void NoteGrant( Connection caller, GameObject root, string what )
	{
		if ( notedGrants.Count >= 1024 ) notedGrants.Clear();
		if ( notedGrants.Add( ((long)caller.SteamId, root, what) ) )
			Log.Info( $"Protection: granted {caller.SteamId} {what} on {root.Name}" );
	}
}
