using DarkRPNext;

public sealed partial class GameManager
{
	private readonly CityBulletinConfig cityBulletin = new();
	private bool cityBulletinLoadAttempted;

	private bool CanReadCityBulletin( Connection owner ) =>
		Application.IsDedicatedServer && Networking.IsHost && ProfileReady( owner )
		&& owner.IsActive && Connection.All.Contains( owner )
		&& RpConfig.Current is { } settings && settings.Enabled( "Characters" ) && settings.Enabled( "Communication" );

	// Core passes this body only to DisplayBulletin (private reader, never a quote receipt).
	partial void ReadCityBulletin( Connection owner, ref string message ) =>
		message = CityBulletinText( owner, false );

	partial void ReadFrenchCityBulletin( Connection owner, ref string message ) =>
		message = CityBulletinText( owner, true );

	private string CityBulletinText( Connection owner, bool french )
	{
		if ( !CanReadCityBulletin( owner ) ) return null;

		var session = sessions[owner.Id];
		if ( !cityBulletinLoadAttempted )
		{
			cityBulletinLoadAttempted = true;
			if ( !cityBulletin.TryReload( out _ ) ) return null;
		}

		return cityBulletin.Enabled && CanReadCityBulletin( owner ) && sessions.GetValueOrDefault( owner.Id ) == session
			? cityBulletin.GetMessage( french ) : null;
	}
}
