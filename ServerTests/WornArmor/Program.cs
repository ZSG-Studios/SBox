// Worn armor: what every client is told, and when the vest goes on and comes off.
using System.Text.RegularExpressions;
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}
DrnItemDefinition Vest( int points, string tier = null, string slot = "armor" ) => new() { Id = "qa.x", Slot = slot, ArmorPoints = points, ArmorTier = tier };

// ---- the packed value ----
var tiers = new[] { "HG1", "HG2", "RF1", "RF2", "RF3" };
for ( var i = 0; i < tiers.Length; i++ )
	foreach ( var points in new[] { 1, 50, 100 } )
	{
		var packed = DrnWornArmor.Pack( Vest( points, tiers[i] ) );
		Check( DrnWornArmor.Look( packed ) == i + 1 && DrnWornArmor.Tier( packed ) == tiers[i] && DrnWornArmor.Points( packed ) == points,
			$"{tiers[i]} at {points} points reads back" );
	}
foreach ( var (points, look) in new[] { (1, 1), (20, 1), (21, 2), (40, 2), (41, 3), (60, 3), (61, 4), (80, 4), (81, 5), (100, 5) } )
	Check( DrnWornArmor.Look( DrnWornArmor.Pack( Vest( points ) ) ) == look, $"{points} points without a tier looks like level {look}" );
Check( DrnWornArmor.Tier( DrnWornArmor.Pack( Vest( 50 ) ) ) == "", "a vest without a tier claims none" );
Check( DrnWornArmor.Look( DrnWornArmor.Pack( Vest( 50, "XX9" ) ) ) == 3 && DrnWornArmor.Tier( DrnWornArmor.Pack( Vest( 50, "XX9" ) ) ) == "", "an unknown tier goes by points" );
Check( DrnWornArmor.Pack( null ) == 0 && DrnWornArmor.Pack( Vest( 0, "HG1" ) ) == 0 && DrnWornArmor.Pack( Vest( 50, "HG1", "head" ) ) == 0, "nothing, a pointless vest and another slot show nothing" );
foreach ( var bad in new[] { 0, -1, 6, 7, int.MinValue } )
	Check( DrnWornArmor.Look( bad ) == 0 && DrnWornArmor.Tier( bad ) == "" && DrnWornArmor.Points( bad ) == 0, $"value {bad} shows nothing" );

// ---- which cut, and which avatar clothes give way ----
void Cuts( int cut, string name, params string[] garments )
{
	foreach ( var garment in garments )
		Check( DrnWornArmor.Cut( "models/citizen_clothes/" + garment ) == cut, $"{garment} takes the {name} cut" );
}
Cuts( DrnWornArmor.WideCut, "wide", "jacket/puffer_jacket/models/puffer_jacket_human.vmdl", "jacket/hoodie/hoodie.vmdl", "jumper/cardigan/cardigan.vmdl",
	"community/leather_coat/leather_coat.vmdl", "full_outfit/pirate_outfit/pirate_outfit.vmdl", "seasonal/2025/wizard_outfit/Wizard_Gown/Models/wizard_gown.vmdl" );
Cuts( DrnWornArmor.CostumeCut, "costume", "seasonal/2024/santa/santa_jacket/Models/Santa_Jacket.vmdl" );
Cuts( DrnWornArmor.ShirtCut, "normal", "shirt/flannel_shirt/flannel_shirt.vmdl", "jumper/loose_jumper/loose_jumper.vmdl", "trousers/jeans/jeans.vmdl" );
Check( DrnWornArmor.Cut( null ) == DrnWornArmor.ShirtCut && !DrnWornArmor.Replaced( null ), "a garment without a model is ignored" );
Check( DrnWornArmor.Replaced( "models/citizen_clothes/vest/Tactical_Vest/models/tactical_vest.vmdl" )
	&& DrnWornArmor.Replaced( "models/citizen_clothes/vest/Chefs_Apron/Models/chefs_apron.vmdl" )
	&& !DrnWornArmor.Replaced( "models/citizen_clothes/shirt/x.vmdl" ), "only the avatar's own vest or apron is hidden" );

// ---- the asset files ----
var root = AppContext.BaseDirectory;
while ( root is not null && !File.Exists( Path.Combine( root, "CLAUDE.md" ) ) ) root = Path.GetDirectoryName( root );
Check( DrnWornArmor.ModelPath( 0, DrnWornArmor.ShirtCut ) == "" && DrnWornArmor.ModelPath( 6, DrnWornArmor.CostumeCut ) == "", "no model outside the five looks" );
for ( var look = 1; look <= DrnWornArmor.Looks; look++ )
	for ( var cut = DrnWornArmor.ShirtCut; cut <= DrnWornArmor.CostumeCut; cut++ )
	{
		var model = Path.Combine( root, "Assets", DrnWornArmor.ModelPath( look, cut ) );
		Check( File.Exists( model ), $"{model} exists" );
		if ( !File.Exists( model ) ) continue;
		var names = Regex.Matches( File.ReadAllText( model ), "\"(models/[^\"]+\\.(?:fbx|vmat))\"" ).Select( m => m.Groups[1].Value ).Distinct().ToArray();
		Check( names.Any( n => n.EndsWith( ".fbx" ) ) && names.Any( n => n.EndsWith( ".vmat" ) ), $"{model} names its mesh and materials" );
		foreach ( var name in names )
		{
			var file = Path.Combine( root, "Assets", name );
			Check( File.Exists( file ), $"{name} exists" );
			if ( !name.EndsWith( ".vmat" ) || !File.Exists( file ) ) continue;
			foreach ( Match map in Regex.Matches( File.ReadAllText( file ), "\"(models/[^\"]+\\.png)\"" ) )
				Check( File.Exists( Path.Combine( root, "Assets", map.Groups[1].Value ) ), $"{map.Groups[1].Value} exists" );
		}
	}

// ---- the five vests ----
Networking.IsHost = true;
Application.IsDedicatedServer = false;
DrnBuiltInArmor.Register();
Check( CompiledProducts.All.Count == 0, "only the dedicated host registers vests" );
Application.IsDedicatedServer = true;
CompiledProducts.Refuse = "drn.vest_rf3";
DrnBuiltInArmor.Register();
DrnBuiltInArmor.Register();
Check( CompiledProducts.All.Select( p => p.Id ).SequenceEqual( DrnBuiltInArmor.All.Take( 4 ).Select( a => a.Id ) ), "each vest is a product once" );
Check( !DrnItems.TryGet( "drn.vest_rf3", out _ ), "a refused product leaves no item behind" );
Check( DrnBuiltInArmor.All.Select( a => DrnWornArmor.Look( DrnWornArmor.Pack( DrnBuiltInArmor.Item( a.Id, a.Tier, a.Points ) ) ) ).SequenceEqual( new[] { 1, 2, 3, 4, 5 } ), "the five vests have five looks" );
Check( DrnItems.TryGet( "drn.vest_rf1", out var carrier ) && carrier.CanEquip && carrier.ArmorPoints == 60, "a vest can be equipped" );

// ---- on and off, over the host's own equipment code ----
void Saved( long account, string product ) =>
	DrnEquipmentStore.TryCommit( account, 0, DrnEquipmentState.Empty.Equip( "armor", product, Guid.Empty, 1, _ => 60, Guid.NewGuid, out _ ).Encode(), out _ );
var game = GameManager.Current = new GameManager();
var system = new DrnWornArmorHost( game.Scene );
Check( system.Order == 2, "it runs after equipment" );
void Tick() => system.Tick();

Saved( 1, "drn.vest_rf1" );
var (me, pawn) = game.Join( 1 );
Tick();
Check( DrnWornArmor.LevelOf( pawn ) == "RF1" && DrnWornArmor.MaxOf( pawn ) == 60, "a saved vest shows at spawn" );
game.Hurt( pawn, 60 );
Tick();
Check( pawn.Armour == 0 && DrnWornArmor.LevelOf( pawn ) == "RF1", "a spent vest is still worn" );
game.Wear( pawn, "drn.vest_rf2" );
Tick();
Check( DrnWornArmor.LevelOf( pawn ) == "RF2", "swapping vests changes the look" );
game.Wear( pawn, null );
Tick();
Check( pawn.PlayerData.WornArmor == 0 && DrnWornArmor.LevelOf( pawn ) == "" && DrnWornArmor.MaxOf( pawn ) == 0, "unequipping or losing it takes it off" );
game.Wear( pawn, "drn.vest_hg1" );
Tick();
Check( DrnWornArmor.LevelOf( pawn ) == "HG1", "it goes back on" );
pawn.PlayerData.WornArmor = DrnWornArmor.Pack( Vest( 100, "RF3" ) );
Tick();
Check( DrnWornArmor.LevelOf( pawn ) == "HG1", "the host overwrites any other value" );
game.NotApplied( pawn );
Tick();
Check( pawn.PlayerData.WornArmor == 0, "armor the host has not applied is not shown" );
game.Wear( pawn, "drn.vest_hg1" );
pawn.Health = 0;
Tick();
Check( pawn.PlayerData.WornArmor == 0, "a dead pawn shows nothing even before the death hook ran" );
pawn.Health = 100;
Tick();
game.Unreadable( pawn );
Tick();
Check( pawn.PlayerData.WornArmor == 0, "equipment the host cannot read shows nothing" );

Saved( 2, "drn.vest_hg2" );
var (_, second) = game.Join( 2 );
Tick();
Check( DrnWornArmor.LevelOf( second ) == "HG2" && pawn.PlayerData.WornArmor == 0, "each player shows only their own" );
game.Die( second );
Tick();
Check( second.PlayerData.WornArmor == 0, "death takes it off" );
var next = game.Spawn( second.Network.Owner );
next.PlayerData = second.PlayerData;
Tick();
Check( DrnWornArmor.LevelOf( next ) == "HG2", "the next life wears it again" );
game.Despawn( next );
Tick();
Check( next.PlayerData.WornArmor == 0, "a removed pawn clears the player's value" );

Networking.IsHost = false;
next.PlayerData.WornArmor = 9;
Tick();
Check( next.PlayerData.WornArmor == 9, "only the host writes" );

Console.WriteLine( $"worn armor: {passed} passed, {failed} failed" );
return failed == 0 ? 0 : 1;
