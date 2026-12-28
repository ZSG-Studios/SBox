using DarkRPNext;

// U4-03 job notices (Server APIs): demotion, losing a job, agenda changes and job or city alerts, as one typed client
// event the HUD can tell apart from other replies. Host only: there is no client request. The host sends them from
// GameManager.JobNotice.Server.cs (called by Server's job paths and Government's alerts); the editor dev session sends
// samples from GameManager.JobNotice.Dev.cs (rp_dev_job_notice).
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>A host notice for the local player. Raised once per notice.</summary>
	internal static event Action<DrnJobNotice> JobNoticeReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobNotice( Guid recipient, byte kind, string title, string text, string jobId )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) ) return;
		if ( !Enum.IsDefined( typeof( DrnJobNoticeKind ), kind ) ) return;
		var notice = new DrnJobNotice( (DrnJobNoticeKind)kind, ListingField( title, DrnJobNotice.TitleMax ),
			ListingField( text, DrnJobNotice.TextMax ), ListingField( jobId, DrnJobNotice.JobIdMax ) );
		if ( notice.Title.Length == 0 && notice.Text.Length == 0 ) return;
		JobNoticeReply?.Invoke( notice );
#endif
	}
}
