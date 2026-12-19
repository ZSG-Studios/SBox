public sealed partial class GameManager
{
	partial void DisplayEmoteMenu( Connection owner, string menu, bool french ) =>
		ReplyReader( owner, french ? "Expressions de proximité" : "Nearby text emotes", menu );

	partial void DisplayEventVenue( Connection owner, string venue, bool french ) =>
		ReplyReader( owner, french ? "Lieu de rendez-vous" : "Event venue", venue );

	partial void DisplayCityEvent( Connection owner, string announcement, bool french ) =>
		ReplyReader( owner, french ? "Événement en ville" : "City event", announcement );

	partial void DisplayBulletin( Connection owner, string bulletin, bool french ) =>
		ReplyReader( owner, french ? "Annonce municipale" : "City announcement", bulletin );

	private void ReplyReader( Connection owner, string heading, string body ) =>
		ReplyReader( owner, heading, body, static () => true );

	private void ReplyReader( Connection owner, string heading, string body, Func<bool> current )
	{
		if ( current is null || !ProfileReady( owner ) || !owner.IsActive || !Connection.All.Contains( owner ) ) return;
		var recipient = owner.Id;
		var account = owner.SteamId.Value;
		var admission = sessions[recipient];
		var route = admission.Route;
		var ticket = route.Ticket;
		bool SameReader() => Current == this && owner.IsActive && owner.Id == recipient && owner.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( recipient ), owner ) && Connection.All.Contains( owner )
			&& ProfileReady( owner ) && ReferenceEquals( sessions[recipient], admission )
			&& ReferenceEquals( admission.Route, route ) && route.Ticket == ticket;

		using ( Rpc.FilterInclude( owner ) )
		{
			if ( !SameReader() || !current() || !SameReader() ) return;
			ReceiveReader( recipient, ticket, ReplyStatus( owner ), heading, body );
		}
	}
}
