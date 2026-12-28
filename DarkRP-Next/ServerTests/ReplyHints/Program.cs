using System.Text.RegularExpressions;
using DarkRPNext;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); }
var rp = Path.Combine( AppContext.BaseDirectory, "rp" );
string Source( string path ) => File.ReadAllText( Path.Combine( rp, path ) ).Replace( "\r\n", "\n" );
var command = new Regex( @"\brp(_[a-z]| [a-z])" );

return GuardedRunner.Run( () =>
{
	Delivery();
	ScreenMessages();
	EveryServerLiteral();
	Routes();
	foreach ( var f in failed ) Console.WriteLine( "FAIL " + f );
	Console.WriteLine( $"{passed} passed, {failed.Count} failed" );
	if ( failed.Count > 0 ) throw new Exception( "U6-18 reply checks failed" );
} );

void Delivery()
{
	var game = new GameManager();
	var player = game.Join();
	const string bought = "Bought 1 × goods.apple for $5. See rp_inventory.";
	game.Typed( player, bought );
	game.FromScreen( player, bought );
	game.Typed( player, bought );
	Check( game.Delivered.Count == 3 && game.Delivered[0].EndsWith( bought ), "a typed command keeps its hint" );
	Check( game.Delivered[1] == "Citizen | $10 | Bought 1 × goods.apple for $5.", "a screen action's reply loses it: " + game.Delivered[1] );
	Check( game.Delivered[2].EndsWith( bought ), "the screen scope ends with the request" );
	game.FromScreen( player, "Use rp_builder <another SteamID64> <axis|collisions> <grant|revoke> or rp_builder clear." );
	Check( game.Delivered.Count == 3, "a reply that is only a command hint sends nothing to a screen" );
	Check( game.Broadcast( "Law enacted: law.noise. Enter rp_laws 1 to read it.", true ) == "Law enacted: law.noise.", "a notice caused by a screen" );
	Check( game.Broadcast( "Law enacted: law.noise. Enter rp_laws 1 to read it.", false ).Contains( "rp_laws 1" ), "a notice from a typed command" );
}

void ScreenMessages()
{
	void Is( string from, string to ) => Check( DrnReplyHints.Strip( from ) == to, $"'{from}' -> '{DrnReplyHints.Strip( from )}', expected '{to}'" );
	Is( "Listing unavailable. Check rp_shop.", "Listing unavailable." );
	Is( "Payment declined. Check rp status before requesting a new quote.", "Payment declined." );
	Is( "Quote unavailable. Check rp_inventory before requesting another quote.", "Quote unavailable." );
	Is( "Your Steam ID is 76561198000000001. Use rp_pay <SteamID64> <whole amount> for a quote.", "Your Steam ID is 76561198000000001." );
	Is( "Bought 2 of 3 × goods.apple for $10. Storage did not confirm the next unit. Check rp_inventory before buying again. See rp_inventory.",
		"Bought 2 of 3 × goods.apple for $10. Storage did not confirm the next unit." );
	Is( "Builder right granted. Use rp_builder clear to revoke all builder rights.", "Builder right granted." );
	Is( "Joined Night Clerk. Use rp citizen to leave.", "Joined Night Clerk." );
	Is( "Vous exercez maintenant le métier Night Clerk. Utilisez rp citizen pour le quitter.", "Vous exercez maintenant le métier Night Clerk." );
	Is( "Allow 765 to change Collisions on ALL your builds for 60s? Enter rp_builder_confirm 0af within 30s.", "Allow 765 to change Collisions on ALL your builds for 60s?" );
	Is( "Poll open for 20s. Enter rp_ballot or rp_vote. Keep the market open?", "Poll open for 20s. Keep the market open?" );
	Is( "Clerk (1/2)\nNext page: rp_job 2", "Clerk (1/2)" );
	Is( "Not enough money.", "Not enough money." );
	Is( "Your sharp aim. Surprised?", "Your sharp aim. Surprised?" );
}

void EveryServerLiteral()
{
	var count = 0;
	var files = Directory.EnumerateFiles( rp, "*.cs", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".Server.cs" ) );
	foreach ( var file in files )
		foreach ( Match literal in Regex.Matches( File.ReadAllText( file ), "\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"" ) )
		{
			var value = literal.Value[1..^1];
			if ( !value.Contains( ' ' ) || !command.IsMatch( value ) ) continue;
			count++;
			Check( !command.IsMatch( DrnReplyHints.Strip( value ) ), "a command survives: " + value );
		}
	Check( count > 40, $"the server reply literals were found ({count})" );
}

void Routes()
{
	// Each request a screen makes opens the scope before its server handler runs.
	foreach ( var (file, method) in new[]
	{
		("Modules/Commerce/Shared/GameManager.Purchases.cs", "RequestPurchaseReview"),
		("Modules/Commerce/Shared/GameManager.Purchases.cs", "RequestScreenPurchaseConfirmation"),
		("Modules/Commerce/Shared/GameManager.ShopQuantity.cs", "RequestPurchaseReviewQuantity"),
		("Core/Shared/GameManager.Payments.cs", "RequestGuidePayment"),
		("Core/Shared/GameManager.Payments.cs", "RequestScreenPaymentConfirmation"),
		("Core/Shared/GameManager.Builders.cs", "RequestScreenBuilder"),
		("Core/Shared/GameManager.Builders.cs", "RequestScreenBuilderConfirmation"),
		("Core/Shared/GameManager.Commands.cs", "RequestScreenRoleplay"),
		("Modules/Jobs/Shared/GameManager.AddonJobs.cs", "RequestLocalizedJobApplication"),
		("Modules/Law/Shared/GameManager.Government.cs", "SendGovernmentAction"),
	} )
	{
		var body = Regex.Match( Source( file ), @"\[Rpc\.Host\]\s+private void " + method + @"\([^\n]*\n\t\{.*?\n\t\}", RegexOptions.Singleline ).Value;
		Check( body.Contains( "#if SERVER" ) && body.Contains( "using var screen = ScreenReplies();" ), method + " opens the screen scope" );
	}
	var typedEntry = new Regex( @"GameManager\.(ConfirmPurchase|ConfirmPayment|ManageBuilder|ConfirmBuilder|RoleplayCommand)\(" );
	var screens = Directory.EnumerateFiles( Path.Combine( rp, "Client" ), "*.*", SearchOption.AllDirectories )
		.Where( f => typedEntry.IsMatch( File.ReadAllText( f ) ) ).Select( Path.GetFileName ).ToArray();
	Check( screens.Length == 0, "screens still use a typed command's request: " + string.Join( ", ", screens ) );
}
