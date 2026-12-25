// U2-09: inventory categories incl. Favorites; unsupported hidden (UI-Plan section 10).
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}

var host = new Host();
var page = new Page();

void Own( string id, int quantity, string category )
{
	host.profile.Inventory[id] = quantity;
	host.Categories[id] = category;
}
string Tabs() => string.Join( ",", page.Shown().Select( t => t.Label ) );
// The host's answer arrives and the page ticks once.
void Deliver( string filter = "", string term = "" )
{
	host.Ask( filter, term );
	DrnInventoryBrowser.Available = true;
	DrnInventoryBrowser.Category = filter;
	DrnInventoryBrowser.Categories = host.Present;
	page.Settle();
}

// An empty inventory offers only the two filters that are not item types.
Deliver();
Check( host.Present.Count == 0 && Tabs() == "All,Favorites", "no items: only All and Favorites" );

// Every supported category, in the plan's order, whatever order the items were saved in.
foreach ( var category in DrnItemCategories.All.Reverse() ) Own( $"qa.{category}", 1, category );
Deliver();
Check( Tabs() == "All,Favorites,Weapons,Tools,Consumables,Armor,Gear,Materials,Other", "all seven item categories and Favorites have a tab" );
Check( host.Present.SequenceEqual( DrnItemCategories.All ), "the host reports them in presentation order" );
Check( page.Shown().All( t => !string.IsNullOrEmpty( t.Label ) && !string.IsNullOrEmpty( t.Icon ) && t.Label != t.Id ), "every tab has a readable label and an icon" );

// Unsupported ones are hidden: not owned, owned at zero, or not a known category.
host.profile.Inventory.Clear();
Own( "qa.bread", 2, DrnItemCategories.Consumables );
Own( "qa.vest", 1, DrnItemCategories.Armor );
Own( "qa.ore", 0, DrnItemCategories.Materials );
Own( "qa.boat", 1, "vehicles" );
Deliver();
Check( Tabs() == "All,Favorites,Consumables,Armor", "a category with no owned item, and an unknown one, get no tab" );
Check( DrnInventoryWire.DecodeCategories( "armor,vehicles,armor,consumables" ).SequenceEqual( new[] { "armor", "consumables" } ),
	"the client drops unknown and repeated category names" );
Check( new DrnItemDefinition { Id = "qa.boat", Category = "vehicles" }.Validate( _ => null ) is { Length: > 0 }, "an item cannot be registered in an unknown category" );
host.profile.Inventory.Remove( "qa.boat" );

// Categories describe the whole inventory, not the filtered page.
Deliver( DrnItemCategories.Armor );
Check( host.Rows.Count == 1 && host.Rows[0].Id == "qa.vest" && host.Present.Count == 2, "a category shows its own items and keeps the other tabs" );
Deliver( "", "nothing like this" );
Check( host.Total == 0 && Tabs() == "All,Favorites,Consumables,Armor", "a search with no match keeps the tabs" );
host.Ask( "vehicles" );
Check( host.Status == "Unknown category" && host.Total == 0 && host.Present.Count == 2, "the host refuses an unknown filter and returns no items" );

// Favorites.
page.category = DrnInventoryFilters.Favorites;
Deliver( DrnInventoryFilters.Favorites );
Check( host.Total == 0 && page.category == DrnInventoryFilters.Favorites && page.NoFavorites( 0, 0 ), "an empty Favorites tab stays open with its own empty state" );
page.query = "x";
Check( !page.NoFavorites( 0, 0 ), "a search inside Favorites shows the search's empty state instead" );
page.query = "";
host.Favorites.Add( "qa.bread" );
Deliver( DrnInventoryFilters.Favorites );
Check( host.Total == 1 && host.Rows[0].Id == "qa.bread" && host.Rows[0].Flags.HasFlag( DrnItemFlags.Favorite ) && !page.NoFavorites( 1, 0 ),
	"Favorites lists the favourite items only" );

// The last item leaves a category.
page.category = DrnItemCategories.Armor;
page.selected = "qa.vest";
page.queuedOffset = 64;
host.profile.Inventory.Remove( "qa.vest" );
Deliver( DrnItemCategories.Armor );
Check( page.category == "" && page.selected == null && page.queuedOffset == 0 && Tabs() == "All,Favorites,Consumables",
	"losing the last item drops the tab and returns to All" );

// A page still waiting for its answer does not move the player.
page.category = DrnItemCategories.Consumables;
DrnInventoryBrowser.Category = "";
DrnInventoryBrowser.Categories = Array.Empty<string>();
page.Settle();
Check( page.category == DrnItemCategories.Consumables, "an answer for another tab does not reset the chosen one" );
DrnInventoryBrowser.Available = false;
DrnInventoryBrowser.Category = DrnItemCategories.Consumables;
page.Settle();
Check( page.category == DrnItemCategories.Consumables, "a failed read keeps the chosen tab for Retry" );

Console.WriteLine( failed == 0 ? $"InventoryCategories passed {passed} checks" : $"InventoryCategories: {failed} failed, {passed} passed" );
return failed == 0 ? 0 : 1;
