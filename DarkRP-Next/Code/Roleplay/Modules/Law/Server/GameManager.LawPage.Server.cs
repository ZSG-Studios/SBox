#if SERVER
using System;
using DarkRPNext;
using System.Linq;

public sealed partial class GameManager
{
	// One page of active laws with their text, for one caller. Read-only.
	private void SendLawPage( Connection caller, int page, Guid token )
	{
		if ( token == Guid.Empty || page is < 1 or > 999 || caller is null || !caller.IsActive || !Application.IsDedicatedServer
			|| !Networking.IsHost || Game.IsOnMenu || !ReferenceEquals( Connection.Find( caller.Id ), caller )
			|| !Connection.All.Contains( caller ) || !ProfileReady( caller ) ) return;
		var session = sessions[caller.Id];
		var time = Time.NowDouble;
		if ( !double.IsFinite( time ) || time < session.NextRequest ) return;
		session.NextRequest = time + 0.25;
		// Laws disabled answers an empty page rather than nothing.
		var enabled = RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Law" );

		var laws = enabled ? activeLaws.ToArray() : [];
		var first = (page - 1) * LawPageSize;
		var rows = laws.Skip( first ).Take( LawPageSize )
			.Select( ( law, offset ) => $"{first + offset + 1}\t{law.Id}\t{ListingField( law.SuggestedText, 512 )}" );
		var payload = string.Join( "\n", rows );

		if ( !ProfileReady( caller ) || !ReferenceEquals( sessions[caller.Id], session ) || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveLawPage( caller.Id, token, page, first + LawPageSize < laws.Length, payload );
	}
}
#endif
