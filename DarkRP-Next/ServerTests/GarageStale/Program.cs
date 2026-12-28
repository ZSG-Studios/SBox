global using DarkRPNext.Client;
// U4-15: a selected vehicle that leaves the garage is deselected with a note; anything stale or broken changes nothing.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	string buggy = new( '1', 32 ), van = new( '2', 32 );
	string Row( string id, string model, string state = "parked" ) => $"{id}:{model}:{state}";
	var both = Row( buggy, "drn.buggy" ) + "\n" + Row( van, "drn.service_van" );
	var vanOnly = Row( van, "drn.service_van" );
	const string gone = "That vehicle is no longer in your garage.";

	var page = new Page();
	page.Reply( "list", "list", both );
	page.Select( buggy );
	Check( page.SelectedId == buggy && page.NoteText is null, "a selection stands while the car is listed" );

	page.Reply( "list", "list", both );
	Check( page.SelectedId == buggy && page.NoteText is null, "a refresh with the car still there keeps it" );

	page.Reply( "list", "list", vanOnly );
	Check( page.SelectedId is null && page.NoteText is null && DrnNotify.Shown is [{ Title: gone, Kind: DrnNotifyKind.Info, Key: "garage" }], "gone from a new list: deselected, with a plain notification" );

	page = new Page();
	page.Reply( "list", "list", both );
	page.Select( buggy );
	page.Reply( "retrieve", "retrieved", vanOnly );
	Check( page.SelectedId is null, "gone after another action: deselected" );

	page = new Page();
	page.Reply( "list", "list", both );
	page.Select( buggy );
	page.Reply( "list", "list", "" );
	Check( page.SelectedId is null && DrnNotify.Shown[^1].Title == gone && page.Count == 0, "the last car gone: an empty garage, nothing selected" );

	page = new Page();
	page.Reply( "list", "list", both );
	page.Select( buggy );
	page.Reply( "park", "too_far", "" );
	Check( page.SelectedId == buggy && page.Count == 2, "a refusal with no rows keeps the list and selection" );

	page.Reply( "list", "list", "not a row" );
	Check( page.SelectedId == buggy && page.Count == 2, "a malformed reply changes nothing" );

	page.Old( "list", vanOnly );
	Check( page.SelectedId == buggy && page.Count == 2, "a reply to an older request is ignored" );

	page.Fleet = false;
	page.Reply( "list", "list", vanOnly );
	Check( page.SelectedId == buggy && page.Count == 2, "a reply while the fleet is not on screen is ignored" );

	page = new Page();
	page.Reply( "list", "list", both );
	page.Select( buggy );
	page.Lend( buggy );
	page.Reply( "list", "list", vanOnly );
	Check( page.LendId is null, "a car picked for a guest pass is dropped too" );

	page = new Page();
	DrnPlayerSettings.Pins = new() { buggy, van };
	page.Reply( "list", "list", vanOnly );
	Check( DrnPlayerSettings.Pins.SetEquals( new[] { van } ), "a full list drops the pin of a car that is gone" );

	page = new Page();
	DrnDevSession.Active = true;
	DrnPlayerSettings.Pins = new() { buggy, van };
	page.Reply( "list", "list", vanOnly );
	page.Reply( "list", "list", "" );
	Check( DrnPlayerSettings.Pins.SetEquals( new[] { buggy, van } ), "the editor dev session's made-up fleet removes no saved pin" );
	DrnDevSession.Active = false;

	Console.WriteLine( $"GarageStale: {passed} checks passed" );
} );

public static class DrnDevSession
{
	public static bool Active;
}

public static class DrnPlayerSettings
{
	public static HashSet<string> Pins = new();
	public static IReadOnlyCollection<string> GaragePins() => Pins.ToArray();
	public static bool SetGaragePinned( string id, bool pinned ) => pinned ? Pins.Add( id ) : Pins.Remove( id );
}

public sealed partial class Page
{
	private sealed record Vehicle( string Id, string ModelId, bool Parked );
	private enum Load { Loading, Ready, Failed }
	private List<Vehicle> vehicles = new();
	private Load load = Load.Loading;
	private Guid pending;
	private string pendingAction, selectedId, lendId, note;

	public bool Fleet = true;
	public string SelectedId => Selected?.Id;
	public string NoteText => note;
	public string LendId => lendId;
	public int Count => vehicles.Count;

	public void Select( string id ) => selectedId = id;
	public void Lend( string id ) => lendId = id;

	public void Reply( string action, string status, string rows )
	{
		var request = Guid.NewGuid();
		pending = request;
		pendingAction = action;
		ReceiveGarage( request, status, rows );
	}

	public void Old( string status, string rows )
	{
		pending = Guid.NewGuid();
		ReceiveGarage( Guid.NewGuid(), status, rows );
	}

	private bool CurrentFleet() => Fleet;
	private void PickWanted() { }
	private void CountForTab() { }
	private static string ResultText( string status ) => status;
}
