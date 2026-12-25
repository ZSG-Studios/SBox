public sealed partial class GameManager
{
#if !SERVER
	private sealed record JobTitleVisit( object Revision, Connection Owner, Guid Recipient, Guid PawnId,
		string English, string French )
	{
		internal bool IsCurrent( GameManager manager ) => ReferenceEquals( Revision, LocalJobRevision )
			&& ReferenceEquals( Owner, Connection.Local ) && manager.HasLocalRecipient( Recipient );
	}

	private JobTitleVisit pendingJobTitle;
	private JobTitleVisit jobTitleVisit;
	// Weak: whatever holds the manager after its scene must not keep the pawn, and through it that scene.
	private System.WeakReference<Player> jobTitlePawnRef;
	private Player jobTitlePawn
	{
		get => jobTitlePawnRef is { } held && held.TryGetTarget( out var value ) ? value : null;
		set => jobTitlePawnRef = value is null ? null : new( value );
	}

	internal static string LocalJobTitle => Current?.ReadLocalJobTitle();

	// Private host replies are for joined clients only, except to the editor host in a dev session
	// (GameManager.DevSession implements the hook; without it the host always ignores them).
	private static bool HostIgnoresOwnReplies
	{
		get
		{
			var dev = false;
			DevSessionActive( ref dev );
			return Networking.IsHost && !dev;
		}
	}

	static partial void DevSessionActive( ref bool active );

	private string ReadLocalJobTitle()
	{
		var pawn = Player.FindLocalPlayer();
		var owned = !HostIgnoresOwnReplies && pawn.IsValid() && !pawn.GameObject.IsDestroyed && pawn.Scene == Scene
			&& ReferenceEquals( pawn.Network.Owner, Connection.Local );

		// A spawn notice can precede Player.OnStart. Bind only when that exact local pawn arrives.
		if ( pendingJobTitle is { } pending )
		{
			if ( !pending.IsCurrent( this ) ) pendingJobTitle = null;
			else if ( owned && pawn.GameObject.Id == pending.PawnId )
			{
				jobTitleVisit = pending;
				jobTitlePawn = pawn;
				pendingJobTitle = null;
			}
		}

		if ( jobTitleVisit is not { } visit ) return null;
		if ( !owned || !ReferenceEquals( pawn, jobTitlePawn ) || pawn.GameObject.Id != visit.PawnId || !visit.IsCurrent( this ) )
		{
			jobTitleVisit = null;
			jobTitlePawn = null;
			return null;
		}

		return Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true
			? visit.French : visit.English;
	}
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTitledJobRevision( Guid recipient, Guid pawnId, string english, string french, bool changed )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) ) return;
		ApplyJobTitle( recipient, pawnId, english, french, changed );
#endif
	}

#if !SERVER
	private void ApplyJobTitle( Guid recipient, Guid pawnId, string english, string french, bool changed )
	{
		if ( changed ) LocalJobRevision = new object();
		pendingJobTitle = null;
		if ( pawnId == Guid.Empty || string.IsNullOrWhiteSpace( english ) || string.IsNullOrWhiteSpace( french ) ) return;
		pendingJobTitle = new( LocalJobRevision, Connection.Local, recipient, pawnId, english, french );
		ReadLocalJobTitle();
	}
#endif
}
