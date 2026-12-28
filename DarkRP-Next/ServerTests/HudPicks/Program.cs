// HUD faults that were seen on screen, held by what the source says. Source checks only: looks still need eyes.
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	string Ui( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "ui", name ) );

	// U3-54: one hotbar slot holds several items, so asking a slot for its weapon can answer with another one (Keys for the M4).
	foreach ( var name in new[] { "DrnAmmo.razor", "DrnCloudActivity.razor" } )
	{
		var source = Ui( name );
		Check( !source.Contains( "GetSlot" ), name + " does not ask a slot which weapon is held" );
		Check( source.Contains( "bag.ActiveWeapon" ) && source.Contains( "ReferenceEquals( weapon.Inventory, bag )" ), name + " still takes the held weapon from the player's own inventory" );
	}

	// U3-51: DrnNotices keeps Sandbox's stack at opacity 0, which the engine counts as hidden. A hidden stack covers nothing.
	var driving = Ui( "DrnHudMount.Driving.cs" );
	Check( driving.Contains( "!Clear(notices.Panel))) return Held(\"the notices\");" ) && !driving.Contains( "!notices.Panel.IsVisible || !Clear" ),
		"a hidden notice stack does not hold the ride card back" );

	// Activity chips live in the left column, which steps aside while the C menu's object card is up.
	Check( Ui( "DrnLeftStack.cs" ).Contains( "SetClass( \"covered\", SpawnMenuHost.IsOpen && SpawnMenuHost.GetActiveMode() is ContextMenuHost )" )
		&& Regex.IsMatch( Ui( "DrnLeftStack.scss" ), @"&\.covered \{ opacity: 0; \}" ), "the left column hides under the C menu" );

	// The slot number layers far enough above the art that the selected slot's check mark is not lifted under it.
	var bar = Ui( "DrnWeaponBar.razor.scss" );
	Check( Regex.IsMatch( bar, @"\.slot \.index \{[^}]*z-index: 10;" ), "the check mark stays above the item art" );

	// U3-27: the Settings switch writes the preference Sandbox's menu host reads (its behaviour is in ServerTests/U3Rows).
	var controls = Ui( "DrnControlsSettings.razor" );
	Check( controls.Contains( "Value=@GamePreferences.ToggleMenus Changed=@SetToggleMenus" ) && controls.Contains( "GamePreferences.ToggleMenus = on;" ),
		"Settings offers hold or toggle for Q and C and stores the choice" );

	// U3-21: the card shows the targeted object's model thumbnail.
	var prop = new GameObject( new Prop { Model = new Model( "models/crate.vmdl" ) } );
	var built = new GameObject( new ModelRenderer { Model = new Model( "models/dev/box.vmdl" ) } );
	Check( Card.PreviewPath( prop ) == "thumb:models/crate.vmdl", "a prop shows its model" );
	Check( Card.PreviewPath( built ) == "thumb:models/dev/box.vmdl", "a built block shows its renderer's model" );
	Check( Card.PreviewPath( new GameObject() ) is null && Card.PreviewPath( new GameObject( new Prop { Model = new Model( "" ) } ) ) is null, "no model file, no picture" );
	var card = Ui( "DrnObjectCard.razor" );
	Check( card.Contains( "Count <= 1 && PreviewPath( target ) is { } picture" ) && card.Contains( "Texture=@Texture.Load( picture )" ), "the card draws it for one object only" );

	// The HUD card carries a care offer; a notice beside it said the same thing twice.
	Check( !Ui( "GameManager.Medical.Flow.cs" ).Contains( "offers {DrnMedicalText" ), "a care offer sends no notice on top of its card" );

	// The right side mirrors the left: same width, edge, padding and gaps as the party card, stripe and words on the right.
	var left = Ui( "DrnPartyCard.razor.scss" );
	Check( left.Contains( "width: $drn-hud-party;" ) && left.Contains( "border-left: $drn-stripe solid" ) && left.Contains( "padding: $drn-hud-pad;" ), "the party card is still the left side's pattern" );
	foreach ( var name in new[] { "DrnNotices", "DrnPickups", "DrnAmmo" } )
	{
		var sheet = Ui( name + ".razor.scss" );
		Check( sheet.Contains( "right: $drn-hud-edge;" ) && sheet.Contains( name == "DrnAmmo" ? "padding: $drn-hud-gap $drn-hud-pad;" : "padding: $drn-hud-pad;" ) && sheet.Contains( "border-radius: $drn-hud-radius;" ), name + " keeps the left cards' edge, padding and radius" );
		Check( sheet.Contains( "flex-direction: row-reverse;" ) && sheet.Contains( "text-align: right;" ) && !sheet.Contains( "border-left" ), name + " runs from the right edge" );
		Check( !sheet.Contains( "ellipsis" ) && !sheet.Contains( "overflow: hidden" ), name + " wraps long text instead of cutting it" );
		Check( sheet.Contains( name == "DrnAmmo" ? "width: $drn-hud-ammo-column;" : "width: $drn-hud-party;" ), name + " keeps its width" );
	}
	var notes = Ui( "DrnNotices.razor" );
	Check( notes.Contains( "border-right-color:{tint};" ) && notes.Contains( "HighContrast, overMenu, rows.Count" ), "a notice's stripe has its own colour" );
	Check( Regex.IsMatch( Ui( "DrnNotices.razor.scss" ), @"(?s)DrnNotices\.over-menu \{\s*top: auto;[^}]*bottom: \$drn-space-md;" ) && notes.Contains( "PlaceOverMenu();" ) && notes.Contains( "Stack = overMenu ? null : this;" ),
		"over a menu the notices leave the top edge, where every menu has its buttons" );
	Check( Regex.IsMatch( Ui( "DrnNotices.razor.scss" ), @"(?s)\.track \{[^}]*justify-content: flex-end;" ), "a notice's time runs out toward the right" );
	var feed = Ui( "DrnPickups.razor" );
	Check( new[] { "DrnAmmo.razor", "DrnPickups.razor" }.All( f => Ui( f ).Contains( " border-right-color: @" ) && !Ui( f ).Contains( " border-color:" ) ),
		"only the right side takes the stripe's colour, so no thin line shows at the far corners" );
	Check( new[] { "DrnNotices.razor", "DrnAmmo.razor", "DrnPickups.razor" }.All( f => Ui( f ).Contains( "DrnPlayerHud.PanelBack(" ) && Ui( f ).Contains( "DrnPlayerHud.BackgroundRevision" ) ), "the right side's ground is the left side's and follows the background setting" );
	Check( feed.Contains( "2 + lines * 22 : 20 + lines * 24" ), "the pickup lane counts lines as high as the engine draws them" );
	Check( feed.Contains( "(compact ? 1 : 3) * pixel" ) && feed.Contains( "10 + (int)MathF.Ceiling( pixel )" ), "the pickup lane counts the pixels the engine rounds up, which are bigger on a small window" );
	Check( Ui( "DrnNotices.Client.cs" ).Contains( "scene.Get<HudLayer>()?.Canvas is not { } hud" ), "notices under the C menu look for the ammo card where it is mounted" );
	Check( new[] { "DrnNotices", "DrnAmmo", "DrnPickups", "DrnPartyCard" }.All( f => Ui( f + ".razor.scss" ).Contains( "border: $drn-hairline solid transparent;" ) ), "no card is drawn with its stripe's colour round the far corners" );
	Check( new[] { "DrnAmmo.razor", "DrnPickups.razor", "DrnPartyCard.razor" }.All( f => Ui( f ).Contains( "DrnHudCard.Outline( " ) && Ui( f ).Contains( "@DrnHudCard.Mark" ) && Ui( f + ".scss" ).Contains( "&.outlined { border: $drn-row-border solid" ) ), "high contrast outlines every side card, as it does the notices" );
	Check( Ui( "DrnPartyCard.razor" ).Contains( "DrnPlayerHud.PanelBack( vitals )" ) && Ui( "DrnPartyCard.razor" ).Contains( "DrnPlayerHud.BackgroundRevision" ), "the party card's ground is the HUD's and follows its background setting" );
	Check( feed.Contains( "Band( DrnNotices.Stack ).End" ) && feed.Contains( "OfType<DrnAmmo>()" ), "pickups stay clear of the notices and the ammo card" );
	Check( feed.Contains( "FeedWidth => Box.Rect.Width" ) && feed.Contains( "hash.Add( (int)FeedWidth );" ), "pickup rows are worked out from the width on screen, so they follow a resized window" );

	// R-59: the party card shows each online member's job, distance, health and armour, from what the client already has.
	// The HUD card and the Party page draw a member with the same row, so neither can go its own way again.
	var party = Ui( "DrnPartyCard.razor" );
	var seen = Ui( "DrnPartyCard.Parties.cs" );
	var row = Ui( "DrnPartyRow.razor" );
	var page = Ui( "DrnPartyPage.razor" );
	Check( party.Contains( "<DrnPartyRow " ) && page.Contains( "<DrnPartyRow " ) && !page.Contains( "DrnBadge" ) && !page.Contains( "<DrnHudMeter" ), "the HUD card and the Party page share one member row" );
	Check( row.Contains( "Text=@Where" ) && row.Contains( "Value=@i.Health" ) && row.Contains( "Value=@i.Armour" ) &&
		row.Contains( "{i.Job} · {metres} m" ), "a party member row shows job, distance, health and armour" );
	Check( row.Contains( "Text=@Letter" ) && row.IndexOf( "Text=@Letter" ) < row.IndexOf( "class=\"picture\"" ), "a member with no picture still has a plate with their first letter, under the picture" );
	Check( Regex.Matches( row, "<DrnHudMeter " ).Count == 2 && row.Contains( "WANTED" ) && !row.Contains( " HP" ) &&
		seen.Contains( "pawn.MaxArmour" ) && seen.Contains( "DrnWanted.IsWanted( member.Account )" ), "health and armour are the HUD's own bars with no figures, and a wanted teammate is marked" );
	Check( seen.Contains( "DrnRosterJobs.For( connection ).Title" ) && seen.Contains( "pawn.Health" ) && seen.Contains( "pawn.Armour" ) &&
		seen.Contains( "Distance( pawn.WorldPosition )" ), "the party card reads the public job and the networked pawn" );
	Check( party.Contains( "PartyHash(), infoHash" ) && party.Contains( "nextLook = RealTime.NowDouble + RefreshSeconds" ),
		"the party card redraws on new figures without reading every frame" );
	Check( party.Contains( "DetailedRows = 4;" ) && party.Contains( "members.Count <= DetailedRows" ) && party.Contains( "Slim=@(!detailed)" ) &&
		row.Contains( "@if ( Slim && Brief.Length > 0 )" ) && row.Contains( "@if ( !Slim && online" ) && party.Contains( "MaxRows - 1" ),
		"a large party gets one line per member so the card stays short" );

	// Wallets: the HUD's cash box, for online members only; an amount not known yet is an empty box, never $0.
	var cash = Ui( "DrnHudCash.razor" );
	var cashSheet = Ui( "DrnHudCash.razor.scss" );
	Check( cashSheet.Contains( ".emblem { width: $drn-cash-row-ring; height: $drn-cash-row-glyph; }" ) && cashSheet.Contains( "height: $drn-cash-row-glyph; line-height: 100%; align-items: center;" ), "a one-line wallet has its icon and amount in boxes of one height" );
	Check( Regex.IsMatch( row, @"@if \( online \)\s*\{\s*<DrnHudCash Amount=@\(Info\?\.Cash\)" ), "an online member has a wallet box, an offline one has none" );
	Check( cash.Contains( "@if ( Amount is { } cash )" ) && cash.Contains( "Amount.HasValue, Amount" ) && row.Contains( "Info?.Cash.HasValue" ) && party.Contains( "pair.Value.Cash.HasValue" ),
		"an unknown amount shows no figure, and turning into a real zero redraws it" );
	Check( cash.Contains( "Text=\"payments\"" ) && cash.Contains( "DrnPlayerHud.Glyph(" ) && cash.Contains( "DrnPlayerHud.SixSlots( cash )" ) && cash.Contains( "DrnPlayerHud.BoxStyle(" ) && cash.Contains( "Colors.CashMark" ),
		"the wallet takes icon, colour, box and amount from the HUD" );
	Check( cashSheet.Contains( "width: $drn-card-money-box;" ) && cashSheet.Contains( "height: $drn-card-box;" ) && cashSheet.Contains( "font-size: $drn-card-money;" ), "the wallet is the HUD box's size" );

	Console.WriteLine( $"HudPicks passed {checks} checks." );
} );

public class Model( string path ) { public string ResourcePath = path; }
public class Prop { public Model Model; }
public class ModelRenderer { public Model Model; }
public class GameObject( params object[] parts )
{
	public T GetComponent<T>() where T : class => parts.OfType<T>().FirstOrDefault();
}
