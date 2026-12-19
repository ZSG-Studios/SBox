namespace DarkRPNext;

/// <summary>
/// Public server API of Parties for other modules. Host and game thread only; every answer is false or empty when
/// Parties are off, not loaded, or called off the dedicated host. Grants are saved per account, so they hold for
/// offline owners too; each caller decides whether an offline owner still counts.
/// </summary>
internal static class DrnParties
{
	private static GameManager Host => Application.IsDedicatedServer && Networking.IsHost && GameManager.Current is { } m
		&& m.Scene == Game.ActiveScene ? m : null;

	private static PartyBook Book => Host is { } m && m.PartySettings.Enabled ? m.LoadedPartyBook : null;

	/// <summary>
	/// True when <paramref name="owner"/> gives <paramref name="actor"/> every flag in <paramref name="permission"/>:
	/// a direct grant, the owner's friends list, or the party set while both are in one party. False for the owner themself.
	/// Protection asks Physgun and Tool, Property asks Doors, Vehicles asks Vehicles.
	/// </summary>
	internal static bool Allows( long owner, long actor, DrnPartyPermission permission ) =>
		Book is { } book && book.Allows( owner, actor, permission, Host.PartySettings.MembersGetPermissions );

	/// <summary>Every flag <paramref name="owner"/> gives <paramref name="actor"/>.</summary>
	internal static DrnPartyPermission Given( long owner, long actor ) =>
		Book is { } book ? book.Given( owner, actor, Host.PartySettings.MembersGetPermissions ) : DrnPartyPermission.None;

	/// <summary>True when both accounts are in the same party (and are not the same account).</summary>
	internal static bool SameParty( long a, long b ) => Book?.SameParty( a, b ) == true;

	/// <summary>The party id of an account, or null.</summary>
	internal static string PartyOf( long account ) => Book?.PartyOf( account )?.Id;

	/// <summary>The party's name, or null.</summary>
	internal static string PartyName( long account ) => Book?.PartyOf( account )?.Name;

	/// <summary>Every member of the account's party, the account included (empty when not in one). For party chat and HUD.</summary>
	internal static IReadOnlyList<long> MembersOf( long account ) =>
		Book?.PartyOf( account )?.Members.Select( m => m.Account ).ToArray() ?? Array.Empty<long>();
}

/// <summary>Routes host frames to Parties (invite expiry, online changes) and refuses member-on-member damage when friendly fire is off.</summary>
internal sealed class DrnPartySystem : GameObjectSystem<DrnPartySystem>, Component.IDamageable.IEvents
{
	public DrnPartySystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 4, Advance, "Parties" );
	}

	private void Advance()
	{
		try
		{
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceParties();
		}
		catch ( Exception e ) { Log.Warning( $"Party update skipped: {e.Message}" ); }
	}

	public override void Dispose()
	{
		if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.ReleasePartyHooks();
		base.Dispose();
	}

	void Component.IDamageable.IEvents.OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e is null || e.Cancelled || !Networking.IsHost || !Application.IsDedicatedServer || !e.Victim.IsValid() ) return;
		if ( GameManager.Current is not { } manager || manager.Scene != Scene ) return;
		if ( e.Victim.Components.Get<Player>() is not { } victim || victim.Network.Owner is not { } hurt ) return;
		var damage = e.DamageInfo;
		var attacker = damage?.Attacker.IsValid() == true ? damage.Attacker.Root.Components.Get<Player>() : null;
		if ( attacker is null || attacker == victim || attacker.Network.Owner is not { } source ) return;
		if ( manager.PartyDamageAllowed( (long)source.SteamId, (long)hurt.SteamId ) ) return;
		e.Cancelled = true;
		e.AcceptedDamage = 0;
	}
}
