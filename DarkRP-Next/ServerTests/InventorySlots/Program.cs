// U5-41: slotted inventory, authoritative browsing, job and special gear, effects.
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}

void Define( string id, string slot, string category, int armor = 0, string[] jobs = null, string capability = "", string weapon = "", string resist = null )
{
	DrnItems.Defined[id] = new()
	{
		Id = id, Slot = slot, Category = category, ArmorPoints = armor, Jobs = jobs ?? Array.Empty<string>(), Capability = capability,
		WeaponPrefab = weapon,
		Actions = slot.Length > 0 ? DrnItemActions.Equip | DrnItemActions.Hotbar : DrnItemActions.Discard,
		Resistances = resist is null ? DrnItemEffects.NoResistances : new Dictionary<string, int> { [resist] = 40 },
	};
	Check( DrnItems.Defined[id].Validate( DrnItems.GetSlot ) is null, $"{id} is a valid definition" );
}
Define( "qa.vest", "armor", DrnItemCategories.Armor, armor: 50 );
Define( "qa.boots", "special", DrnItemCategories.Gear, resist: "fall" );
Define( "qa.kit", "job", DrnItemCategories.Gear, jobs: new[] { "drn.medic" } );
Define( "qa.badge", "special", DrnItemCategories.Gear, capability: "drn.staff" );
Define( "qa.pistol", "", DrnItemCategories.Weapons, weapon: "weapons/pistol.prefab" );

var game = new GameManager();
var (me, pawn, mine) = game.Join( 1001 );

// Slots.
var view = game.Send( me );
DrnEquipmentSlotView Slot( string id ) => view.Slots.Single( s => s.Slot == id );
Check( view.Slots.Select( s => s.Slot ).SequenceEqual( new[] { "armor", "special", "job" } ), "the slots are armor, special and job" );
Check( Slot( "armor" ).Visible && !Slot( "special" ).Visible && !Slot( "job" ).Visible, "special and job slots stay hidden without gear for them" );
Check( ReferenceEquals( view.To, me ), "the reply goes to the asking player only" );
foreach ( var id in new[] { "qa.vest", "qa.boots", "qa.kit", "qa.badge", "qa.pistol" } ) mine.Inventory[id] = 1;
view = game.Send( me );
Check( view.Slots.All( s => s.Visible && s.Instance == Guid.Empty ), "owning gear for a slot shows it, still empty" );

// Equipping and effects.
view = game.Send( me, "equip", "armor", "qa.vest" );
Check( view.Status == "Equipped" && Slot( "armor" ).Product == "qa.vest" && Slot( "armor" ).Condition == 50 && Slot( "armor" ).Effects == "armor:50", "armor goes into its slot with its effect" );
Check( pawn.Armour == 50, "the armor effect is on the pawn" );
view = game.Send( me, "equip", "special", "qa.boots" );
Check( view.Status == "Equipped" && Slot( "special" ).Effects == "resist.fall:40", "special gear goes into its slot with its resistance" );
var rows = game.Ask( me, DrnInventoryFilters.Equipped ).Rows;
Check( rows.Select( r => r.Id ).SequenceEqual( new[] { "qa.boots", "qa.vest" } ) && rows.All( r => r.Equipped == 1 ), "browsing shows what is equipped" );
Check( game.WeaponSyncs == 2 && game.ShortcutPushes == 2, "each change updates granted weapons and shortcuts" );

// Refusals.
Check( game.Send( me, "equip", "special", "qa.vest" ).Status == "Item does not fit this slot", "an item cannot go into another slot" );
Check( game.Send( me, "equip", "armor", "qa.pistol" ).Status == DrnEquipmentSlotDefinition.WeaponsCarried, "a weapon is never equipped" );
Check( game.Send( me, "equip", "primary", "qa.pistol" ).Status == DrnEquipmentSlotDefinition.WeaponsCarried, "there is no weapon slot" );
Check( game.Send( me, "equip", "armor", "qa.helmet" ).Status == "Item not owned", "an unowned item cannot be equipped" );
Check( game.Send( me, "equip", "head", "qa.vest" ).Status == "Unknown equipment slot", "an unknown slot is refused" );
Check( game.Send( me, "unequip", "armor", expected: 0 ).Status == "Equipment changed · Review and try again" && pawn.Armour == 50, "a request made against older slots changes nothing" );

// Job and special gear.
Check( game.Send( me, "equip", "job", "qa.kit" ).Status == "Restricted for your job or permissions", "job gear is refused outside its job" );
Check( game.Ask( me ).Rows.Single( r => r.Id == "qa.kit" ).Flags.HasFlag( DrnItemFlags.Restricted ), "and marked restricted in the list, still owned" );
mine.Job = "drn.medic";
view = game.Send( me, "equip", "job", "qa.kit" );
Check( view.Status == "Equipped" && Slot( "job" ).Product == "qa.kit" && !Slot( "job" ).Restricted, "the job's gear equips on duty" );
game.Send( me, "unequip", "special" );
Check( game.Send( me, "equip", "special", "qa.badge" ).Status == "Restricted for your job or permissions", "staff gear needs the capability" );
Rp.Server.Capabilities.Add( "drn.staff" );
Check( game.Send( me, "equip", "special", "qa.badge" ).Status == "Equipped", "and equips with it" );

// Worn armor keeps its condition.
pawn.Armour = 20;
view = game.Send( me, "unequip", "armor" );
Check( view.Status == "Unequipped" && pawn.Armour == 0 && view.Units.Any( u => u.Product == "qa.vest" && u.Condition == 20 && u.MaxCondition == 50 ), "unequipping keeps the worn condition and removes the effect" );
view = game.Send( me, "equip", "armor", "qa.vest" );
Check( pawn.Armour == 20 && Slot( "armor" ).Condition == 20, "putting it back gives the same worn armor" );

// Hotbar toggle goes through the same checks.
Check( game.Shortcut( me, "qa.vest" ) == "" && pawn.Armour == 0 && game.Shortcut( me, "qa.vest" ) == "" && pawn.Armour == 20, "a shortcut takes it off and puts it on" );
Check( game.Shortcut( me, "qa.pistol" ) == "Shortcut unavailable", "a shortcut cannot equip a weapon" );

// The host alone decides.
var replay = Guid.NewGuid();
game.Send( me, request: replay );
Check( game.Send( me, "unequip", "armor", request: replay ) is null && pawn.Armour == 20, "a replayed request is ignored" );
game.Send( me );
Check( game.Send( me, "unequip", "armor", wait: 0 ) is null && pawn.Armour == 20, "requests are rate limited" );
Application.IsDedicatedServer = false;
Check( game.Send( me ) is null && game.Ask( me ) is null, "nothing is answered off the dedicated server" );
Application.IsDedicatedServer = true;
pawn.Health = 0;
Check( game.Send( me, "unequip", "armor" ).Status == "Not available right now", "a dead player cannot change gear" );
pawn.Health = 100;

// Authoritative browsing.
var (other, _, theirs) = game.Join( 2002 );
theirs.Inventory["qa.boots"] = 3;
var page = game.Ask( other );
Check( page.Total == 1 && page.Rows.Single() is { Id: "qa.boots", Quantity: 3, Equipped: 0 } && ReferenceEquals( page.To, other ), "each player browses only their own items" );
Check( page.Categories.SequenceEqual( new[] { DrnItemCategories.Gear } ) && page.Revision == theirs.Sequence, "with the categories and revision of their own account" );
for ( var i = 0; i < 70; i++ ) theirs.Inventory[$"bulk.item{i:00}"] = 1;
page = game.Ask( other, count: 500 );
Check( page.Rows.Count == DrnInventoryWire.MaxPage && page.Total == 71, "a page is capped and reports the full total" );
page = game.Ask( other, offset: 64 );
Check( page.Rows.Count == 7 && page.Offset == 64, "the next page holds the rest" );
Check( game.Ask( other, query: "item07" ).Rows.Single().Id == "bulk.item07", "search runs on the host" );
Check( game.Ask( other, query: new string( 'x', 65 ) ) is null && game.Ask( other, category: new string( 'x', 30 ) ) is null, "oversized requests are dropped" );
game.Favorites[2002] = new() { "qa.boots" };
Check( game.Ask( other, DrnInventoryFilters.Favorites ).Rows.Single().Id == "qa.boots" && game.Ask( me, DrnInventoryFilters.Favorites ).Total == 0, "Favorites are per account" );
game.Enabled = false;
Check( game.Ask( me ) is { Revision: -1, Total: 0, Status: "Inventory unavailable" } && game.Send( me ).Status == "Equipment unavailable", "with the inventory switched off nothing is listed or changed" );
game.Enabled = true;

// A save that fails leaves no unsaved effect behind.
DrnEquipmentStore.Fail = true;
view = game.Send( me, "unequip", "armor" );
Check( view.Status == "Save unconfirmed · Reload before editing" && pawn.Armour == 0, "a failed save removes the effect until the record is read again" );
DrnEquipmentStore.Fail = false;

Console.WriteLine( failed == 0 ? $"InventorySlots passed {passed} checks" : $"InventorySlots: {failed} failed, {passed} passed" );
return failed == 0 ? 0 : 1;
