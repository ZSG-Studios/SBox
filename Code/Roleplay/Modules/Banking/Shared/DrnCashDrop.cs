namespace DarkRPNext;

/// <summary>
/// Carried cash dropped where a player was killed. Anyone presses Use on it to collect it; the host checks range and
/// life, claims the drop before it writes, and credits it once. The pickup system (<see cref="DrnWorldPickups"/>) keeps it
/// non-solid to players, merges drops that land close together and despawns old ones (its pickup rules). Cash in a
/// despawned drop is gone, as in classic city roleplay. The amount is public: it is shown on the pickup.
/// </summary>
[Title( "DarkRP Next Cash Drop" ), Category( "DarkRP Next" ), Icon( "payments" )]
public sealed class DrnCashDrop : Component, Component.IPressable, IDrnSafePickup
{
	/// <summary>Assets' banded note stacks (about 10 x 9 x 3.4 units, origin on the floor under the centre).</summary>
	public const string DefaultModel = "models/drn/cash/cash_bundle.vmdl";

	/// <summary>Fallback look if the cash model is missing or failed to compile: a small green box.</summary>
	public const string FallbackModel = "models/dev/box.vmdl";

	/// <summary>Cash in this pickup, as everyone sees it. Set by the host only.</summary>
	[Sync( SyncFlags.FromHost )] public int Amount { get; set; }

	/// <summary>Host: the claim that guards the single credit. Null on clients.</summary>
	internal CashDropClaim Claim { get; private set; }

	/// <summary>Host: the account the cash came from (zero for a dev-session drop). Logged only.</summary>
	internal long Source { get; private set; }

	/// <summary>The id a pickup request names, and the journal reference of the death drop.</summary>
	public Guid DropId => GameObject.Id;

	/// <summary>Host: the active drop with this id whose cash is still unclaimed, or null.</summary>
	internal static DrnCashDrop Find( Scene scene, Guid id ) => id == Guid.Empty || scene is null ? null
		: scene.GetAll<DrnCashDrop>().FirstOrDefault( x => x.IsValid() && x.Active && x.Claim is { Taken: false }
			&& x.GameObject.Id == id );

	string IDrnSafePickup.PickupKind => "cash";

	bool IDrnSafePickup.TryAbsorb( IDrnSafePickup other )
	{
		if ( !Networking.IsHost || other is not DrnCashDrop drop || !drop.IsValid() || Claim is null
			|| !Claim.TryAbsorb( drop.Claim ) ) return false;
		Log.Info( $"[drn.bank] cash drop {drop.DropId:N} (${drop.Amount}) merged into {DropId:N}, now ${Claim.Amount}" );
		Amount = Claim.Amount;
		return true;
	}

	void IDrnSafePickup.OnPickupExpired( string reason )
	{
		if ( !Networking.IsHost || Claim is null || !Claim.TryExpire() ) return;
		Log.Info( $"[drn.bank] cash drop {DropId:N} (${Claim.Amount}, from {Source}) despawned unclaimed: {reason}" );
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		Amount > 0 ? new Component.IPressable.Tooltip( DrnBanking.Money( Amount ), "payments", "Pick up cash" ) : null;

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && Amount > 0 && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || Amount <= 0 || !LocalPresser( e ) ) return false;
		GameManager.RequestCashPickup( DropId );
		return true;
	}

	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}

	/// <summary>Host: build a drop of <paramref name="amount"/> on the ground under <paramref name="at"/>, not yet networked.
	/// Its <see cref="DropId"/> exists now, so the journal row can name it; call <see cref="Publish"/> after the write,
	/// or destroy the object if the write was refused.</summary>
	internal static DrnCashDrop Create( Scene scene, Vector3 at, int amount, long source )
	{
		if ( !Networking.IsHost || scene is null || amount <= 0 ) return null;
		var ground = scene.Trace.Ray( at + Vector3.Up * 16f, at + Vector3.Down * 256f )
			.WithoutTags( "player", DrnWorldPickups.PickupTag ).Run();
		var position = (ground.Hit ? ground.HitPosition : at) + Vector3.Up * 1.5f;

		var go = scene.CreateObject( false );
		go.Name = "drn_cash_drop";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = position;
		go.WorldRotation = Rotation.FromYaw( Game.Random.Float( 0f, 360f ) );
		var model = go.Components.Create<ModelRenderer>();
		var cash = Model.Load( DefaultModel );
		if ( cash is { IsError: false } )
		{
			model.Model = cash;
			var box = go.Components.Create<BoxCollider>();
			box.Scale = cash.Bounds.Size;
			box.Center = cash.Bounds.Center;
		}
		else
		{
			go.LocalScale = new Vector3( 0.24f, 0.12f, 0.05f );
			model.Model = Model.Load( FallbackModel );
			model.Tint = new Color( 0.30f, 0.75f, 0.38f );
			go.Components.Create<BoxCollider>().Scale = new Vector3( 50f, 50f, 50f );
		}
		var drop = go.Components.Create<DrnCashDrop>();
		drop.Claim = new CashDropClaim( amount );
		drop.Amount = amount;
		drop.Source = source;
		return drop;
	}

	// Host: true once shown. An unpublished drop (refused or uncertain death-drop write) was never anyone's cash on the ground.
	private bool published;

	/// <summary>Host: a shown drop destroyed with its cash unclaimed (remover, admin cleanup, map change) is logged, so the
	/// server log accounts for every drop. Pickup, despawn and merge take the claim first, so they are not logged here.</summary>
	protected override void OnDestroy()
	{
		if ( !Networking.IsHost || !published || Claim is null || Claim.Taken || Claim.Amount <= 0 ) return;
		Log.Info( $"[drn.bank] cash drop {DropId:N} (${Claim.Amount}, from {Source}) removed unclaimed" );
	}

	/// <summary>Host: show the drop to everyone and put it under prop safety.</summary>
	internal void Publish()
	{
		if ( !Networking.IsHost || !this.IsValid() ) return;
		published = true;
		GameObject.Enabled = true;
		GameObject.NetworkSpawn();
		DrnWorldPickups.RegisterPickup( this );
	}
}
