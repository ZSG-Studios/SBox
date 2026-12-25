using DarkRPNext.Client;

var passed = 0;
void Check( bool ok, string what ) { if ( !ok ) throw new Exception( what ); passed++; Console.WriteLine( "ok   " + what ); }
var all = DrnItemActions.Discard | DrnItemActions.Protect;
DrnInventoryRow Stack( int quantity = 5, DrnItemActions? actions = null, DrnItemFlags flags = DrnItemFlags.None, string id = "goods.medkit" ) =>
	new( id, quantity, 0, "Medkit", "consumables", actions ?? all, "", flags, 99, "" );
var allowed = true;
DrnItemManage page = null;
void Show( DrnInventoryRow row )
{
	DrnInventoryBrowser.Current = row;
	page.Row = row;
	page.Parameters();
}
void Fresh( DrnInventoryRow row = null )
{
	page?.OnDeleted();
	allowed = true;
	GameManager.Discards.Clear();
	page = new DrnItemManage { CanAct = () => allowed };
	Show( row ?? Stack() );
	page.Tick();
}
// Opens the box for three of five.
View Open()
{
	Fresh();
	page.Render().More();
	page.Render().More();
	page.Render().Ask();
	return page.Render();
}

return GuardedRunner.Run( () =>
{
	var box = Open();
	Check( box.Open && GameManager.Discards.Count == 0, "Discard opens the box and sends nothing" );
	Check( box.Question == "Discard 3 × Medkit? This can't be undone.", "the box names the amount and the item, and says it is final" );

	box.Cancel();
	Check( !page.Render().Open && GameManager.Discards.Count == 0, "Cancel closes it and sends nothing" );
	box.Confirm();
	Check( GameManager.Discards.Count == 0, "the closed box's confirm button does nothing" );

	box = Open();
	box.Confirm();
	Check( GameManager.Discards is [{ Id: "goods.medkit", Amount: 3, Held: 5 }], "Confirm sends one request: the item, the shown amount, the held count" );
	Check( !page.Render().Open && page.Waiting, "the box closes and the row waits for the answer" );
	box.Confirm();
	page.Render().Ask();
	Check( GameManager.Discards.Count == 1 && !page.Render().Open, "a second press sends nothing, and no new box opens while waiting" );
	GameManager.Outcome( 3, 2, DrnDiscardRefusal.None );
	Check( !page.Waiting && !page.Failed && page.Status == "Discarded 3. You now hold 2.", "the answer is shown" );

	box = Open();
	box.Confirm();
	GameManager.Outcome( 0, 5, DrnDiscardRefusal.Disabled );
	Check( page.Failed && page.Status == "Nothing was discarded. Discarding is off on this server.", "a refusal says why" );

	box = Open();
	Show( Stack( 4 ) );
	Check( !page.Render().Open, "a changed stack closes the box" );
	box.Confirm();
	Check( GameManager.Discards.Count == 0, "and its old confirm button sends nothing" );

	box = Open();
	Show( Stack( id: "goods.apple" ) );
	box.Confirm();
	Check( !page.Render().Open && GameManager.Discards.Count == 0, "selecting another item closes it and sends nothing" );

	box = Open();
	GameManager.Limit( 2 );
	Check( !page.Render().Open && page.Amount == 2, "a lower server limit arriving under the box closes it and lowers the amount" );
	box.Confirm();
	Check( GameManager.Discards.Count == 0, "and the old confirm button sends nothing" );

	box = Open();
	allowed = false;
	box.Confirm();
	Check( GameManager.Discards.Count == 0, "confirm sends nothing once the screen may no longer act" );

	Fresh();
	GameManager.Limit( 0 );
	page.Render().Ask();
	Check( !page.Render().CanDiscard && !page.Render().Open, "with discarding off there is no Discard and no box" );
	foreach ( var (row, what) in new[] { (Stack( flags: DrnItemFlags.Protected ), "an item you protected"),
		(Stack( flags: DrnItemFlags.ServerProtected ), "an item the server protects"), (Stack( actions: DrnItemActions.Protect ), "an item that can't be discarded") } )
	{
		Fresh( row );
		page.Render().Ask();
		Check( !page.Render().CanDiscard && !page.Render().Open, what + " gets no box" );
	}

	var theme = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnConfirmRow.razor" ) );
	Check( theme.Contains( "Disabled=@Busy Pressed=@(() => { Cancelled?.Invoke(); })" ) && theme.Contains( "Disabled=@Busy Pressed=@(() => { Confirmed?.Invoke(); })" ),
		"the shared box wires Cancel and Confirm to those two callbacks (source check)" );
	Console.WriteLine( $"Discard confirmation passed: {passed} checks." );
} );
