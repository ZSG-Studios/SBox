public sealed partial class GameManager
{
	internal static void CheckPrivateDelivery( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 801 );
		Connection.All = [local];
		var id = Guid.NewGuid();
		manager.Deliver( local.Id, id );
		var delayed = scene.Ballot.PendingSubmit;
		scene.Ballot.Cancel();
		check( scene.Ballot == null, "dismissed ballot before delayed delivery" );
		var logs = Log.Messages.Count;
		void Reject( string reason )
		{
			delayed( id, "1" );
			check( manager.Votes.Count == 0 && Current.Votes.Count == 0, reason + " blocks captured submission" );
			manager.Deliver( local.Id, Guid.NewGuid() );
			manager.ReceiveReportReply( local.Id, "Private reply" );
			manager.ReceiveStaffMessage( local.Id, "Staff · 702\nPrivate update" );
			foreach ( var target in new[] { scene, Game.ActiveScene }.Distinct() )
			{
				check( target.Ballot == null && Log.Messages.Count == logs, reason + " rejects ballot and fallback" );
				check( DarkRPNext.Client.ReportPanel.Shown == null, reason + " rejects report" );
				check( target.Inbox == null, reason + " rejects staff message" );
			}
		}
		Connection.All = [];
		Reject( "departed local" );
		Connection.All = [local];
		Current = new();
		Reject( "retired manager" );
		Current = manager;
		Game.ActiveScene = new();
		Reject( "stale scene" );
		Game.ActiveScene = scene;
		scene.IsDestroyed = true;
		Reject( "destroyed scene" );
		scene.IsDestroyed = false;
	}
}
