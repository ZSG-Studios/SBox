using DarkRPNext.Api;
using Sandbox.UI;

// c41d3af: every Api.CityGuide opener opens the M menu on a rail page through DrnMenuShell.TryOpenPage, behind the
// same idle gate (CanOpen). No opener restores an old DrnMenuShell topic body, prefills a product or sends a request.
namespace DarkRPNext.Client
{
	public partial class DrnPaymentsPage
	{
		internal static long? PrefilledForChecks => prefill?.Account;
	}

	public partial class DrnShopPage
	{
		internal static string PrefilledForChecks => prefill?.Id;
	}

	public partial class DrnMenuShell
	{
		// True only when this call opened an overlay from idle.
		private static Func<bool> Opener( Action open ) => () =>
		{
			var before = ActiveOverlay( Game.ActiveScene );
			open();
			return before == null && ActiveOverlay( Game.ActiveScene ) != null;
		};

		internal static void CheckGuideOpeners( Action<bool,string> check )
		{
			var scene = Game.ActiveScene;
			scene.Retiring.Clear();
			var counts = (GameManager.Requests.Count, GameManager.Pages.Count, GameManager.GuideActions.Count,
				GameManager.PurchaseQuotes.Count, GameManager.ShopReviews.Count);
			var openers = new (string Name, Func<bool> Open, string Page)[]
			{
				("Jobs", Opener( CityGuide.OpenJobs ), "jobs"),
				("Courier", Opener( CityGuide.OpenCourier ), "jobs"),
				("Shop", Opener( CityGuide.OpenShop ), "shop"),
				("ShopProduct", () => CityGuide.TryOpenShopProduct( "pack.item" ), "shop"),
				("Property", Opener( CityGuide.OpenProperty ), "property"),
				("Voting", Opener( CityGuide.OpenVoting ), "city"),
				("Laws", Opener( CityGuide.OpenLaws ), "city"),
				("Inventory", Opener( CityGuide.OpenInventory ), "inventory"),
				("Collection 1", () => CityGuide.TryOpenCollection( 1 ), "inventory"),
				("Collection 12", () => CityGuide.TryOpenCollection( 12 ), "inventory"),
				("CollectionSources 1", () => CityGuide.TryOpenCollectionSources( 1 ), "inventory"),
				("CollectionSources 12", () => CityGuide.TryOpenCollectionSources( 12 ), "inventory"),
				("Needs", Opener( CityGuide.OpenNeeds ), "inventory"),
				("FoodPicker", Opener( CityGuide.OpenFoodPicker ), "inventory"),
				("Rest", Opener( CityGuide.OpenRest ), "inventory"),
				("RestBenefit", Opener( CityGuide.OpenRestBenefitHelp ), "inventory"),
				("Clinic", Opener( CityGuide.OpenClinicHelp ), "inventory"),
				("ClinicDirectory", Opener( CityGuide.OpenClinicDirectory ), "inventory"),
				("ChatHelp", Opener( CityGuide.OpenChatHelp ), "help"),
				("WhisperHelp", Opener( CityGuide.OpenWhisperHelp ), "help"),
				("AsideHelp", Opener( CityGuide.OpenAsideHelp ), "help"),
				("TeamChatHelp", Opener( CityGuide.OpenTeamChatHelp ), "help"),
				("Postcards", Opener( CityGuide.OpenPostcards ), "messages"), // Addons f5338dd: postcards are letters, on the Messages page
				("PostcardStatus", Opener( CityGuide.OpenPostcardStatus ), "messages"), // Addons f5338dd: postcards are letters, on the Messages page
				("PostcardComposer", Opener( CityGuide.OpenPostcardComposer ), "messages"), // Addons f5338dd: postcards are letters, on the Messages page
				("ActivityHelp", Opener( CityGuide.OpenActivityHelp ), "help"),
			};
			// The Messages rail shows when Communication's DrnMessagesPage is compiled in, as in the game.
			var messagesAdded = DrnMenuPageHost.Compiled.Add( "messages" );
			foreach ( var (name, open, page) in openers )
			{
				pageRequest = null;
				InputFocus.Next = new TextEntry();
				check( !open() && ActiveOverlay( scene ) == null && pageRequest == null, "pending text focus blocks opener " + name );
				InputFocus.Next = null;
				Application.IsFocused = false;
				try { check( !open() && ActiveOverlay( scene ) == null && pageRequest == null, "unfocused window blocks opener " + name ); }
				finally { Application.IsFocused = true; }
				check( open(), "idle opener " + name + " opens the menu" );
				var menu = ActiveOverlay( scene ) as DrnMenuShell;
				check( menu is { atHome: true } && pageRequest == page && RailAfterRoute( menu ) == page && pageRequest == null,
					"opener " + name + " lands on the " + page + " rail page, not an old topic body" );
				check( openers.All( other => !other.Open() ) && ActiveOverlay( scene ) == menu && menu.ShellPage == page
					&& pageRequest == null, "an open menu blocks every opener after " + name );
				var noticeOpens = DrnCityPage.NoticeOpens;
				CityGuide.OpenNotices();
				check( DrnCityPage.NoticeOpens == noticeOpens && ActiveOverlay( scene ) == menu, "OpenNotices never routes over the open menu after " + name );
				Toggle();
				scene.Retiring.Clear();
				check( ActiveOverlay( scene ) == null, "menu closes after opener " + name );
			}
			if ( messagesAdded ) DrnMenuPageHost.Compiled.Remove( "messages" );
			// c7cb075: CityOverlay's focus gate uses DrnFocus.Has (window focus or the editor dev session). With
			// rp_dev_session 1 on the editor host the open menu survives an unfocused window; without it the menu closes.
			var devSaved = (DrnDevSession.Enabled, Application.IsEditor, Networking.IsHost);
			void DevTick( DrnMenuShell shown )
			{
				Application.FrameCount++;
				Input.Suppressed = false;
				Input.Keyboard.Keys = [];
				((Component.ISceneStage)shown).Start();
			}
			try
			{
				Toggle();
				var devMenu = ActiveOverlay( scene ) as DrnMenuShell;
				DrnDevSession.Enabled = Application.IsEditor = Networking.IsHost = true;
				Application.IsFocused = false;
				DevTick( devMenu );
				check( devMenu != null && DrnDevSession.Active && DrnFocus.Has && ActiveOverlay( scene ) == devMenu,
					"the editor dev session keeps the menu open with the window unfocused" );
				(DrnDevSession.Enabled, Application.IsEditor, Networking.IsHost) = devSaved;
				DevTick( devMenu );
				check( !DrnFocus.Has && ActiveOverlay( scene ) == null, "without the dev session an unfocused window closes the menu" );
			}
			finally
			{
				(DrnDevSession.Enabled, Application.IsEditor, Networking.IsHost) = devSaved;
				Application.IsFocused = true;
				if ( ActiveOverlay( scene ) is DrnMenuShell ) Toggle();
				scene.Retiring.Clear();
				pageRequest = null;
			}
			check( DrnFocus.Has && ActiveOverlay( scene ) == null, "focus and idle state are restored after the dev session case" );
			check( !CityGuide.TryOpenShopProduct( " pack.item" ) && !CityGuide.TryOpenShopProduct( "Pack.Item" )
				&& !CityGuide.TryOpenCollection( 0 ) && !CityGuide.TryOpenCollection( 13 )
				&& !CityGuide.TryOpenCollectionSources( 0 ) && !CityGuide.TryOpenCollectionSources( 13 )
				&& ActiveOverlay( scene ) == null && pageRequest == null,
				"invalid product IDs and collection indexes open nothing" );

			// 6675ebc: TryOpenShopProduct hands the exact product to DrnShopPage, and clears it if the menu cannot open.
			DrnShopPage.PrefillProduct( null );
			InputFocus.Next = new TextEntry();
			check( !CityGuide.TryOpenShopProduct( "pack.item" ) && DrnShopPage.PrefilledForChecks == null,
				"pending text focus blocks the product opener before any handoff" );
			InputFocus.Next = null;
			check( !CityGuide.TryOpenShopProduct( " pack.item" ) && DrnShopPage.PrefilledForChecks == null,
				"a padded product ID is never handed to Shop" );
			check( CityGuide.TryOpenShopProduct( "pack.item" ) && DrnShopPage.PrefilledForChecks == "pack.item",
				"the product opener hands the exact product to Shop" );
			var shopMenu = ActiveOverlay( scene ) as DrnMenuShell;
			check( !CityGuide.TryOpenShopProduct( "pack.other" ) && DrnShopPage.PrefilledForChecks == "pack.item"
				&& RailAfterRoute( shopMenu ) == "shop", "an open menu keeps the first product handoff" );
			Toggle();
			scene.Retiring.Clear();
			DrnShopPage.PrefillProduct( "pack.other" );
			Game.IsMainMenuVisible = true;
			try
			{
				check( !CityGuide.TryOpenShopProduct( "pack.item" ) && DrnShopPage.PrefilledForChecks == null
					&& ActiveOverlay( scene ) == null, "a product opener whose page fails to open clears the handoff" );
			}
			finally { Game.IsMainMenuVisible = false; DrnShopPage.PrefillProduct( null ); pageRequest = null; }

			var local = Connection.Local;
			var savedAccount = local.SteamId;
			local.SteamId = new( 76561198000000001 );
			const string bob = "76561198000000022";
			try
			{
				DrnPaymentsPage.PrefillRecipient( 0 );
				foreach ( var bad in new[] { null, "", "abc", "910", " " + bob, bob + " ", "76561198000000001" } )
					check( !CityGuide.TryOpenPaymentRecipient( bad ) && ActiveOverlay( scene ) == null
						&& DrnPaymentsPage.PrefilledForChecks == null, "payment opener rejects recipient '" + bad + "'" );
				InputFocus.Next = new TextEntry();
				check( !CityGuide.TryOpenPaymentRecipient( bob ) && DrnPaymentsPage.PrefilledForChecks == null
					&& ActiveOverlay( scene ) == null, "pending text focus blocks the payment opener before any prefill" );
				InputFocus.Next = null;
				Networking.IsActive = false;
				try
				{
					check( !CityGuide.TryOpenPaymentRecipient( bob ) && DrnPaymentsPage.PrefilledForChecks == null,
						"offline payment opener prefills nothing" );
				}
				finally { Networking.IsActive = true; }
				check( CityGuide.TryOpenPaymentRecipient( bob ) && DrnPaymentsPage.PrefilledForChecks == long.Parse( bob ),
					"payment opener prefills the exact recipient" );
				var menu = ActiveOverlay( scene ) as DrnMenuShell;
				check( menu is { atHome: true } && pageRequest == "payments" && RailAfterRoute( menu ) == "payments",
					"payment opener lands on the payments rail page" );
				check( !CityGuide.TryOpenPaymentRecipient( "76561198000000033" )
					&& DrnPaymentsPage.PrefilledForChecks == long.Parse( bob ) && ActiveOverlay( scene ) == menu,
					"an open menu keeps the first recipient handoff" );
				Toggle();
				scene.Retiring.Clear();
				DrnPaymentsPage.PrefillRecipient( 76561198000000033 );
				Game.IsMainMenuVisible = true;
				try
				{
					check( !CityGuide.TryOpenPaymentRecipient( bob ) && DrnPaymentsPage.PrefilledForChecks == null
						&& ActiveOverlay( scene ) == null, "a payment opener whose page fails to open clears the handoff" );
				}
				finally { Game.IsMainMenuVisible = false; }
			}
			finally
			{
				local.SteamId = savedAccount;
				DrnPaymentsPage.PrefillRecipient( 0 );
				pageRequest = null;
			}
			CheckInventoryRoutes( check );
			check( counts == (GameManager.Requests.Count, GameManager.Pages.Count, GameManager.GuideActions.Count,
				GameManager.PurchaseQuotes.Count, GameManager.ShopReviews.Count),
				"CityGuide openers send no request, page read, quote or review" );
		}

		// e2f965e: a confirmed hotbar item (OpenMealShortcut) and the I/K key (TryOpenInventoryShortcut) open the
		// Inventory rail page behind their existing guards; the old Inventory topic and meal preview are gone.
		private static void CheckInventoryRoutes( Action<bool,string> check )
		{
			var scene = Game.ActiveScene;
			pageRequest = null;
			foreach ( var bad in new[] { null, "", " pack.apple", "Pack.Apple" } )
			{
				OpenMealShortcut( bad );
				check( ActiveOverlay( scene ) == null && pageRequest == null, "an invalid hotbar item opens nothing '" + bad + "'" );
			}
			Application.IsFocused = false;
			try
			{
				OpenMealShortcut( "pack.apple" );
				check( ActiveOverlay( scene ) == null && pageRequest == null, "an unfocused window ignores a hotbar item" );
			}
			finally { Application.IsFocused = true; }
			InputFocus.Next = new TextEntry();
			OpenMealShortcut( "pack.apple" );
			check( ActiveOverlay( scene ) == null && pageRequest == null, "pending text focus blocks the hotbar item route" );
			InputFocus.Next = null;
			OpenMealShortcut( "pack.apple" );
			var menu = ActiveOverlay( scene ) as DrnMenuShell;
			check( menu is { atHome: true } && RailAfterRoute( menu ) == "inventory" && menu.topic != Inventory,
				"a confirmed hotbar item opens the Inventory rail page, not the old Inventory topic" );
			OpenMealShortcut( "pack.other" );
			check( ActiveOverlay( scene ) == menu && menu.ShellPage == "inventory", "an open menu ignores another hotbar item" );
			Toggle();
			scene.Retiring.Clear();

			var shortcut = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.InventoryShortcut.cs" ) );
			var guard = shortcut.IndexOf( "if(!DrnGuideKeys.CityInputFree(scene) || !QuietEntry() || ActiveOverlay(scene)!=null || !SameOwner())", StringComparison.Ordinal );
			var open = shortcut.IndexOf( "return TryOpenPage(\"inventory\");", StringComparison.Ordinal );
			check( shortcut.Contains( "if(!EnglishNavigation(language) || !scene.IsValid()" ) && guard > 0 && open > guard
				&& shortcut.Split( "TryOpenPage(" ).Length == 2 && !shortcut.Contains( "Show(" ) && !shortcut.Contains( "Restore(" )
				&& !shortcut.Contains( "Inventory)" ), "the I/K key keeps its guards, then opens only the Inventory rail page" );
		}
	}
}
