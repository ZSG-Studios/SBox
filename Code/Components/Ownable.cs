using System.Text.Json.Serialization;

/// <summary>
/// Tracks the current owner of this object.
/// </summary>
public sealed class Ownable : Component
{
	[Sync( SyncFlags.FromHost )]
	private Guid _ownerId { get; set; }

	// Host only. Other components may already be gone when OnDestroy runs.
	internal int SpawnMask;

	internal bool OwnedBy( Guid id ) => _ownerId == id;

	[Property, ReadOnly, JsonIgnore]
	public Connection Owner
	{
		get => Connection.Find( _ownerId );
		internal set
		{
			var id = value?.Id ?? Guid.Empty;
			if ( id == _ownerId ) return;

			var previous = Owner;
			_ownerId = id;
			if ( !Networking.IsHost || SpawnMask == 0 ) return;

			PlayerData.For( previous )?.AdjustSpawnCounts( SpawnMask, -1 );
			PlayerData.For( value )?.AdjustSpawnCounts( SpawnMask, 1 );
		}
	}

	/// <summary>
	/// Sets a gameObject as owned by a connection. If the gameObject already has an Ownable component, it'll just update the owner.
	/// </summary>
	/// <param name="go"></param>
	/// <param name="owner"></param>
	/// <returns></returns>
	public static Ownable Set( GameObject go, Connection owner )
	{
		var ownable = go.GetOrAddComponent<Ownable>();
		ownable.Owner = owner;
		return ownable;
	}

	internal static Dictionary<Guid, int> CountByOwner()
		=> Game.ActiveScene.GetAll<Ownable>().Where( x => x.GameObject.IsRoot ).CountBy( x => x._ownerId ).ToDictionary();

	protected override void OnDestroy()
	{
		if ( Networking.IsHost && SpawnMask != 0 && !Scene.IsDestroyed )
			PlayerData.For( Owner )?.AdjustSpawnCounts( SpawnMask, -1 );
	}

	/// <summary>
	/// When enabled, players can only change objects they own. Host and admins are always exempt.
	/// </summary>
	[Title( "Prop Protection" )]
	[ConVar( "sandbox.ownership.checks", ConVarFlags.Replicated | ConVarFlags.Server | ConVarFlags.GameSetting, Help = "Enforce ownership, players can only interact with their own props." )]
	public static bool OwnershipChecks { get; private set; } = false;

	internal bool CallerHasAccess( Connection caller )
	{
		if ( !OwnershipChecks ) return true;
		if ( Permissions.Has( caller, Permissions.Admin ) ) return true;

		var owner = Owner;
		if ( owner is null || owner == caller ) return true;

		// DarkRP Next patch 0001 (Tools/SandboxCore/patches): host-only, after the rule above refused,
		// listeners may grant access (shares, trusted builders, business staff). They can never revoke.
		if ( !Networking.IsHost || caller is null ) return false;
		var e = new OwnableAccessEvent { Caller = caller, Target = GameObject, Owner = owner };
		Scene?.RunEvent<IOwnableAccessEvents>( x => x.OnAccessDenied( e ) );
		return e.Granted;
	}
}

/// <summary>
/// DarkRP Next patch 0001. Host only: raised when <see cref="Ownable"/>'s ownership rule refused a caller
/// (an owner is set, it is not the caller, the caller is not an admin). Listeners may only grant.
/// </summary>
public interface IOwnableAccessEvents : ISceneEvent<IOwnableAccessEvents>
{
	void OnAccessDenied( OwnableAccessEvent e ) { }
}

/// <summary>
/// DarkRP Next patch 0001. One refused access check; call <see cref="Grant"/> to allow it.
/// </summary>
public sealed class OwnableAccessEvent
{
	public Connection Caller { get; init; }

	/// <summary>The GameObject that carries the <see cref="Ownable"/> (the prop's root).</summary>
	public GameObject Target { get; init; }

	public Connection Owner { get; init; }

	public bool Granted { get; private set; }

	/// <summary>Allow this caller. A grant can't be taken back by another listener.</summary>
	public void Grant() => Granted = true;
}

public static class OwnableExtensions
{
	/// <summary>
	/// Whether a host RPC from <paramref name="caller"/> may change this object. A player and everything
	/// they carry only answers to that player, props follow <see cref="Ownable.OwnershipChecks"/>.
	/// </summary>
	public static bool HasAccess( this GameObject go, Connection caller )
	{
		if ( !go.IsValid() || caller is null ) return false;
		if ( caller.IsHost ) return true;

		if ( go.FindPlayer() is { } player )
			return player.Network.Owner == caller || Permissions.Has( caller, Permissions.Admin );

		var ownable = go.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		return !ownable.IsValid() || ownable.CallerHasAccess( caller );
	}

	/// <summary>
	/// The player this object belongs to. Not the scene root, seats and vehicles parent the player.
	/// </summary>
	public static Player FindPlayer( this GameObject go )
		=> go.Components.Get<Player>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
}
