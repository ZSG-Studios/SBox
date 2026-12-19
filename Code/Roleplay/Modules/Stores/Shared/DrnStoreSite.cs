namespace DarkRPNext;

/// <summary>
/// One store: a building's counter spot and facing, where customers stand to use it. The host spawns one per
/// configured site (<c>darkrp/stores/&lt;map&gt;.json</c>, else the built-in list for the map), puts the counter model
/// on it and an NPC clerk behind it, and networks it. Every request names the site by <see cref="SiteKey"/> (its object
/// id) and is checked again on the host. Clients read the synced state only to label prompts; it grants nothing.
/// </summary>
[Title( "DarkRP Next Store Site" ), Category( "DarkRP Next" ), Icon( "storefront" )]
public sealed class DrnStoreSite : Component
{
	/// <summary>Counter model used until a site names another. Assets owns the file.</summary>
	public const string DefaultCounterModel = "models/drn/store/counter.vmdl";
	/// <summary>Stand-in while the counter model is missing: an engine box, never hidden.</summary>
	public const string FallbackCounterModel = "models/dev/box.vmdl";

	/// <summary>Stable site id from config, for example <c>downtown.gun1</c>.</summary>
	[Sync( SyncFlags.FromHost )] public string SiteId { get; set; }
	/// <summary>What this store sells.</summary>
	[Sync( SyncFlags.FromHost )] public DrnStoreKind Kind { get; set; }
	/// <summary>Display name, for example "Downtown Guns".</summary>
	[Sync( SyncFlags.FromHost )] public string Title { get; set; }
	/// <summary>Who serves the store now.</summary>
	[Sync( SyncFlags.FromHost )] public DrnStoreMode Mode { get; set; }
	/// <summary>The markup the NPC clerk sells at now (city or owner), in percent.</summary>
	[Sync( SyncFlags.FromHost )] public int Markup { get; set; } = DrnStoreRules.CityMarkup;
	/// <summary>Sale by trade on this map: how close buyer and seller stand (units) and how long an offer lasts (seconds).
	/// From the store file's TradeDistance and TradeSeconds; the host decides, this is for screens.</summary>
	[Sync( SyncFlags.FromHost )] public int TradeDistance { get; set; } = 200;
	[Sync( SyncFlags.FromHost )] public int TradeSeconds { get; set; } = 60;

	/// <summary>Host only: when the grace period ends (RealTime), while <see cref="Mode"/> is Grace.</summary>
	internal double GraceEnds { get; set; }
	/// <summary>Host only: the business this site belongs to, or null while Business has none for it.</summary>
	internal string BusinessId { get; set; }
	/// <summary>Host only: true for sites the host spawned from config; never saved or cloned.</summary>
	internal bool Spawned { get; set; }

	/// <summary>The id a store request names.</summary>
	public Guid SiteKey => GameObject.Id;

	/// <summary>The display name, or the kind's noun when the site has none.</summary>
	public string DisplayTitle => string.IsNullOrWhiteSpace( Title ) ? DrnStoreRules.KindName( Kind ) : Title;

	/// <summary>Every active store site in <paramref name="scene"/>.</summary>
	public static IEnumerable<DrnStoreSite> In( Scene scene ) =>
		scene is null ? Enumerable.Empty<DrnStoreSite>() : scene.GetAll<DrnStoreSite>().Where( x => x.IsValid() && x.Active );

	/// <summary>The active site with this object id in <paramref name="scene"/>, or null.</summary>
	public static DrnStoreSite Find( Scene scene, Guid id ) =>
		id == Guid.Empty ? null : In( scene ).FirstOrDefault( x => x.GameObject.Id == id );
}

/// <summary>
/// Use on a store's counter or its NPC clerk. Pressing only asks the host to open the store
/// (<see cref="GameManager.RequestStoreOpen"/>); the host checks life, range and line of sight to the counter.
/// The prompt shows the store's name and who serves it; prices live in the store screen and shelf prompts only.
/// </summary>
[Title( "DarkRP Next Store Use" ), Category( "DarkRP Next" ), Icon( "point_of_sale" )]
public sealed class DrnStoreUse : Component, Component.IPressable
{
	/// <summary>The <see cref="DrnStoreSite.SiteKey"/> this counter or clerk serves.</summary>
	[Sync( SyncFlags.FromHost )] public Guid Site { get; set; }

	private DrnStoreSite FindSite() => DrnStoreSite.Find( Scene, Site );

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		if ( FindSite() is not { } site ) return null;
		var action = site.Mode switch
		{
			DrnStoreMode.Staffed => "Ask staff",
			DrnStoreMode.Grace => "Changing shift",
			DrnStoreMode.Closed => "Closed",
			_ => "Shop"
		};
		return new Component.IPressable.Tooltip( site.DisplayTitle, "storefront", action );
	}

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && FindSite() is not null && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || FindSite() is null || !LocalPresser( e ) ) return false;
		GameManager.RequestStoreOpen( Site );
		return true;
	}

	// Only the local player's own controller asks; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
