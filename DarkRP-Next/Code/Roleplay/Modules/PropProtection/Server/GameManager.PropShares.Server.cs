using DarkRPNext;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double NextShareRead;
		internal int ShareReads;
	}

	// Read only: what the owner has shared on one of their own props, sent to the owner alone. Paced apart from changes,
	// so an open object card never delays an Allow or a Revoke.
	internal void SendPropShares( Connection actor, GameObject target )
	{
		if ( !BuilderReady( actor ) ) return;
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( now >= session.NextShareRead )
		{
			session.NextShareRead = now + 1;
			session.ShareReads = 0;
		}
		if ( session.ShareReads >= 4 ) return;
		session.ShareReads++;
		if ( !target.IsValid() || target.IsDestroyed || target.Scene != Scene || target.FindPlayer().IsValid()
			|| target.GetComponent<Ownable>( true )?.Owner != actor ) return;
		if ( DrnSafeguardBridge.Shares( actor, target ) is not { } rows ) return;
		var wire = string.Join( "\n", rows );
		using ( Rpc.FilterInclude( actor ) )
			PropSharing.ReceiveShares( actor.Id, target.Id, wire );
	}
}
