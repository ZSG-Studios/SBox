using DarkRPNext;

// NPC posts (Docs/Places.md): Use on a placed business NPC asks the host, which resolves the player from Rpc.Caller and
// checks life, range and line of sight from the player's eye to the NPC before it answers with the screen to open.
// The same host code answers on a dedicated server and for the editor host in the dev session (rp_dev_session 1);
// pages opened from here keep their own host checks for every action.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> npcPostNextRequest = new();

#if !SERVER
	/// <summary>The host accepted Use on an NPC post: its post id and kind, after the screen was asked to open.</summary>
	internal static event Action<string, DrnNpcPostKind> NpcPostOpened;

	/// <summary>The host refused Use on an NPC post, and why.</summary>
	internal static event Action<DrnNpcPostRefusal> NpcPostRefused;
#endif

	/// <summary>Ask the host to open this NPC post for the local player (Use).</summary>
	internal static void RequestNpcPostOpen( Guid post )
	{
		if ( post != Guid.Empty ) Current?.RequestNpcPost( post );
	}

	[Rpc.Host]
	private void RequestNpcPost( Guid post )
	{
		var caller = Rpc.Caller;
		if ( caller is null || !Networking.IsHost ) return;
		var refusal = CheckNpcPost( caller, post, out var found );
		if ( refusal == DrnNpcPostRefusal.Busy || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveNpcPost( caller.Id, post, (byte)(found?.Kind ?? 0), found?.PostId ?? "", (byte)refusal );
	}

	// Host: who may use the post. Runs on a dedicated host and on the editor host in the dev session only.
	private DrnNpcPostRefusal CheckNpcPost( Connection caller, Guid key, out DrnNpcPost post )
	{
		post = null;
		if ( !Application.IsDedicatedServer && !DrnDevSession.Active ) return DrnNpcPostRefusal.Busy;
		var now = RealTime.NowDouble;
		if ( npcPostNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnNpcPostRefusal.Busy;
		npcPostNextRequest[caller.Id] = now + DrnNpcPostRules.RequestInterval;

		var pawn = Scene.GetAll<Player>().FirstOrDefault( p => p.IsValid() && p.Scene == Scene && ReferenceEquals( p.Network.Owner, caller ) );
		if ( pawn is null || !pawn.Active || pawn.Health <= 0 ) return DrnNpcPostRefusal.NotAlive;
		post = DrnNpcPost.Find( Scene, key );
		if ( post is null || post.Scene != Scene || string.IsNullOrEmpty( post.PostId ) ) { post = null; return DrnNpcPostRefusal.Gone; }

		var eye = pawn.EyeTransform.Position;
		var npcFeet = post.WorldPosition;
		if ( !DrnNpcPostRules.InReach( eye, npcFeet ) ) return DrnNpcPostRefusal.TooFar;
		// Line of sight: nothing solid between the eye and the NPC's chest except the NPC itself.
		var at = npcFeet + Vector3.Up * DrnNpcPostRules.ChestHeight;
		var distance = eye.Distance( at );
		var hit = Scene.Trace.Ray( eye, at ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( hit.Hit && hit.Distance < distance - 8f )
		{
			var go = hit.GameObject;
			if ( !go.IsValid() || (go != post.GameObject && !go.IsAncestor( post.GameObject )) ) return DrnNpcPostRefusal.TooFar;
		}
		return DrnNpcPostRefusal.None;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNpcPost( Guid recipient, Guid post, byte kind, string postId, byte refusal )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) ) return;
		if ( refusal != (byte)DrnNpcPostRefusal.None )
		{
			NpcPostRefused?.Invoke( refusal <= (byte)DrnNpcPostRefusal.Gone ? (DrnNpcPostRefusal)refusal : DrnNpcPostRefusal.Gone );
			return;
		}
		if ( !DrnNpcPostRules.ValidKind( kind ) ) return;
		var k = (DrnNpcPostKind)kind;
		if ( !OpenNpcPostScreen( k, post ) ) return;
		NpcPostOpened?.Invoke( postId ?? "", k );
#endif
	}

#if !SERVER
	// Each kind opens a screen that already exists: an M-menu page, or Banking's ATM screen for the teller.
	private bool OpenNpcPostScreen( DrnNpcPostKind kind, Guid post )
	{
		if ( kind == DrnNpcPostKind.Teller )
		{
			// Banking re-checks range on its own desk ATM and answers with AtmOpened.
			if ( DrnNpcPost.Find( Scene, post )?.DeskAtm is not { } desk ) return false;
			RequestAtmOpen( desk.AtmId );
			return true;
		}
		// Permit desks land on City · Permits (UI City 64383d8).
		if ( kind == DrnNpcPostKind.Permits ) return DarkRPNext.Client.DrnCityPage.OpenPermits();
		return DrnNpcPostRules.Page( kind ) is { } page && DarkRPNext.Client.DrnMenu.TryOpenPage( page );
	}
#endif
}
