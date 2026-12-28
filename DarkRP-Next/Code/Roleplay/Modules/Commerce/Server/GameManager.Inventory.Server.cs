using DarkRPNext;

public sealed partial class GameManager
{
	private readonly InventoryLabelsConfig inventoryLabels = new();

	private const int DelistedPageSize = 4;

	private static string InventoryStackRow( string id, int quantity, HashSet<string> protectedIds, bool french )
	{
		var row = $"{id} × {quantity}";
		if ( protectedIds?.Contains( id ) != true ) return row;
		return row + (french ? " [Protégé]" : " [Protected]");
	}

	private static IEnumerable<KeyValuePair<string, int>> DelistedStacks(
		IReadOnlyDictionary<string, int> holdings, ProductCatalog approved ) =>
		holdings.Where( item => item.Value > 0 && approved.Resolve( item.Key ).Definition is null )
			.OrderBy( item => item.Key, StringComparer.Ordinal );
	private static (int Total, string Message) DelistedStacksPage( IReadOnlyDictionary<string, int> holdings,
		ProductCatalog approved, int page, bool french, HashSet<string> protectedIds )
	{
		if ( approved is null ) return (0, french ? "Catalogue approuvé indisponible." : "Approved catalog unavailable.");
		var skip = (page - 1) * DelistedPageSize;
		var rows = new List<string>( DelistedPageSize + 1 );
		var total = 0;
		foreach ( var item in DelistedStacks( holdings, approved ) )
		{
			if ( total++ < skip || rows.Count == DelistedPageSize ) continue;
			rows.Add( InventoryStackRow( item.Key, item.Value, protectedIds, french ) );
		}
		if ( total == 0 ) return (0, french ? "Aucune pile hors catalogue." : "No delisted stacks.");
		if ( rows.Count == 0 ) return (total, french ? "Aucun objet sur cette page." : "No items on that page.");
		if ( total - skip > DelistedPageSize )
			rows.Add( french ? $"Page suivante : {page + 1}" : $"Next page: {page + 1}" );
		return (total, string.Join( "\n", rows ));
	}

	private void ShowInventorySummary( Connection caller, bool french = false ) =>
		ReadInventoryCatalog( caller, french, null );

	private void ShowHeldStack( Connection caller, string id, bool french ) =>
		ReadInventoryCatalog( caller, french, null, id ?? string.Empty );

	private readonly record struct RestockPlan( string First, int FirstTarget, string Second, int SecondTarget,
		string Third = null, int ThirdTarget = 0, Guid? AmountRequest = null, bool SingleOnly = false )
	{
		internal bool Valid => FirstTarget is >= 1 and <= 9999 && Purchase.ValidProduct( First )
			&& (SingleOnly
				? AmountRequest.HasValue && Second is null && SecondTarget == 0 && Third is null && ThirdTarget == 0
				: SecondTarget is >= 1 and <= 9999 && First != Second && Purchase.ValidProduct( Second )
					&& (Third is null ? ThirdTarget == 0 : ThirdTarget is >= 1 and <= 9999
						&& Third != First && Third != Second && Purchase.ValidProduct( Third )));

		internal string[] Ids => SingleOnly ? new[] { First }
			: Third is null ? new[] { First, Second } : new[] { First, Second, Third };
	}

	private void ShowRestockList( Connection caller, string first, int firstTarget, string second, int secondTarget, bool french ) =>
		ReadInventoryCatalog( caller, french, null, plan: new RestockPlan( first, firstTarget, second, secondTarget ) );

	private void ShowRestockTrio( Connection caller, string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, bool french ) =>
		ReadInventoryCatalog( caller, french, null,
			plan: new RestockPlan( first, firstTarget, second, secondTarget, third ?? string.Empty, thirdTarget ) );

	private void SendRestockSingleAmount( Connection caller, string id, int target, Guid request )
	{
		if ( request == Guid.Empty || Current != this ) return;
		var plan = new RestockPlan( id, target, null, 0, AmountRequest: request, SingleOnly: true );
		ReadInventoryCatalog( caller, false, null, plan: plan );
	}

	private void SendRestockPairAmounts( Connection caller, string first, int firstTarget, string second, int secondTarget,
		Guid request )
	{
		if ( request == Guid.Empty || Current != this ) return;
		var plan = new RestockPlan( first, firstTarget, second, secondTarget, AmountRequest: request );
		ReadInventoryCatalog( caller, false, null, plan: plan );
	}

	private void SendRestockAmounts( Connection caller, string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, Guid request )
	{
		if ( request == Guid.Empty || Current != this ) return;
		var plan = new RestockPlan( first, firstTarget, second, secondTarget, third ?? string.Empty, thirdTarget, request );
		ReadInventoryCatalog( caller, false, null, plan: plan );
	}

	private static bool TryRestockPrice( ProductCatalog approved, ShopStartup shop, string id, out ShopPrice price )
	{
		price = default;
		return approved?.Resolve( id ).Definition is { } listing && listing.Id == id
			&& shop?.ApprovalIdentity( id ) is { } approval
			&& shop.TryGet( id, out var live, out price ) && live == listing
			&& price.Cost > 0 && price.StockLimit > 0 && ReferenceEquals( approval, shop.ApprovalIdentity( id ) );
	}

	private void ShowQuickRestock( Connection caller, string first, string second, string third, bool french, Guid request = default ) =>
		ReadInventoryCatalog( caller, french, null, quickIds: new[] { first, second, third }, quickRequest: request );

	private static string EstimateQuickRestock( string[] ids, Profile profile, RpSettings settings,
		ProductCatalog approved, ShopStartup shop, bool french, out int affordableMask )
	{
		var (space, slots) = PurchaseQuotes.FreeRoom( profile, settings );
		// Each distinct depleted slot needs one unit and one new stack. Project both plans independently.
		var room = Math.Min( space, slots );
		var balance = Math.Max( 0L, (long)profile.Balance + profile.Cash );
		affordableMask = 0;
		var affordable = new List<int>( ids.Length );
		long subtotal = 0;
		var rows = new List<string>( 4 );
		long total = 0;
		var included = 0;
		foreach ( var id in ids )
		{
			var held = profile.Inventory.GetValueOrDefault( id );
			string line;
			if ( held > 0 )
				line = french ? $"En stock × {held}" : $"Held × {held}";
			else if ( approved is null )
				line = french ? "Catalogue indisponible" : "Catalog unavailable";
			else if ( approved.Resolve( id ).Definition is null )
				line = french ? "Hors catalogue" : "Delisted";
			else if ( !TryRestockPrice( approved, shop, id, out var price ) )
				line = french ? "Prix indisponible" : "Price unavailable";
			else if ( PurchaseQuotes.StackLimit( price, settings ) < 1 )
				line = french ? "Limite par pile atteinte" : "Per-stack limit reached";
			else
			{
				var fitsBudget = affordable.Count < room && price.Cost <= balance - subtotal;
				if ( fitsBudget )
				{
					affordableMask |= 1 << rows.Count;
					affordable.Add( rows.Count + 1 );
					subtotal = checked( subtotal + price.Cost );
				}

				if ( included < room )
				{
					total = checked( total + price.Cost );
					included++;
					line = french ? $"+1 pour {DrnMoney.Number( price.Cost )} $" : $"+1 for {DrnMoney.Text( price.Cost )}";
				}
				else if ( fitsBudget )
					line = french ? $"Autre choix : +1 pour {DrnMoney.Number( price.Cost )} $" : $"Alternative: +1 for {DrnMoney.Text( price.Cost )}";
				else if ( included >= space )
					line = french ? "Limite totale d’unités atteinte" : "Total unit limit reached";
				else
					line = french ? "Limite de piles atteinte" : "Stack count limit reached";
			}
			rows.Add( $"{id} | {line}" );
		}

		var shortfall = Math.Max( 0L, total - balance );
		var summary = french ? $"Unités incluses : {included} | Total estimé : {DrnMoney.Number( total )} $" : $"Units included: {included} | Estimated total: {DrnMoney.Text( total )}";
		if ( shortfall > 0 )
		{
			summary += french ? $" | Manque : {DrnMoney.Number( shortfall )} $" : $" | Short by {DrnMoney.Text( shortfall )}";
			var picks = affordable.Count > 0 ? string.Join( ", ", affordable ) : (french ? "aucun" : "none");
			summary += french ? $"\nEstimation selon le solde | Emplacements : {picks} | {DrnMoney.Number( subtotal )} $"
				: $"\nWithin-budget estimate | Slots: {picks} | {DrnMoney.Text( subtotal )}";
		}
		rows.Add( summary + (french ? " | Vendeur commun non vérifié." : " | Common seller not checked.") );
		return string.Join( "\n", rows );
	}

	// Both estimates price only the requested units that fit all inventory limits.
	private static (long Add, string Note) RestockBudget( long fits, long budget, int unitCost, bool french )
	{
		var add = Math.Min( fits, budget / unitCost );
		if ( add == fits ) return (add, "");

		var extra = checked( fits * unitCost - budget );
		var note = french ? $" | Budget restant : {DrnMoney.Number( budget )} $ | Pour +{fits}, il manque {DrnMoney.Number( extra )} $"
			: $" | Remaining budget: {DrnMoney.Text( budget )} | For +{fits}, need {DrnMoney.Text( extra )} more";
		return (add, note);
	}

	private static string RestockLimits( long requested, long fits, long additional, bool french )
	{
		var spaceGap = requested - fits;
		var budgetGap = fits - additional;
		return french ? $" | Manque de place : {spaceGap} | Budget insuffisant : {budgetGap}"
			: $" | Limited by space: {spaceGap} | Limited by budget: {budgetGap}";
	}

	private static string EstimateRestockList( RestockPlan plan, Profile profile, RpSettings settings,
		ShopPrice firstPrice, ShopPrice secondPrice, bool french, ShopPrice thirdPrice,
		out (int First, int Second, int Third) amounts )
	{
		var budget = Math.Max( 0L, (long)profile.Balance + profile.Cash );
		var (space, slots) = PurchaseQuotes.FreeRoom( profile, settings );
		long totalCost = 0;

		string Allocate( string id, int target, ShopPrice price, out int amount )
		{
			var held = Math.Max( 0, profile.Inventory.GetValueOrDefault( id ) );
			var needed = Math.Max( 0, target - held );
			var room = Math.Max( 0, PurchaseQuotes.StackLimit( price, settings ) - held );
			var blocked = held == 0 && slots == 0;
			// Price only units that fit before spending this row's share of the remaining balance.
			var rowSpace = space;
			var fits = blocked ? 0L : Math.Min( Math.Min( needed, room ), rowSpace );
			var (add, budgetNote) = RestockBudget( fits, budget, price.Cost, french );
			if ( held == 0 && add > 0 ) slots--;
			var cost = checked( add * price.Cost );
			budget -= cost;
			space -= add;
			totalCost = checked( totalCost + cost );
			amount = checked( (int)add );
			if ( plan.AmountRequest.HasValue ) return null;

			var note = "";
			if ( blocked )
				note = french ? " | Aucun emplacement de pile libre" : " | No free stack slots";
			else if ( fits < needed && room == fits )
				note = french ? $" | Marge par pile : {room}" : $" | Stack room: {room}";
			if ( fits < needed && rowSpace == fits )
				note += french ? $" | Marge totale : {rowSpace}" : $" | Total room: {rowSpace}";
			note += budgetNote;
			if ( add < needed ) note += RestockLimits( needed, fits, add, french );

			return french
				? $"{id} | Stock : {held} | Objectif : {target} | +{add} pour {DrnMoney.Number( cost )} $ | Manque : {needed - add}{note}"
				: $"{id} | Held: {held} | Target: {target} | +{add} for {DrnMoney.Text( cost )} | Shortfall: {needed - add}{note}";
		}

		var firstRow = Allocate( plan.First, plan.FirstTarget, firstPrice, out var firstAmount );
		if ( plan.SingleOnly )
		{
			amounts = (firstAmount, 0, 0);
			return null;
		}
		var secondRow = Allocate( plan.Second, plan.SecondTarget, secondPrice, out var secondAmount );
		var thirdAmount = 0;
		var thirdRow = plan.Third is null ? "" : "\n" + Allocate( plan.Third, plan.ThirdTarget, thirdPrice, out thirdAmount );
		amounts = (firstAmount, secondAmount, thirdAmount);
		if ( plan.AmountRequest.HasValue ) return null;
		var summary = french ? $"Total estimé : {DrnMoney.Number( totalCost )} $ | Aucune réservation."
			: $"Estimated total: {DrnMoney.Text( totalCost )} | Nothing reserved.";
		return $"{firstRow}\n{secondRow}{thirdRow}\n{summary}";
	}

	private void ShowRestockEstimate( Connection caller, string id, int desiredTotal, bool french ) =>
		ReadInventoryCatalog( caller, french, null, id ?? string.Empty, desiredTotal );

	private static string RestockEstimate( string id, int held, int target, Profile profile, RpSettings settings, ShopPrice price, bool french )
	{
		var room = Math.Max( 0, PurchaseQuotes.StackLimit( price, settings ) - held );
		var (inventoryRoom, slots) = PurchaseQuotes.FreeRoom( profile, settings );
		var requested = target - held;
		var noSlot = held == 0 && slots == 0;
		var fits = noSlot ? 0L : Math.Min( inventoryRoom, Math.Min( requested, room ) );
		var (additional, note) = RestockBudget( fits, Math.Max( 0L, (long)profile.Balance + profile.Cash ), price.Cost, french );
		if ( additional < requested )
		{
			note += french ? $"\nUnités manquantes : {requested - additional}" : $"\nUnits short of target: {requested - additional}";
			note += RestockLimits( requested, fits, additional, french );
		}
		if ( noSlot )
			return french ? $"{id} | Objectif : {target} | Limite de piles atteinte. Estimation : +0.{note}"
				: $"{id} | Target: {target} | Stack limit reached. Estimated addition: +0.{note}";
		var cost = checked( additional * price.Cost );
		if ( requested > inventoryRoom )
		{
			var attainable = held + additional;
			return french
				? $"{id} × {held} | Objectif : {target} | Prix unitaire : {DrnMoney.Number( price.Cost )} $\nMarge pour ce produit : {room} | Places libres dans l’inventaire : {inventoryRoom}\nTotal estimé selon le solde et les limites : {attainable} (+{additional} pour {DrnMoney.Number( cost )} $){note}"
				: $"{id} × {held} | Target: {target} | Unit price: {DrnMoney.Text( price.Cost )}\nRoom under product limit: {room} | Free inventory units: {inventoryRoom}\nEstimated total within balance and limits: {attainable} (+{additional} for {DrnMoney.Text( cost )}){note}";
		}

		return french
			? $"{id} × {held} | Objectif : {target} | Prix unitaire : {DrnMoney.Number( price.Cost )} $ | Marge sous la limite : {room}\nEstimation selon le solde : +{additional} pour {DrnMoney.Number( cost )} ${note}"
			: $"{id} × {held} | Target: {target} | Unit price: {DrnMoney.Text( price.Cost )} | Room under limit: {room}\nEstimated within balance: +{additional} for {DrnMoney.Text( cost )}{note}";
	}

	private static long PhysicalStackRoom( long freeUnits, int held, RpSettings settings )
	{
		var stackRoom = settings.MaxUnitsPerStack == 0 ? long.MaxValue : Math.Max( 0L, settings.MaxUnitsPerStack - held );
		return Math.Min( freeUnits, stackRoom );
	}

	private static string StackRoomMessage( string id, Profile profile, RpSettings settings, ProductCatalog approved,
		ShopStartup shop, bool french )
	{
		var held = Math.Max( 0, profile.Inventory.GetValueOrDefault( id ) );
		var (freeUnits, freeStacks) = PurchaseQuotes.FreeRoom( profile, settings );
		var prefix = $"{id} × {held}";
		if ( TryRestockPrice( approved, shop, id, out var price ) )
		{
			var productRoom = Math.Max( 0, PurchaseQuotes.StackLimit( price, settings ) - held );
			var room = held == 0 && freeStacks == 0 ? 0L : Math.Min( freeUnits, productRoom );
			return french
				? $"{prefix} | Au catalogue | Unités supplémentaires selon les limites : {room} | Solde non vérifié."
				: $"{prefix} | Listed | Additional units within limits: {room} | Balance not checked.";
		}

		var unlisted = approved is not null && approved.Resolve( id ).Definition is null;
		if ( held == 0 )
			return unlisted ? (french ? "Objet absent du stock et du catalogue." : "Item neither held nor listed.")
				: (french ? "Catalogue indisponible." : "Catalog unavailable.");

		// A saved stack can have physical room without an approved shop listing.
		var status = unlisted ? (french ? "Hors catalogue" : "Unlisted")
			: (french ? "Catalogue indisponible" : "Catalog unavailable");
		var remaining = PhysicalStackRoom( freeUnits, held, settings );
		var capacity = remaining == long.MaxValue ? (french ? "illimitée" : "unlimited") : remaining.ToString();
		return french ? $"{prefix} | {status} | Capacité supplémentaire de l’inventaire seul : {capacity}"
			: $"{prefix} | {status} | Additional inventory room only: {capacity}";
	}

	private static string HeldPairRoomMessage( string first, string second, Profile profile, RpSettings settings,
		ProductCatalog approved, ShopStartup shop, bool french )
	{
		// Both stacks exist. Each additional pair spends two units but no distinct stack slots.
		var free = PurchaseQuotes.FreeRoom( profile, settings ).Units;
		var pairs = free == long.MaxValue ? long.MaxValue : free / 2;
		var inventoryOnly = false;
		long Room( string id )
		{
			var limit = settings.MaxUnitsPerStack;
			if ( TryRestockPrice( approved, shop, id, out var price ) )
				limit = PurchaseQuotes.StackLimit( price, settings );
			else inventoryOnly = true;
			return limit == 0 ? long.MaxValue : Math.Max( 0L, (long)limit - profile.Inventory[id] );
		}

		var a = Room( first );
		var b = Room( second );
		var max = Math.Min( pairs, Math.Min( a, b ) );
		var message = french ? $"{first} et {second} | Une unité de chaque : {(max > 0 ? "oui" : "non")}."
			: $"{first} and {second} | One more of each fits: {(max > 0 ? "yes" : "no")}.";
		if ( max == long.MaxValue )
			message += french ? " Aucune limite de capacité configurée pour ces ajouts." : "No configured capacity limit for these additions.";
		else
		{
			var limits = new List<string>( 3 );
			if ( pairs == max ) limits.Add( french ? "capacité totale" : "total capacity" );
			if ( a == max ) limits.Add( first );
			if ( b == max ) limits.Add( second );
			message += french ? $" Ajout maximal : {max} de chaque. Limite : " : $" Maximum addition: {max} of each. Limited by: ";
			message += string.Join( ", ", limits ) + ".";
		}
		if ( inventoryOnly )
			message += french ? " Limites du catalogue non vérifiées pour au moins un objet." : "Catalog limits unverified for at least one item.";
		return message + (french ? " Capacité uniquement, sans devis." : "Capacity only, no quote.");
	}

	private bool MatchesHeldTag( string id, string tag ) =>
		AddonMetadata.ValidId( id ) && inventoryLabels.GetTags( id ).Contains( tag, StringComparer.Ordinal );

	private void ReadInventoryCatalog( Connection caller, bool french, int? delistedPage, string inspectId = null, int? desiredTotal = null, bool capacityOnly = false, RestockPlan? plan = null, string roomId = null, string secondRoomId = null, string[] quickIds = null, string heldTag = null, Guid quickRequest = default, Guid roomRequest = default, Guid? delistedRequest = null, (int Page, Guid Request)? tagChoices = null, string thirdRoomId = null )
	{
		if ( tagChoices is { } choice && (Current != this || heldTag is null || choice.Request == Guid.Empty
			|| choice.Page is < 1 or > 9999) ) return;
		if ( delistedRequest.HasValue && (delistedRequest == Guid.Empty || Current != this
			|| delistedPage is null or < 1 or > int.MaxValue / DelistedPageSize) ) return;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => ProfileReady( caller ) && sessions[caller.Id] == session && caller.IsActive
			&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		var now = Time.NowDouble;
		if ( !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		var settings = RpConfig.Current;
		if ( !settings.Enabled( "Inventory" ) )
		{
			if ( plan?.AmountRequest is not null || quickRequest != Guid.Empty || roomRequest != Guid.Empty || delistedRequest.HasValue || tagChoices.HasValue ) return;
			var disabledMessage = french ? "Inventaire désactivé." : "Inventory is disabled.";
			ReplyIfCurrent( caller, disabledMessage, () => CurrentReader() && Current == this
				&& ReferenceEquals( settings, RpConfig.Current ) && settings.Enabled( "Characters" ) && !settings.Enabled( "Inventory" ) );
			return;
		}

		bool CurrentInventoryReader() => CurrentReader() && Current == this && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" );

		if ( plan is { Valid: false } )
		{
			if ( plan.Value.AmountRequest.HasValue ) return;
			if ( plan.Value.Third is not null )
				ReplyIfCurrent( caller, french ? "Choisissez trois produits distincts et trois objectifs de 1 à 9999."
					: "Choose three distinct products and targets from 1 to 9999.", CurrentInventoryReader );
			else ReplyIfCurrent( caller, french ? "Choisissez deux produits distincts et deux objectifs de 1 à 9999."
				: "Choose two distinct products and targets from 1 to 9999.", CurrentInventoryReader );
			return;
		}

		if ( capacityOnly )
		{
			if ( profile is null ) return;
			bool CurrentRoomReader() => CurrentReader() && Current == this && ReferenceEquals( settings, RpConfig.Current );
			if ( roomId is not null )
			{
				if ( roomRequest == Guid.Empty || !Purchase.ValidProduct( roomId ) ) return;
				var held = profile.Inventory.GetValueOrDefault( roomId );
				if ( held <= 0 ) return;
				if ( secondRoomId is not null )
				{
					if ( roomId == secondRoomId || !Purchase.ValidProduct( secondRoomId ) ) return;
					var secondHeld = profile.Inventory.GetValueOrDefault( secondRoomId );
					if ( secondHeld <= 0 ) return;

					// Each set adds one to every existing stack. The fullest reaches the stack cap first.
					var fullest = Math.Max( held, secondHeld );
					var thirdHeld = 0;
					if ( thirdRoomId is not null )
					{
						if ( thirdRoomId == roomId || thirdRoomId == secondRoomId || !Purchase.ValidProduct( thirdRoomId ) ) return;
						thirdHeld = profile.Inventory.GetValueOrDefault( thirdRoomId );
						if ( thirdHeld <= 0 ) return;
						fullest = Math.Max( fullest, thirdHeld );
					}

					var unitsLeft = PurchaseQuotes.FreeRoom( profile, settings ).Units;
					var setSize = thirdRoomId is null ? 2 : 3;
					var roomForSets = PhysicalStackRoom( unitsLeft == long.MaxValue ? long.MaxValue : unitsLeft / setSize,
						fullest, settings );
					var additional = roomForSets == long.MaxValue ? -1L : roomForSets;
					if ( !CurrentRoomReader() ) return;
					using ( Rpc.FilterInclude( caller ) )
					{
						if ( !CurrentRoomReader() || profile.Inventory.GetValueOrDefault( roomId ) != held
							|| profile.Inventory.GetValueOrDefault( secondRoomId ) != secondHeld
							|| (thirdRoomId is not null && profile.Inventory.GetValueOrDefault( thirdRoomId ) != thirdHeld)
							|| PurchaseQuotes.FreeRoom( profile, settings ).Units != unitsLeft ) return;
						if ( thirdRoomId is null )
							ReceiveHeldPairSpace( caller.Id, roomRequest, roomId, secondRoomId, additional );
						else
							ReceiveHeldTrioSpace( caller.Id, roomRequest, roomId, secondRoomId, thirdRoomId, additional );
					}
					return;
				}
				// Adding to an existing stack uses no new stack slot.
				var singleUnitsLeft = PurchaseQuotes.FreeRoom( profile, settings ).Units;
				var additionalRoom = PhysicalStackRoom( singleUnitsLeft, held, settings );
				if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentRoomReader() || profile.Inventory.GetValueOrDefault( roomId ) != held
						|| PurchaseQuotes.FreeRoom( profile, settings ).Units != singleUnitsLeft ) return;
					ReceiveHeldRoom( caller.Id, roomRequest, roomId, held, additionalRoom == long.MaxValue ? -1L : additionalRoom );
				}
				return;
			}
			var (used, heldStacks) = PurchaseQuotes.Usage( profile.Inventory );
			var unitLimit = settings.MaxInventoryUnits;
			var room = Math.Max( 0L, unitLimit - used );
			if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
			if ( roomRequest != Guid.Empty )
			{
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentRoomReader() || PurchaseQuotes.Usage( profile.Inventory ) != (used, heldStacks) ) return;
					ReceiveInventoryRoom( caller.Id, roomRequest, used, heldStacks, unitLimit, settings.MaxInventoryStacks, settings.MaxUnitsPerStack );
				}
				return;
			}
			var stackLimit = settings.MaxInventoryStacks;
			var perStackLimit = settings.MaxUnitsPerStack;
			var capacity = unitLimit == 0
				? (french ? $"Unités en inventaire : {used} | Capacité illimitée" : $"Units held: {used} | Unlimited capacity")
				: (french ? $"Unités en inventaire : {used}/{unitLimit} | Places disponibles : {room}"
					: $"Units held: {used}/{unitLimit} | Available space: {room}");
			if ( unitLimit == 0 && (stackLimit > 0 || perStackLimit > 0) )
				capacity = french ? $"Unités en inventaire : {used} | Unités illimitées" : $"Units held: {used} | Unlimited units";
			if ( stackLimit > 0 )
			{
				var free = Math.Max( 0, stackLimit - heldStacks );
				capacity += french ? $"\nPiles : {heldStacks}/{stackLimit} | Places pour de nouveaux produits : {free}"
					: $"\nStacks: {heldStacks}/{stackLimit} | New product slots: {free}";
			}
			if ( perStackLimit > 0 )
				capacity += french ? $"\nUnités par pile : {perStackLimit}"
					: $"\nUnits per stack: {perStackLimit}";
			ReplyIfCurrent( caller, capacity, () => CurrentRoomReader()
				&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" )
				&& settings.MaxInventoryUnits == unitLimit && settings.MaxInventoryStacks == stackLimit
				&& settings.MaxUnitsPerStack == perStackLimit && PurchaseQuotes.Usage( profile.Inventory ) == (used, heldStacks) );
			return;
		}

		if ( delistedPage is < 1 or > int.MaxValue / DelistedPageSize )
		{
			ReplyIfCurrent( caller, french ? "Page invalide." : "Invalid page.", CurrentInventoryReader );
			return;
		}

		if ( desiredTotal is < 1 or > 9999 )
		{
			ReplyIfCurrent( caller, french ? "Objectif invalide. Choisissez de 1 à 9999." : "Invalid target. Choose 1 to 9999.", CurrentInventoryReader );
			return;
		}

		if ( heldTag is not null )
		{
			if ( heldTag.Length is < 1 or > 24
				|| heldTag.Any( c => c is not ( (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ) ) )
			{
				if ( tagChoices.HasValue ) return;
				ReplyIfCurrent( caller, french ? "Étiquette d’inventaire invalide." : "Invalid inventory tag.", CurrentInventoryReader );
				return;
			}
			var refreshed = inventoryLabels.TryRefresh( out _ );
			if ( profile is null || !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
			if ( !refreshed )
			{
				if ( tagChoices.HasValue ) return;
				var tagSnapshot = inventoryLabels.ActiveSnapshot;
				ReplyIfCurrent( caller, french ? "Étiquettes d’inventaire indisponibles." : "Inventory tags unavailable.",
					() => CurrentInventoryReader() && ReferenceEquals( tagSnapshot, inventoryLabels.ActiveSnapshot ) );
				return;
			}

			if ( tagChoices is { } picker )
			{
				// Only the tag snapshot is needed. Shop availability never determines membership.
				const int pageSize = 4;
				IEnumerable<string> TaggedPage() => profile.Inventory.Where( item => item.Value > 0 && MatchesHeldTag( item.Key, heldTag ) )
					.Select( item => item.Key ).OrderBy( id => id, StringComparer.Ordinal )
					.Skip( (picker.Page - 1) * pageSize ).Take( pageSize );
				var taggedIds = TaggedPage().ToArray();
				bool CurrentTagReader() => CurrentReader() && Current == this && ReferenceEquals( settings, RpConfig.Current );
				if ( !CurrentTagReader() ) return;
				string Slot( int index ) => index < taggedIds.Length ? taggedIds[index] : "";
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentTagReader() || !taggedIds.SequenceEqual( TaggedPage(), StringComparer.Ordinal ) ) return;
					ReceiveTaggedStackChoices( caller.Id, picker.Request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
				}
				return;
			}
		}

		var reviewedLabels = false;
		if ( inspectId is not null )
		{
			var validId = Purchase.ValidProduct( inspectId );
			var initialCount = validId ? profile.Inventory.GetValueOrDefault( inspectId ) : 0;
			bool SameQuantity() => CurrentInventoryReader()
				&& (!validId || profile.Inventory.GetValueOrDefault( inspectId ) == initialCount);
			if ( !validId || (desiredTotal is null && initialCount <= 0) )
			{
				ReplyIfCurrent( caller, french ? "Objet absent de votre inventaire." : "Item not held.", SameQuantity );
				return;
			}
			if ( desiredTotal is int target && initialCount >= target )
			{
				ReplyIfCurrent( caller, french ? $"{inspectId} | Objectif déjà atteint." : $"{inspectId} | Target already met.", SameQuantity );
				return;
			}
			if ( desiredTotal is null ) reviewedLabels = inventoryLabels.TryRefresh( out _ );
			if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		}

		if ( roomId is not null && !Purchase.ValidProduct( roomId ) )
		{
			ReplyIfCurrent( caller, french ? "Identifiant de produit invalide." : "Invalid product ID.", CurrentInventoryReader );
			return;
		}
		if ( roomId is not null && profile is null ) return;
		bool InvalidRoomPair() => secondRoomId is not null && (roomId is null || roomId == secondRoomId || !Purchase.ValidProduct( secondRoomId )
			|| profile.Inventory.GetValueOrDefault( roomId ) <= 0 || profile.Inventory.GetValueOrDefault( secondRoomId ) <= 0);
		if ( InvalidRoomPair() )
		{
			ReplyIfCurrent( caller, french ? "Choisissez deux objets différents de votre inventaire." : "Choose two distinct held items.",
				() => CurrentInventoryReader() && InvalidRoomPair() );
			return;
		}
		if ( quickIds is not null && (quickIds.Length != 3 || !quickIds.All( Purchase.ValidProduct )
			|| quickIds.Distinct( StringComparer.Ordinal ).Count() != 3) )
		{
			if ( quickRequest != Guid.Empty ) return;
			ReplyIfCurrent( caller, french ? "Choisissez trois identifiants d’objet distincts." : "Choose three distinct item IDs.", CurrentInventoryReader );
			return;
		}
		var restockIds = quickIds ?? plan?.Ids ?? (desiredTotal.HasValue && inspectId is not null ? new[] { inspectId } : null);
		var restockShop = restockIds is null ? null : ShopStartup.Get( Scene );
		var approvals = restockIds?.Select( id => restockShop?.ApprovalIdentity( id ) ).ToArray();
		var guardRestock = restockIds is not null;
		if ( guardRestock && profile is null ) return;
		var restockCatalog = guardRestock ? restockShop?.CatalogIdentity : null;
		var restockBalance = guardRestock ? (long)profile.Balance + profile.Cash : 0;
		var restockRoom = guardRestock ? PurchaseQuotes.FreeRoom( profile, settings ) : default;
		var restockHeld = guardRestock ? restockIds.Select( id => profile.Inventory.GetValueOrDefault( id ) ).ToArray() : null;
		bool CurrentRestock()
		{
			if ( !CurrentReader() || Current != this || !ReferenceEquals( settings, RpConfig.Current )
				|| !ReferenceEquals( restockShop, ShopStartup.Get( Scene ) ) ) return false;
			for ( var index = 0; index < restockIds.Length; index++ )
				if ( !ReferenceEquals( approvals[index], restockShop?.ApprovalIdentity( restockIds[index] ) ) ) return false;
			return true;
		}
		bool CurrentRestockDelivery()
		{
			if ( !guardRestock || !CurrentRestock() || !ReferenceEquals( restockCatalog, restockShop?.CatalogIdentity )
				|| (long)profile.Balance + profile.Cash != restockBalance || PurchaseQuotes.FreeRoom( profile, settings ) != restockRoom ) return false;
			for ( var index = 0; index < restockIds.Length; index++ )
				if ( profile.Inventory.GetValueOrDefault( restockIds[index] ) != restockHeld[index] ) return false;
			return true;
		}
		var roomHeld = roomId is null ? 0 : profile.Inventory.GetValueOrDefault( roomId );
		var secondRoomHeld = secondRoomId is null ? 0 : profile.Inventory.GetValueOrDefault( secondRoomId );
		var originalRoom = roomId is null ? default : PurchaseQuotes.FreeRoom( profile, settings );
		var roomShop = roomId is null ? null : ShopStartup.Get( Scene );
		var roomCatalog = roomShop?.CatalogIdentity;
		var roomApproval = roomShop?.ApprovalIdentity( roomId );
		var secondApproval = secondRoomId is null ? null : roomShop?.ApprovalIdentity( secondRoomId );

		var taggedLabels = heldTag is null ? null : inventoryLabels.ActiveSnapshot;
		var summaryOnly = inspectId is null && roomId is null && restockIds is null && !delistedPage.HasValue;
		var summaryShop = summaryOnly ? ShopStartup.Get( Scene ) : null;
		var summaryCatalog = summaryShop?.CatalogIdentity;
		var delistedShop = delistedPage.HasValue && !delistedRequest.HasValue ? ShopStartup.Get( Scene ) : null;
		var delistedCatalog = delistedShop?.CatalogIdentity;
		var inspecting = inspectId is not null && desiredTotal is null;
		var inspectLabels = inspecting ? inventoryLabels.ActiveSnapshot : null;
		var inspectShop = inspecting ? ShopStartup.Get( Scene ) : null;
		var inspectCatalog = inspectShop?.CatalogIdentity;
		var inspectApproval = inspectShop?.ApprovalIdentity( inspectId );

		// Unavailable discovery gives no evidence that a saved product was delisted.
		ProductCatalog approved = null;
		ShopStartup approvedShop = null;
		object catalogIdentity = null;
		if ( settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" )
			&& ShopStartup.Get( Scene ) is { } shop && shop.TryGetApprovedProducts( out var products ) )
		{
			approved = products;
			approvedShop = shop;
			if ( delistedRequest.HasValue ) catalogIdentity = shop.CatalogIdentity;
		}

		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( guardRestock && approved is not null && (restockCatalog is null || !ReferenceEquals( approvedShop, restockShop )) ) return;
		if ( delistedRequest is Guid nonce )
		{
			// Discovery checks the active approval generation. No catalog means no evidence of delisting.
			if ( approved is null || approvedShop is null || profile is null || delistedPage is not int choicePage ) return;
			IEnumerable<string> DelistedPage() => DelistedStacks( profile.Inventory, approved )
				.Skip( (choicePage - 1) * DelistedPageSize ).Take( DelistedPageSize ).Select( item => item.Key );
			var ids = DelistedPage().ToArray();
			bool CurrentDelistedReader() => CurrentReader() && Current == this
				&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( approvedShop, ShopStartup.Get( Scene ) )
				&& catalogIdentity is not null && ReferenceEquals( catalogIdentity, approvedShop.CatalogIdentity );
			if ( ids.Any( id => !Purchase.ValidProduct( id ) ) || !CurrentDelistedReader() ) return;
			string Slot( int index ) => index < ids.Length ? ids[index] : "";
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentDelistedReader() || !ids.SequenceEqual( DelistedPage(), StringComparer.Ordinal ) ) return;
				ReceiveDelistedStackChoices( caller.Id, nonce, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			}
			return;
		}
		if ( quickIds is not null )
		{
			if ( profile is null || !CurrentRestock() ) return;
			var estimate = EstimateQuickRestock( quickIds, profile, settings, approved, approvedShop, french, out var mask );
			if ( !CurrentRestock() ) return;
			if ( quickRequest == Guid.Empty ) ReplyIfCurrent( caller, estimate, CurrentRestockDelivery );
			else
			{
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentRestockDelivery() ) return;
					ReceiveAffordableQuickSet( caller.Id, quickRequest, mask );
				}
			}
			return;
		}
		if ( roomId is not null )
		{
			bool CurrentRoom() => CurrentInventoryReader()
				&& profile.Inventory.GetValueOrDefault( roomId ) == roomHeld
				&& (secondRoomId is null || profile.Inventory.GetValueOrDefault( secondRoomId ) == secondRoomHeld)
				&& PurchaseQuotes.FreeRoom( profile, settings ) == originalRoom
				&& ReferenceEquals( roomCatalog, roomShop?.CatalogIdentity )
				&& (approved is null || (roomCatalog is not null && ReferenceEquals( approvedShop, roomShop )))
				&& ReferenceEquals( roomShop, ShopStartup.Get( Scene ) )
				&& ReferenceEquals( roomApproval, roomShop?.ApprovalIdentity( roomId ) )
				&& (secondRoomId is null || ReferenceEquals( secondApproval, roomShop?.ApprovalIdentity( secondRoomId ) ));
			if ( profile is null || !CurrentRoom() ) return;
			var roomMessage = secondRoomId is null
				? StackRoomMessage( roomId, profile, settings, approved, approvedShop, french )
				: HeldPairRoomMessage( roomId, secondRoomId, profile, settings, approved, approvedShop, french );
			if ( CurrentRoom() ) ReplyIfCurrent( caller, roomMessage, CurrentRoom );
			return;
		}

		if ( plan is RestockPlan request )
		{
			if ( profile is null || !CurrentRestock() ) return;
			if ( !request.AmountRequest.HasValue && !CurrentRestockDelivery() ) return;
			var result = request.Third is null
				? (french ? "Estimation indisponible. Deux prix approuvés sont nécessaires."
					: "Estimate unavailable. Both items need approved prices.")
				: (french ? "Estimation indisponible. Trois prix approuvés sont nécessaires."
					: "Estimate unavailable. All three items need approved prices.");
			ShopPrice secondPrice = default, thirdPrice = default;
			if ( TryRestockPrice( approved, approvedShop, request.First, out var firstPrice )
				&& (request.SingleOnly || TryRestockPrice( approved, approvedShop, request.Second, out secondPrice ))
				&& (request.Third is null || TryRestockPrice( approved, approvedShop, request.Third, out thirdPrice )) )
			{
				result = EstimateRestockList( request, profile, settings, firstPrice, secondPrice, french, thirdPrice, out var amounts );
				if ( request.AmountRequest is Guid amountNonce )
				{
					if ( amountNonce == Guid.Empty || !CurrentRestock() ) return;
					using ( Rpc.FilterInclude( caller ) )
					{
						if ( !CurrentRestockDelivery() ) return;
						ReceiveRestockAmounts( caller.Id, amountNonce, amounts.First, amounts.Second, amounts.Third );
					}
					return;
				}
			}
			else if ( request.AmountRequest.HasValue ) return;

			if ( !CurrentRestock() ) return;
			ReplyIfCurrent( caller, result, CurrentRestockDelivery );
			return;
		}

		if ( inspectId is not null )
		{
			if ( desiredTotal.HasValue && !CurrentRestockDelivery() ) return;
			var quantity = profile.Inventory.GetValueOrDefault( inspectId );
			if ( quantity <= 0 && desiredTotal is null ) return;
			if ( desiredTotal is int desired )
			{
				var estimate = french ? "Estimation indisponible. Aucun prix approuvé." : "Estimate unavailable. No approved price.";
				if ( TryRestockPrice( approved, approvedShop, inspectId, out var unit ) )
					estimate = RestockEstimate( inspectId, Math.Max( 0, quantity ), desired, profile, settings, unit, french );

				if ( !CurrentRestock() ) return;
				ReplyIfCurrent( caller, estimate, CurrentRestockDelivery );
				return;
			}
			var locked = session.ProtectedDiscards?.Contains( inspectId ) == true;
			var detail = $"{inspectId} × {quantity}";
			if ( reviewedLabels && inventoryLabels.Get( inspectId, french ) is string label ) detail += $" — {label}";
			detail += french
				? $"\nProtection contre la suppression pour cette session : {(locked ? "activée" : "désactivée")}"
				: $"\nDiscard protection for this session: {(locked ? "on" : "off")}";
			var serverProtected = !settings.CanDiscardProduct( inspectId );
			detail += french
				? $"\nProtection contre la suppression par le serveur : {(serverProtected ? "activée" : "désactivée")}"
				: $"\nServer discard protection: {(serverProtected ? "on" : "off")}";
			var status = french ? "Inconnu" : "Unknown";
			var pricing = "";
			var priced = TryRestockPrice( approved, approvedShop, inspectId, out var price );
			if ( approved is not null )
			{
				if ( approved.Resolve( inspectId ).Definition is null )
					status = french ? "Hors catalogue" : "Delisted";
				else if ( priced )
				{
					status = french ? "Approuvé" : "Approved";
					var ceiling = PurchaseQuotes.StackLimit( price, settings );
					var room = Math.Max( 0, ceiling - quantity );
					pricing = french
						? $"\nPrix unitaire : {DrnMoney.Number( price.Cost )} $ | Limite par compte : {ceiling} | Marge sous la limite : {room}"
						: $"\nUnit price: {DrnMoney.Text( price.Cost )} | Account limit: {ceiling} | Room under limit: {room}";
					if ( room > 0 )
					{
						var estimate = (long)price.Cost * room;
						pricing += french
							? $"\nEstimation au prix catalogue pour {room} unité(s) : {DrnMoney.Number( estimate )} $"
							: $"\nCatalog estimate for {room} more: {DrnMoney.Text( estimate )}";
					}
				}
			}
			bool SameInspection() => CurrentInventoryReader()
				&& profile.Inventory.GetValueOrDefault( inspectId ) == quantity
				&& (session.ProtectedDiscards?.Contains( inspectId ) == true) == locked
				&& settings.CanDiscardProduct( inspectId ) != serverProtected
				&& ReferenceEquals( inspectLabels, inventoryLabels.ActiveSnapshot )
				&& ReferenceEquals( inspectShop, ShopStartup.Get( Scene ) )
				&& ReferenceEquals( inspectCatalog, inspectShop?.CatalogIdentity )
				&& ReferenceEquals( inspectApproval, inspectShop?.ApprovalIdentity( inspectId ) )
				&& (approved is null || (inspectCatalog is not null && ReferenceEquals( approvedShop, inspectShop )));
			bool CurrentDetail() => SameInspection()
				&& TryRestockPrice( approved, approvedShop, inspectId, out var latestPrice ) == priced
				&& (!priced || (latestPrice.Cost == price.Cost && latestPrice.StockLimit == price.StockLimit)) && SameInspection();
			if ( !SameInspection() ) return;
			ReplyIfCurrent( caller, detail + (french ? $"\nCatalogue : {status}" : $"\nCatalog: {status}") + pricing, CurrentDetail );
			return;
		}

		if ( delistedPage is int page )
		{
			bool SameCatalog() => CurrentInventoryReader() && ReferenceEquals( delistedShop, ShopStartup.Get( Scene ) )
				&& ReferenceEquals( delistedCatalog, delistedShop?.CatalogIdentity )
				&& (approved is null || (delistedCatalog is not null && ReferenceEquals( approvedShop, delistedShop )));
			if ( profile is null || !SameCatalog() ) return;
			var displayed = DelistedStacksPage( profile.Inventory, approved, page, french, session.ProtectedDiscards );
			ReplyIfCurrent( caller, displayed.Message, () => SameCatalog()
				&& displayed == DelistedStacksPage( profile.Inventory, approved, page, french, session.ProtectedDiscards ) );
			return;
		}

		const int limit = 3;
		var removedIds = new List<string>( limit + 1 );
		var delisted = 0;
		long units = 0;
		var stacks = 0;
		var protectedIds = session.ProtectedDiscards;
		var originalLimit = settings.MaxPersonalInventoryLocks;
		var snapshotLocks = heldTag is null && protectedIds is not null
			? new HashSet<string>( protectedIds, StringComparer.Ordinal ) : null;
		var summaryRows = new Dictionary<string, (int Quantity, bool Personal, bool Server, bool Delisted, object Approval)>( StringComparer.Ordinal );
		var serverLocks = 0;
		var protectedStacks = 0;
		foreach ( var item in profile.Inventory )
		{
			if ( item.Value <= 0 || (heldTag is not null && !MatchesHeldTag( item.Key, heldTag )) ) continue;
			var blocked = heldTag is not null && !settings.CanDiscardProduct( item.Key );
			var personal = protectedIds?.Contains( item.Key ) == true;
			var removed = approved is not null && approved.Resolve( item.Key ).Definition is null;
			summaryRows.Add( item.Key, (item.Value, personal, blocked, removed, summaryShop?.ApprovalIdentity( item.Key )) );
			if ( blocked ) serverLocks++;
			if ( personal ) protectedStacks++;
			if ( removed )
			{
				delisted++;
				// Keep the first three ordinal IDs without sorting the entire inventory.
				if ( heldTag is null && AddonMetadata.ValidId( item.Key ) )
				{
					var index = 0;
					while ( index < removedIds.Count && string.CompareOrdinal( removedIds[index], item.Key ) < 0 ) index++;
					if ( index < limit ) removedIds.Insert( index, item.Key );
					if ( removedIds.Count > limit ) removedIds.RemoveAt( limit );
				}
			}
			units += item.Value;
			stacks++;
		}

		bool CurrentSource() => CurrentInventoryReader()
			&& ReferenceEquals( protectedIds, session.ProtectedDiscards )
			&& (snapshotLocks is null || snapshotLocks.SetEquals( protectedIds ))
			&& originalLimit == settings.MaxPersonalInventoryLocks
			&& (heldTag is null || ReferenceEquals( taggedLabels, inventoryLabels.ActiveSnapshot ))
			&& ReferenceEquals( summaryShop, ShopStartup.Get( Scene ) )
			&& ReferenceEquals( summaryCatalog, summaryShop?.CatalogIdentity )
			&& (approved is null || (summaryCatalog is not null && ReferenceEquals( approvedShop, summaryShop )));
		bool CurrentTotals()
		{
			if ( !CurrentSource() ) return false;
			// Matching every positive ID and quantity also fixes the first three ordinal delisted IDs.
			var matched = 0;
			foreach ( var item in profile.Inventory )
			{
				if ( item.Value <= 0 || (heldTag is not null && !MatchesHeldTag( item.Key, heldTag )) ) continue;
				if ( !summaryRows.TryGetValue( item.Key, out var row ) || row.Quantity != item.Value
					|| row.Personal != (protectedIds?.Contains( item.Key ) == true)
					|| row.Server != (heldTag is not null && !settings.CanDiscardProduct( item.Key ))
					|| row.Delisted != (approved is not null && approved.Resolve( item.Key ).Definition is null)
					|| !ReferenceEquals( row.Approval, summaryShop?.ApprovalIdentity( item.Key ) ) ) return false;
				matched++;
			}
			return matched == summaryRows.Count && CurrentSource();
		}
		if ( !CurrentSource() ) return;
		if ( heldTag is not null )
		{
			var totals = french
				? $"Étiquette {heldTag} | Unités : {units} | Piles : {stacks}\nPiles protégées par vous : {protectedStacks} | Par le serveur : {serverLocks}"
				: $"Tag {heldTag} | Units: {units} | Stacks: {stacks}\nStacks protected by you: {protectedStacks} | By server: {serverLocks}";
			totals += approved is null
				? (french ? "\nCatalogue indisponible." : "\nCatalog unavailable.")
				: (french ? $"\nPiles hors catalogue : {delisted}" : $"\nDelisted stacks: {delisted}");
			ReplyIfCurrent( caller, totals, CurrentTotals );
			return;
		}

		var message = french
			? $"Inventaire | Unités : {units} | Piles : {stacks}"
			: $"Inventory | Units: {units} | Stacks: {stacks}";
		if ( approved is not null )
			message += french ? $" | Piles hors catalogue : {delisted}" : $" | Delisted stacks: {delisted}";
		if ( removedIds.Count > 0 )
		{
			message += "\n" + string.Join( ", ", removedIds );
			var more = delisted - removedIds.Count;
			if ( more > 0 ) message += french ? $" (+{more} de plus)" : $" (+{more} more)";
		}
		if ( protectedIds is { Count: > 0 } )
		{
			var unprotectedStacks = stacks - protectedStacks;
			var depleted = protectedIds.Count - protectedStacks;
			message += french
				? $"\nProtection contre la suppression | Piles protégées : {protectedStacks} | Non protégées : {unprotectedStacks} | Protections sans stock : {depleted}"
				: $"\nDiscard protection | Protected stacks: {protectedStacks} | Unprotected stacks: {unprotectedStacks} | Locks on depleted items: {depleted}";
		}
		if ( settings.MaxPersonalInventoryLocks < 64 )
		{
			var lockLimit = settings.MaxPersonalInventoryLocks;
			var lockCount = protectedIds?.Count ?? 0;
			var freeLocks = Math.Max( 0, lockLimit - lockCount );
			message += french ? $"\nPlaces libres pour les protections : {freeLocks}/{lockLimit}" : $"\nFree personal lock slots: {freeLocks}/{lockLimit}";
			if ( lockCount > lockLimit )
				message += french ? $" | Dépassement : {lockCount - lockLimit}. Protections conservées."
					: $" | Over limit by {lockCount - lockLimit}. Existing locks kept.";
		}
		ReplyIfCurrent( caller, message, CurrentTotals );
	}

	private void ShowLowStacks( Connection caller, int maximumQuantity, int page, bool french, Guid? request = null ) =>
		ShowStacksByQuantity( caller, maximumQuantity, page, french, request, high: false );

	private void ShowStackRange( Connection caller, int minimum, int maximum, int page, Guid request )
	{
		if ( request == Guid.Empty || minimum < 1 || minimum > maximum || maximum > 9999 || page is < 1 or > 9999 ) return;
		ShowStacksByQuantity( caller, maximum, page, false, request, high: false, rangeMinimum: minimum );
	}

	private void ShowStackRangeTotals( Connection caller, int minimum, int maximum, Guid request )
	{
		if ( request == Guid.Empty || minimum < 1 || minimum > maximum || maximum > 9999 ) return;
		ShowStacksByQuantity( caller, maximum, 1, false, request, high: false, rangeMinimum: minimum, totalsOnly: true );
	}

	// The first page needs only four entries and, for text, one extra row for the next-page hint.
	private static List<KeyValuePair<string, int>> FirstQuantityRows(
		IEnumerable<KeyValuePair<string, int>> source, bool high, int limit )
	{
		var best = new List<KeyValuePair<string, int>>( limit );
		foreach ( var item in source )
		{
			var index = best.Count;
			while ( index > 0 )
			{
				var prior = best[index - 1];
				var before = item.Value == prior.Value
					? StringComparer.Ordinal.Compare( item.Key, prior.Key ) < 0
					: (high ? item.Value > prior.Value : item.Value < prior.Value);
				if ( !before ) break;
				index--;
			}
			if ( index == limit ) continue;
			if ( best.Count == limit ) best.RemoveAt( limit - 1 );
			best.Insert( index, item );
		}
		return best;
	}

	private void ShowStacksByQuantity( Connection caller, int threshold, int page, bool french, Guid? request, bool high, int? rangeMinimum = null, bool totalsOnly = false )
	{
		if ( request == Guid.Empty ) return;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => ProfileReady( caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		var now = Time.NowDouble;
		if ( !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		var settings = RpConfig.Current;
		var enabled = settings.Enabled( "Inventory" );
		bool CurrentPageReader() => CurrentReader() && Current == this && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" ) == enabled;
		if ( !enabled )
		{
			if ( request.HasValue ) return;
			ReplyIfCurrent( caller, french ? "Inventaire désactivé." : "Inventory is disabled.", CurrentPageReader );
			return;
		}

		const int size = 4;
		if ( threshold is < 1 or > 9999 || page is < 1 or > 9999
			|| (rangeMinimum is int min && (min < 1 || min > threshold)) )
		{
			if ( request.HasValue ) return;
			var error = rangeMinimum.HasValue
				? (french ? "Plage de quantités ou page invalide." : "Invalid quantity range or page.")
				: (french ? "Quantité maximale ou page invalide." : "Invalid maximum quantity or page.");
			ReplyIfCurrent( caller, error, CurrentPageReader );
			return;
		}

		if ( profile is null ) return;
		var lower = rangeMinimum ?? 1;
		var filtered = high
			? profile.Inventory.Where( item => item.Value >= threshold )
			: profile.Inventory.Where( item => item.Value >= lower && item.Value <= threshold );
		bool CurrentStackReader() => CurrentReader() && Current == this && ReferenceEquals( settings, RpConfig.Current );
		if ( totalsOnly )
		{
			if ( request is not Guid totalsRequest || !rangeMinimum.HasValue || high ) return;
			bool TryTotals( out int stacks, out long units )
			{
				stacks = 0;
				units = 0;
				foreach ( var item in filtered )
				{
					if ( !Purchase.ValidProduct( item.Key ) ) return false;
					stacks++;
					units += item.Value;
				}
				return true;
			}

			if ( !TryTotals( out var count, out var total ) || !CurrentStackReader() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentStackReader() || !TryTotals( out var currentCount, out var currentTotal )
					|| currentCount != count || currentTotal != total ) return;
				ReceiveStackRangeTotals( caller.Id, totalsRequest, count, total );
			}
			return;
		}
		List<KeyValuePair<string, int>> ReadRows( int take )
		{
			if ( page == 1 ) return FirstQuantityRows( filtered, high, take );
			var ranked = high ? filtered.OrderByDescending( item => item.Value ) : filtered.OrderBy( item => item.Value );
			return ranked.ThenBy( item => item.Key, StringComparer.Ordinal )
				.Skip( (page - 1) * size ).Take( take ).ToList();
		}

		if ( request is Guid nonce )
		{
			var selected = ReadRows( size );
			if ( !CurrentStackReader() || selected.Any( item => !Purchase.ValidProduct( item.Key ) ) ) return;
			string Slot( int index ) => index < selected.Count ? selected[index].Key : "";
			using ( Rpc.FilterInclude( caller ) )
			{
				// Compare both the ordered IDs and the quantities that determined their positions.
				if ( !CurrentStackReader() || !selected.SequenceEqual( ReadRows( size ) ) ) return;
				if ( rangeMinimum.HasValue )
					ReceiveStackRange( caller.Id, nonce, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
				else if ( high )
					ReceiveHighStackChoices( caller.Id, nonce, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
				else
					ReceiveLowStackChoices( caller.Id, nonce, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			}
			return;
		}

		var rows = new List<string>( size + 1 );
		var displayed = ReadRows( size + 1 );
		var locks = session.ProtectedDiscards;
		var snapshot = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		foreach ( var item in displayed )
		{
			if ( rows.Count == size )
			{
				if ( page < 9999 ) rows.Add( french ? $"Page suivante : {page + 1}" : $"Next page: {page + 1}" );
				break;
			}
			rows.Add( InventoryStackRow( item.Key, item.Value, snapshot, french ) );
		}

		if ( rows.Count == 0 )
		{
			if ( page > 1 ) rows.Add( french ? "Aucun objet sur cette page." : "No items on that page." );
			else if ( rangeMinimum.HasValue )
				rows.Add( french ? "Aucune pile dans cette plage de quantités." : "No stacks in this quantity range." );
			else rows.Add( french ? "Aucune pile ne correspond à cette quantité maximale." : "No stacks match this quantity limit." );
		}
		if ( rangeMinimum.HasValue )
			rows.Insert( 0, french ? $"Quantité par pile : de {lower} à {threshold} inclus"
				: $"Units per stack: {lower} to {threshold} inclusive" );

		// Include the lookahead row that controls the next-page hint.
		ReplyIfCurrent( caller, string.Join( "\n", rows ), () => CurrentPageReader()
			&& ReferenceEquals( locks, session.ProtectedDiscards ) && (locks is null || snapshot.SetEquals( locks ))
			&& displayed.SequenceEqual( ReadRows( size + 1 ) ) );
	}

	private void ShowInventoryPage( Connection caller, int page, bool? language = null, bool largestFirst = false, bool unprotectedOnly = false, bool byLabel = false, string term = null, Guid? choices = null, bool totalsOnly = false, bool smallestFirst = false )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| !Connection.All.Contains( caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => Current == this && ProfileReady( caller ) && sessions[caller.Id] == session
			&& caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		var now = Time.NowDouble;
		if ( profile is null || !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() ) return;
		var settings = RpConfig.Current;
		if ( !settings.Enabled( "Characters" ) ) return;
		var enabled = settings.Enabled( "Inventory" );
		bool CurrentPolicy() => CurrentReader() && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" ) == enabled;
		if ( !enabled )
		{
			if ( choices.HasValue ) return;
			ReplyIfCurrent( caller, language == true ? "Inventaire désactivé." : "Inventory is disabled.", CurrentPolicy );
			return;
		}

		var reviewed = language.HasValue && inventoryLabels.TryRefresh( out _ );
		if ( !CurrentPolicy() ) return;
		var holdings = new Dictionary<string, int>( profile.Inventory, StringComparer.Ordinal );
		bool CurrentHoldings() => CurrentPolicy() && profile.Inventory.Count == holdings.Count
			&& profile.Inventory.All( item => holdings.TryGetValue( item.Key, out var amount ) && amount == item.Value );
		if ( language is not bool french )
		{
			ReplyIfCurrent( caller, InventoryPage.Format( holdings, page ), CurrentHoldings );
			return;
		}

		var publication = inventoryLabels.ActiveSnapshot;
		var locks = session.ProtectedDiscards;
		var snapshot = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		bool CurrentPage() => CurrentHoldings() && ReferenceEquals( publication, inventoryLabels.ActiveSnapshot )
			&& ReferenceEquals( locks, session.ProtectedDiscards ) && (locks is null || snapshot.SetEquals( locks ));
		var labels = reviewed ? inventoryLabels : null;
		if ( choices is Guid request )
		{
			const int size = 4;
			if ( !byLabel || term is null || request == Guid.Empty || page is < 1 or > int.MaxValue / size ) return;
			var matches = InventoryLabelRows( holdings, labels, french, term );
			if ( totalsOnly )
			{
				var rows = matches.ToArray();
				var units = InventoryLabelUnits( rows );
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentPage() ) return;
					ReceiveInventoryLabelTotals( caller.Id, request, rows.Length, units );
				}
				return;
			}
			var selected = matches
				.Skip( (page - 1) * size ).Take( size ).Select( item => item.Key ).ToArray();
			if ( selected.Any( id => !Purchase.ValidProduct( id ) ) ) return;
			string Slot( int index ) => index < selected.Length ? selected[index] : "";
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentPage() ) return;
				ReceiveInventoryLabelChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			}
			return;
		}
		var message = LocalizedInventoryPage( holdings, page, french, labels,
			largestFirst, snapshot, unprotectedOnly, byLabel, term, smallestFirst );
		ReplyIfCurrent( caller, message, CurrentPage );
	}

	private static IEnumerable<KeyValuePair<string, int>> InventoryLabelRows( IReadOnlyDictionary<string, int> holdings,
		InventoryLabelsConfig labels, bool french, string term ) =>
		holdings.Where( item => item.Value > 0 && (term is null || item.Key.Contains( term, StringComparison.OrdinalIgnoreCase )
			|| labels?.Get( item.Key, french )?.Contains( term, StringComparison.OrdinalIgnoreCase ) == true) )
			.OrderBy( item => labels?.Get( item.Key, french ) ?? item.Key, StringComparer.OrdinalIgnoreCase )
			.ThenBy( item => item.Key, StringComparer.Ordinal );

	private static long InventoryLabelUnits( IEnumerable<KeyValuePair<string, int>> rows ) =>
		rows.Sum( item => (long)item.Value );

	private static string LocalizedInventoryPage( IReadOnlyDictionary<string, int> holdings, int page, bool french,
		InventoryLabelsConfig labels, bool largestFirst, HashSet<string> protectedIds, bool unprotectedOnly, bool byLabel, string term, bool smallestFirst )
	{
		const int size = 4;
		if ( page < 1 || page > int.MaxValue / size ) return french ? "Page invalide." : "Invalid page.";
		var sortedRows = byLabel ? InventoryLabelRows( holdings, labels, french, term ) : null;
		if ( smallestFirst )
		{
			var positive = holdings.Where( item => item.Value > 0 );
			// Without search totals the fifth row is enough to decide whether to show Next.
			sortedRows = page == 1 && term is null
				? FirstQuantityRows( positive, false, size + 1 )
				: positive.OrderBy( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal );
		}
		if ( term is not null && sortedRows is not null ) sortedRows = sortedRows.ToArray();
		var count = sortedRows?.Count() ?? (largestFirst
			? holdings.Count( item => item.Value > 0 && (!unprotectedOnly || protectedIds?.Contains( item.Key ) != true) )
			: holdings.Count);
		string WithSearchTotals( string message )
		{
			if ( term is null || sortedRows is null ) return message;
			var units = InventoryLabelUnits( sortedRows );
			var personal = sortedRows.Count( item => protectedIds?.Contains( item.Key ) == true );
			return french ? $"{message}\nPiles trouvées : {count} | Unités : {units} | Protections personnelles contre la suppression : {personal}"
				: $"{message}\nMatching stacks: {count} | Units: {units} | Personal discard locks: {personal}";
		}

		if ( term is not null && count == 0 )
			return WithSearchTotals( french ? "Aucun objet ne correspond à cette recherche." : "No items match this search." );
		if ( unprotectedOnly && count == 0 )
			return french ? "Aucune pile sans protection contre la suppression." : "No stacks without discard protection.";
		if ( count == 0 ) return french ? "Votre inventaire est vide." : "Your inventory is empty.";
		var skip = (page - 1) * size;
		if ( skip >= count ) return WithSearchTotals( french ? "Aucun objet sur cette page." : "No items on that page." );

		var rows = new List<string>( size + 1 );
		var ordered = sortedRows ?? (largestFirst
			? InventoryPage.Largest( holdings, unprotectedOnly ? protectedIds : null )
			: holdings.OrderBy( item => item.Key, StringComparer.Ordinal ));
		foreach ( var item in ordered.Skip( skip ).Take( size ) )
		{
			var row = InventoryStackRow( item.Key, item.Value, protectedIds, french );
			rows.Add( labels?.Get( item.Key, french ) is string label ? $"{row} — {label}" : row );
		}
		if ( count > skip + size )
			rows.Add( french ? $"Page suivante : {page + 1}" : $"Next page: {page + 1}" );
		return WithSearchTotals( string.Join( "\n", rows ) );
	}

	partial void ReadItemCount( Connection owner, string id, bool french, ref string message )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !Purchase.ValidProduct( id )
			|| !ProfileReady( owner ) || !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| !RpConfig.Current.Enabled( "Characters" ) || !RpConfig.Current.Enabled( "Inventory" ) ) return;

		var session = sessions[owner.Id];
		var profile = Accounts.Get( owner.Id );
		var settings = RpConfig.Current;
		var count = profile.Inventory.GetValueOrDefault( id );
		if ( count <= 0 )
		{
			message = $"{id} × 0";
			return;
		}

		var labels = inventoryLabels;
		var reviewed = labels.TryRefresh( out _ );
		if ( !ProfileReady( owner ) || sessions[owner.Id] != session || !owner.IsActive
			|| !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| !ReferenceEquals( profile, Accounts.Get( owner.Id ) ) || !ReferenceEquals( settings, RpConfig.Current ) ) return;

		message = $"{id} × {count}";
		if ( reviewed && labels.Get( id, french ) is string label ) message += $" — {label}";
		if ( reviewed && labels.GetCountNote( id, french ) is string note ) message += $"\n{note}";
	}

	partial void FindInventory( Connection owner, string query, int page, bool french, ref string message )
	{
		const int size = 4;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner )
			|| !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| page is < 1 or > 9999 || query is not { Length: >= 1 and <= 48 }
			|| !RpConfig.Current.Enabled( "Characters" ) ) return;
		if ( !RpConfig.Current.Enabled( "Inventory" ) )
		{
			message = french ? "Inventaire désactivé." : "Inventory is disabled.";
			return;
		}

		var session = sessions[owner.Id];
		var profile = Accounts.Get( owner.Id );
		var settings = RpConfig.Current;
		var labels = inventoryLabels;
		var reviewed = labels.TryRefresh( out _ );
		if ( !ProfileReady( owner ) || sessions[owner.Id] != session || !owner.IsActive
			|| !ReferenceEquals( Connection.Find( owner.Id ), owner )
			|| !ReferenceEquals( profile, Accounts.Get( owner.Id ) ) || !ReferenceEquals( settings, RpConfig.Current ) ) return;

		bool Matches( string text ) => text?.Contains( query, StringComparison.OrdinalIgnoreCase ) == true;

		// One pass per holding, even when an ID, a label and multiple tags all match.
		var skip = (page - 1) * size;
		var matches = 0;
		var rows = new List<string>( size + 1 );
		foreach ( var item in profile.Inventory.OrderBy( item => item.Key, StringComparer.Ordinal ) )
		{
			if ( item.Value <= 0 ) continue;
			if ( !Matches( item.Key ) && !(reviewed && labels.MatchesLabel( item.Key, query, french ))
				&& !(reviewed && labels.GetTags( item.Key ).Any( Matches )) ) continue;

			matches++;
			if ( matches <= skip || rows.Count == size ) continue;
			var label = reviewed ? labels.Get( item.Key, french ) : null;
			var row = $"{item.Key} × {item.Value}";
			rows.Add( label is null ? row : $"{row} — {label}" );
		}

		var pages = matches == 0 ? 0 : 1 + (matches - 1) / size;
		if ( rows.Count == 0 )
			rows.Add( french ? "Aucun objet correspondant." : "No matching items." );
		else if ( page < pages && page < 9999 )
			rows.Add( french ? $"Page suivante : rp invfindfr {page + 1} {query}" : $"Next page: rp invfind {page + 1} {query}" );

		var totals = french ? $"Résultats : {matches} | Pages : {pages}" : $"Matches: {matches} | Pages: {pages}";
		message = totals + "\n" + string.Join( "\n", rows );
	}
}
