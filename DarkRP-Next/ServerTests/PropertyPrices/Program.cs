global using Sandbox;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string name )
	{
		checks++;
		if ( !ok ) throw new Exception( name );
	}
	const string map = "thieves.rpdowntown3t", path = "darkrp/property-prices/thieves.rpdowntown3t.json";
	var groups = new[] { (map, "downtown.trade_door004"), (map, "downtown.bldg_001"), ("other.map", "downtown.trade_elsewhere") };
	var prices = new PropertyPrices();
	bool Load( string json )
	{
		FileSystem.Data.Files[path] = json;
		Log.Warnings.Clear();
		return prices.TryReload( map, groups, out _ );
	}
	int Price( string id ) => prices.TryGetPrice( map, id, out var price ) ? price : 0;
	static string Entry( string id, int price ) => $"\"{id}\":{{\"Price\":{price}}}";

	Check( Load( "{" + Entry( "downtown.trade_door004", 900 ) + "," + Entry( "downtown.trade_pair005", 700 ) + ","
		+ Entry( "downtown.bldg_001", 4000 ) + "}" ), "a retired trade id no longer rejects the file" );
	Check( Price( "downtown.trade_door004" ) == 900 && Price( "downtown.bldg_001" ) == 4000 && Price( "downtown.trade_pair005" ) == 0,
		"the other entries apply and the retired one is never sold" );
	Check( Log.Warnings.Count == 1 && Log.Warnings[0].Contains( "downtown.trade_pair005" ), "the retired id is named in the log" );
	Check( Load( "{" + Entry( "downtown.trade_manhole001", 1 ) + "}" ) && Log.Warnings.Count == 0 && Price( "downtown.trade_manhole001" ) == 0,
		"ladder hatches stay silently ignored" );
	Check( Load( "{" + Entry( "downtown.trade_door004", 900 ) + "}" ) && Log.Warnings.Count == 0, "a current file logs nothing" );
	Check( !Load( "{" + Entry( "downtown.bldg_999", 1 ) + "}" ) && Price( "downtown.trade_door004" ) == 900,
		"any other unknown group still rejects the file and keeps the old prices" );
	Check( !Load( "{" + Entry( "downtown.trade_elsewhere", 1 ) + "}" ), "a trade group of another map still rejects" );
	Check( !Load( "{\"downtown.trade_pair005\":{\"Price\":-1}}" ), "a retired entry must still be valid" );

	Console.WriteLine( $"PropertyPrices: {checks} checks passed" );
} );

namespace Sandbox
{
	public static class Log
	{
		public static readonly List<string> Warnings = new();
		public static void Warning( string text ) => Warnings.Add( text );
	}
	public static class FileSystem { public static Store Data { get; } = new(); }
	public sealed class Store : DrnStandins.TextFiles { }
}

namespace DarkRPNext
{
	internal static class RpConfig { internal static string NormalizeMapId( string id ) => (id ?? "").Trim().ToLowerInvariant(); }
	internal static class NamespacedId { internal static bool IsValid( string id ) => !string.IsNullOrEmpty( id ) && id.Contains( '.' ); }
}
