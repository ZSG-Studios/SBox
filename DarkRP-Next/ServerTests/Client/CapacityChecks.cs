using DarkRPNext;
using DarkRPNext.Client;

public sealed partial class GameManager
{
	internal const int InventoryMaxStacks = 4096;
	internal static Guid CapacityRequest { get; set; }
	internal static int CapacitySendAttempts { get; set; }
	internal static bool CapacitySendSucceeds { get; set; } = true;
	internal static event Action<Guid, int, int, int, int> InventoryCapacityReply;

	internal static bool RequestInventoryCapacity( Guid request )
	{
		CapacityRequest = request;
		CapacitySendAttempts++;
		return CapacitySendSucceeds;
	}

	internal static void DeliverCapacity( Guid request, int used, int limit, int units ) =>
		InventoryCapacityReply?.Invoke( request, used, limit, units, 0 );
}

namespace DarkRPNext.Client
{
	internal static partial class DrnInventoryBrowser
	{
		internal static int DevCapacityUsed => -1;
	}

	public partial class DrnInventoryPage
	{
		internal string CapacitySubtitle => ItemsSubtitle( 0, 0 );
		internal int CapacityRenders { get; private set; }
		internal void TickCapacityFixture() => TickCapacity();
		internal void DisposeCapacityFixture() => UnsubscribeCapacity();
		private bool SyncSession() => true;
		private void StateHasChanged() => CapacityRenders++;
		private static string ItemCount( int items, int weapons ) => "1 item";
	}
}

internal static class CapacityChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var scope = (GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
			RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest,
			GameManager.CapacityRequest, GameManager.CapacitySendAttempts, GameManager.CapacitySendSucceeds);
		var page = new DrnInventoryPage();
		try
		{
			Game.ActiveScene = new();
			GameManager.Current = new();
			Game.IsOnMenu = Game.IsMainMenuVisible = false;
			Connection.Local = new Connection( 2408 );
			Connection.All = [Connection.Local];
			Player.Local = new Player { Owner = Connection.Local, GameObject = new( true, "Capacity QA pawn" ) };
			RealTime.NowDouble = 20;
			GameManager.CapacityRequest = Guid.Empty;
			GameManager.CapacitySendAttempts = 0;
			GameManager.CapacitySendSucceeds = true;
			DrnInventoryBrowser.Reset();
			var row = new DrnInventoryRow( "qa.pack", 1, 0, "Pack", DrnItemCategories.Gear,
				DrnItemActions.None, "", DrnItemFlags.None, 0, "" );

			Guid OpenCapacityRead( long revision )
			{
				RealTime.NowDouble++;
				check( DrnInventoryBrowser.Read( 0, "", "", DrnInventorySort.Name ), "capacity fixture reads a new inventory page" );
				GameManager.DeliverInventoryBrowse( GameManager.InventoryBrowseRequest, revision, row );
				var previous = GameManager.CapacityRequest;
				page.TickCapacityFixture();
				var request = GameManager.CapacityRequest;
				check( request != Guid.Empty && request != previous, "a finished inventory page starts a fresh capacity request" );
				return request;
			}

			Guid RetryAtOneSecond( Guid failedRequest, string failure )
			{
				var failedAt = RealTime.NowDouble;
				var attempts = GameManager.CapacitySendAttempts;
				for ( var frame = 1; frame <= 3; frame++ )
				{
					RealTime.NowDouble = failedAt + frame / 64d;
					page.TickCapacityFixture();
				}
				check( GameManager.CapacitySendAttempts == attempts,
					$"capacity does not retry every frame after {failure}" );
				RealTime.NowDouble = failedAt + 63d / 64;
				page.TickCapacityFixture();
				check( GameManager.CapacitySendAttempts == attempts,
					$"capacity still has not retried just before one second after {failure}" );
				RealTime.NowDouble = failedAt + 1;
				page.TickCapacityFixture();
				var retry = GameManager.CapacityRequest;
				check( retry != Guid.Empty && retry != failedRequest && GameManager.CapacitySendAttempts == attempts + 1,
					$"capacity sends one fresh request at one second after {failure}" );
				return retry;
			}

			void CheckRetryExhausted( Guid retry, string failure )
			{
				var attempts = GameManager.CapacitySendAttempts;
				RealTime.NowDouble += 1;
				page.TickCapacityFixture();
				RealTime.NowDouble += 6;
				page.TickCapacityFixture();
				check( GameManager.CapacitySendAttempts == attempts && GameManager.CapacityRequest == retry
					&& page.CapacitySubtitle == "1 item",
					$"capacity stays unknown without a third attempt in the same generation after repeated {failure}" );
			}

			page.TickCapacityFixture();
			check( GameManager.CapacityRequest == Guid.Empty && page.CapacitySubtitle == "1 item",
				"capacity is absent before any finished inventory page" );
			var first = OpenCapacityRead( 1 );
			GameManager.DeliverCapacity( Guid.NewGuid(), 4096, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item" && page.CapacityRenders == 0,
				"no limit is invented while waiting and an unmatched token cannot add one" );
			GameManager.DeliverCapacity( first, 3686, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item · 3,686 of 4,096 kinds",
				"one kind below the 90 percent boundary does not show nearly full" );

			var second = OpenCapacityRead( 2 );
			GameManager.DeliverCapacity( first, 4096, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item · 3,686 of 4,096 kinds" && page.CapacityRenders == 1,
				"an earlier capacity token cannot replace the display during a fresh request" );
			GameManager.DeliverCapacity( second, 3687, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item · 3,687 of 4,096 kinds · nearly full",
				"nearly full begins at the first whole kind at or above 90 percent" );

			var third = OpenCapacityRead( 3 );
			GameManager.DeliverCapacity( third, 4095, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item · 4,095 of 4,096 kinds · nearly full",
				"one kind below the host limit is still nearly full" );
			var fourth = OpenCapacityRead( 4 );
			GameManager.DeliverCapacity( fourth, 4096, 4096, 9000 );
			check( page.CapacitySubtitle == "1 item · 4,096 of 4,096 kinds · full",
				"full begins exactly at the host limit and takes precedence" );

			var fifth = OpenCapacityRead( 5 );
			GameManager.DeliverCapacity( fifth, 9, 10, 9000 );
			check( page.CapacitySubtitle == "1 item · 9 of 10 kinds · nearly full",
				"the display uses the reported kind limit and count instead of fixed limits or total units" );

			var superseded = OpenCapacityRead( 6 );
			var acceptedRenders = page.CapacityRenders;
			const string accepted = "1 item · 9 of 10 kinds · nearly full";
			RealTime.NowDouble += 0.15625;
			check( DrnInventoryBrowser.Read( 0, "", "", DrnInventorySort.Name ),
				"a newer inventory read can begin while capacity is pending" );
			GameManager.DeliverCapacity( superseded, 10, 10, 9000 );
			check( page.CapacitySubtitle == accepted && page.CapacityRenders == acceptedRenders,
				"a capacity reply cannot refresh the hint after a newer inventory read begins" );
			GameManager.DeliverInventoryBrowse( GameManager.InventoryBrowseRequest, 7, row );
			page.TickCapacityFixture();
			check( GameManager.CapacityRequest == superseded && page.CapacitySubtitle == accepted,
				"the new page retains the last accepted hint and waits for host pacing" );
			RealTime.NowDouble += 0.09375;
			page.TickCapacityFixture();
			var newest = GameManager.CapacityRequest;
			check( newest != Guid.Empty && newest != superseded,
				"the newest page requests capacity once the 250 ms window expires" );
			GameManager.DeliverCapacity( superseded, 10, 10, 9000 );
			check( page.CapacitySubtitle == accepted && page.CapacityRenders == acceptedRenders,
				"a duplicate superseded reply cannot update the hint while the latest capacity request is pending" );
			GameManager.DeliverCapacity( newest, 8, 10, 9000 );
			check( page.CapacitySubtitle == "1 item · 8 of 10 kinds" && page.CapacityRenders == acceptedRenders + 1,
				"the latest generation can update the last accepted capacity hint" );

			var expired = OpenCapacityRead( 8 );
			RealTime.NowDouble += 6;
			GameManager.DeliverCapacity( expired, 10, 10, 9000 );
			check( page.CapacitySubtitle is "1 item" or "1 item · 8 of 10 kinds",
				"a matching reply at the deadline is ignored before Tick runs" );
			page.TickCapacityFixture();
			check( page.CapacitySubtitle == "1 item", "a timeout removes the previously accepted capacity hint" );
			var timeoutRetry = RetryAtOneSecond( expired, "timeout" );
			RealTime.NowDouble += 6;
			page.TickCapacityFixture();
			CheckRetryExhausted( timeoutRetry, "timeouts" );
			var recovered = OpenCapacityRead( 9 );
			GameManager.DeliverCapacity( recovered, 10, 10, 9000 );
			check( page.CapacitySubtitle == "1 item · 10 of 10 kinds · full",
				"a later browse generation requests and receives capacity after timeout" );

			GameManager.CapacitySendSucceeds = false;
			var rejected = OpenCapacityRead( 10 );
			check( page.CapacitySubtitle == "1 item", "a failed send immediately removes the previously accepted capacity hint" );
			var rejectedRetry = RetryAtOneSecond( rejected, "failed send" );
			GameManager.CapacitySendSucceeds = true;
			CheckRetryExhausted( rejectedRetry, "failed sends" );
			var afterRejection = OpenCapacityRead( 11 );
			GameManager.DeliverCapacity( afterRejection, 2, 12, 9000 );
			check( page.CapacitySubtitle == "1 item · 2 of 12 kinds",
				"a later browse generation requests and receives capacity after failed sends" );
		}
		finally
		{
			page.DisposeCapacityFixture();
			DrnInventoryBrowser.Reset();
			(GameManager.Current, Game.ActiveScene, Connection.Local, Connection.All, Player.Local,
				RealTime.NowDouble, Game.IsOnMenu, Game.IsMainMenuVisible, GameManager.InventoryBrowseRequest,
				GameManager.CapacityRequest, GameManager.CapacitySendAttempts, GameManager.CapacitySendSucceeds) = scope;
		}
	}
}
