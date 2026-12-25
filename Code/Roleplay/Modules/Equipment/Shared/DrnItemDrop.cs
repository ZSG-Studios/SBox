namespace DarkRPNext;

/// <summary>
/// An item a player dropped into the world (inventory Drop, drag off the Inventory page, or the drop key for the held
/// weapon). Anyone nearby presses Use on it to pick it up; the host checks range and life, claims the drop before it
/// writes and credits the units once. The pickup system (<see cref="DrnWorldPickups"/>) keeps it non-solid to players and
/// despawns old ones. A drop that despawns, is removed or is lost to a restart goes back to the player who dropped it.
/// </summary>
[Title( "DarkRP Next Item Drop" ), Category( "DarkRP Next" ), Icon( "inventory_2" )]
public sealed class DrnItemDrop : Component, Component.IPressable, IDrnSafePickup
{
	/// <summary>Placeholder look for items without any model: a small box.</summary>
	public const string DefaultModel = "models/dev/box.vmdl";

	/// <summary>The product id inside. Set by the host only.</summary>
	[Sync( SyncFlags.FromHost )] public string Product { get; set; } = "";

	/// <summary>Units inside, as everyone sees them. Set by the host only.</summary>
	[Sync( SyncFlags.FromHost )] public int Quantity { get; set; }

	/// <summary>Display name shown on the Use prompt. Set by the host only.</summary>
	[Sync( SyncFlags.FromHost )] public string Label { get; set; } = "";

	/// <summary>Host: true once a pickup, return or expiry has taken the units. Never cleared after a write may have committed.</summary>
	internal bool Taken { get; set; }

	/// <summary>Host: the account the units came from (zero for a dev-session drop).</summary>
	internal long Source { get; set; }

	/// <summary>Host: the session (connection id) that dropped it, for the return on despawn.</summary>
	internal Guid SourceSession { get; set; }

	/// <summary>The id a pickup request names, and the journal reference of the drop and its pickup.</summary>
	public Guid DropId => GameObject.Id;

	/// <summary>Host: the active drop with this id whose units are still unclaimed, or null.</summary>
	internal static DrnItemDrop Find( Scene scene, Guid id ) => id == Guid.Empty || scene is null ? null
		: scene.GetAll<DrnItemDrop>().FirstOrDefault( x => x.IsValid() && x.Active && !x.Taken && x.Quantity > 0
			&& x.GameObject.Id == id );

	/// <summary>Host: raised when prop safety despawns an unclaimed drop, before it is destroyed (GameManager returns it).</summary>
	internal static event Action<DrnItemDrop, string> Expired;

	/// <summary>Host: raised when something else destroys a shown drop whose units are unclaimed.</summary>
	internal static event Action<DrnItemDrop> Removed;

	string IDrnSafePickup.PickupKind => "item:" + Product;

	// Never merge: every drop keeps its own source for the return on despawn.
	bool IDrnSafePickup.TryAbsorb( IDrnSafePickup other ) => false;

	void IDrnSafePickup.OnPickupExpired( string reason )
	{
		if ( !Networking.IsHost || Taken ) return;
		Expired?.Invoke( this, reason );
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		Quantity > 0 ? new Component.IPressable.Tooltip( Quantity > 1 ? $"{Label} ×{Quantity}" : Label, "inventory_2", "Pick up" ) : null;

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && Quantity > 0 && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || Quantity <= 0 || !LocalPresser( e ) ) return false;
		GameManager.RequestItemPickup( DropId );
		return true;
	}

	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}

	/// <summary>Host: build a drop on the ground near <paramref name="at"/>, not yet networked. Its <see cref="DropId"/>
	/// exists now so the journal rows can name it; call <see cref="Publish"/> after the debit, or destroy it if nothing was taken.</summary>
	internal static DrnItemDrop Create( Scene scene, Vector3 at, string product, string label, string model, long source, Guid sourceSession )
	{
		if ( !Networking.IsHost || scene is null || string.IsNullOrEmpty( product ) ) return null;
		var ground = scene.Trace.Ray( at + Vector3.Up * 16f, at + Vector3.Down * 256f )
			.WithoutTags( "player", DrnWorldPickups.PickupTag, DrnWorldPickups.GhostTag ).Run();
		var position = (ground.Hit ? ground.HitPosition : at) + Vector3.Up * 2f;

		var go = scene.CreateObject( false );
		go.Name = "drn_item_drop";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = position;
		go.WorldRotation = Rotation.FromYaw( Game.Random.Float( 0f, 360f ) );
		var renderer = go.Components.Create<ModelRenderer>();
		// The item's registered model wins; otherwise the official model its tile picture was rendered from.
		if ( string.IsNullOrEmpty( model ) && DrnItemModels.For( product )?.Model is { } known ) model = known;
		var custom = !string.IsNullOrEmpty( model ) && model.EndsWith( ".vmdl", StringComparison.Ordinal ) ? Model.Load( model ) : null;
		if ( custom is not null && !custom.IsError )
		{
			renderer.Model = custom;
			// Lowest point on the ground: worn meshes sit at body height and would float.
			var bounds = custom.Bounds;
			// A weapon lies on its side, so its outline shows from above; standing on its grip it is seen end-on.
			if ( model.StartsWith( "weapons/", StringComparison.Ordinal ) )
			{
				var side = Rotation.FromRoll( 90f );
				go.WorldRotation *= side;
				bounds = bounds.Rotate( side );
			}
			go.WorldPosition = position - Vector3.Up * bounds.Mins.z;
		}
		else
		{
			renderer.Model = Model.Load( DefaultModel );
			go.LocalScale = new Vector3( 0.2f, 0.2f, 0.2f );
			renderer.Tint = new Color( 0.85f, 0.72f, 0.45f );
		}
		var box = go.Components.Create<BoxCollider>();
		box.Scale = custom is not null && !custom.IsError ? custom.Bounds.Size : new Vector3( 50f, 50f, 50f );
		if ( custom is not null && !custom.IsError ) box.Center = custom.Bounds.Center;
		var drop = go.Components.Create<DrnItemDrop>();
		drop.Product = product;
		drop.Label = string.IsNullOrWhiteSpace( label ) ? product : label;
		drop.Source = source;
		drop.SourceSession = sourceSession;
		return drop;
	}

	/// <summary>Host: show the drop to everyone and put it under prop safety.</summary>
	internal void Publish( int quantity )
	{
		if ( !Networking.IsHost || !this.IsValid() || quantity <= 0 ) return;
		Quantity = quantity;
		published = true;
		GameObject.Enabled = true;
		GameObject.NetworkSpawn();
		DrnWorldPickups.RegisterPickup( this );
	}

	private bool published;

	/// <summary>Host: a shown drop destroyed with its units unclaimed (remover, admin cleanup, map change).</summary>
	protected override void OnDestroy()
	{
		if ( !Networking.IsHost || !published || Taken || Quantity <= 0 ) return;
		Log.Info( $"[drn.items] item drop {DropId:N} ({Product} x{Quantity}, from {Source}) removed unclaimed" );
		Removed?.Invoke( this );
	}
}
