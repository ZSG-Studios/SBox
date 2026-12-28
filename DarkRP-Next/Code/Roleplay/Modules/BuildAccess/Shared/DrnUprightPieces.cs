namespace DarkRPNext;

/// <summary>
/// The Structure list's walls are the builder's thin boxes, which lie flat as made, and the catalogue has no upright box.
/// A click on one asks the host to stand the caller's next block of that piece up. Only the turn of that new block
/// changes: every spawn rule has already run, and Building Props spawns the same piece flat.
/// </summary>
internal sealed partial class DrnUprightPieces : GameObjectSystem<DrnUprightPieces>, Global.ISpawnEvents
{
	private const float Patience = 10f; // A first spawn may wait for its material.

	private readonly Dictionary<Connection, (string Id, RealTimeSince Since)> asked = new();

	public DrnUprightPieces( Scene scene ) : base( scene ) { }

	/// <summary>A box a quarter unit thick and at least one unit each way: a wall.</summary>
	internal static bool Stands( string id ) =>
		BuilderCatalog.Find( id ) is { Kind: BuilderCatalog.Shape.Box } piece && piece.Size.x >= 1 && piece.Size.z == 0.25f;

	// Sent just before the spawn request, so the host has it when the block arrives.
	[Rpc.Host]
	internal static void Ask( string id )
	{
#if SERVER
		Remember( Rpc.Caller, id );
#else
		DevAsk( id );
#endif
	}

	private static void Remember( Connection caller, string id )
	{
		if ( caller is null || !Stands( id ) || Game.ActiveScene?.GetSystem<DrnUprightPieces>() is not { } system ) return;
		foreach ( var gone in system.asked.Keys.Where( c => !c.IsActive ).ToList() ) system.asked.Remove( gone );
		system.asked[caller] = (id, 0);
	}

	void Global.ISpawnEvents.OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( !Networking.IsHost || e.Player is null || e.Spawner is not BuilderSpawner block ) return;
		if ( !asked.Remove( e.Player, out var ask ) || ask.Since > Patience || (block.Data ?? "").Split( '|', 2 )[0] != ask.Id ) return;

		// On a wall or ceiling the piece already lies the way it was aimed.
		var up = e.Transform.Rotation.Up;
		if ( up.z < 0.7f ) return;

		foreach ( var go in e.Objects )
		{
			if ( !go.IsValid() || go.GetComponent<ModelRenderer>()?.Model is not { } model ) continue;
			var turned = e.Transform.Rotation * Rotation.FromPitch( 90 );
			var lowest = model.Bounds.Corners.Min( corner => Vector3.Dot( turned * corner, up ) );
			go.WorldTransform = new Transform( e.Transform.Position - up * lowest, turned );
			go.Transform.ClearInterpolation();
		}
	}
}
