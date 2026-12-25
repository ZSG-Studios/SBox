using DarkRPNext;

// NPC posts (Docs/Places.md): Use on a placed business NPC asks the host, which resolves the player from Rpc.Caller and
// checks life, range and line of sight from the player's eye to the NPC before it answers with the screen to open.
// The same host code answers on a dedicated server and for the editor host in the dev session (rp_dev_session 1);
// pages opened from here keep their own host checks for every action.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> npcPostNextRequest = new();

	// Outfit prefabs can carry the NPC on a disabled child. Configure it before enabling the fixture.
	private const string BusinessNpcFixtureTag = DrnBusinessNpc.FixtureTag;

	private static void SetBusinessNpcFacing( GameObject go, float yaw, bool silent = false )
	{
		if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is not { } npc ) return;
		npc.Yaw = yaw;
		if ( silent ) npc.Greeting = "";
	}

	private static void StopBusinessNpcGreeting( GameObject go )
	{
		if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is not { } npc ) return;
		npc.GreetDistance = 0;
		npc.Greeting = "";
	}

	private static void DisableBusinessNpc( GameObject go )
	{
		if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc ) npc.Enabled = false;
	}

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
#if SERVER
		HandleNpcPost( Rpc.Caller, post );
#else
		DevNpcPost( Rpc.Caller, post );
#endif
	}

	private void HandleNpcPost( Connection caller, Guid post )
	{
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

		var npc = post;
		var eye = pawn.EyeTransform.Position;
		var npcFeet = post.WorldPosition;
		if ( !DrnNpcPostRules.InReach( eye, npcFeet ) ) return DrnNpcPostRefusal.TooFar;
		// Line of sight: nothing solid between the eye and the NPC's chest or face except the NPC itself. Several
		// points across the body, so a thin window bar in line with the middle does not refuse a player who sees them.
		var side = Vector3.Cross( (npcFeet - eye).WithZ( 0 ).Normal, Vector3.Up );
		foreach ( var offset in DrnNpcPostRules.SightOffsets )
		{
			var across = side * offset;
			if ( Sees( across, DrnNpcPostRules.ChestHeight ) || Sees( across, DrnNpcPostRules.FaceHeight ) )
				return DrnNpcPostRefusal.None;
		}
		return DrnNpcPostRefusal.TooFar;

		bool Sees( Vector3 across, float height )
		{
			var at = npcFeet + across + Vector3.Up * height;
			var distance = eye.Distance( at );
			var hit = Scene.Trace.Ray( eye, at ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
			if ( !hit.Hit || hit.Distance >= distance - 8f ) return true;
			var go = hit.GameObject;
			return go.IsValid() && (go == npc.GameObject || go.IsAncestor( npc.GameObject ));
		}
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
