namespace DarkRPNext;

/// <summary>
/// A store shelf showing one product. Staff place shelves near their counter (<c>rp_store_shelf</c>); the host spawns
/// them with the store and keeps the synced name, price and units current. The look-at prompt shows the item name with
/// its price and units left: prices are never drawn floating in the world. Use opens the store (the same request as
/// the counter); the host checks range and line of sight to the counter and prices every sale itself, so the synced
/// values only label the prompt.
/// </summary>
[Title( "DarkRP Next Store Shelf" ), Category( "DarkRP Next" ), Icon( "shelves" )]
public sealed class DrnStoreShelf : Component, Component.IPressable
{
	/// <summary>Shelf model (Assets: 48 wide, 16 deep, 72 tall, origin at floor centre).</summary>
	public const string DefaultModel = "models/drn/store/shelf.vmdl";

	/// <summary>The <see cref="DrnStoreSite.SiteKey"/> of the store this shelf belongs to.</summary>
	[Sync( SyncFlags.FromHost )] public Guid Site { get; set; }
	/// <summary>The product shown here.</summary>
	[Sync( SyncFlags.FromHost )] public string ProductId { get; set; }
	/// <summary>The product's display name.</summary>
	[Sync( SyncFlags.FromHost )] public string ProductName { get; set; }
	/// <summary>Price of one unit now, or 0 while the store doesn't sell it.</summary>
	[Sync( SyncFlags.FromHost )] public int Price { get; set; }
	/// <summary>Units left in a staffed store, or -1 when the NPC sells (no counted stock).</summary>
	[Sync( SyncFlags.FromHost )] public int Stock { get; set; } = -1;

	private DrnStoreSite FindSite() => DrnStoreSite.Find( Scene, Site );

	/// <summary>The prompt's second line for a shelf in this state.</summary>
	public static string Describe( DrnStoreMode mode, int price, int stock )
	{
		if ( mode is DrnStoreMode.Grace or DrnStoreMode.Closed ) return DrnStoreRules.Localize( "shelf", "notSelling", "Not selling right now" );
		if ( price <= 0 ) return mode == DrnStoreMode.Staffed ? DrnStoreRules.Localize( "shelf", "outOfStock", "Out of stock" )
			: DrnStoreRules.Localize( "shelf", "notForSale", "Not for sale here" );
		if ( stock < 0 ) return $"{DrnMoney.Text( price )}";
		return stock == 0 ? DrnStoreRules.Localize( "shelf", "outOfStock", "Out of stock" )
			: $"{DrnMoney.Text( price )} · {stock:N0} {DrnStoreRules.Localize( "shelf", "left", "left" )}";
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		if ( FindSite() is not { } site ) return null;
		var name = string.IsNullOrWhiteSpace( ProductName ) ? ProductId ?? "" : ProductName;
		return new Component.IPressable.Tooltip( name, "shelves", Describe( site.Mode, Price, Stock ) );
	}

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && FindSite() is not null && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || FindSite() is null || !LocalPresser( e ) ) return false;
		GameManager.RequestStoreOpen( Site );
		return true;
	}

	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
