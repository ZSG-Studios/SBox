global using DarkRPNext;
// Only what DrnItemManage.razor.cs touches. Requests are recorded; replies are raised by the test.
namespace Sandbox { public static class RealTime { public static double NowDouble; } }
namespace Sandbox.UI
{
	public class Panel
	{
		public bool IsDeleting;
		public bool IsValid() => true;
		public void AddClass( string name ) { }
		public void StateHasChanged() { }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual void OnParametersSet() { }
	}
}
namespace DarkRPNext.Client
{
	public record View( bool Open, bool CanDiscard, string Question, Action Ask, Action Confirm, Action Cancel, Action Less, Action More );
	public partial class DrnItemManage : Sandbox.UI.Panel
	{
		public DrnInventoryRow Row;
		public Func<bool> CanAct;

		// The page reports through DrnNotify (../NotifyDouble.cs): the last card under its key.
		private static DrnNotify.Card Told => DrnNotify.Shown.LastOrDefault( c => c.Key == "inventory-item" );
		public string Status => Told?.Title ?? "";
		public bool Failed => Told?.Kind == DrnNotifyKind.Warning;
		public bool Waiting => Busy;
		public int Amount => amount;
		public void Parameters() => OnParametersSet();
	}
	public static class DrnInventoryBrowser
	{
		public static int Session = 1;
		public static bool Available = true;
		public static DrnInventoryRow Current;
		public static DrnInventoryRow Find( string id ) => Current?.Id == id ? Current : null;
		public static bool BindSession() => true;
		public static void Reload() { }
	}
	public static class DrnItemDrops
	{
		public static void Expire() { }
		public static bool Droppable( DrnInventoryRow row ) => false;
		public static int Most( DrnInventoryRow row ) => 1;
		public static bool Send( DrnInventoryRow row, int amount, Action<bool> done ) => false;
	}
	public static class GameManager
	{
		public static readonly List<(string Id, int Amount, Guid Request, int Held)> Discards = new();
		public static Guid LimitRequest;
		public static void RequestReviewedDiscard( string id, int amount, string request, int held ) => Discards.Add( (id, amount, Guid.Parse( request ), held) );
		public static void ReadDiscardLimit( Guid request ) => LimitRequest = request;
		public static void SetReviewedProtection( string id, int held, bool was, bool on, bool french, Guid request ) { }
		public static bool RequestItemFavorite( Guid request, string id, bool on ) => true;
		public static void PreviewNearbyInventoryGive( string id, int quantity, bool french ) { }
		public static event Action<Guid, int> DiscardLimitReply;
		public static event Action<Guid, string, int, int, DrnDiscardRefusal> InventoryDiscardOutcome;
		public static event Action<Guid, string, int> InventoryDiscardPending { add { } remove { } }
		public static event Action<Guid, string, int, bool, bool> ReviewedProtectionResult { add { } remove { } }
		public static event Action<Guid, string, bool, string> ItemFavoriteReply { add { } remove { } }
		public static void Limit( int value ) => DiscardLimitReply?.Invoke( LimitRequest, value );
		public static void Outcome( int removed, int held, DrnDiscardRefusal reason ) =>
			InventoryDiscardOutcome?.Invoke( Discards[^1].Request, Discards[^1].Id, removed, held, reason );
	}
}
