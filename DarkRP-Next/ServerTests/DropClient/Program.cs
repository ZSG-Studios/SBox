// D-12, the player's side of dropping: the details Drop button, what the host's answer shows, and Use on a drop.
// The host's own checks are ServerTests/ItemDrops'; the drop key is Settings'; dragging off the page is DragOffDrop's.
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		checks++;
	}

	var bread = new DrnInventoryRow( "bread", 12, 2, DrnItemActions.Discard, 0 );
	DrnInventoryBrowser.Rows["bread"] = bread;
	var card = new Manage { Row = bread, selectedId = "bread", reviewedRow = bread, amount = 3 };

	card.Press();
	Check( GameManager.Sent.Count == 1 && GameManager.Sent[0].Product == "bread" && GameManager.Sent[0].Quantity == 3, "Drop asks for the picked amount of the selected item" );
	card.Press();
	Check( GameManager.Sent.Count == 1, "a second press waits for the answer" );
	GameManager.Answer( GameManager.Sent[0].Request, DrnItemDropRefusal.None, "bread", 3 );
	Check( card.Line == "Dropped 3 in front of you." && !card.Failed && !card.dropping && card.amount == 1, "the answer is shown and the amount resets" );
	Check( DrnInventoryBrowser.Reloads == 1, "and the inventory is read again" );
	GameManager.Answer( GameManager.Sent[0].Request, DrnItemDropRefusal.None, "bread", 3 );
	Check( DrnInventoryBrowser.Reloads == 1, "a repeated answer is ignored" );

	card.amount = 50;
	card.Press();
	Check( GameManager.Sent[^1].Quantity == GameManager.ItemDropMaxQuantity, "never more than one request may take" );
	GameManager.Answer( Guid.NewGuid(), DrnItemDropRefusal.None, "bread", 8 );
	Check( card.dropping, "an answer to another request is ignored" );
	GameManager.Answer( GameManager.Sent[^1].Request, DrnItemDropRefusal.None, "water", 8 );
	Check( card.dropping, "an answer naming another item is ignored" );
	GameManager.Answer( GameManager.Sent[^1].Request, DrnItemDropRefusal.NotDroppable, "bread", 0 );
	Check( card.Line == "This item can't be dropped." && card.Failed && card.amount == 50, "a refusal says why" );

	// Every refusal the host can send has its own short line, but for the catch-all.
	var lines = Enum.GetValues<DrnItemDropRefusal>().Where( c => c != DrnItemDropRefusal.None ).Select( DrnItemDrops.Reason ).ToList();
	Check( lines.All( l => l.Length is > 0 and < 60 ) && lines.Distinct().Count() == lines.Count, "each refusal reads differently" );

	card.Press();
	RealTime.NowDouble += 7;
	DrnItemDrops.Expire();
	Check( card.dropping, "still waiting inside eight seconds" );
	RealTime.NowDouble += 2;
	DrnItemDrops.Expire();
	Check( !card.dropping && card.Failed && card.Line.StartsWith( "No answer" ), "a lost request ends with a line" );

	GameManager.Refuse = true;
	card.Press();
	Check( !card.dropping && card.Failed && card.Line == "Dropping is unavailable right now.", "nothing sent: says so and unlocks" );
	GameManager.Refuse = false;

	var before = GameManager.Sent.Count;
	foreach ( var (row, what) in new[] {
		(bread with { Actions = 0 }, "job gear and starting tools offer no drop"),
		(bread with { Flags = DrnItemFlags.Protected }, "the player's own lock holds"),
		(bread with { Flags = DrnItemFlags.ServerProtected }, "the server's lock holds"),
		(bread with { Equipped = 12 }, "equipped units stay") } )
	{
		DrnInventoryBrowser.Rows["bread"] = card.Row = card.reviewedRow = row;
		card.Press();
		Check( GameManager.Sent.Count == before, what );
	}
	DrnInventoryBrowser.Rows["bread"] = card.Row = card.reviewedRow = bread;

	// ---- Use on a dropped item ----
	var controller = new PlayerController();
	var player = new Player { Health = 100, Controller = controller };
	Player.Local = player;
	var drop = new DrnItemDrop { Label = "Bread", Quantity = 2 };
	Component.IPressable press = drop;
	var mine = new Component.IPressable.Event( controller );
	Check( press.GetTooltip( mine ) is { Title: "Bread ×2", Description: "Pick up" }, "the Use prompt names the item and amount" );
	Check( press.CanPress( mine ) && press.Press( mine ) && GameManager.Pickups.SequenceEqual( [drop.DropId] ), "Use asks the host for this drop" );
	Check( !press.Press( new( new PlayerController() ) ), "someone else's press sends nothing from here" );
	player.Health = 0;
	Check( !press.CanPress( mine ) && !press.Press( mine ), "a dead player can't use it" );
	player.Health = 100;
	drop.Quantity = 0;
	Check( press.GetTooltip( mine ) == null && !press.Press( mine ), "an empty drop offers nothing" );
	drop.Quantity = 1;
	drop.Active = false;
	Check( !press.Press( mine ) && GameManager.Pickups.Count == 1, "a removed drop sends nothing" );

	Console.WriteLine( $"DropClient: {checks} checks passed" );
} );

namespace Sandbox
{
	public static class RealTime { public static double NowDouble; }
}

public class Component
{
	public bool Active = true;
	public interface IPressable
	{
		Tooltip? GetTooltip( Event e );
		bool CanPress( Event e );
		bool Press( Event e );
		public record struct Tooltip( string Title, string Icon, string Description );
		public record struct Event( object Source );
	}
}
public sealed class PlayerController { public bool IsValid() => true; }
public sealed class Player
{
	public static Player Local;
	public float Health;
	public PlayerController Controller;
	public bool IsValid() => true;
	public static Player FindLocalPlayer() => Local;
}
public sealed partial class DrnItemDrop
{
	public Guid DropId { get; } = Guid.NewGuid();
	public string Label;
	public int Quantity;
}

public sealed class GameManager
{
	public const int ItemDropMaxQuantity = 8;
	public static bool Refuse;
	public static readonly List<(Guid Request, string Product, int Quantity)> Sent = new();
	public static readonly List<Guid> Pickups = new();
	internal static event Action<Guid, DrnItemDropRefusal, string, int> ItemDropResult;
	public static bool RequestItemDrop( Guid request, string product, int quantity )
	{
		if ( Refuse ) return false;
		Sent.Add( (request, product, quantity) );
		return true;
	}
	public static bool RequestItemPickup( Guid id ) { Pickups.Add( id ); return true; }
	internal static void Answer( Guid request, DrnItemDropRefusal code, string product, int quantity ) => ItemDropResult?.Invoke( request, code, product, quantity );
}

namespace DarkRPNext.Client
{
	[Flags] public enum DrnItemActions { Discard = 1 }
	[Flags] public enum DrnItemFlags { Protected = 1, ServerProtected = 2 }
	public sealed record DrnInventoryRow( string Id, int Quantity, int Equipped, DrnItemActions Actions, DrnItemFlags Flags );
	internal static class DrnInventoryBrowser
	{
		public static readonly Dictionary<string, DrnInventoryRow> Rows = new();
		public static int Reloads, Session;
		public static bool Available = true;
		public static DrnInventoryRow Find( string id ) => Rows.GetValueOrDefault( id );
		public static void Reload() => Reloads++;
	}

	// The card's state around the copied members.
	public sealed partial class Manage
	{
		public DrnInventoryRow Row, reviewedRow;
		public string selectedId, status;
		// What happened to a drop is a notification card now (DrnItemDrops.Tell).
		private static DrnNotify.Card Told => DrnNotify.Shown.LastOrDefault( c => c.Key == "inventory-drop" );
		public string Line => Told?.Title;
		public bool Failed => Told is not null && Told.Kind != DrnNotifyKind.Success;
		public int amount = 1, session;
		private int selection;
		public bool dropping, confirming;
		private bool Busy => dropping;
		private bool Allowed() => true;
		private bool CurrentSession() => true;
		private void StateHasChanged() { }
		public void Press() => Drop( Row );
	}
}
