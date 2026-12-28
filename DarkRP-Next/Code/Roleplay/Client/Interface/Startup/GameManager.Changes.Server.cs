using System;
using System.Collections.Generic;
using DarkRPNext;
using Sandbox;

public sealed partial class GameManager
{
	// One answer per connection every few seconds: the client asks once per join.
	private const float ChangesPace = 5f;
	private readonly Dictionary<Guid, RealTimeSince> changesAsked = new();

	partial void LeaveChanges( Guid session ) => changesAsked.Remove( session );

	private void ChangesOnHost( Connection caller )
	{
		if ( caller is null || !Networking.IsHost || !Connection.All.Contains( caller ) ) return;
		if ( changesAsked.TryGetValue( caller.Id, out var since ) && since < ChangesPace ) return;
		changesAsked[caller.Id] = 0;

		var notice = DrnChangesNotice.Read( out var error );
		if ( error is not null ) Log.Warning( error );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveChanges( caller.Id, notice?.Id ?? "", notice?.Date ?? "",
				notice is null ? "" : string.Join( "\n", notice.Lines ), notice?.Help ?? "" );
	}
}
