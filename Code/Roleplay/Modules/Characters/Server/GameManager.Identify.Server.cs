public sealed partial class GameManager
{
	private bool HiddenFromIdentify( Session session ) =>
		session.HideFromIdentify ?? characterNamePolicy.HideFromIdentifyByDefault;

	private static bool IdentifyAvailable( bool enabled, int range ) => enabled && range is >= 1 and <= 320;

	private void SendIdentifyPreference( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || Current != this || caller is null ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var scene = Scene;
		if ( !sessions.TryGetValue( recipient, out var session ) || !ReferenceEquals( session.Owner, caller )
			|| !BeginCharacterNameRequest( caller, out _ ) ) return;

		var settings = DarkRPNext.RpConfig.Current;
		bool CurrentReader() => Application.IsDedicatedServer && Networking.IsHost && Current == this
			&& Scene == scene && ProfileReady( caller ) && !Game.IsOnMenu && !scene.IsEditor && caller.IsActive
			&& caller.Id == recipient && caller.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ReferenceEquals( sessions.GetValueOrDefault( recipient ), session ) && ReferenceEquals( session.Owner, caller )
			&& ReferenceEquals( settings, DarkRPNext.RpConfig.Current ) && settings?.Enabled( "Characters" ) == true;
		if ( !CurrentReader() ) return;
		var preference = session.HideFromIdentify;
		var enabled = characterNamePolicy.Enabled;
		var range = characterNamePolicy.IdentifyRange;
		var hiddenByDefault = characterNamePolicy.HideFromIdentifyByDefault;
		var available = IdentifyAvailable( enabled, range );
		var mode = !available ? "unavailable" : preference switch
		{
			true => "hide",
			false => "show",
			null => "default"
		};
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentReader() || preference != session.HideFromIdentify || enabled != characterNamePolicy.Enabled
				|| range != characterNamePolicy.IdentifyRange || hiddenByDefault != characterNamePolicy.HideFromIdentifyByDefault ) return;
			ReceiveIdentifyPreference( recipient, request, mode, available && (preference ?? hiddenByDefault), available ? range : 0 );
		}
	}

	partial void NameVisibility( Connection owner, string mode, ref string message )
	{
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session )
			|| !CurrentNameReader( owner, owner.Id, owner.SteamId.Value, session, Scene, DarkRPNext.RpConfig.Current )
			|| !IdentifyAvailable( characterNamePolicy.Enabled, characterNamePolicy.IdentifyRange ) ) return;

		switch ( mode )
		{
			case "hide": session.HideFromIdentify = true; break;
			case "show": session.HideFromIdentify = false; break;
			case "default":
				session.HideFromIdentify = null;
				message = HiddenFromIdentify( session )
					? "Following the server default. Your RP name is hidden from the player list."
					: "Following the server default. Your RP name is visible in the player list.";
				return;
			case "status": break;
			default: return;
		}

		message = HiddenFromIdentify( session )
			? "Your RP name is hidden from the player list this session."
			: "Your RP name is visible in the player list this session.";
	}

	partial void IdentifyCharacter( Connection owner, ref string message )
	{
		if ( owner is null || !characterNamePolicy.Enabled ) return;
		var recipient = owner.Id;
		var account = owner.SteamId.Value;
		var scene = Scene;
		var settings = DarkRPNext.RpConfig.Current;
		if ( !sessions.TryGetValue( recipient, out var admission ) ) return;
		var range = characterNamePolicy.IdentifyRange;
		var hiddenByDefault = characterNamePolicy.HideFromIdentifyByDefault;
		bool CurrentLookup() => CurrentNameReader( owner, recipient, account, admission, scene, settings )
			&& characterNamePolicy.Enabled && characterNamePolicy.IdentifyRange == range
			&& characterNamePolicy.HideFromIdentifyByDefault == hiddenByDefault;

		if ( !CurrentLookup() ) return;
		var target = NearbyPlayerTarget( owner, range );
		if ( target is null || !CurrentLookup() ) return;

		var targetId = target.Id;
		var targetAccount = target.SteamId.Value;
		if ( targetId == recipient || !sessions.TryGetValue( targetId, out var session )
			|| !CurrentNameReader( target, targetId, targetAccount, session, scene, settings )
			|| HiddenFromIdentify( session ) || characterNames.Get( targetId ) is not { } name ) return;
		message = $"RP name: {name}";
	}

	// Resolve the first hit independently of any name visibility or payment policy.
	private Connection NearbyPlayerTarget( Connection owner, int range )
	{
		if ( range is < 1 or > 320 || !Application.IsDedicatedServer || !ProfileReady( owner )
			|| !owner.IsActive || Scene.IsEditor || Game.IsOnMenu ) return null;

		var player = FindLivePlayer( owner );
		if ( !CurrentNearbyPlayer( player, owner ) ) return null;

		var eye = player.EyeTransform;
		if ( !(eye.Position.Distance( player.WorldPosition ) <= 100) ) return null;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * range )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();

		if ( !hit.Hit || hit.StartedSolid || !(eye.Position.Distance( hit.HitPosition ) <= range)
			|| !hit.GameObject.IsValid() || hit.GameObject.IsDestroyed || hit.GameObject.Scene != Scene ) return null;

		var other = hit.GameObject.Components.Get<Player>( FindMode.Enabled | FindMode.InSelf | FindMode.InAncestors );
		if ( !other.IsValid() || other == player ) return null;
		var target = other.Network.Owner;
		if ( target is null || target.Id == owner.Id || !ProfileReady( target )
			|| !CurrentNearbyPlayer( other, target ) || FindLivePlayer( target ) != other
			|| !CurrentNearbyPlayer( player, owner ) || FindLivePlayer( owner ) != player ) return null;

		return target;
	}

	private bool CurrentNearbyPlayer( Player player, Connection owner ) =>
		player.IsValid() && player.Scene == Scene && player.Health > 0 && player.Controller.IsValid()
		&& owner.IsActive && ReferenceEquals( player.Network.Owner, owner )
		&& IsCurrentPlayerData( player.PlayerData, owner );
}
