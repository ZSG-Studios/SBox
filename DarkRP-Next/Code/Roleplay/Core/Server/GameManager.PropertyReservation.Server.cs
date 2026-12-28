#if SERVER
using DarkRPNext;

public sealed partial class GameManager
{
	private bool ActivePropertyHost( Scene scene ) => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Current == this && scene == Scene && scene == Game.ActiveScene
		&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor;

	/// <summary>Silent final aim check inside the title writer. The caller separately verifies
	/// funding and the reservation validates the title, claim and ownership limit.</summary>
	internal bool StillAimingAtProperty( Connection caller, GameObject target, PropertyDoorTitle expected, Profile buyer )
	{
		var scene = Scene;
		if ( !ActivePropertyHost( scene ) || !ProfileReady( caller ) || buyer is null
			|| !ReferenceEquals( target, expected.Target ) || expected.Price is not > 0
			|| expected.Title is not { Owner: null, IsWorld: false } || expected.Door.Group is null
			|| expected.Title.Key != new PropertyKey( expected.Door.Group.MapId, expected.Door.Group.GroupId )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Property" )
			|| !settings.Enabled( "Characters" ) || !settings.Enabled( "Economy" ) || settings.MaxProperties <= 0
			|| !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( expected.Door.Group.MapId ) ) ) return false;

		var id = caller.Id;
		var session = sessions[id];
		var player = FindLivePlayer( caller );
		if ( !player.IsValid() ) return false;
		var data = player.PlayerData;
		var controller = player.Controller;
		var lookup = PropertyTitleLookup.Get( scene );
		var bindings = PropertyBindings.Get( scene );
		var generation = bindings?.PurchaseGeneration;

		bool Ready() => generation is not null && generation == bindings.PurchaseGeneration
			&& ActivePropertyHost( scene ) && ReferenceEquals( settings, RpConfig.Current )
			&& caller.Id == id && ReferenceEquals( Connection.Find( id ), caller ) && Connection.All.Contains( caller )
			&& sessions.GetValueOrDefault( id ) == session && ProfileReady( caller )
			&& ReferenceEquals( Accounts.Get( id ), buyer )
			&& player.IsValid() && player.Health > 0 && FindLivePlayer( caller ) == player
			&& controller.IsValid() && player.Controller == controller
			&& player.PlayerData == data && IsCurrentPlayerData( data, caller )
			&& PropertyTitleLookup.Get( scene ) == lookup && PropertyBindings.Get( scene ) == bindings
			&& target.IsValid() && !target.IsDestroyed && target.Scene == scene
			&& bindings.TryResolve( target, out var door, out var price ) && price == expected.Price
			&& ReferenceEquals( door.Group, expected.Door.Group ) && door.DoorKey == expected.Door.DoorKey
			&& generation == bindings.PurchaseGeneration
			&& ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( door.Group.MapId ) );

		if ( lookup is null || bindings is null || !Ready() ) return false;
		var eye = player.EyeTransform;
		var origin = eye.Position;
		var forward = eye.Forward;
		if ( !(origin.Distance( player.WorldPosition ) <= 100) ) return false;
		var hit = scene.Trace.Ray( origin, origin + forward * 110 )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !ReferenceEquals( hit.GameObject, target )
			|| !(origin.Distance( hit.HitPosition ) <= 110) || !Ready() ) return false;

		var current = player.EyeTransform;
		return current.Position == origin && current.Forward == forward && origin.Distance( player.WorldPosition ) <= 100;
	}

	/// <summary>Host preflight only. Dispose the returned hold on every exit.
	/// The balance check reserves no funds and cannot authorize a debit or title change.</summary>
	internal PropertyTitleLookup.VacancyReservation ReserveAimedProperty( Connection caller )
	{
		var scene = Scene;

		if ( !ActivePropertyHost( scene ) || caller is null || !ProfileReady( caller )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Property" )
			|| !settings.Enabled( "Characters" ) || !settings.Enabled( "Economy" )
			|| settings.MaxProperties <= 0 ) return null;

		var id = caller.Id;
		var session = sessions[id];
		var buyer = Accounts.Get( id );
		var player = FindLivePlayer( caller );
		if ( buyer is null || !player.IsValid() || !ReferenceEquals( Connection.Find( id ), caller ) ) return null;
		var data = player.PlayerData;
		var controller = player.Controller;
		var lookup = PropertyTitleLookup.Get( scene );
		var bindings = PropertyBindings.Get( scene );
		var generation = bindings?.PurchaseGeneration;

		bool Ready() => generation is not null && generation == bindings.PurchaseGeneration
			&& ActivePropertyHost( scene ) && ReferenceEquals( settings, RpConfig.Current )
			&& caller.Id == id && ReferenceEquals( Connection.Find( id ), caller ) && Connection.All.Contains( caller )
			&& sessions.GetValueOrDefault( id ) == session && ProfileReady( caller )
			&& ReferenceEquals( Accounts.Get( id ), buyer )
			&& player.IsValid() && player.Health > 0 && FindLivePlayer( caller ) == player
			&& controller.IsValid() && player.Controller == controller
			&& player.PlayerData == data && IsCurrentPlayerData( data, caller )
			&& PropertyTitleLookup.Get( scene ) == lookup && PropertyBindings.Get( scene ) == bindings;

		if ( lookup is null || bindings is null
			|| !TryAimAtProperty( caller, out var target, out var door, out var price )
			|| !Ready() || door.Group is null || !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( door.Group.MapId ) )
			|| price is not > 0 || buyer.Balance < price.Value
			|| lookup.Lookup( target, out var observed ) != PropertyLookupStatus.Found
			|| !ReferenceEquals( door.Group, observed.Door.Group ) || door.DoorKey != observed.Door.DoorKey
			|| observed.Price != price || !ReferenceEquals( observed.Target, target ) ) return null;

		var hold = lookup.ReserveVacancy( caller, target, observed );
		if ( hold is null ) return null;
		var accepted = false;
		try
		{
			accepted = hold.IsCurrent( caller, target ) && Ready()
				&& ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( door.Group.MapId ) );
			return accepted ? hold : null;
		}
		finally
		{
			if ( !accepted ) hold.Dispose();
		}
	}
}
#endif
