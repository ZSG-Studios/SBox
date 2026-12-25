// R-71: per-job loadouts are given on duty, taken off duty, never droppable and configured by the server owner.
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	const string physgun = "weapons/physgun/physgun.prefab", toolgun = "weapons/toolgun/toolgun.prefab",
		cuffs = "weapons/police/handcuffs.prefab", baton = "weapons/police/baton.prefab", colt = "weapons/colt1911/colt1911.prefab",
		keys = "darkrp/property/downtown/keys.prefab";
	var manager = GameManager.Current;
	var owner = new Connection( 1 );
	var player = new Player { Network = new() { Owner = owner } };
	var bag = player.Inventory = new PlayerInventory { Player = player };
	manager.Member = owner;
	manager.Pawn = player;
	manager.Accounts.All[owner.Id] = new Profile();
	string Held() => string.Join( ",", bag.Items.Select( w => w.GameObject.PrefabInstanceSource ).OrderBy( p => p, StringComparer.Ordinal ) );
	string List( params string[] paths ) => string.Join( ",", paths.OrderBy( p => p, StringComparer.Ordinal ) );
	void Owner( string json )
	{
		if ( json is null ) FileSystem.Data.Files.Remove( JobLoadoutConfig.Path );
		else FileSystem.Data.Files[JobLoadoutConfig.Path] = json;
		GameManager.ReloadJobLoadoutsCommand( null );
		Check( JobLoadoutConfig.TryReload( out _ ), "the owner's file loads" );
	}

	// Given on duty, taken off duty.
	Owner( null );
	manager.Becomes( "drn.citizen" );
	Check( Held() == List( physgun, toolgun ), "a citizen holds the two tools: " + Held() );
	manager.Becomes( "drn.police" );
	Check( Held() == List( physgun, toolgun, cuffs, baton ), "police get their gear on the job change: " + Held() );

	// Never droppable: through Sandbox's own drop request.
	foreach ( var gear in new[] { cuffs, baton, physgun } )
	{
		bag.AskToDrop( gear );
		Check( bag.Dropped.Count == 0, "Sandbox's drop is refused for " + gear );
	}
	manager.Becomes( "drn.citizen" );
	Check( Held() == List( physgun, toolgun ), "leaving takes the gear back: " + Held() );

	// Configured by the server owner: another list, another job, none, and a bad file keeps the last good one.
	Owner( $$"""{"drn.police":["{{colt}}"],"pack.medic":["{{baton}}"]}""" );
	manager.Becomes( "drn.police" );
	Check( Held() == List( physgun, toolgun, colt ), "the owner's list replaces the default: " + Held() );
	bag.AskToDrop( colt );
	Check( bag.Dropped.Count == 0, "the owner's job weapon cannot be dropped either" );
	manager.Becomes( "drn.citizen" );
	manager.Becomes( "drn.citizen" );
	AddonJobCatalog.Current.Add( new( "pack.medic" ) );
	manager.Becomes( "pack.medic" );
	Check( Held() == List( physgun, toolgun, baton ), "an addon job gets the gear the owner listed: " + Held() );
	manager.Becomes( "drn.citizen" );
	Owner( """{"drn.police":[]}""" );
	manager.Becomes( "drn.police" );
	Check( Held() == List( physgun, toolgun ), "an empty list gives nothing: " + Held() );
	manager.Becomes( "drn.citizen" );

	// A weapon from an owned item stays off duty and leaves only as a DarkRP Next item.
	Owner( null );
	manager.Accounts.All[owner.Id].Inventory["drn.pistol"] = 1;
	bag.Pickup( colt, false );
	manager.Becomes( "drn.police" );
	manager.Becomes( "drn.citizen" );
	Check( Held() == List( physgun, toolgun, colt ), "an owned weapon survives the job changes: " + Held() );
	bag.AskToDrop( colt );
	Check( bag.Dropped.Count == 0, "an owned weapon cannot leave through Sandbox's drop, which would not take the item" );
	bag.Pickup( keys, false );
	bag.AskToDrop( keys );
	Check( bag.Dropped.Count == 0, "the property keys cannot be dropped" );
	bag.Pickup( "weapons/loose/loose.prefab", false );
	bag.AskToDrop( "weapons/loose/loose.prefab" );
	Check( bag.Dropped.Count == 1, "a weapon that is none of these still drops" );

	// DarkRP Next's own drop, and the commit that calls the refresh.
	static string Root( [CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
	string Read( string path ) => File.ReadAllText( Path.Combine( Root(), "Code/Roleplay", path ) );
	Check( Regex.IsMatch( Read( "Modules/Equipment/Server/GameManager.ItemDrops.Server.cs" ),
		@"if \( held \)[\s\S]{0,300}session\.GrantedWeapons\?[\s\S]{0,300}if \( product is null \) \{ SendItemDropResult\( caller, request, DrnItemDropRefusal\.NotDroppable" ),
		"the drop key drops only a weapon an owned item gave" );
	Check( Regex.IsMatch( Read( "Modules/Jobs/Server/GameManager.JobTransitions.Server.cs" ), @"RefreshJobLoadout\( account \);" ),
		"a committed job change refreshes the loadout" );

	Console.WriteLine( $"JobGear: {passed} checks passed" );
} );
