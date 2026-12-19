using DarkRPNext;

public sealed partial class GameManager
{
	private void ShowPropertyDirectory( Connection caller, int page, bool french, int? maximum = null )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !ProfileReady( caller )
			|| !caller.IsActive || !Connection.All.Contains( caller ) || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" )
			|| !ProfileReady( caller ) || sessions[caller.Id] != session ) return;

		var settings = RpConfig.Current;
		var bindings = PropertyBindings.Get( Scene );
		var message = french ? "Annuaire immobilier indisponible." : "Property directory unavailable.";
		if ( settings.Enabled( "Property" ) && bindings is not null )
			message = bindings.DirectoryPage( page, french, maximum ) ?? message;

		if ( ProfileReady( caller ) && sessions[caller.Id] == session && caller.IsActive
			&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( bindings, PropertyBindings.Get( Scene ) ) ) Reply( caller, message );
	}

	private void ShowPropertyInspection( Connection caller, bool? french = null )
	{
		if ( !TryAimAtProperty( caller, out _, out var door, out var price, french, out var title ) ) return;
		var label = PropertyBindings.PriceText( price, french == true );
		Reply( caller, $"{title} ({door.Group.GroupId}) | {label}" );
	}

	private bool TryAimAtProperty( Connection caller, out GameObject target, out PropertyDoorBinding door, out int? price ) =>
		TryAimAtProperty( caller, out target, out door, out price, null, out _ );

	private bool TryAimAtProperty( Connection caller, out GameObject target, out PropertyDoorBinding door, out int? price,
		bool? french, out string title )
	{
		title = null;
		target = null;
		door = default;
		price = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| !Connection.All.Contains( caller ) ) return false;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) ) return false;
		if ( !RpConfig.Current.Enabled( "Property" ) )
		{
			Reply( caller, french == true ? "Les propriétés sont désactivées." : "Property is disabled." );
			return false;
		}

		var player = FindLivePlayer( caller );
		if ( !player.IsValid() || !(player.Health > 0) || !player.Controller.IsValid()
			|| !IsCurrentPlayerData( player.PlayerData, caller ) ) return false;

		var eye = player.EyeTransform;
		if ( !(eye.Position.Distance( player.WorldPosition ) <= 100) ) return false;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		var bindings = PropertyBindings.Get( Scene );
		if ( !hit.Hit || hit.StartedSolid || !(eye.Position.Distance( hit.HitPosition ) <= 110)
			|| bindings is null || !bindings.TryResolve( hit.GameObject, out door, out price, french, out title ) )
		{
			Reply( caller, french == true ? "Visez directement une porte de propriété marquée à proximité." : "Aim directly at a nearby marked property door." );
			return false;
		}

		target = hit.GameObject;
		return true;
	}
}
