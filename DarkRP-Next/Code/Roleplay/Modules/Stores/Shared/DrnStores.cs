namespace DarkRPNext;

/// <summary>What a store sells. Each kind maps to item categories (<see cref="DrnStoreRules.Categories"/>); a server
/// owner can list exact product IDs per kind instead (<c>darkrp/stores/&lt;map&gt;.json</c>).</summary>
public enum DrnStoreKind : byte { General, Gun, Hardware, Armour, Car }

/// <summary>Who serves a store right now (Docs/Business-Plan.md section 2, "States").</summary>
public enum DrnStoreMode : byte
{
	/// <summary>Unowned. The NPC clerk sells at the city markup; the markup goes to the city treasury.</summary>
	City,
	/// <summary>Owned, nobody on duty. The NPC clerk sells at the owner's markup; the markup goes to the business account.</summary>
	OwnerAway,
	/// <summary>The owner or an employee is on duty. The NPC has left; staff sell (counter, shelves, trade).</summary>
	Staffed,
	/// <summary>The last staff member left. Nobody sells until the grace period ends and the NPC returns.</summary>
	Grace,
	/// <summary>The business is closed (its owner closed it, or Business can't answer for it). Nobody sells.</summary>
	Closed
}

/// <summary>Why a store request was refused. Sent as a byte; <see cref="DrnStoreRules.Reason"/> gives the English text.</summary>
public enum DrnStoreRefusal : byte
{
	None, Unavailable, Busy, NotAlive, TooFar, Closed, NotListed, Changed, Funds, Capacity, Declined, QuoteExpired, NoPermission, NoStaff, OutOfStock, OutOfBounds, BusinessFunds, NoPermit, NoBuyer
}

/// <summary>One catalogue row as a store shows it: product, display name, price for one unit, holding limit, units held,
/// and units in store stock (-1 when the NPC sells from the catalogue, which has no stock).</summary>
public readonly record struct DrnStoreRow( string ProductId, string Name, int Price, int Limit, int Held, int Stock = -1 );

/// <summary>What the host sends when Use on a store is accepted.</summary>
public sealed record DrnStoreSnapshot( Guid Site, string Title, DrnStoreKind Kind, DrnStoreMode Mode, int Markup,
	IReadOnlyList<DrnStoreRow> Rows );

/// <summary>One product as staff manage it: the shop's base price, the price it sells for while staff serve (the staff
/// price, or the owner markup until one is set), the highest price staff may set, and units in stock.</summary>
public readonly record struct DrnStoreStockRow( string ProductId, string Name, int BasePrice, int Price, int MaxPrice, int Stock );

/// <summary>
/// Pure store rules shared by the host, the editor dev session, the store screen and the test suites: price maths,
/// markup bounds, the NPC handover state machine and the row wire format. No scene, storage or network access.
/// </summary>
public static class DrnStoreRules
{
	/// <summary>Markup on an unowned (city) store, in percent of the base price.</summary>
	public const int CityMarkup = 25;
	/// <summary>Absolute markup bounds any price may use, in percent. The owner's range (0-75 by default, configurable up to
	/// 200 in BusinessPolicy) is enforced by Business when the owner sets it; staff shelf prices use
	/// <see cref="DefaultStaffMaxMarkup"/> from the store file.</summary>
	public const int MinMarkup = 0, MaxMarkup = 200;
	/// <summary>Owner markup default and default ceiling (Business policy), in percent.</summary>
	public const int DefaultOwnerMarkup = 25, DefaultOwnerMax = 75;
	/// <summary>Default ceiling for staff prices: base + this percent.</summary>
	public const int DefaultStaffMaxMarkup = 100;
	/// <summary>Seconds after the last staff member leaves before the NPC clerk returns.</summary>
	public const int DefaultGraceSeconds = 60;
	/// <summary>How close (world units, eye to counter) a customer must be to use a store.</summary>
	public const int UseDistance = 160;
	/// <summary>Most rows one store lists.</summary>
	public const int MaxRows = 48;
	/// <summary>How far from the counter an on-duty staff member can be and still serve (and earn the cut).</summary>
	public const int StaffServeDistance = 600;
	/// <summary>Seconds between store requests from one player.</summary>
	public const double RequestInterval = 0.25;

	/// <summary>A markup is valid when it is a whole percent in [<see cref="MinMarkup"/>, <see cref="MaxMarkup"/>].</summary>
	public static bool ValidMarkup( int markup ) => markup is >= MinMarkup and <= MaxMarkup;

	/// <summary>Clamp an owner's markup into bounds.</summary>
	public static int ClampMarkup( int markup ) => Math.Clamp( markup, MinMarkup, MaxMarkup );

	/// <summary>
	/// Price for one unit: base plus <paramref name="markup"/> percent, the markup rounded up to a whole dollar (the same rule as Business's <c>DrnBusinessRules.WithMarkup</c>).
	/// Null for a non-positive base, a markup out of bounds, or a price that would not fit an int.
	/// </summary>
	public static int? Price( int baseCost, int markup )
	{
		if ( baseCost <= 0 || !ValidMarkup( markup ) ) return null;
		var total = baseCost + MarkupShare( baseCost, markup );
		return total <= int.MaxValue ? (int)total : null;
	}

	/// <summary>The markup part of <see cref="Price"/>, in dollars (0 for an invalid input).</summary>
	public static long MarkupShare( int baseCost, int markup ) =>
		baseCost <= 0 || !ValidMarkup( markup ) ? 0 : ((long)baseCost * markup + 99) / 100;

	/// <summary>True when the NPC clerk is at the counter and sells.</summary>
	public static bool NpcSells( DrnStoreMode mode ) => mode is DrnStoreMode.City or DrnStoreMode.OwnerAway;

	/// <summary>The markup the NPC clerk sells at in <paramref name="mode"/>; null when the NPC does not sell.</summary>
	public static int? NpcMarkup( DrnStoreMode mode, int ownerMarkup ) => mode switch
	{
		DrnStoreMode.City => CityMarkup,
		DrnStoreMode.OwnerAway => ClampMarkup( ownerMarkup ),
		_ => null
	};

	/// <summary>
	/// The next handover state. Staff on duty always win. When the last one leaves a staffed store, a grace period
	/// starts (<paramref name="graceSeconds"/> &lt;= 0 skips it); when it ends the NPC returns, as City when the store is
	/// unowned or OwnerAway when owned. An NPC state follows ownership at once.
	/// </summary>
	public static (DrnStoreMode Mode, double GraceEnds) Next( DrnStoreMode mode, double graceEnds, bool owned, int onDuty,
		double now, double graceSeconds )
	{
		var npc = owned ? DrnStoreMode.OwnerAway : DrnStoreMode.City;
		if ( onDuty > 0 ) return (DrnStoreMode.Staffed, 0);
		return mode switch
		{
			DrnStoreMode.Staffed when graceSeconds > 0 && double.IsFinite( graceSeconds ) => (DrnStoreMode.Grace, now + graceSeconds),
			DrnStoreMode.Grace when !(now >= graceEnds) => (DrnStoreMode.Grace, graceEnds),
			_ => (npc, 0)
		};
	}

	/// <summary>Item categories a kind sells when no product list is configured. Car stores sell vehicle listings instead.</summary>
	public static IReadOnlyList<string> Categories( DrnStoreKind kind ) => kind switch
	{
		DrnStoreKind.Gun => new[] { DrnItemCategories.Weapons },
		DrnStoreKind.Armour => new[] { DrnItemCategories.Armor, DrnItemCategories.Gear },
		DrnStoreKind.Hardware => new[] { DrnItemCategories.Tools, DrnItemCategories.Materials },
		DrnStoreKind.General => new[] { DrnItemCategories.Consumables, DrnItemCategories.Misc },
		_ => Array.Empty<string>()
	};

	/// <summary>
	/// The client's phrase lookup (Game.Language.GetPhrase), set by GameManager on clients; null on the host and in offline
	/// suites, where the English text is used. Keys: drn.stores.{reason,kind,shelf}.&lt;camelCase name&gt; (Localization/en/drn_stores.json).
	/// </summary>
	public static System.Func<string, string> Phrase { get; set; }

	internal static string Localize( string group, string name, string english )
	{
		if ( Phrase is null || string.IsNullOrEmpty( name ) ) return english;
		var key = $"drn.stores.{group}.{char.ToLowerInvariant( name[0] )}{name.Substring( 1 )}";
		var text = Phrase( key );
		return string.IsNullOrEmpty( text ) || text == key ? english : text;
	}

	/// <summary>The English noun for a kind, for titles and prompts.</summary>
	public static string KindName( DrnStoreKind kind ) => Localize( "kind", kind.ToString(), KindEnglish( kind ) );

	private static string KindEnglish( DrnStoreKind kind ) => kind switch
	{
		DrnStoreKind.Gun => "Gun store",
		DrnStoreKind.Hardware => "Hardware store",
		DrnStoreKind.Armour => "Armor store",
		DrnStoreKind.Car => "Car dealer",
		_ => "General store"
	};

	/// <summary>
	/// A trade or restock reply from its key (drn.stores.message.&lt;key&gt;) and values. The host sends the key, the
	/// client words it. "reason" takes a refusal number.
	/// </summary>
	public static string Message( string key, params string[] args )
	{
		args ??= System.Array.Empty<string>();
		if ( key == "reason" )
			return args.Length == 1 && int.TryParse( args[0], out var why ) && why >= 0 && why <= (int)LastRefusal
				? Reason( (DrnStoreRefusal)why ) : Reason( DrnStoreRefusal.Unavailable );
		var english = MessageEnglish( key );
		if ( english.Length == 0 ) return Reason( DrnStoreRefusal.Unavailable );
		var values = new object[4];
		for ( var i = 0; i < values.Length; i++ ) values[i] = i < args.Length ? args[i] : "";
		try { return string.Format( Localize( "message", key, english ), values ); }
		catch ( System.FormatException ) { return string.Format( english, values ); }
	}

	private static string MessageEnglish( string key ) => key switch
	{
		"counterFloor" => "Look at the floor within 3 m where the counter should stand.",
		"counterNotYours" => "Stand inside your building. Only its owner can place the counter of a store founded there.",
		"counterIndoors" => "Place the counter inside your building, in sight of one of its doors.",
		"counterFull" => "This map has no room for another store.",
		"counterPlaced" => "Your counter is placed. It opens in a moment.",
		"standInStore" => "Stand in the store you work at, near its counter.",
		"carsAtCounter" => "Cars are sold at the counter.",
		"tradeStaffedOnly" => "Trades work only while staff run the store.",
		"noPlayer" => "No player by that name is online.",
		"severalPlayers" => "Several players match that name; type more of it.",
		"standByBuyer" => "Stand next to the player you're selling to.",
		"offered" => "Offered {0} for ${1} to {2}. They have {3} seconds to buy it.",
		"offeredToYou" => "{0} offers you {1} for ${2}.",
		"noPermission" => "Only on-duty staff with the right role can do that here.",
		"stockUnreadable" => "This store's stock book can't be read right now. Try again shortly.",
		"restockRange" => "Restock 1 to {0} units at a time, up to {1} of one product in stock or on the way.",
		"paymentChecking" => "The payment for that stock is still being checked. The units arrive once it is confirmed; don't order them again yet.",
		"businessCantPay" => "The business account couldn't pay ${0} for that stock.",
		"ordered" => "Ordered {0} × {1} for ${2} (${3} shipping). A courier brings it to the store, or your staff can collect it at the depot.",
		"paidNotRecorded" => "The stock was paid for but couldn't be recorded. Staff have been told in the server log.",
		"bought" => "Bought {0} × {1} for ${2}. {3} in stock.",
		"priceRange" => "Set a price from ${0} to ${1}.",
		"priceSet" => "{0} now sells for ${1} while staff serve.",
		_ => ""
	};

	/// <summary>Short English reason for a refusal.</summary>
	public static string Reason( DrnStoreRefusal refusal ) =>
		refusal == DrnStoreRefusal.None ? "" : Localize( "reason", refusal.ToString(), ReasonEnglish( refusal ) );

	private static string ReasonEnglish( DrnStoreRefusal refusal ) => refusal switch
	{
		DrnStoreRefusal.None => "",
		DrnStoreRefusal.Busy => "Too fast. Try again in a moment.",
		DrnStoreRefusal.NotAlive => "You need to be alive to shop.",
		DrnStoreRefusal.TooFar => "Move closer to the counter.",
		DrnStoreRefusal.Closed => "This store isn't selling right now. Staff are changing shift or it is closed.",
		DrnStoreRefusal.NotListed => "This store doesn't sell that.",
		DrnStoreRefusal.Changed => "The price or listing changed. Check the store again.",
		DrnStoreRefusal.Funds => "You can't afford this.",
		DrnStoreRefusal.Capacity => "Your inventory has no room for this.",
		DrnStoreRefusal.Declined => "Purchase declined.",
		DrnStoreRefusal.QuoteExpired => "That quote expired. Check the store again.",
		DrnStoreRefusal.NoPermission => "You don't have permission to do that here.",
		DrnStoreRefusal.NoStaff => "Nobody is at the counter to serve you. Ask a member of staff.",
		DrnStoreRefusal.OutOfStock => "This store is out of that.",
		DrnStoreRefusal.OutOfBounds => "That amount is outside what this store allows.",
		DrnStoreRefusal.BusinessFunds => "The business account can't pay for that.",
		DrnStoreRefusal.NoPermit => "You need a gun permit to buy this. Get one at City Hall.",
		DrnStoreRefusal.NoBuyer => "Pick a player standing next to you.",
		_ => "Stores are unavailable right now."
	};

	// Wire format: one row per line, fields separated by tabs: id, name, price, limit, held[, stock]. Stock is written only when known.
	/// <summary>Pack rows for one RPC string. Names lose tabs and line breaks and are cut to 64 characters.</summary>
	public static string Pack( IEnumerable<DrnStoreRow> rows )
	{
		var builder = new System.Text.StringBuilder();
		foreach ( var row in rows.Take( MaxRows ) )
		{
			var name = (row.Name ?? "").Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' );
			if ( name.Length > 64 ) name = name[..64];
			builder.Append( row.ProductId ).Append( '\t' ).Append( name ).Append( '\t' ).Append( row.Price )
				.Append( '\t' ).Append( row.Limit ).Append( '\t' ).Append( row.Held );
			if ( row.Stock >= 0 ) builder.Append( '\t' ).Append( row.Stock );
			builder.Append( '\n' );
		}
		return builder.ToString();
	}

	/// <summary>Read packed rows; malformed lines are skipped, never guessed.</summary>
	public static IReadOnlyList<DrnStoreRow> Unpack( string packed )
	{
		var rows = new List<DrnStoreRow>();
		if ( string.IsNullOrEmpty( packed ) || packed.Length > 16384 ) return rows;
		foreach ( var line in packed.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var f = line.Split( '\t' );
			var stock = -1;
			if ( f.Length is not (5 or 6) || (f.Length == 6 && (!int.TryParse( f[5], out stock ) || stock < 0))
				|| !AddonMetadata.ValidId( f[0] ) || f[1].Length > 64
				|| !int.TryParse( f[2], out var price ) || price <= 0
				|| !int.TryParse( f[3], out var limit ) || limit < 0
				|| !int.TryParse( f[4], out var held ) || held < 0 ) continue;
			rows.Add( new DrnStoreRow( f[0], f[1], price, limit, held, stock ) );
			if ( rows.Count == MaxRows ) break;
		}
		return rows;
	}

	/// <summary>The last refusal a client accepts from the wire; anything above reads as Unavailable.</summary>
	public const DrnStoreRefusal LastRefusal = DrnStoreRefusal.NoBuyer;

	// Stock wire: one row per line, tab-separated: id, name, base, price, max, stock.
	/// <summary>Pack staff stock rows for one RPC string.</summary>
	public static string PackStock( IEnumerable<DrnStoreStockRow> rows )
	{
		var builder = new System.Text.StringBuilder();
		foreach ( var row in rows.Take( MaxRows ) )
		{
			var name = (row.Name ?? "").Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' );
			if ( name.Length > 64 ) name = name[..64];
			builder.Append( row.ProductId ).Append( '\t' ).Append( name ).Append( '\t' ).Append( row.BasePrice ).Append( '\t' )
				.Append( row.Price ).Append( '\t' ).Append( row.MaxPrice ).Append( '\t' ).Append( row.Stock ).Append( '\n' );
		}
		return builder.ToString();
	}

	/// <summary>Read packed stock rows; malformed lines are skipped.</summary>
	public static IReadOnlyList<DrnStoreStockRow> UnpackStock( string packed )
	{
		var rows = new List<DrnStoreStockRow>();
		if ( string.IsNullOrEmpty( packed ) || packed.Length > 16384 ) return rows;
		foreach ( var line in packed.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var f = line.Split( '\t' );
			if ( f.Length != 6 || !AddonMetadata.ValidId( f[0] ) || f[1].Length > 64
				|| !int.TryParse( f[2], out var basePrice ) || basePrice <= 0
				|| !int.TryParse( f[3], out var price ) || price < basePrice
				|| !int.TryParse( f[4], out var max ) || max < price
				|| !int.TryParse( f[5], out var stock ) || stock < 0 ) continue;
			rows.Add( new DrnStoreStockRow( f[0], f[1], basePrice, price, max, stock ) );
			if ( rows.Count == MaxRows ) break;
		}
		return rows;
	}
}
