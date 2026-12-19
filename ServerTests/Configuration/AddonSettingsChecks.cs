using System.Text.Json;
using DarkRPNext;
using Sandbox;

// Settings 85d4dfd4 (H2-12): addon settings layer (addon default -> operator -> map), validated against the .drnsettings declaration.
internal static class AddonSettingsChecks
{
	static AddonSettingsResource Pack( string pack, params AddonSettingEntry[] entries ) => new() { Pack = pack, Settings = entries.ToList() };
	static AddonSettingEntry Bool( string key, bool value ) => new() { Key = key, Kind = AddonSettingKind.Bool, DefaultBool = value };
	static AddonSettingEntry Int( string key, int value, int min, int max ) => new() { Key = key, Kind = AddonSettingKind.Int, DefaultInt = value, Min = min, Max = max };
	static AddonSettingEntry Text( string key, string value ) => new() { Key = key, Kind = AddonSettingKind.Text, DefaultText = value };

	internal static void Run( Action<bool,string> check )
	{
		var quay = Pack( "quayside", Bool( "valet_open", true ), Int( "fee", 5, 0, 50 ), Text( "sign", "Valet" ) );
		var built = AddonSettingsCatalog.Build( new[] { quay } );
		check( built.Count == 3 && built["quayside.fee"].Default is 5 && built["quayside.valet_open"].Default is true, "addon settings: a valid declaration defines each key" );
		foreach ( var reserved in new[] { "drn", "darkrp", "sandbox" } )
			check( AddonSettingsCatalog.Build( new[] { Pack( reserved, Bool( "x", true ) ) } ).Count == 0, "addon settings: reserved pack declaration refused " + reserved );
		check( AddonSettingsCatalog.Build( new[] { Pack( "twin", Bool( "a", true ) ), Pack( "twin", Bool( "b", true ) ), quay } ).Keys.All( k => k.StartsWith( "quayside." ) ),
			"addon settings: a pack declared twice drops both declarations, other packs stay" );
		foreach ( var (label, bad) in new[] {
			("repeated key", Pack( "bad", Bool( "a", true ), Bool( "a", false ) )),
			("default outside Min..Max", Pack( "bad", Bool( "ok", true ), Int( "n", 9, 0, 5 ) )),
			("Min above Max", Pack( "bad", Int( "n", 1, 5, 0 ) )),
			("uppercase key", Pack( "bad", Bool( "Open", true ) )),
			("multi-line text", Pack( "bad", Text( "t", "a\nb" ) )),
			("schema version", new AddonSettingsResource { SchemaVersion = 2, Pack = "bad", Settings = new() { Bool( "a", true ) } }),
			("65 keys", Pack( "bad", Enumerable.Range( 0, 65 ).Select( i => Bool( "k" + i, true ) ).ToArray() )) } )
			check( AddonSettingsCatalog.Build( new[] { bad } ).Count == 0, "addon settings: invalid declaration dropped whole: " + label );
		check( AddonSettingsCatalog.Build( new[] { Pack( "full", Enumerable.Range( 0, 64 ).Select( i => Bool( "k" + i, true ) ).ToArray() ) } ).Count == 64,
			"addon settings: 64 keys accepted" );

		var mounted = ResourceLibrary.Mounted;
		ResourceLibrary.Mounted = new GameResource[] { quay };
		try
		{
			AddonSettingValue Get( RpSettings s, string key ) => s.TryGetAddon( "quayside", key, out var v ) ? v : null;
			var plain = RpSettings.Parse( "{}" );
			check( Get( plain, "fee" ) is { Value: 5, Source: AddonSettingSource.Addon } && !plain.TryGetAddon( "quayside", "missing", out _ ) && !plain.TryGetAddon( "elsewhere", "fee", out _ ),
				"addon settings: unset keys use the addon default; undeclared keys are not found" );
			const string op = """{"Addons":{"quayside":{"fee":20,"valet_open":false,"sign":"Valet parking"}}}""";
			var layered = RpSettings.ForMap( op, """{"Addons":{"quayside":{"fee":30}}}""" );
			check( Get( layered, "fee" ) is { Value: 30, Source: AddonSettingSource.Map } && Get( layered, "valet_open" ) is { Value: false, Source: AddonSettingSource.Operator }
				&& Get( layered, "sign" ) is { Value: "Valet parking", Source: AddonSettingSource.Operator },
				"addon settings: map overrides operator only for the keys it names; operator overrides the default" );
			var wrong = RpSettings.Parse( """{"Addons":{"quayside":{"fee":51,"valet_open":3,"sign":true},"ghost":{"x":1}}}""" );
			check( Get( wrong, "fee" ) is { Value: 5, Source: AddonSettingSource.Addon } && Get( wrong, "valet_open" ) is { Value: true, Source: AddonSettingSource.Addon }
				&& Get( wrong, "sign" ) is { Value: "Valet", Source: AddonSettingSource.Addon } && wrong.AddonSettings().Count == 3,
				"addon settings: wrong type, out of range and undeclared packs fall back to the addon default" );
			foreach ( var (label, json) in new[] {
				("reserved drn", """{"Addons":{"drn":{"x":1}}}"""), ("reserved darkrp", """{"Addons":{"darkrp":{"x":1}}}"""), ("reserved sandbox", """{"Addons":{"sandbox":{"x":1}}}"""),
				("uppercase key", """{"Addons":{"quayside":{"Fee":1}}}"""), ("object value", """{"Addons":{"quayside":{"fee":{}}}}"""),
				("65 packs", JsonSerializer.Serialize( new { Addons = Enumerable.Range( 0, 65 ).ToDictionary( i => "p" + i, _ => new { x = 1 } ) } )),
				("65 keys", JsonSerializer.Serialize( new { Addons = new { quayside = Enumerable.Range( 0, 65 ).ToDictionary( i => "k" + i, _ => 1 ) } } )) } )
			{
				var refused = false;
				try { RpSettings.Parse( json ); } catch ( JsonException ) { refused = true; }
				check( refused, "addon settings: settings.json refused: " + label );
			}
			check( RpSettings.Parse( op ).Summary().Contains( "\nAddons = quayside.fee=20, quayside.sign=Valet parking, quayside.valet_open=False" ) && !plain.Summary().Contains( "Addons =" ),
				"addon settings: status lists set addon values, and nothing when none are set" );
			check( plain.ChangesTo( layered ).Contains( "Addons [] -> [quayside.fee=30, quayside.sign=Valet parking, quayside.valet_open=False]" ) && plain.ChangesTo( RpSettings.Parse( "{}" ) ).All( c => !c.StartsWith( "Addons" ) ),
				"addon settings: preview shows the addon change line only when values differ" );
		}
		finally { ResourceLibrary.Mounted = mounted; }
	}
}
