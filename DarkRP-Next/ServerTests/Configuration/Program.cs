using SettingsApi = DarkRPNext.Api.Rp.Settings;
using DarkRPNext;
using Sandbox;
using System.Text.Json;
using System.Text.Json.Nodes;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
int checks = 0;
void Check( bool condition, string message )
{
	if ( !condition ) throw new Exception( message );
	checks++;
}

// Historical purchase replay retains its own grammar. These are reviewed compatibility vectors.
var part32 = "a" + new string( '9', 31 );
foreach ( var (id, valid) in new (string, bool)[] {
	(null,false), ("",false), ("a.z",true), ("drn.citizen",true), ("a1.b_2",true),
	(part32 + "." + part32,true), (part32 + "a.b",false), ("a." + part32 + "a",false),
	("a.b.c",false), ("a.",false), (".b",false), ("A.b",false), ("1a.b",false),
	("a.2b",false), ("a.b-c",false), ("a.b ",false), ("a.é",false), ("a.b\n",false) })
{
	Check( AddonMetadata.ValidId( id ) == valid && NamespacedId.IsValid( id ) == valid,
		"addon and operator ID grammar for " + id );
	Check( Purchase.ValidProduct( id ) == valid, "historical purchase ID grammar for " + id );
}

var data = FileSystem.Data;
var host = new Connection( true );
string ActiveDoctor( Connection caller, string topic, string extra = null )
{
    var before = (data.Probes,data.Reads,data.Writes,RpConfig.Current);
    var index = Log.Messages.Count;
    RpConfig.DoctorCommand( caller, topic, extra );
    Check( before == (data.Probes,data.Reads,data.Writes,RpConfig.Current), topic + " doctor reads active settings only" );
    return Log.Messages.Skip( index ).SingleOrDefault();
}
string AppearanceDoctor( Connection caller, string extra = null ) => ActiveDoctor( caller, "appearance", extra );
IReadOnlyList<KeyValuePair<string,bool>> InspectSettings( RpSettings expected, string label )
{
	var counters = (data.Probes, data.Reads, data.Writes);
	var snapshot = SettingsApi.Current;
	var list = SettingsApi.GetModules();
	var known = SettingsApi.TryGetModule( "building", out var building );
	Check( ReferenceEquals( expected, snapshot ) && !SettingsApi.TryGetModule( "Missing", out var unknown ) && !unknown,
		label + " effective snapshot and unknown name" );
	if ( expected == null )
		Check( !known && !building && list.Count == 0, label + " unavailable without active map" );
	else
	{
		Check( known && !building && list.Any( p => p.Key == "Building" && !p.Value )
			&& list.SequenceEqual( expected.GetModules() ) && list.SequenceEqual( list.OrderBy( p => p.Key, StringComparer.Ordinal ) ),
			label + " disabled building and sorted modules" );
		Check( !ReferenceEquals( list, SettingsApi.GetModules() )
			&& list is ICollection<KeyValuePair<string,bool>> { IsReadOnly: true }, label + " detached read-only modules" );
	}
	Check( counters == (data.Probes, data.Reads, data.Writes), label + " settings API performs no storage calls" );
	return list;
}
InspectSettings( null, "cold" );
string Status()
{
	var before = (data.Probes, data.Reads, data.Writes, RpConfig.Current);
	Log.Messages.Clear();
	RpConfig.StatusCommand( host );
	Check( before == (data.Probes, data.Reads, data.Writes, RpConfig.Current), "status touched storage or snapshot" );
	return Log.Messages.Single();
}

var statusCommand = (ConCmdAttribute)Attribute.GetCustomAttribute(
	typeof( RpConfig ).GetMethod( nameof( RpConfig.StatusCommand ) ), typeof( ConCmdAttribute ) );
Check( statusCommand.Name == "rp_settings_status" && statusCommand.Flags == (ConVarFlags.Server | ConVarFlags.Admin), "status flags" );
RpConfig.StatusCommand( null );
RpConfig.StatusCommand( new Connection( false ) );
Check( Log.Messages.Count == 0 && data.Probes == 0 && data.Reads == 0 && data.Writes == 0, "deny status" );
Check( Status().StartsWith( "No active settings." ), "cold status" );
Log.Messages.Clear();

string Preview( string content )
{
	data.Content = content;
	var before = RpConfig.Current;
	int writes = data.Writes;
	Log.Messages.Clear();
	RpConfig.PreviewCommand( host );
	Check( before == RpConfig.Current && writes == data.Writes && content == data.Content, "preview mutated state" );
	return Log.Messages.Single();
}

var command = (ConCmdAttribute)Attribute.GetCustomAttribute(
	typeof( RpConfig ).GetMethod( nameof( RpConfig.PreviewCommand ) ), typeof( ConCmdAttribute ) );
Check( command.Name == "rp_settings_preview" && command.Flags == (ConVarFlags.Server | ConVarFlags.Admin), "preview flags" );
RpConfig.PreviewCommand( null );
RpConfig.PreviewCommand( new Connection( false ) );
Check( data.Probes == 0 && data.Reads == 0 && data.Writes == 0 && Log.Messages.Count == 0, "deny preview before access" );
Check( Preview( null ).Contains( "Missing settings file" ), "no generation on preview" );
Check( Preview( "{}" ).Contains( "No active snapshot" ), "cold validation" );
const string tintLoss = "Newly blocked clothing tints";
Check( !Preview( """{"Modules":{"FullStrengthTints":false}}""" ).Contains( tintLoss ), "cold preview has no palette baseline" );
data.Files[ShopPrices.Path] = """{"papermill.notebook":{"Cost":25,"StockLimit":8}}""";
Log.Messages.Clear();
RpConfig.DoctorCommand( host, "prices", "papermill.notebook" );
Check( Log.Messages.Single().EndsWith( "Empty inventory illustration only · No active settings to calculate a ceiling." )
    && RpConfig.Current == null && data.Writes == 0, "cold price inspection does not initialize settings" );
data.Files.Remove( ShopPrices.Path );
{
    const string path = StaffMessageConfig.Path;
    string StaffDoctor( string json )
    {
        if ( json == null ) data.Files.Remove( path );
        else data.Files[path] = json;
        var snapshot = (data.Writes,RpConfig.Current,data.Content);
        var index = Log.Messages.Count;
        RpConfig.DoctorCommand( host, "staff-messages" );
        Check( snapshot == (data.Writes,RpConfig.Current,data.Content) && data.Files.GetValueOrDefault( path ) == json,
            "staff message preview preserves configuration and input file" );
        return Log.Messages.Skip( index ).Single();
    }
    Check( ActiveDoctor( new Connection( false ), "staff-messages" ) == null
        && ActiveDoctor( host, "staff-messages", "extra" ).StartsWith( "Usage: rp_settings_doctor " ),
        "staff message doctor requires host and exact topic" );
    const string staffPending = "\nComparison pending. No loaded staff message policy.";
    Check( StaffDoctor( null ) == $"Missing {path}. Defaults would apply — Enabled = False, AllowReviewRequests = False, MaxMessageLength = 240, MessageCooldownMilliseconds = 3000." + staffPending,
        "first missing file only describes effective disabled defaults" );
    Check( StaffDoctor( """{"Enabled":"secret"}""" ) == $"Invalid {path}. Check JSON syntax, duplicate fields, names, types and limits. No changes applied.",
        "malformed candidate produces a controlled diagnostic" );
    Check( StaffDoctor( """{"Enabled":true,"AllowReviewRequests":false,"MaxMessageLength":120,"MessageCooldownMilliseconds":2000}""" )
        == "Staff message policy dry run valid, not applied — Enabled = True, AllowReviewRequests = False, MaxMessageLength = 120, MessageCooldownMilliseconds = 2000." + staffPending,
        "valid staff message limits are independent of review permission" );
    data.Files.Remove( path );
}
const string incomingNotice = "Incoming driver pass default ";
Check( !Preview( """{"Modules":{"GarageIncomingOptIn":true}}""" ).Contains( incomingNotice ),
    "no incoming default transition without a loaded baseline" );
const string parkingNotice = "Existing parked vehicles are retained. Retrieval still requires active capacity and placement checks.";
const string grantNotice = "Lowering MaxGarageGrantsPerAdmission preserves existing passes. Owners at or above the new limit cannot issue more passes during this admission.";
var coldGarage = Preview( """{"MaxParkedVehicles":0,"MaxGarageGrantsPerAdmission":2}""" );
Check( !coldGarage.Contains( parkingNotice ) && !coldGarage.Contains( grantNotice ), "cold garage preview has no baseline" );
const string tighterHeader = "Tighter limits on new shop additions for ";
Check( !Preview( """{"MaxInventoryUnits":2}""" ).Contains( tighterHeader ), "no tightening without active settings" );
data.Content = "{";
Check( !RpConfig.EnsureLoaded() && RpConfig.Current == null && data.Content == "{", "invalid startup" );
Check( AppearanceDoctor( host ) == "No active settings. Check host initialization and rp_settings_status."
    && AppearanceDoctor( new Connection( false ) ) == null && AppearanceDoctor( host, "extra" ).StartsWith( "Usage: rp_settings_doctor " ),
    "appearance diagnostics require operator and exact scope even before startup" );
foreach ( var scope in new[] { "inventory", "garage", "moderation" } )
    Check( ActiveDoctor( host, scope ) == "No active settings. Check host initialization and rp_settings_status."
        && ActiveDoctor( new Connection( false ), scope ) == null
        && ActiveDoctor( host, scope, "extra" ) == "Usage: rp_settings_doctor [appearance|inventory|garage|bank|moderation|names|reports|staff-messages|prices [pack.product]|vehicles [pack.vehicle]]",
        scope + " operator-only exact scope" );
data.Content = null;
data.DenyDefaultWrite = true;
Log.Messages.Clear();
Check( !RpConfig.EnsureLoaded() && RpConfig.Current == null && data.Content == null &&
	Log.Messages.Single() == "Warning Cannot load darkrp/settings.json. Cannot create defaults. Check server write access.",
	"denied default creation remains retryable and redacts the storage exception" );
data.DenyDefaultWrite = false;
foreach ( var length in new[] { 0, 15 } )
{
	data.Content = null;
	data.InterruptWriteAt = length;
	var previousReads = data.Reads;
	Log.Messages.Clear();
	Check( !RpConfig.EnsureLoaded() && RpConfig.Current == null && data.Reads == previousReads
		&& data.Content == RpSettings.DefaultJson()[..length] && Log.Messages.Single().Contains( "rp_settings_preview" )
		&& Log.Messages.Single().Contains( "rp_settings_reload" ) && !Log.Messages.Single().Contains( "qa_private" ),
		$"partial default at byte {length} fails without publication or readback and gives repair guidance" );
	data.InterruptWriteAt = null;
	var fragment = data.Content;
	var afterFailure = data.Writes;
	Check( !RpConfig.EnsureLoaded() && RpConfig.Current == null && data.Content == fragment
		&& data.Writes == afterFailure && !Preview( fragment ).Contains( "qa_private" ),
		$"retry and preview preserve incomplete operator input at byte {length}" );
}
data.Content = """{"qa_private_key":"qa_private_value"}""";
Log.Messages.Clear();
Check( !RpConfig.EnsureLoaded() && RpConfig.Current == null && Log.Messages.Single().StartsWith( "Warning Cannot load " )
	&& !Log.Messages.Single().Contains( "qa_private" ), "startup redacts rejected settings" );
data.Content = null;
Check( RpConfig.EnsureLoaded(), "retry and create defaults" );
var initial = RpConfig.Current;
const string allHues = "sky_blue, sage, terracotta, plum, amber, rose";
const string inventoryScope = "\nPersonal session locks, catalog availability and player holdings are not checked.";
Check( ActiveDoctor( host, "inventory", "archive.retired" ) ==
    "Active discard policy · archive.retired\nNo server product restriction.\nDeliberate discard enabled by module settings." + inventoryScope
    && ActiveDoctor( new Connection( false ), "inventory", "archive.retired" ) == null,
    "operator may inspect the exact inventory rule without consulting the catalog or player records" );
foreach ( var badProduct in new[] { "", "archive", "Archive.retired", "archive.retired ", "archive..retired", "archive.*" } )
    Check( ActiveDoctor( host, "inventory", badProduct ) ==
        "Usage: rp_settings_doctor [appearance|inventory|garage|bank|moderation|names|reports|staff-messages|prices [pack.product]|vehicles [pack.vehicle]]",
        "invalid product arguments neither echo input nor silently return an inventory summary" );
var initialAppearance = AppearanceDoctor( host );
const string moderationReady = "Reports and staff chat · Characters and Moderation enabled.";
const string custodyReady = "Manual custody actions · Characters, Moderation and Custody enabled.";
string ModerationSummary( string reportsLine, string custodyLine ) =>
    $"Active moderation switches\n{reportsLine}\n{custodyLine}"
    + "\nReport submissions follow the report policy. Staff chat requires its own enabled policy and staff permission."
    + "\nManual custody requires action-specific permission. These switches grant no roles and do not activate custody.";
Check( ActiveDoctor( host, "moderation" ) == ModerationSummary( moderationReady, custodyReady )
    && ActiveDoctor( new Connection( false ), "moderation" ) == null,
    "the operator sees enabled switches without implying staff grants or custody activation" );
var defaultGarageDoctor = ActiveDoctor( host, "garage" );
Check( defaultGarageDoctor.Contains( "New guest driver grants permitted by policy for the session or for 2 or 10 minutes." )
    && defaultGarageDoctor.Contains( "MaxGarageGrantsPerAdmission = 1024 successful grants" )
    && defaultGarageDoctor.EndsWith( "MaxParkedVehicles = 32 per owner. A lower active vehicle limit also caps parking. Lowering the cap retains parked vehicles." ),
    "default operator garage grant and parking ceilings" );
Check( ActiveDoctor( host, "inventory" ).Contains( "Total units (MaxInventoryUnits) = 0 (unlimited)" )
    && ActiveDoctor( host, "inventory" ).Contains( "Personal locks (MaxPersonalInventoryLocks) = 64 · NonDiscardableProducts = 0" ),
    "default inventory scope includes unlimited units and personal protection" );
Check( initialAppearance == $"Active clothing policy · Original restore always allowed\nPermitted light hues = {allHues}\nPermitted full hues = {allHues}"
    + "\nDisabled switches = none\nDisabledClothingHues = []\nAppearanceCooldownMilliseconds = 500 ms (configured interval for new changes)"
    && RpSettings.Parse( """{"Modules":{"Jobs":false}}""" ).DescribeAppearance() == initialAppearance,
    "both default palettes are independent of job availability" );
foreach ( var disabledTintModule in new[] { "Characters", "Appearance" } )
{
    var disabledPalette = RpSettings.Parse( JsonSerializer.Serialize( new { Modules = new Dictionary<string,bool> { [disabledTintModule] = false } } ) );
    Check( disabledPalette.DescribeAppearance().Contains( "Permitted light hues = none\nPermitted full hues = none\nDisabled switches = Modules." + disabledTintModule ),
        "palette gated by " + disabledTintModule );
}
Check( RpSettings.Parse( JsonSerializer.Serialize( new { DisabledClothingHues = allHues.Split( ", " ) } ) )
    .DescribeAppearance().Contains( "Permitted light hues = none\nPermitted full hues = none" ), "all hues explicitly disabled" );
InspectSettings( null, "operator only" );
Check( initial.StartingBalance == 500 && initial.DeliveryPay == 75 && initial.MaxProps == 50
	&& initial.DisconnectGraceSeconds == 180, "contract" );
Check( !initial.Enabled( null ) && !initial.Enabled( "unknown" ), "unknown module" );
var defaults = JsonNode.Parse( data.Content ).AsObject();
foreach ( var module in new[] { "Communication", "Law", "Moderation", "Vehicles", "JobSpawns", "Custody", "Appearance", "GarageSessionPasses", "FullStrengthTints", "ExtendedTints", "InventoryDiscard", "GarageGuestGrants", "GarageTenMinutePasses" } )
{
	var disabledJson = JsonSerializer.Serialize( new { Modules = new Dictionary<string, bool> { [module] = false } } );
	Check( RpSettings.Parse( "{}" ).Enabled( module ), module + " compatible default" );
	Check( !RpSettings.ForMap( "{}", disabledJson ).Enabled( module ) && RpSettings.Parse( disabledJson ).Enabled( "Characters" ),
		module + " independently disabled on map" );
}

IReadOnlyList<string> NotesForDisabled( params string[] names ) =>
	RpSettings.Parse( JsonSerializer.Serialize( new { Modules = names.ToDictionary( name => name, _ => false ) } ) ).DiagnoseModules();
var noCharacters = NotesForDisabled( "Characters" );
foreach ( var feature in new[] { "Proximity chat and noticeboard reads", "Team chat (/team)", "Law enactment, reads and snapshots",
	"Reports and staff messages", "Vehicle listings", "Job spawn points", "Manual custody actions", "Clothing tints" } )
	Check( noCharacters.Contains( feature + " unavailable. Enable Modules.Characters to use this feature." ), feature + " character dependency" );
Check( NotesForDisabled( "Appearance" ).Count == 0
    && !NotesForDisabled( "Characters", "Appearance" ).Any( note => note.StartsWith( "Clothing tints " ) ),
    "disabled appearance does not require characters or block other features" );
Check( NotesForDisabled( "Moderation" ).Single() == "Manual custody actions unavailable. Enable Modules.Moderation to use this feature."
	&& NotesForDisabled( "Moderation", "Custody" ).Count == 0, "manual custody depends on moderation only when enabled" );
Check( NotesForDisabled( "Jobs" ).SequenceEqual( new[] {
	"Job spawn points unavailable. Enable Modules.Jobs to use this feature.",
	"Team chat (/team) unavailable. Enable Modules.Jobs to use this feature."
} ), "jobs gate affects spawn points and team chat" );
Check( NotesForDisabled( "Jobs", "Characters" ).Contains(
	"Job spawn points unavailable. Enable Modules.Jobs and Modules.Characters to use this feature." ), "combined spawn prerequisites" );
Check( NotesForDisabled( "Jobs", "JobSpawns" ).Single().StartsWith( "Team chat (/team) unavailable. Enable Modules.Jobs " ),
	"disabled spawn module omits its own dependency warning" );
Check( NotesForDisabled( "Inventory" ).Single().StartsWith( "Shop browsing and purchases " ), "inventory does not gate vehicles" );
Check( NotesForDisabled( "Commerce" ).Single().StartsWith( "Vehicle listings unavailable. Enable Modules.Commerce " ),
	"vehicle listings require commerce" );
Check( NotesForDisabled( "Commerce", "Vehicles" ).Count == 0, "disabled vehicles remove the commerce dependency" );
Check( !NotesForDisabled( "Characters", "Jobs", "Communication", "Law", "Moderation", "Vehicles" )
	.Any( note => note.Contains( "chat" ) || note.StartsWith( "Law " ) || note.StartsWith( "Reports " ) || note.StartsWith( "Vehicle " ) ),
	"disabled features suppress their dependency notes" );

// Settings 130d12f adds PropsTakeDamage (false) to the generated defaults; DisabledVehicles (b7431f3) stays out of them.
Check( defaults.Count == RpSettings.Rules.Count + 7 && !defaults["PropsTakeDamage"].GetValue<bool>() && !defaults.ContainsKey( "DisabledVehicles" ) && defaults["StartingLoadoutEnabled"].GetValue<bool>() && defaults["StartingLoadout"].AsArray().Count == 2 && defaults["DisabledClothingHues"].AsArray().Count == 0
	&& defaults["NonDiscardableProducts"].AsArray().Count == 0
	&& !defaults["ShowProposalDirectory"].GetValue<bool>(), "default field count" );
foreach ( var (key, rule) in RpSettings.Rules )
	Check( defaults[key].GetValue<int>() == rule.Default, $"generated default for {key}" );

var properties = new JsonObject();
foreach ( var (key, rule) in RpSettings.Rules )
{
	properties[key] = new JsonObject { ["type"] = "integer", ["minimum"] = rule.Min,
		["maximum"] = rule.Max, ["default"] = rule.Default };
	foreach ( int value in new[] { rule.Min, rule.Max, rule.Min - 1, rule.Max + 1 } )
	{
		var json = new JsonObject { [key] = value }.ToJsonString();
		bool accepted;
		try
		{
			RpSettings.Parse( json );
			accepted = true;
		}
		catch ( JsonException )
		{
			accepted = false;
		}
		Check( accepted == (value >= rule.Min && value <= rule.Max), json );
	}
}
var switches = new JsonObject();
foreach ( var (key, value) in defaults["Modules"].AsObject() )
{
	var expectedDefault = key != "GarageIncomingOptIn";
	Check( initial.Enabled( key.ToUpperInvariant() ) == expectedDefault && value.GetValue<bool>() == expectedDefault, key );
	var off = RpSettings.Parse( new JsonObject { ["Modules"] = new JsonObject { [key] = false } }.ToJsonString() );
	Check( !off.Enabled( key.ToLowerInvariant() ), key );
	switches[key] = new JsonObject { ["type"] = "boolean", ["default"] = value.DeepClone() };
}
Check( switches.Count == 26 && new[] { "ItemDrops", "Processing", "Bank", "Jobs", "Economy", "Characters", "Building", "PropProtection", "Commerce", "Inventory", "Property", "Voting", "Communication", "Law", "Moderation", "Vehicles", "JobSpawns", "Custody", "Appearance", "GarageSessionPasses", "FullStrengthTints", "ExtendedTints", "InventoryDiscard", "GarageGuestGrants", "GarageTenMinutePasses", "GarageIncomingOptIn" }.All( switches.ContainsKey ), "module contract" );
const string optInGarage = """{"Modules":{"GarageIncomingOptIn":true}}""";
Check( !RpSettings.Parse( "{}" ).Enabled( "GarageIncomingOptIn" ) && RpSettings.ForMap( "{}", optInGarage ).Enabled( "GarageIncomingOptIn" )
    && !RpSettings.ForMap( optInGarage, """{"Modules":{"GarageIncomingOptIn":false}}""" ).Enabled( "GarageIncomingOptIn" ),
    "incoming passes stay open by default and map policy overrides either direction" );
JsonObject ObjectSchema( JsonObject fields ) => new()
{
	["type"] = "object", ["additionalProperties"] = false, ["properties"] = fields
};
properties["ProposalSupportTarget"]["not"] = new JsonObject { ["const"] = 1 };
properties["ShowProposalDirectory"] = new JsonObject { ["type"] = "boolean", ["default"] = false };
properties["PropsTakeDamage"] = new JsonObject { ["type"] = "boolean", ["default"] = false };
// Settings b7431f3: optional, not in the generated defaults.
properties["DisabledVehicles"] = new JsonObject
{
	["type"] = "array", ["uniqueItems"] = true, ["maxItems"] = 128,
	["items"] = new JsonObject { ["type"] = "string", ["pattern"] = @"^[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}(?![\s\S])" },
	["description"] = "Owned-car model IDs (pack.name) that can no longer be sold or granted. Players keep cars they already own. Omit for none."
};
properties["StartingLoadoutEnabled"] = new JsonObject { ["type"] = "boolean", ["default"] = true };
properties["StartingLoadout"] = new JsonObject
{
	["type"] = "array", ["uniqueItems"] = true, ["maxItems"] = 16,
	["items"] = new JsonObject { ["type"] = "string", ["maxLength"] = 120, ["pattern"] = @"^(?!/)(?!.*\.\.)[^\\:\s]+\.prefab$" },
	["default"] = new JsonArray( "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab" )
};
properties["ServerName"] = new JsonObject { ["type"] = new JsonArray( "string", "null" ), ["maxLength"] = 48 };
properties["Atms"] = new JsonObject
{
	["type"] = "array", ["maxItems"] = 32,
	["description"] = "Map files only (darkrp/maps/<map>.json). Omit to use the built-in list for the map; [] means no ATMs.",
	["items"] = new JsonObject
	{
		["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray( "Position" ),
		["properties"] = new JsonObject
		{
			["Position"] = new JsonObject { ["type"] = "array", ["minItems"] = 3, ["maxItems"] = 3,
				["items"] = new JsonObject { ["type"] = "number", ["minimum"] = -1000000, ["maximum"] = 1000000 } },
			["Yaw"] = new JsonObject { ["type"] = "number", ["minimum"] = -360, ["maximum"] = 360, ["default"] = 0 },
			["Label"] = new JsonObject { ["type"] = new JsonArray( "string", "null" ), ["maxLength"] = 32 }
		}
	}
};
properties["NonDiscardableProducts"] = new JsonObject
{
	["type"] = "array", ["uniqueItems"] = true, ["default"] = new JsonArray(),
	["items"] = new JsonObject { ["type"] = "string", ["pattern"] = @"^[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}(?![\s\S])" }
};
properties["DisabledClothingHues"] = new JsonObject
{
	["type"] = "array", ["uniqueItems"] = true, ["maxItems"] = 6,
	["items"] = new JsonObject { ["type"] = "string",
		["enum"] = new JsonArray( "sky_blue", "sage", "terracotta", "plum", "amber", "rose" ) },
	["default"] = new JsonArray()
};
// Settings 85d4dfd4 (H2-12): server-owner values for addons' own settings, keyed pack then key.
const string addonName = @"^[a-z][a-z0-9_]{0,31}(?![\s\S])";
properties["Addons"] = new JsonObject
{
	["type"] = "object",
	["description"] = "Server-owner values for addons' own settings (declared in their .drnsettings). A map file sets only the keys it names. Values that don't match the addon's declaration are ignored.",
	["maxProperties"] = 64,
	["propertyNames"] = new JsonObject { ["pattern"] = addonName, ["not"] = new JsonObject { ["enum"] = new JsonArray( "drn", "darkrp", "sandbox" ) } },
	["additionalProperties"] = new JsonObject
	{
		["type"] = "object",
		["maxProperties"] = 64,
		["propertyNames"] = new JsonObject { ["pattern"] = addonName },
		["additionalProperties"] = new JsonObject
		{
			["oneOf"] = new JsonArray(
				new JsonObject { ["type"] = "boolean" },
				new JsonObject { ["type"] = "integer", ["minimum"] = int.MinValue, ["maximum"] = int.MaxValue },
				new JsonObject { ["type"] = "string", ["maxLength"] = 256 } )
		}
	}
};
properties["Modules"] = ObjectSchema( switches );
var schema = ObjectSchema( properties );
schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
void Verify( string name, JsonNode expected )
{
	string file = Path.Combine( "Docs", "Configuration", name );
	if ( args.Contains( "--generate" ) )
	{
		// Keep the file's own line endings (settings.* are LF, shop-prices.* CRLF), whatever the OS newline; new files get LF. The final newline is always LF, as before.
		var newline = File.Exists( file ) && File.ReadAllText( file ).Contains( "\r\n" ) ? "\r\n" : "\n";
		File.WriteAllText( file, expected.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ).ReplaceLineEndings( newline ) + "\n" );
	}
	Check( JsonNode.DeepEquals( JsonNode.Parse( File.ReadAllText( file ) ), expected ), $"Drift in {file}. Review changes before running Check.ps1 -Generate." );
}
Verify( "settings.schema.json", schema );
Verify( "settings.example.json", defaults );

Check( initial.PropShareSeconds == 600 && initial.MaxPropRecipients == 8, "sharing defaults" );
Check( RpSettings.Rules["PropShareSeconds"] == new RpSettings.Rule( 600, 1, 86400 )
	&& RpSettings.Rules["MaxPropRecipients"] == new RpSettings.Rule( 8, 0, 64 ), "sharing bounds" );
const string legacy = """
	{"StartingBalance":400,"DeliveryPay":85,"MaxProps":35,"DisconnectGraceSeconds":60,
	 "Modules":{"Jobs":false,"Economy":true,"Characters":true,"PropProtection":true,"Building":false}}
	""";
var existing = RpSettings.Parse( legacy );
Check( existing.PropShareSeconds == 600 && existing.MaxPropRecipients == 8 && existing.StartingBalance == 400
	&& existing.DeliveryPay == 85 && existing.MaxProps == 35 && existing.DisconnectGraceSeconds == 60
	&& !existing.Enabled( "Jobs" ) && !existing.Enabled( "Building" ), "old operator file inherits sharing defaults" );
var sharePreview = Preview( """{"PropShareSeconds":120,"MaxPropRecipients":3}""" );
Check( sharePreview.Split( '\n' ).Skip( 1 ).SequenceEqual( new[] {
	"PropShareSeconds 600 -> 120", "MaxPropRecipients 8 -> 3"
} ), "sharing preview" );
foreach ( var badShare in new[] { """{"PropShareSeconds":0}""", """{"MaxPropRecipients":65}""",
	"""{"MaxPropRecipients":1.5}""", """{"PropShareSeconds":"600"}""", """{"PropShareSeconds":1,"PropShareSeconds":2}""" } )
	Check( Preview( badShare ).StartsWith( "Warning Cannot preview" ), "invalid sharing preview" );

int reads = data.Reads;
data.Content = """{"DeliveryPay":99,"Modules":{"Jobs":false}}""";
Check( RpConfig.EnsureLoaded() && data.Reads == reads, "idempotent" );
RpConfig.ReloadCommand( null );
RpConfig.ReloadCommand( new Connection( false ) );
Check( data.Reads == reads && RpConfig.Current == initial, "reject non-host" );
RpConfig.ReloadCommand( host );
var active = RpConfig.Current;
Check( active.DeliveryPay == 99 && !active.Enabled( "jOBS" ) && active.MaxProps == 50, "partial override" );
Check( Preview( data.Content ).Contains( "No effective changes" ), "equal settings" );
var diff = Preview( """{"MaxProps":30,"Modules":{"Building":false}}""" );
Check( diff.Split( '\n' ).Skip( 1 ).SequenceEqual( new[] {
	"DeliveryPay 99 -> 75", "MaxProps 50 -> 30", "Modules.Jobs False -> True", "Modules.Building True -> False"
} ), "partial overrides and deleted keys" );
Check( Preview( data.Content ) == diff, "repeat preview" );
var beforeDiagnosticPreview = data.Content;
Check( Preview( """{"MaxInventoryUnits":7}""" ).Contains( tighterHeader + "MaxInventoryUnits (previously unlimited)." ),
    "finite base limit replaces unlimited units" );
data.Content = beforeDiagnosticPreview;
var candidateWarning = Preview( """{"Modules":{"Commerce":false}}""" );
Check( candidateWarning.Split( '\n' )[0].EndsWith( " | Candidate warnings — Vehicle listings unavailable. Enable Modules.Commerce to use this feature." )
	&& !candidateWarning.Contains( "Team chat" ) && candidateWarning.Contains( "Modules.Commerce True -> False" )
	&& !diff.Contains( "Candidate warnings" ), "preview warnings use proposed switches only" );
const string sentinel = "qa_private_key";
var invalidPreview = Preview( """{"qa_private_key":"qa_private_value"}""" );
Check( invalidPreview.StartsWith( "Warning Cannot preview darkrp/settings.json." ) && !invalidPreview.Contains( "qa_private" ),
	"preview omits unknown key and raw input" );
Log.Messages.Clear();
int beforeInvalidWrite = data.Writes;
RpConfig.ReloadCommand( host );
Check( Log.Messages.Single().StartsWith( "Warning Cannot load darkrp/settings.json." ) && !Log.Messages.Single().Contains( sentinel )
	&& !Log.Messages.Single().Contains( "qa_private_value" ) && RpConfig.Current == active && data.Writes == beforeInvalidWrite,
	"controlled reload diagnostic retains active snapshot without leaking fields" );
data.Content = beforeDiagnosticPreview;

// Use the checked-in operator example for the complete ordered status contract.
// Overlay only the committed inputs, never the pending preview or Summary() itself.
var expectedStatus = JsonNode.Parse( File.ReadAllText( "Docs/Configuration/settings.example.json" ) ).AsObject();
expectedStatus["DeliveryPay"] = 99;
expectedStatus["Modules"]["Jobs"] = false;
var expectedLines = new List<string> { "Active DarkRP settings" };
foreach ( var field in expectedStatus.Where( pair => pair.Key != "Modules" ) )
	expectedLines.Add( field.Key switch
	{
		"DisabledClothingHues" => "DisabledClothingHues = []",
		"NonDiscardableProducts" => $"NonDiscardableProducts = {field.Value.AsArray().Count}",
		"ShowProposalDirectory" => $"ShowProposalDirectory = {field.Value.GetValue<bool>()}",
		"PropsTakeDamage" => $"PropsTakeDamage = {field.Value.GetValue<bool>()}",
		"StartingLoadoutEnabled" => $"StartingLoadoutEnabled = {field.Value.GetValue<bool>()}",
		"StartingLoadout" => $"StartingLoadout = [{string.Join( ", ", field.Value.AsArray().Select( entry => entry.GetValue<string>() ) )}]",
		"MaxInventoryUnits" or "MaxInventoryStacks" or "MaxUnitsPerStack" when field.Value.GetValue<int>() == 0 => $"{field.Key} = 0 (unlimited)",
		_ => $"{field.Key} = {field.Value.GetValue<int>()}"
	} );
foreach ( var field in expectedStatus["Modules"].AsObject() )
	expectedLines.Add( $"Modules.{field.Key} = {(field.Value.GetValue<bool>() ? "enabled" : "disabled")}" );
var summary = Status();
Check( summary == string.Join( "\n", expectedLines ), "exact active status excludes pending edits" );
Check( summary.Contains( "MaxProperties = 3\nVoteDurationSeconds = 60\nVoteQuorumPercent = 50\nVoteResultSeconds = 300\n" )
	&& summary.Contains( "Modules.Property = enabled\nModules.Voting = enabled" ), "voting status order and defaults" );
Check( existing.Enabled( "Voting" ) && existing.VoteDurationSeconds == 60 && existing.VoteQuorumPercent == 50 && existing.VoteResultSeconds == 300 && !existing.ShowProposalDirectory,
	"legacy voting defaults" );
Check( RpSettings.Rules["VoteDurationSeconds"] == new RpSettings.Rule( 60, 10, 600 )
	&& RpSettings.Rules["VoteQuorumPercent"] == new RpSettings.Rule( 50, 1, 100 )
	&& RpSettings.Rules["VoteResultSeconds"] == new RpSettings.Rule( 300, 0, 3600 ), "voting bounds" );
const string configuredSupport = """{"ProposalSupportTarget":64}""";
const string directoryOn = """{"ShowProposalDirectory":true}""";
Check( RpSettings.Parse( directoryOn ).ProposalSupportTarget == 0 && RpSettings.Parse( configuredSupport ).ProposalSupportTarget == 0
	&& RpSettings.ForMap( configuredSupport, directoryOn ).ProposalSupportTarget == 64
	&& RpSettings.ForMap( directoryOn, """{"ProposalSupportTarget":2}""" ).ProposalSupportTarget == 2,
	"proposal support requires both settings and inherits configured target across map layers" );
const string supportOn = """{"ShowProposalDirectory":true,"ProposalSupportTarget":2}""";
Check( RpSettings.ForMap( supportOn, """{"ShowProposalDirectory":false}""" ).ProposalSupportTarget == 0
	&& RpSettings.ForMap( supportOn, """{"ProposalSupportTarget":0}""" ).ProposalSupportTarget == 0,
	"map can disable petition support through either setting" );
// ServerName (Settings 111dd9d): optional, trimmed, at most 48 characters after trimming, no control characters; blank or null is unset.
bool ServerNameAccepted( string json )
{
	try { RpSettings.Parse( json ); return true; }
	catch ( JsonException ) { return false; }
}
string NameJson( string name ) => new JsonObject { ["ServerName"] = name }.ToJsonString();
Check( RpSettings.Parse( "{}" ).ServerName == null && !RpSettings.Parse( "{}" ).Summary().Contains( "ServerName" ),
	"ServerName is unset by default and absent from the status" );
Check( RpSettings.Parse( NameJson( "  Harbour City  " ) ).ServerName == "Harbour City"
	&& RpSettings.Parse( NameJson( "  Harbour City  " ) ).Summary().Split( '\n' )[1] == "ServerName = \"Harbour City\"",
	"ServerName is trimmed and listed second in the status when set" );
Check( RpSettings.Parse( NameJson( "   " ) ).ServerName == null && RpSettings.Parse( """{"ServerName":null}""" ).ServerName == null,
	"a blank or null ServerName is unset" );
Check( ServerNameAccepted( NameJson( "  " + new string( 'a', 48 ) + "  " ) ) && !ServerNameAccepted( NameJson( new string( 'a', 49 ) ) ),
	"ServerName allows 48 characters after trimming and rejects 49" );
Check( !ServerNameAccepted( NameJson( "Harbour\nCity" ) ) && !ServerNameAccepted( NameJson( "Harbour\tCity" ) )
	&& !ServerNameAccepted( NameJson( "Harbour\u0007" ) ),
	"ServerName rejects line breaks and other control characters" );
Check( !ServerNameAccepted( """{"ServerName":7}""" ) && !ServerNameAccepted( """{"ServerName":true}""" )
	&& !ServerNameAccepted( """{"ServerName":["a"]}""" ) && !ServerNameAccepted( """{"ServerName":{}}""" ),
	"ServerName rejects non-strings" );
Check( RpSettings.ForMap( NameJson( "Harbour City" ), NameJson( "" ) ).ServerName == null
	&& RpSettings.ForMap( NameJson( "Harbour City" ), NameJson( "Night Market" ) ).ServerName == "Night Market"
	&& RpSettings.ForMap( NameJson( "Harbour City" ), "{}" ).ServerName == "Harbour City",
	"a map's blank ServerName clears the operator's, a map name replaces it, and no map name keeps it" );
Check( RpSettings.Parse( "{}" ).ChangesTo( RpSettings.Parse( NameJson( "Harbour City" ) ) ).Contains( "ServerName \"\" -> \"Harbour City\"" )
	&& RpSettings.Parse( NameJson( "Harbour City" ) ).ChangesTo( RpSettings.Parse( "{}" ) ).Contains( "ServerName \"Harbour City\" -> \"\"" )
	&& !RpSettings.Parse( NameJson( "Harbour City" ) ).ChangesTo( RpSettings.Parse( NameJson( " Harbour City " ) ) ).Any( change => change.StartsWith( "ServerName" ) ),
	"ChangesTo lists a ServerName change both ways and ignores surrounding spaces" );
var pendingBeforeVotePreview = data.Content;
var votePreview = Preview( """{"DeliveryPay":99,"VoteDurationSeconds":600,"VoteQuorumPercent":1,"VoteResultSeconds":0,"ProposalSupportTarget":2,"ShowProposalDirectory":true,"Modules":{"Jobs":false,"Voting":false}}""" );
Check( votePreview.Split( '\n' ).Skip( 1 ).SequenceEqual( new[] {
	"VoteDurationSeconds 60 -> 600", "VoteQuorumPercent 50 -> 1", "VoteResultSeconds 300 -> 0", "ProposalSupportTarget 0 -> 2", "ShowProposalDirectory False -> True", "Modules.Voting True -> False"
} ) && Status() == summary, "voting preview exact delta without activation" );
var voteMap = RpSettings.ForMap( data.Content,
	"""{"VoteDurationSeconds":10,"VoteQuorumPercent":100,"VoteResultSeconds":3600,"ShowProposalDirectory":true,"Modules":{"Voting":true}}""" );
Check( voteMap.ShowProposalDirectory && voteMap.Enabled( "VOTING" ) && voteMap.VoteDurationSeconds == 10 && voteMap.VoteQuorumPercent == 100
	&& voteMap.VoteResultSeconds == 3600 && RpSettings.ForMap( data.Content, """{"VoteResultSeconds":0}""" ).VoteResultSeconds == 0,
	"map voting overrides operator limits and switch" );
data.Content = pendingBeforeVotePreview;
Log.Messages.Clear();
RpConfig.StatusCommand( new Connection( false ) );
Check( Log.Messages.Count == 0, "deny loaded status" );

void RejectLayers( string settings, string map )
{
	try
	{
		RpSettings.ForMap( settings, map );
	}
	catch ( JsonException )
	{
		Check( RpConfig.Current == active, "invalid layer changed active settings" );
		return;
	}
	throw new Exception( $"Accepted invalid layers {settings} / {map}" );
}

foreach ( var badVote in new[] { """{"ProposalSupportTarget":1}""", """{"ProposalSupportTarget":2.5}""", """{"ShowProposalDirectory":1}""", """{"ShowProposalDirectory":"true"}""", """{"VoteResultSeconds":-1}""", """{"VoteResultSeconds":3601}""",
	 """{"VoteDurationSeconds":9}""", """{"VoteQuorumPercent":101}""",
	"""{"VoteDurationSeconds":10.5}""", """{"VoteQuorumPercent":"50"}""",
	"""{"VoteQuorumPercent":1,"VoteQuorumPercent":100}""", """{"Modules":{"Voting":1}}""" } )
	RejectLayers( "{}", badVote );
const string disabledColors = """{"DisabledClothingHues":["sky_blue","rose"]}""";
var inheritedColors = RpSettings.ForMap( disabledColors, "{}" );
var replacedColors = RpSettings.ForMap( disabledColors, """{"DisabledClothingHues":["sage"]}""" );
var resetColors = RpSettings.ForMap( disabledColors, """{"DisabledClothingHues":[]}""" );
Check( new[] { 1, 5, 10, 14 }.All( id => initial.AllowsClothingHue( id ) && existing.AllowsClothingHue( id )
	&& !inheritedColors.AllowsClothingHue( id ) && replacedColors.AllowsClothingHue( id ) && resetColors.AllowsClothingHue( id ) )
	&& inheritedColors.AllowsClothingHue( 0 ) && inheritedColors.AllowsClothingHue( 2 )
	&& !replacedColors.AllowsClothingHue( 2 ) && !replacedColors.AllowsClothingHue( 6 ),
	"map hue lists replace both strengths, inherit omission and clear explicitly" );
foreach ( var invalidHue in new[] { "null", "true", """["original"]""", """["Sage"]""", """["sage","sage"]""",
	"""["rose",1]""", """["plum","amber","rose","sage","sky_blue","terracotta","rose"]""" } )
	RejectLayers( disabledColors, "{\"DisabledClothingHues\":" + invalidHue + "}" );
const string protectedGoods = """{"NonDiscardableProducts":["orchardtray.apple"]}""";
Check( initial.CanDiscardProduct( "orchardtray.apple" ) && !initial.CanDiscardProduct( "Invalid" )
	&& !RpSettings.ForMap( protectedGoods, "{}" ).CanDiscardProduct( "orchardtray.apple" )
	&& RpSettings.ForMap( protectedGoods, """{"NonDiscardableProducts":[]}""" ).CanDiscardProduct( "orchardtray.apple" ),
	"operator protection defaults empty, inherits on omission and clears on explicit empty" );
foreach ( var malformed in new[] { "null", "true", """["Bad"]""", """["pack.id","pack.id"]""", """["pack.id",1]""" } )
	RejectLayers( protectedGoods, "{\"NonDiscardableProducts\":" + malformed + "}" );
const string discardCap = """{"MaxDiscardUnitsPerAction":1}""";
Check( initial.MaxDiscardUnitsPerAction == 8 && existing.MaxDiscardUnitsPerAction == 8
    && RpSettings.Rules["MaxDiscardUnitsPerAction"] == new RpSettings.Rule( 8, 1, 8 )
    && RpSettings.ForMap( discardCap, "{}" ).MaxDiscardUnitsPerAction == 1
    && RpSettings.ForMap( discardCap, """{"MaxDiscardUnitsPerAction":8}""" ).MaxDiscardUnitsPerAction == 8,
    "manual discard defaults to eight, inherits one and accepts the explicit upper boundary" );
foreach ( var invalidDiscard in new[] { "0", "9", "1.5", "\"1\"", "false", "null" } )
    RejectLayers( discardCap, "{\"MaxDiscardUnitsPerAction\":" + invalidDiscard + "}" );
const string personalLockCap = """{"MaxPersonalInventoryLocks":1,"MaxUnitsPerStack":7}""";
Check( initial.MaxPersonalInventoryLocks == 64 && existing.MaxPersonalInventoryLocks == 64
    && RpSettings.Rules["MaxPersonalInventoryLocks"] == new RpSettings.Rule( 64, 1, 64 )
    && RpSettings.ForMap( personalLockCap, "{}" ).MaxPersonalInventoryLocks == 1
    && RpSettings.ForMap( personalLockCap, """{"MaxPersonalInventoryLocks":64}""" ) is
        { MaxPersonalInventoryLocks: 64, MaxUnitsPerStack: 7 },
    "personal lock ceiling defaults to 64 and maps may inherit or explicitly restore it" );
foreach ( var invalidLockCap in new[] { "0", "65", "1.5", "\"1\"", "false", "null" } )
    RejectLayers( personalLockCap, "{\"MaxPersonalInventoryLocks\":" + invalidLockCap + "}" );
const string perStackCap = """{"MaxUnitsPerStack":1000000,"MaxInventoryUnits":10,"MaxInventoryStacks":2}""";
Check( initial.MaxUnitsPerStack == 0 && existing.MaxUnitsPerStack == 0
    && RpSettings.Rules["MaxUnitsPerStack"] == new RpSettings.Rule( 0, 0, 1_000_000 )
    && RpSettings.ForMap( perStackCap, "{}" ).MaxUnitsPerStack == 1_000_000
    && RpSettings.ForMap( perStackCap, """{"MaxUnitsPerStack":0}""" ) is
        { MaxUnitsPerStack: 0, MaxInventoryUnits: 10, MaxInventoryStacks: 2 }
    && RpSettings.ForMap( "{}", """{"MaxUnitsPerStack":1}""" ).MaxUnitsPerStack == 1,
    "per-product capacity inherits and resets independently of total units and stack count" );
const string stackCap = """{"MaxInventoryStacks":1024,"MaxInventoryUnits":10}""";
Check( initial.MaxInventoryStacks == 0 && existing.MaxInventoryStacks == 0
    && RpSettings.Rules["MaxInventoryStacks"] == new RpSettings.Rule( 0, 0, 1024 )
    && RpSettings.ForMap( stackCap, "{}" ).MaxInventoryStacks == 1024
    && RpSettings.ForMap( stackCap, """{"MaxInventoryStacks":0}""" ) is { MaxInventoryStacks: 0, MaxInventoryUnits: 10 }
    && RpSettings.ForMap( "{}", """{"MaxInventoryStacks":1}""" ) is { MaxInventoryStacks: 1, MaxInventoryUnits: 0 },
    "distinct stack limit defaults to unlimited and inherits independently of units" );
foreach ( var badStacks in new[] { "-1", "1025", "1.5", "\"3\"", "false", "null" } )
    RejectLayers( stackCap, "{\"MaxInventoryStacks\":" + badStacks + "}" );
const string unitCap = """{"MaxInventoryUnits":1000000}""";
Check( initial.MaxInventoryUnits == 0 && existing.MaxInventoryUnits == 0
    && RpSettings.Rules["MaxInventoryUnits"] == new RpSettings.Rule( 0, 0, 1_000_000 )
    && RpSettings.ForMap( unitCap, "{}" ).MaxInventoryUnits == 1_000_000
    && RpSettings.ForMap( unitCap, """{"MaxInventoryUnits":0}""" ).MaxInventoryUnits == 0
    && RpSettings.ForMap( "{}", """{"MaxInventoryUnits":1}""" ).MaxInventoryUnits == 1,
    "inventory capacity defaults to unlimited, inherits the base and accepts explicit map overrides" );
foreach ( var badUnits in new[] { """{"MaxInventoryUnits":-1}""", """{"MaxInventoryUnits":1000001}""",
    """{"MaxInventoryUnits":"3"}""", """{"MaxInventoryUnits":1.5}""" } )
    RejectLayers( unitCap, badUnits );
RejectLayers("{}", """{"MaxProperties":101}""");
RejectLayers("{}", """{"MaxProperties":-1}""");
const string operatorJson = """{"MaxProps":80,"StartingBalance":700,"Modules":{"Building":false,"Jobs":false}}""";
const string mapA = """{"Modules":{"Jobs":true},"MaxProps":0,"DeliveryPay":120}""";
const string mapB = """{"DisconnectGraceSeconds":0,"Modules":{"Economy":false}}""";
var storageBefore = (data.Reads, data.Writes, data.Probes, data.Content);
var firstMap = RpSettings.ForMap( operatorJson, mapA );
Check( firstMap.StartingBalance == 700 && firstMap.MaxProps == 0 && firstMap.DeliveryPay == 120
	&& firstMap.DisconnectGraceSeconds == 180, "map over operator over defaults" );
Check( firstMap.Enabled( "jobs" ) && !firstMap.Enabled( "Building" ) && firstMap.Enabled( "Economy" ),
	"merge individual switches" );
RejectLayers( operatorJson, """{"MaxProps":5,"Modules":{"Jobs":true,"Unknown":false}}""" );
RejectLayers( """{"MaxProps":-1}""", mapA );
RejectLayers( operatorJson, """{"maxProps":10}""" );
RejectLayers( operatorJson, "" );
var secondMap = RpSettings.ForMap( operatorJson, mapB );
Check( secondMap.MaxProps == 80 && secondMap.DeliveryPay == 75 && secondMap.DisconnectGraceSeconds == 0
	&& !secondMap.Enabled( "Jobs" ) && !secondMap.Enabled( "Economy" ), "map B excludes A" );
var operatorOnly = RpSettings.Parse( operatorJson );
foreach ( string absent in new[] { null, "{}", """{"Modules":{}}""" } )
	Check( operatorOnly.ChangesTo( RpSettings.ForMap( operatorJson, absent ) ).Count == 0, "no map changes" );
var revisit = RpSettings.ForMap( operatorJson, mapA );
Check( revisit != firstMap && revisit.Summary() == firstMap.Summary() && firstMap.Enabled( "Jobs" )
	&& firstMap.DeliveryPay == 120, "independent A to B to A" );
Check( revisit.Summary() == RpSettings.ForMap( operatorJson,
	"""{"MaxProps":0,"DeliveryPay":120,"Modules":{"Jobs":true}}""" ).Summary(), "order independent" );
Check( storageBefore == (data.Reads, data.Writes, data.Probes, data.Content) && RpConfig.Current == active,
	"map resolution has no live effects" );

foreach ( string invalid in new[] { null, "{", "[]", "null", """{"MaxProps":1.5}""",
	"""{"DeliveryPay":10,"MaxProps":-1}""", """{"StartingBalance":2147483648}""",
	"""{"DeliveryPay":"1"}""", """{"Modules":{"Jobs":1}}""", """{"Modules":null}""",
	"""{"Modules":{"Fake":true}}""", """{"Modules":{"jobs":false}}""",
	"""{"Modules":{"Jobs":false,"Jobs":true}}""", """{"MaxProps":1,"MaxProps":2}""", """{"Extra":1}""" } )
{
	if ( invalid is not null ) RejectLayers( operatorJson, invalid );

	Check( Preview( invalid ).StartsWith( "Warning Cannot preview darkrp/settings.json." ), "invalid preview" );

	data.Content = invalid;
	RpConfig.ReloadCommand( host );
	Check( RpConfig.Current == active && data.Content == invalid && RpConfig.EnsureLoaded(), "lost snapshot" );
}
data.Content = "{}";
Check( Preview( "{}" ).Contains( "DeliveryPay 99 -> 75" ), "preview after error" );

data.Fail = true;
Check( Preview( "{}" ).Contains( "Read failed" ), "preview read failure" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current == active, "read error" );
Check( Status() == summary, "retain active status across failed reload" );

data.Fail = false;
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.DeliveryPay == 75 && RpConfig.Current.Enabled( "jobs" ) && active.DeliveryPay == 99, "recovery" );
string Preset( string name ) => File.ReadAllText( Path.Combine( "Docs", "Configuration", "Presets", name + ".json" ) );
var small = Preset( "small-city" );
var courier = Preset( "courier-event" );
Check( Preview( small ).Contains( "MaxProps 50 -> 20" ), "small city preview" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.MaxProps == 20 && RpConfig.Current.DisconnectGraceSeconds == 90
	&& RpConfig.Current.Enabled( "Building" ), "small city reload" );
Check( Preview( courier ).Contains( "MaxProps 20 -> 50" ), "replacement resets omitted fields" );
RpConfig.ReloadCommand( host );
var city = RpConfig.Current;
Check( city.StartingBalance == 250 && city.DeliveryPay == 100 && !city.Enabled( "Building" )
	&& city.MaxProps == 50 && city.DisconnectGraceSeconds == 180
	&& new[] { "Jobs", "Characters", "Economy", "PropProtection" }.All( city.Enabled ), "courier event reload" );

var backup = """{"MaxProps":35,"Modules":{"Jobs":false}}""";
data.Content = backup;
RpConfig.ReloadCommand( host );
var merged = JsonNode.Parse( backup );
merged["Modules"]["Building"] = JsonNode.Parse( courier )["Modules"]["Building"].DeepClone();
Check( Preview( merged.ToJsonString() ).Split( '\n' ).Skip( 1 ).Single() == "Modules.Building True -> False", "selective migration" );
RpConfig.ReloadCommand( host );
Check( !RpConfig.Current.Enabled( "Jobs" ) && !RpConfig.Current.Enabled( "Building" )
	&& RpConfig.Current.MaxProps == 35, "keep local overrides" );
Check( Preview( backup ).Contains( "Modules.Building False -> True" ), "rollback preview" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.ChangesTo( RpSettings.Parse( backup ) ).Count == 0, "restore backup" );

var exampleMaps = new[] {
	( Name: "old-town", Props: 12, Grace: 90, Pay: 75, Building: false ),
	( Name: "harbor", Props: 20, Grace: 150, Pay: 110, Building: true ),
	( Name: (string)null, Props: 20, Grace: 90, Pay: 75, Building: true )
};
var reportIndex = Array.IndexOf( args, "--map-reports" );
var mapReports = reportIndex < 0 ? null : JsonNode.Parse( File.ReadAllText( args[reportIndex + 1] ) ).AsObject();
// The operator report displays the sorted ID list as text. These shipped scenarios have no protected IDs.
JsonNode OperatorValue( string key, JsonNode value )
{
	// StartingLoadout is shown as "[a, b]" in its configured order (Settings 0704a2a); paths never contain ", ".
	if ( key == "StartingLoadout" )
	{
		var text = value.GetValue<string>();
		Check( text.StartsWith( '[' ) && text.EndsWith( ']' ), "operator displays StartingLoadout as a bracketed list" );
		var inner = text[1..^1];
		return new JsonArray( (inner.Length == 0 ? Array.Empty<string>() : inner.Split( ", " )).Select( p => (JsonNode)JsonValue.Create( p ) ).ToArray() );
	}
	if ( key is not ("NonDiscardableProducts" or "DisabledClothingHues") ) return value;
	Check( value.GetValue<string>() == "[]", $"operator displays an empty list for {key}" );
	return new JsonArray();
}
if ( mapReports != null )
{
	CheckBuildingReports();
	foreach ( var name in new[] { "Fresh", "NoJobs" } )
	{
		var preview = mapReports[name].AsArray().ToDictionary( r => (string)r["Key"] );
		Check( preview.Count == RpSettings.Rules.Count + switches.Count + 13
			&& (string)preview["ServerName"]["Effective"] == "" && (string)preview["ServerName"]["Origin"] == "Default"
			&& (string)preview["Atms"]["Effective"] == "map default" && (string)preview["Atms"]["Origin"] == "Default"
			&& (bool)preview["JobSelectionModulesEnabled"]["Effective"] == (name == "Fresh")
			&& (string)preview["drn.citizen"]["Effective"] == "Mandatory"
			&& (string)preview["drn.courier"]["Effective"] == "Enabled"
			&& (int)preview["ApprovedAddonJobs"]["Effective"] == 0 && (int)preview["SalaryAmounts"]["Effective"] == 0,
			"first-install built-in policy independent of Jobs " + name );
		var effectiveSettings = new JsonObject { ["Modules"] = new JsonObject() };
		foreach ( var pair in preview.Where( p => p.Value["Origin"].GetValue<string>() is "Default" or "Map" ) )
		{
			var key = pair.Key;
			// Display fallbacks checked above have no corresponding generated default.
			if ( key is "ServerName" or "Atms" ) continue;
			var module = key.StartsWith( "Modules.", StringComparison.Ordinal );
			(module ? effectiveSettings["Modules"].AsObject() : effectiveSettings).Add(
				module ? key["Modules.".Length..] : key, OperatorValue( key, pair.Value["Effective"] ).DeepClone() );
		}
		var expected = defaults.DeepClone();
		if ( name == "NoJobs" ) expected["Modules"]["Jobs"] = false;
		Check( JsonNode.DeepEquals( expected, effectiveSettings ), "all first-install effective values " + name );
	}
}
void CheckBuildingReports()
{
	var prior = BuildingBurstPolicy.Parse( File.ReadAllText( "Docs/Configuration/building-burst.small.json" ) );
	var defaults = BuildingBurstPolicy.Defaults;
	var bursts = mapReports["Burst"].AsArray();
	Check( bursts.Count == 3, "burst comparison fixtures" );
	foreach ( var sample in bursts )
	{
		var next = BuildingBurstPolicy.Parse( sample["Policy"].GetValue<string>() );
		var rows = sample["Rows"].AsArray();
		void CompareBurst( string key, int standard, int previous, int proposed )
		{
			var row = rows.Single( r => (string)r["Key"] == key );
			Check( (int)row["Default"] == standard && (int)row["Before"] == previous
				&& (int)row["Candidate"] == proposed && (bool)row["Changed"] == (previous != proposed), key + " comparison" );
		}
		CompareBurst( "MaxRoots", defaults.MaxRoots, prior.MaxRoots, next.MaxRoots );
		CompareBurst( "WindowSeconds", defaults.WindowSeconds, prior.WindowSeconds, next.WindowSeconds );
	}
	var models = mapReports["Models"].AsArray();
	string[][] reasons = [["EmptyAllowed","EmptyAllowed"],["Listed","NotListed"],["Blocked","NotListed"]];
	Check( models.Count == reasons.Length, "model comparison fixtures" );
	for ( int i = 0; i < models.Count; i++ )
	{
		var next = BuildingModelPolicy.Parse( (string)models[i]["Policy"] );
		var rows = models[i]["Rows"].AsArray();
		Check( rows.Count == 2, "model row count" );
		for ( int j = 0; j < rows.Count; j++ )
		{
			var row = rows[j];
			var model = j == 0 ? "models/chair.vmdl" : "models/table.vmdl";
			Check( (string)row["ModelPath"] == model && (string)row["Before"] == "Unrestricted"
				&& (string)row["Candidate"] == reasons[i][j] && (bool)row["Changed"]
				&& (bool)row["BeforeAllowed"] == BuildingModelPolicy.Defaults.IsAllowed( model )
				&& (bool)row["CandidateAllowed"] == next.IsAllowed( model ), "building model comparison " + model );
		}
	}
}
foreach ( var example in exampleMaps )
{
	string json = example.Name is null ? null
		: File.ReadAllText( Path.Combine( "Docs", "Configuration", "Maps", example.Name + ".json" ) );
	var result = RpSettings.ForMap( small, json );
	Check( result.MaxProps == example.Props && result.DisconnectGraceSeconds == example.Grace
		&& result.DeliveryPay == example.Pay && result.Enabled( "Building" ) == example.Building
		&& result.StartingBalance == 500, $"documented map example {example.Name}" );
	if ( mapReports == null ) continue;

	var mapName = example.Name ?? "base";
	var reportRows = mapReports[mapName].AsArray();
	var effective = new JsonObject { ["Modules"] = new JsonObject() };
	var baseLayer = JsonNode.Parse( small );
	var mapLayer = JsonNode.Parse( json ?? "{}" );
	foreach ( var row in reportRows )
	{
		var key = row["Key"].GetValue<string>();
		if ( key == "ServerName" )
		{
			Check( (string)row["Default"] == "" && (string)row["Base"] == "" && (string)row["Effective"] == ""
				&& (string)row["Origin"] == "Default" && !(bool)row["Changed"] && result.ServerName == null,
				$"operator report {mapName} shows the unset server name" );
			continue;
		}
		if ( key == "Atms" )
		{
			// Map files only, listed by count (Settings 0704a2a): never part of the operator layer rebuilt below.
			var listed = JsonNode.Parse( json ?? "{}" )["Atms"]?.AsArray().Count;
			Check( (string)row["Default"] == "map default" && (string)row["Base"] == "map default"
				&& (string)row["Effective"] == (listed is { } n ? $"{n} (map file)" : "map default")
				&& (string)row["Origin"] == (listed is null ? "Default" : "Map"),
				$"operator report {mapName} lists Atms by count from the map file only" );
			continue;
		}
		var module = key.StartsWith( "Modules.", StringComparison.Ordinal );
		var field = module ? key["Modules.".Length..] : key;
		JsonNode Value( JsonNode layer ) => module ? layer["Modules"]?[field] : layer[field];
		var origin = Value( mapLayer ) != null ? "Map" : Value( baseLayer ) != null ? "Base" : "Default";
		Check( row["Origin"].GetValue<string>() == origin && JsonNode.DeepEquals( OperatorValue( key, row["Default"] ), Value( defaults ) )
			&& JsonNode.DeepEquals( OperatorValue( key, row["Base"] ), Value( baseLayer ) ?? Value( defaults ) )
			&& row["Changed"].GetValue<bool>() == !JsonNode.DeepEquals( OperatorValue( key, row["Effective"] ), Value( defaults ) ),
			$"operator report {mapName} origin and change for {key}" );
		(module ? effective["Modules"].AsObject() : effective).Add( field, OperatorValue( key, row["Effective"] ).DeepClone() );
	}
	Check( reportRows.Count == RpSettings.Rules.Count + switches.Count + 8
		&& reportRows.Select( row => (string)row["Key"] ).Distinct( StringComparer.Ordinal ).Count() == reportRows.Count
		&& result.ChangesTo( RpSettings.Parse( effective.ToJsonString() ) ).Count == 0,
		$"operator report matches all runtime values for {mapName}" );
}

const string mapPath = "darkrp/maps/drn.old-town.json";
data.Content = operatorJson;
data.Maps[mapPath] = mapA;
Check( RpConfig.SelectMap( "DRN.Old-Town" ) && RpConfig.Current.ChangesTo( firstMap ).Count == 0, "select normalized package" );
Check( Status().Contains( "Map = drn.old-town" ), "selected map status" );
data.Maps[mapPath] = """{"Modules":{"Jobs":true,"JobSpawns":false}}""";
Check( Preview( operatorJson ).Contains( "Modules.JobSpawns True -> False" ) && RpConfig.Current.Enabled( "JobSpawns" ),
	"spawn preview leaves active switch intact" );
RpConfig.ReloadCommand( host );
var pausedSpawns = RpConfig.Current;
Check( !pausedSpawns.Enabled( "JobSpawns" ) && pausedSpawns.Enabled( "Jobs" ) && pausedSpawns.Enabled( "Characters" ),
	"host pauses job spawn points independently" );
data.Maps[mapPath] = """{"Modules":{"JobSpawns":1}}""";
RpConfig.ReloadCommand( host );
Check( RpConfig.Current == pausedSpawns, "invalid job spawn reload retains disabled snapshot" );
data.Maps[mapPath] = mapA;
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.Enabled( "JobSpawns" ) && !pausedSpawns.Enabled( "JobSpawns" ), "legacy map restores job spawn default" );
var firstActive = RpConfig.Current;
var firstModules = InspectSettings( firstActive, "first map" );
data.Maps[mapPath] = mapB;
var pending = Preview( operatorJson );
Check( pending.Contains( "DeliveryPay 120 -> 75" ) && pending.Contains( "Modules.Economy True -> False" ), "preview selected map" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.ChangesTo( secondMap ).Count == 0, "reload selected map" );
var lastGood = RpConfig.Current;
var reloadedModules = InspectSettings( lastGood, "same map reload" );
Check( firstActive.Enabled( "Jobs" ) && firstModules.Single( p => p.Key == "Jobs" ).Value
	&& !reloadedModules.Single( p => p.Key == "Jobs" ).Value && !lastGood.Enabled( "Jobs" ),
	"retained settings and list survive effective job switch change" );
data.Maps[mapPath] = "{";
Check( Preview( operatorJson ).Contains( mapPath ), "map preview identifies invalid source" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current == lastGood && RpConfig.EnsureLoaded(), "map reload keeps good settings" );
Check( !RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current == lastGood, "same canonical map retains snapshot" );

InspectSettings( lastGood, "failed same map reload" );
int mapWrites = data.Writes;
const string workshop = "4100000001";
const string workshopPath = "darkrp/maps/4100000001.json";
data.Maps[workshopPath] = """{"DeliveryPay":0}""";
Check( !RpConfig.SelectMap( workshop ) && RpConfig.Current is null, "transition drops previous snapshot" );
InspectSettings( null, "failed map change" );
Check( !RpConfig.EnsureLoaded() && RpConfig.Current is null && Status().Contains( "No active settings" ), "failed retry stays closed" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current is null, "bad transition reload cannot recover old map" );
data.Maps[workshopPath] = mapA;
Check( Preview( operatorJson ).Contains( "No active snapshot" ) && RpConfig.Current is null, "preview cannot activate corrected map" );
Check( RpConfig.EnsureLoaded() && RpConfig.Current.ChangesTo( firstMap ).Count == 0, "recover selected numeric map" );
data.Maps.Remove( workshopPath );
Check( Preview( operatorJson ).Contains( "MaxProps 0 -> 80" ), "preview removed override" );
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.ChangesTo( operatorOnly ).Count == 0, "removed override restores operator" );

data.Maps[mapPath] = mapB;
data.FailPath = mapPath;
Check( !RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current is null && !RpConfig.EnsureLoaded(), "map read failure" );
data.FailPath = null;
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.ChangesTo( secondMap ).Count == 0, "reload recovers selected map" );
data.Content = null;
Check( !RpConfig.SelectMap( "drn.no_override" ) && RpConfig.Current is null && !RpConfig.EnsureLoaded()
	&& data.Content is null, "missing operator on transition cannot generate new defaults" );
data.Content = operatorJson;
Check( RpConfig.SelectMap( "drn.no_override" ) && RpConfig.Current.ChangesTo( operatorOnly ).Count == 0, "absent map uses operator" );
data.Content = "{";
Check( !RpConfig.SelectMap( workshop ) && RpConfig.Current is null, "invalid operator on transition" );
data.Content = operatorJson;
Check( RpConfig.EnsureLoaded() && RpConfig.Current.ChangesTo( operatorOnly ).Count == 0, "operator recovery" );

var beforeInvalid = (data.Probes, data.Reads, data.Writes);
foreach ( string id in new[] { null, "", " ", "Old Town", "harbor", " drn.map", "drn.map ", "drn.map\n",
	"../map", "drn../xx", "drn.map/xx", @"drn.map\xx", "drn.map:1", "drn.map.json", "drn.%2f",
	"drn..map", ".map", "drn.", "drn.Key", "drn.\0xx", "CON.map", "com1.map", "LPT2.map",
	"workshop://123", "0", "001", "+1", "-1", "１２", "18446744073709551616", "drn." + new string( 'a', 64 ) } )
{
	Check( !RpConfig.SelectMap( id ) && RpConfig.Current is null && !RpConfig.EnsureLoaded(), $"reject map ID {id}" );
}
RpConfig.ReloadCommand( host );
InspectSettings( null, "invalid map" );
Check( Preview( operatorJson ).Contains( "Select a valid map ID" ) && RpConfig.Current is null
	&& beforeInvalid == (data.Probes, data.Reads, data.Writes), "invalid selection blocks all disk access" );
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.ChangesTo( secondMap ).Count == 0, "valid selection unblocks" );
InspectSettings( RpConfig.Current, "valid selection restored" );
Check( data.Writes == mapWrites, "map transitions never create map files" );

var shortShares = Preset( "short-shares" );
var noSharing = File.ReadAllText( Path.Combine( "Docs", "Configuration", "Maps", "no-sharing.json" ) );
data.Content = shortShares;
data.Maps.Remove( workshopPath );
Check( RpConfig.SelectMap( workshop ) && RpConfig.Current.PropShareSeconds == 300
	&& RpConfig.Current.MaxPropRecipients == 4, "operator sharing preset" );
data.Maps[workshopPath] = noSharing;
Check( Preview( shortShares ).Split( '\n' ).Skip( 1 ).Single() == "MaxPropRecipients 4 -> 0", "preview zero recipient map" );
RpConfig.ReloadCommand( host );
var disabled = RpConfig.Current;
Check( disabled.MaxPropRecipients == 0 && disabled.PropShareSeconds == 300
	&& disabled.Enabled( "PropProtection" ) && Status().Contains( "MaxPropRecipients = 0" ), "zero recipient map inherits duration" );
foreach ( string badMap in new[] { """{"PropShareSeconds":0,"MaxPropRecipients":1}""",
	"""{"PropShareSeconds":86401}""", """{"PropShareSeconds":120,"MaxPropRecipients":-1}""", """{"MaxPropRecipients":65}""" } )
{
	data.Maps[workshopPath] = badMap;
	RpConfig.ReloadCommand( host );
	Check( RpConfig.Current == disabled && RpConfig.EnsureLoaded(), "failed map reload preserves zero limit" );
}
data.Maps[workshopPath] = """{"PropShareSeconds":1,"MaxPropRecipients":64}""";
data.Content = """{"PropShareSeconds":0}""";
RpConfig.ReloadCommand( host );
Check( RpConfig.Current == disabled, "valid map cannot mask invalid operator duration" );
data.Content = shortShares;
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.PropShareSeconds == 1 && RpConfig.Current.MaxPropRecipients == 64
	&& disabled.MaxPropRecipients == 0, "corrected map overrides both fields" );
data.Maps[workshopPath] = """{"PropShareSeconds":86400}""";
RpConfig.ReloadCommand( host );
Check( RpConfig.Current.PropShareSeconds == 86400 && RpConfig.Current.MaxPropRecipients == 4, "removed recipient override" );
data.Content = legacy;
data.Maps[mapPath] = noSharing;
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.PropShareSeconds == 600
	&& RpConfig.Current.MaxPropRecipients == 0 && RpConfig.Current.MaxProps == 35, "legacy operator with sharing map" );
Check( RpConfig.SelectMap( "drn.no_override" ) && RpConfig.Current.PropShareSeconds == 600
	&& RpConfig.Current.MaxPropRecipients == 8, "no sharing overrides leak across maps" );

var prices = new ShopPrices();
const string notebook = "papermill.notebook";
const string postcard = "papermill.postcard";
string[] definitions = { notebook, postcard };
Check( !prices.TryGet( notebook, out var absentPrice ) && absentPrice == default, "deny before shop load" );
data.Files[ShopPrices.Path] = """{"papermill.notebook":{"Cost":25,"StockLimit":8}}""";
Check( prices.TryReload( _ => definitions, out var priceError ) && priceError is null, "trusted shop load" );
Check( prices.TryGet( notebook, out var original ) && original == new ShopPrice( 25, 8 ), "listed shop price" );
Check( !prices.TryGet( postcard, out _ ) && !prices.TryGet( null, out _ )
	&& !prices.TryGet( "PaperMill.Notebook", out _ ), "unlisted and noncanonical lookup denied" );
data.Files[ShopPrices.Path] = """{"papermill.notebook":{"Cost":25,"StockLimit":0}}""";
Check( prices.TryReload( _ => definitions, out _ ) && !prices.TryGet( notebook, out var disabledPrice )
	&& disabledPrice == default, "zero stock denies listing" );

var priceFields = ObjectSchema( new JsonObject {
	["Cost"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = int.MaxValue },
	["StockLimit"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = int.MaxValue }
} );
priceFields["required"] = new JsonArray( "Cost", "StockLimit" );
Verify( "shop-prices.schema.json", new JsonObject {
	["$schema"] = "https://json-schema.org/draft/2020-12/schema",
	["type"] = "object",
	["propertyNames"] = new JsonObject { ["pattern"] = @"^[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}(?![\s\S])" },
	["additionalProperties"] = priceFields
} );
Verify( "shop-prices.example.json", JsonNode.Parse( """
	{"papermill.postcard":{"Cost":5,"StockLimit":50},"papermill.notebook":{"Cost":25,"StockLimit":8}}
	""" ) );
var shopExample = File.ReadAllText( Path.Combine( "Docs", "Configuration", "shop-prices.example.json" ) );
var settingsBeforeShop = (RpConfig.Current, data.Content, data.Writes);
data.Files[ShopPrices.Path] = shopExample;
Check( prices.TryReload( ids => ids.SequenceEqual( definitions ) ? definitions : null, out _ ), "sorted approvals" );
bool ExampleRetained() => prices.TryGet( notebook, out var book ) && book == original
	&& prices.TryGet( postcard, out var card ) && card == new ShopPrice( 5, 50 );
Check( ExampleRetained(), "example loaded" );

void RejectPriceFile( string json )
{
	data.Files[ShopPrices.Path] = json;
	bool resolved = false;
	Check( !prices.TryReload( ids => { resolved = true; return ids; }, out var error )
		&& !string.IsNullOrEmpty( error ) && !resolved && ExampleRetained(), $"invalid prices reached discovery or changed state {json}" );
}
foreach ( var json in new[] {
	"", "{", "[]", "null", """{"test.item":null}""", """{"test.item":{}}""",
	"""{"test.item":{"Cost":1,"StockLimit":2},"test.item":{"Cost":2,"StockLimit":3}}""",
	"""{"test.item":{"Cost":1,"Cost":2,"StockLimit":3}}""",
	"""{"test.item":{"Cost":1,"StockLimit":2,"StockLimit":3}}""",
	"""{"test.item":{"Cost":1,"StockLimit":3,"Extra":2}}""",
	"""{"test.item":{"Cost":1}}""", """{"test.item":{"StockLimit":1}}""",
	"""{"test.item":{"Cost":0,"StockLimit":1}}""", """{"test.item":{"Cost":1,"StockLimit":-1}}""",
	"""{"test.item":{"Cost":1.5,"StockLimit":1}}""", """{"test.item":{"Cost":1,"StockLimit":"1"}}""",
	"""{"test.item":{"Cost":2147483648,"StockLimit":1}}""", """{"test.item":{"Cost":1,"StockLimit":2147483648}}"""
} ) RejectPriceFile( json );
string Listing( string id ) => new JsonObject {
	[id] = new JsonObject { ["Cost"] = int.MaxValue, ["StockLimit"] = int.MaxValue }
}.ToJsonString();
foreach ( var id in new[] { "", "item", "a.", ".b", "a.b.c", "Pack.item", "a.2b", "a.b-c", "a.b\n", "a.é",
	"../test", new string( 'a', 33 ) + ".b", "a." + new string( 'b', 33 ) } )
	RejectPriceFile( Listing( id ) );

data.Files[ShopPrices.Path] = shopExample;
Check( !prices.TryReload( _ => new[] { notebook }, out var missing ) && missing.Contains( postcard )
	&& ExampleRetained(), "missing definition rejects entire shop" );
Check( !prices.TryReload( _ => new[] { notebook, postcard, notebook }, out _ ) && ExampleRetained(), "duplicate definition" );
Check( !prices.TryReload( _ => null, out _ ) && ExampleRetained(), "failed discovery" );
Check( !prices.TryReload( _ => throw new InvalidOperationException(), out _ ) && ExampleRetained(), "discovery exception" );
data.FailPath = ShopPrices.Path;
Check( !prices.TryReload( _ => definitions, out _ ) && ExampleRetained(), "shop read error" );
data.FailPath = null;
data.Files.Remove( ShopPrices.Path );
Check( !prices.TryReload( _ => definitions, out _ ) && ExampleRetained(), "missing shop file" );
string longest = new string( 'a', 32 ) + ".b" + new string( '_', 30 ) + "1";
data.Files[ShopPrices.Path] = Listing( longest );
Check( prices.TryReload( _ => new[] { longest }, out _ ) && prices.TryGet( longest, out var maximum )
	&& maximum == new ShopPrice( int.MaxValue, int.MaxValue ) && !prices.TryGet( notebook, out _ ), "replace snapshot at upper bounds" );
data.Files[ShopPrices.Path] = "{}";
Check( prices.TryReload( _ => Array.Empty<string>(), out _ ) && !prices.TryGet( longest, out _ ), "empty file object clears approvals" );
data.Files[ShopPrices.Path] = shopExample;
Check( prices.TryReload( _ => definitions, out _ ) && ExampleRetained(), "restore prior file" );
Check( settingsBeforeShop == (RpConfig.Current, data.Content, data.Writes), "shop leaves game settings and storage untouched" );

{
    const string cartId = "millhaven.market_cart", podId = "millhaven.survey_pod";
    var vehiclePrices = new VehiclePrices();
    data.Files[VehiclePrices.Path] = """{"millhaven.market_cart":{"Price":42}}""";
    Check( vehiclePrices.TryReload( new[] { cartId, podId }, out _ ), "seed independent published vehicle price" );
    data.Files[VehiclePrices.Path] = File.ReadAllText( Path.Combine( "Docs", "Configuration", "vehicle-prices.example.json" ) );
    string VehicleImpact( string selector = null )
    {
        var before = (ResourceLibrary.Discoveries, data.Writes, RpConfig.Current);
        Log.Messages.Clear();
        RpConfig.DoctorCommand( host, "vehicles", selector );
        Check( before == (ResourceLibrary.Discoveries, data.Writes, RpConfig.Current)
            && vehiclePrices.TryGetPrice( cartId, out var livePrice ) && livePrice == 42,
            "vehicle doctor keeps the accepted price without discovery or writes" );
        return Log.Messages.Single().Split( '\n' )[0];
    }
    Check( VehicleImpact().Contains( "1 priced, 1 explicitly blocked." )
        && VehicleImpact( cartId ).Contains( cartId + " (proposed Price = 12500)." )
        && VehicleImpact( podId ).Contains( podId + " (explicitly blocked)." )
        && VehicleImpact( "fleet.absent" ).Contains( "fleet.absent (unlisted)." ),
        "vehicle preview distinguishes the proposed price, block and absence" );
    const string pendingVehicle = "Comparison pending. No accepted vehicle prices for this scene.";
    Check( VehicleImpact().EndsWith( pendingVehicle ) && VehicleImpact( cartId ).EndsWith( pendingVehicle ),
        "independent vehicle prices are never a scene publication" );
    var beforeSelectors = (data.Probes, data.Reads);
    foreach ( var selector in new[] { "", " " + cartId, cartId.ToUpperInvariant() } )
        Check( VehicleImpact( selector ).StartsWith( "Invalid vehicle ID." )
            && beforeSelectors == (data.Probes, data.Reads), "reject malformed selector before either file read" );
    data.Files[VehiclePrices.Path] = """{"millhaven.market_cart":{"Price":12500},"fleet.invalid":{"Price":0}}""";
    Check( VehicleImpact( cartId ).StartsWith( $"Invalid {VehiclePrices.Path}." ),
        "a malformed sibling rejects the entire vehicle preview" );
    data.Files.Remove( VehiclePrices.Path );
}

var moduleSchema = JsonNode.Parse( File.ReadAllText( Path.Combine( "Docs", "Configuration", "settings.schema.json" ) ) )
	["properties"]["Modules"];
foreach ( string key in new[] { "Commerce", "Inventory" } )
{
	var field = moduleSchema["properties"][key];
	Check( field["type"].GetValue<string>() == "boolean" && field["default"].GetValue<bool>()
		&& moduleSchema["required"] is null && defaults["Modules"][key].GetValue<bool>(), $"optional enabled schema for {key}" );
	Check( existing.Enabled( key ) && RpSettings.ForMap( legacy, mapA ).Enabled( key ), $"legacy settings inherit {key}" );
}

var journal = new InventoryJournalDouble();
var profile = new Profile( 1, 42, DarkRPNext.Api.JobId.Citizen, 500 );
journal.Save( profile );
foreach ( var id in new[] { notebook, notebook, "unmounted.keepsake" } )
	profile = journal.TryPurchase( profile, id, 25, 8, Guid.NewGuid() );
var rows = data.Files.Where( pair => pair.Key.StartsWith( "drn_profiles/" ) ).ToArray();
var service = new ShopStartup( Game.ActiveScene );
ResourceLibrary.Mounted = new[] {
	new ProductResource { SchemaVersion = 1, ProductId = notebook, DisplayName = "Notebook", Description = "Paper" },
	new ProductResource { SchemaVersion = 1, ProductId = postcard, DisplayName = "Postcard", Description = "Card" }
};
string PriceImpact( string candidate, string selector = null )
{
    data.Files[ShopPrices.Path] = candidate;
    var before = (ResourceLibrary.Discoveries, data.Writes, RpConfig.Current, service.ApprovalIdentity( notebook ));
    Log.Messages.Clear();
    RpConfig.DoctorCommand( host, "prices", selector );
    Check( before == (ResourceLibrary.Discoveries, data.Writes, RpConfig.Current, service.ApprovalIdentity( notebook ))
        && data.Files[ShopPrices.Path] == candidate, "price doctor neither discovers products nor publishes edits" );
    return Log.Messages.Single();
}
Check( PriceImpact( shopExample ).Contains( "Comparison pending. No prices have loaded." ),
    "cold shop has no baseline for price impact" );
data.Files[ShopPrices.Path] = "{}";
((ISceneStartup)service).OnHostInitialize();
Check( PriceImpact( shopExample ).Contains( "Loaded prices. Override keys added = 2, changed = 0, removed = 0." ),
    "published empty prices form a real baseline" );
ShopStartup.RefreshCommand( host );
const string changedOverrides = """{"papermill.notebook":{"Cost":25,"StockLimit":0},"archive.next":{"Cost":1,"StockLimit":2}}""";
Check( PriceImpact( changedOverrides ).Contains( "Loaded prices. Override keys added = 1, changed = 1, removed = 1." )
    && PriceImpact( changedOverrides, notebook ).Contains( "Current override: Cost = 25, StockLimit = 8. Pending override: blocked, Cost = 25, StockLimit = 0." )
    && PriceImpact( "{}", notebook ).Contains( "Removal pending. Pending override: omitted." ),
    "blocked, added and removed overrides compare against published prices" );
Check( PriceImpact( changedOverrides, notebook ).EndsWith( "Empty inventory illustration only · Blocked by zero stock (0 units)." )
    && PriceImpact( "{}", notebook ).EndsWith( "Empty inventory illustration only · No proposed stock limit." )
    && !PriceImpact( shopExample ).Contains( "Empty inventory illustration only" ),
    "only a selected price receives an illustration and omission differs from blocked stock" );
data.Files[ShopPrices.Path] = "{";
ShopStartup.RefreshCommand( host );
Check( PriceImpact( changedOverrides ).Contains( "Retained prices (refresh rejected or pending). Override keys added = 1, changed = 1, removed = 1." )
    && service.TryGet( notebook, out _, out var retainedNotebook ) && retainedNotebook == original,
    "rejected refresh leaves the original price visible to the doctor and shop" );
data.Files[ShopPrices.Path] = shopExample;
ShopStartup.RefreshCommand( host );
bool ShopOpen() => service.Browse( 1 ).Contains( notebook ) && service.TryGet( notebook, out _, out _ );
bool ShopClosed() => service.Browse( 1 ) == "Shop unavailable." && !service.TryGet( notebook, out _, out _ );
Check( ShopOpen(), "shop initially available" );
data.ProbedPaths.Clear();
int writesBeforeSwitches = data.Writes;
const string commerceOff = """{"Modules":{"Commerce":false}}""";
const string inventoryOff = """{"Modules":{"Inventory":false}}""";
const string bothOff = """{"Modules":{"Commerce":false,"Inventory":false}}""";
bool Switches( bool commerce, bool inventory ) =>
	RpConfig.Current.Enabled( "commerce" ) == commerce && RpConfig.Current.Enabled( "INVENTORY" ) == inventory
	&& RpConfig.Current.Enabled( "Economy" ) && RpConfig.Current.Enabled( "Characters" );
Check( Preview( commerceOff ).Contains( "Modules.Commerce True -> False" ) && Switches( true, true ), "commerce preview only" );
RpConfig.ReloadCommand( host );
Check( Switches( false, true ), "disable commerce independently" );
Check( ShopClosed(), "commerce switch blocks browse and lookup" );

data.Content = inventoryOff;
RpConfig.ReloadCommand( host );
Check( Switches( true, false ), "disable inventory independently" );
Check( ShopClosed(), "inventory switch blocks browse and lookup" );

data.Content = bothOff;
RpConfig.ReloadCommand( host );
Check( data.Writes == writesBeforeSwitches && !data.ProbedPaths.Any( p => p.StartsWith( "drn_profiles/" ) ),
	"disabling services never accesses profiles" );

var recovered = new InventoryJournalDouble().Load( 42 );
Check( recovered.Balance == 425 && recovered.Inventory[notebook] == 2
	&& recovered.Inventory["unmounted.keepsake"] == 1, "disabled inventory survives journal restart" );
data.ProbedPaths.Clear();

var paused = RpConfig.Current;
Check( Switches( false, false ), "disable both services" );
foreach ( string invalid in new[] {
	"""{"Modules":{"Commerce":true,"Inventory":0}}""", """{"Modules":{"Commerce":"false"}}""",
	"""{"Modules":{"Commerce":true,"Commerce":false}}""", """{"Modules":{"inventory":true}}""" } )
{
	data.Content = invalid;
	RpConfig.ReloadCommand( host );
	Check( RpConfig.Current == paused && Switches( false, false ), "invalid reload preserves disabled snapshot" );
}
Check( initial.MaxParkedVehicles == 32 && existing.MaxParkedVehicles == 32
    && RpSettings.Rules["MaxParkedVehicles"] == new RpSettings.Rule( 32, 0, 32 )
    && RpSettings.ForMap( """{"MaxParkedVehicles":0}""", "{}" ).MaxParkedVehicles == 0
    && RpSettings.ForMap( """{"MaxParkedVehicles":0}""", """{"MaxParkedVehicles":32}""" ).MaxParkedVehicles == 32,
    "garage parking cap defaults to 32 and inherits zero unless explicitly overridden" );
Check( initial.MaxGarageGrantsPerAdmission == 1024 && existing.MaxGarageGrantsPerAdmission == 1024
    && RpSettings.Rules["MaxGarageGrantsPerAdmission"] == new RpSettings.Rule( 1024, 1, 1024 ),
    "default and legacy garage grant budget per admission" );
Check( initial.AppearanceCooldownMilliseconds == 500 && existing.AppearanceCooldownMilliseconds == 500
    && RpSettings.Rules["AppearanceCooldownMilliseconds"] == new RpSettings.Rule( 500, 100, 10_000 ),
    "default and legacy appearance cooldown in milliseconds" );
data.Content = """{"AppearanceCooldownMilliseconds":100}""";
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.AppearanceCooldownMilliseconds == 100,
    "map inherits the minimum appearance cooldown" );
var tintBase = data.Content;
string PreviewPalette()
{
    var snapshot = (RpConfig.Current,data.Writes,AppearanceDoctor(host),AppearanceDoctor(host,"6"));
    var start = Log.Messages.Count;
    RpConfig.DoctorCommand(new Connection(false),"appearance","preview");
    RpConfig.DoctorCommand(host,"appearance","preview");
    var message = Log.Messages.Skip(start).Single();
    Check(snapshot == (RpConfig.Current,data.Writes,AppearanceDoctor(host),AppearanceDoctor(host,"6")),
        "appearance preview leaves the selected policy and exact preset unchanged");
    return message;
}
data.Maps[mapPath] = """{"AppearanceCooldownMilliseconds":500}""";
Check(!PreviewPalette().Contains("Newly unavailable"),"cooldown alone removes no presets");
data.Maps[mapPath] = "{";
Check(PreviewPalette().StartsWith($"Warning Cannot preview darkrp/settings.json and {mapPath}."),
    "malformed map yields only a controlled preview warning");
data.Maps[mapPath] = """{"Modules":{"FullStrengthTints":false},"DisabledClothingHues":["sage"]}""";
Check( Preview( tintBase ).Contains( $"{tintLoss} · Light [sage] · Full [{allHues}] · Disabled switches [Modules.FullStrengthTints] · DisabledClothingHues [sage]. Original restore remains available." ),
    "combined map restrictions list each lost hue once per strength" );
Check(PreviewPalette() == "Appearance policy dry run valid, not applied"
    + $"\nActive · Light [{allHues}] · Full [{allHues}] · AppearanceCooldownMilliseconds = 100 ms"
    + "\nProposed · Light [sky_blue, terracotta, plum, amber, rose] · Full [none] · AppearanceCooldownMilliseconds = 100 ms"
    + "\nNewly unavailable preset IDs for saved looks = 1, 2, 3, 6, 8, 9, 10."
    + "\nOriginal (0) remains available during cooldown and when customization is disabled.",
    "operator sees sorted newly unavailable IDs at both strengths and keeps original restore");
data.Maps[mapPath] = """{"Modules":{"ExtendedTints":false,"FullStrengthTints":false},"DisabledClothingHues":["sage"]}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && AppearanceDoctor( host ) ==
    "Active clothing policy · Original restore always allowed\nPermitted light hues = sky_blue, terracotta\nPermitted full hues = none"
    + "\nDisabled switches = Modules.ExtendedTints, Modules.FullStrengthTints\nDisabledClothingHues = [sage]"
    + "\nAppearanceCooldownMilliseconds = 100 ms (configured interval for new changes)", "operator sees map palette and inherited cooldown" );
Check( !Preview( tintBase ).Contains( tintLoss ), "unchanged map restrictions are not new losses" );
Check( AppearanceDoctor( host, "0" ) == "Personal preset 0 · Original restore always allowed, including during cooldown."
    && AppearanceDoctor( host, "4" ) == "Unsupported clothing preset 4."
    && AppearanceDoctor( host, "5" ) == "Personal preset 5 · sky_blue · light · Approved by active settings."
    && AppearanceDoctor( host, "6" ) == "Personal preset 6 · sage · light · Restricted by DisabledClothingHues (sage)."
    && AppearanceDoctor( host, "8" ) == "Personal preset 8 · plum · full · Restricted by Modules.FullStrengthTints, Modules.ExtendedTints."
    && AppearanceDoctor( host, "12" ) == "Personal preset 12 · plum · light · Restricted by Modules.ExtendedTints."
    && AppearanceDoctor( new Connection( false ), "5" ) == null, "operator checks personal preset against the exact active palette" );
foreach ( var malformedPreset in new[] { "", "08", "+8", " 8", "8 ", "-1", "2147483648" } )
    Check( AppearanceDoctor( host, malformedPreset ) == "Usage: rp_settings_doctor appearance [preset]. Use an unsigned decimal ID without leading zeros.",
        "personal tint doctor rejects noncanonical and overflowing IDs" );
data.Maps[mapPath] = """{"Modules":{"Characters":false}}""";
Check( Preview( tintBase ).Contains( $"{tintLoss} · Light [sky_blue, terracotta] · Disabled switches [Modules.Characters]. Original restore remains available." ),
    "disabling characters reports only the remaining permitted light hues" );
data.Maps[mapPath] = """{"AppearanceCooldownMilliseconds":10000}""";
Check( !Preview( tintBase ).Contains( tintLoss ) && !PreviewPalette().Contains("Newly unavailable"),
    "expanding palette and changing cooldown do not block hues" );
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.AppearanceCooldownMilliseconds == 10_000
    && Status().Contains( "AppearanceCooldownMilliseconds = 10000\n" ), "map accepts maximum appearance cooldown" );
var cooldownSnapshot = RpConfig.Current;
foreach ( var invalidCooldown in new[] { """{"AppearanceCooldownMilliseconds":99}""", """{"AppearanceCooldownMilliseconds":10001}""" } )
{
    data.Maps[mapPath] = invalidCooldown;
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( cooldownSnapshot, RpConfig.Current ), "out-of-range cooldown retains the effective map settings" );
}
data.Content = """{"MaxInventoryUnits":3,"MaxUnitsPerStack":5}""";
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && PriceImpact( shopExample, notebook ).EndsWith(
    "Empty inventory illustration only · Unit ceiling = 3 · Active MaxUnitsPerStack = 5 · MaxInventoryUnits = 3." ),
    "active total cap wins over stack cap and proposed stock" );
data.Maps[mapPath] = """{"MaxInventoryUnits":0,"MaxUnitsPerStack":0}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && PriceImpact( shopExample, notebook ).EndsWith(
    "Empty inventory illustration only · Unit ceiling = 8 · Active MaxUnitsPerStack = 0 (unlimited) · MaxInventoryUnits = 0 (unlimited)." ),
    "unlimited map caps leave proposed stock as the ceiling" );
var liveInventory = RpConfig.Current;
var activeInventoryText = ActiveDoctor(host,"inventory");
string InventoryDryRun()
{
    var start = Log.Messages.Count;
    var writes = data.Writes;
    RpConfig.DoctorCommand(new Connection(false),"inventory","preview");
    RpConfig.DoctorCommand(host,"inventory","preview");
    var result = Log.Messages.Skip(start).Single();
    Check(ReferenceEquals(liveInventory,RpConfig.Current) && writes == data.Writes
        && ActiveDoctor(host,"inventory") == activeInventoryText,"inventory preview cannot apply the proposal");
    return result;
}
data.Content = """{"MaxInventoryUnits":12,"MaxInventoryStacks":4,"MaxUnitsPerStack":7,"MaxGarageGrantsPerAdmission":5}""";
data.Maps[mapPath] = """{"MaxInventoryStacks":0,"MaxPersonalInventoryLocks":2,"NonDiscardableProducts":["archive.retired"],"MaxParkedVehicles":0,"Modules":{"GarageSessionPasses":false,"InventoryDiscard":false}}""";
var inventoryProposal = data.Maps[mapPath];
var inventoryRows = InventoryDryRun();
Check(inventoryRows.StartsWith("Inventory policy dry run valid, not applied\nActive · MaxInventoryUnits = 0 (unlimited) · MaxInventoryStacks = 0 (unlimited) · MaxUnitsPerStack = 0 (unlimited)")
    && inventoryRows.Contains("\nProposed · MaxInventoryUnits = 12 · MaxInventoryStacks = 0 (unlimited) · MaxUnitsPerStack = 7"
        + "\nPersonal lock slots (MaxPersonalInventoryLocks) = 2 · NonDiscardableProducts = 1 · MaxDiscardUnitsPerAction = 8"
        + "\nDeliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available.")
    && ActiveDoctor(host,"inventory","preview.item").Contains("Active discard policy · preview.item"),
    "exact inventory preview shows effective map limits while product lookup stays separate");
data.Maps[mapPath] = """{"Modules":{"Inventory":false}}""";
Check(InventoryDryRun().Contains("Enable Modules.Inventory for inventory access."),"inventory off disables protections too");
data.Maps[mapPath] = "{";
Check(InventoryDryRun().StartsWith("Warning Cannot preview "),"malformed proposal only reports rejection");
data.Maps[mapPath] = inventoryProposal;
Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "inventory" ) ==
    "Active inventory policy\nDeliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available."
    + "\nTotal units (MaxInventoryUnits) = 12\nStacks (MaxInventoryStacks) = 0 (unlimited) · one per distinct product held"
    + "\nUnits per stack (MaxUnitsPerStack) = 7\nPersonal locks (MaxPersonalInventoryLocks) = 2 · NonDiscardableProducts = 1"
    + "\nCapacity limits apply to new shop additions. Lower limits retain excess items and existing locks."
    + "\nManual discard (MaxDiscardUnitsPerAction) = 8 units per action · disabled", "mixed inventory limits and retained excess" );
Check( ActiveDoctor( host, "garage" ) ==
    "Active garage policy · Ownership comes from scene assignments. This policy does not enable purchases."
    + "\nNew guest driver grants limited to timed passes (2 or 10 minutes). Modules.GarageSessionPasses is disabled. Existing passes keep their original duration. Guests can still return passes and owners can revoke them while their sessions remain current."
    + "\nGarageIncomingOptIn = false. New passes default to allowed unless the recipient sets a preference."
    + "\nMaxGarageGrantsPerAdmission = 5 successful grants per owner admission across all durations. Returns and revocations do not refund grants."
    + "\nMaxParkedVehicles = 0 per owner. New parking disabled. Retrieval checks still apply. Lowering the cap retains parked vehicles.", "garage timed-only and zero parking retain retrieval" );
const string discardOff = "\nDeliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available.";
Check( ActiveDoctor( host, "inventory", "archive.retired" ) ==
    "Active discard policy · archive.retired\nServer protection blocks discard (NonDiscardableProducts)." + discardOff + inventoryScope
    && ActiveDoctor( host, "inventory", "archive.retired2" ) ==
    "Active discard policy · archive.retired2\nNo server product restriction." + discardOff + inventoryScope,
    "exact server restriction and disabled module remain independent for neighboring IDs" );
var inventoryBase = data.Content;
Check( !Preview( inventoryBase ).Contains( tighterHeader ), "unchanged effective map limits" );
data.Maps[mapPath] = """{"MaxInventoryStacks":3,"MaxPersonalInventoryLocks":1}""";
var inventoryDiff = Preview( """{"MaxInventoryUnits":10,"MaxUnitsPerStack":5}""" ).Split( '\n' );
Check( inventoryDiff[0].Contains( tighterHeader + "MaxInventoryStacks (previously unlimited), MaxInventoryUnits, MaxUnitsPerStack. Existing items are retained, including excess stock." )
    && inventoryDiff[0].Contains( "Lower personal inventory lock limit applies to additions only." )
    && inventoryDiff[0].Split( tighterHeader ).Length == 2
    && inventoryDiff.Skip( 1 ).Where( row => row.StartsWith( "MaxInventory" ) || row.StartsWith( "MaxUnitsPerStack " ) )
        .SequenceEqual( new[] { "MaxInventoryUnits 12 -> 10", "MaxInventoryStacks 0 -> 3", "MaxUnitsPerStack 7 -> 5" } ),
    "one combined tightening warning alongside lock guidance with ordered capacity rows" );
data.Maps[mapPath] = "{}";
Check( !Preview( """{"MaxInventoryUnits":13,"MaxUnitsPerStack":0}""" ).Contains( tighterHeader )
    && !Preview( "{}" ).Contains( tighterHeader ), "looser finite and restored unlimited limits need no warning" );
data.Content = inventoryBase;
data.Maps[mapPath] = optInGarage;
const string incomingScope = " only for players following the server default this session.";
const string retainedIncoming = " Personal preferences, active breaks and existing passes stay unchanged.";
var optInRows = Preview( inventoryBase ).Split( '\n' );
Check( optInRows[0].Contains( incomingNotice + "allow -> decline" + incomingScope + retainedIncoming )
    && optInRows.Skip( 1 ).Count( line => line == "Modules.GarageIncomingOptIn False -> True" ) == 1,
    "new opt-in default gets one effective diff row and scoped header" );
data.Maps[mapPath] = """{"MaxGarageGrantsPerAdmission":2,"Modules":{"GarageIncomingOptIn":true}}""";
var combinedIncoming = Preview( inventoryBase ).Split( '\n' )[0];
Check( combinedIncoming.Contains( grantNotice ) && combinedIncoming.Contains( incomingNotice + "allow -> decline" + incomingScope
    + " Personal preferences and active breaks stay unchanged." ) && !combinedIncoming.Contains( retainedIncoming ),
    "lower grant cap supplies the only existing-pass advisory" );
data.Maps[mapPath] = optInGarage;
Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "garage" ).Contains(
    "GarageIncomingOptIn = true. New passes default to declined until the recipient opts in this session." ), "opt-in policy diagnosis" );
var maskedIncoming = Preview( """{"Modules":{"GarageIncomingOptIn":false}}""" );
Check( !maskedIncoming.Contains( incomingNotice ) && !maskedIncoming.Contains( "Modules.GarageIncomingOptIn " ),
    "map masks an opposing base preference without an effective transition" );
data.Maps[mapPath] = """{"Modules":{"GarageSessionPasses":false}}""";
var optOutRows = Preview( inventoryBase ).Split( '\n' );
Check( optOutRows[0].Contains( incomingNotice + "decline -> allow" + incomingScope + " Personal preferences and active breaks stay unchanged." )
    && optOutRows[0].Split( "Existing passes keep their original duration." ).Length == 2
    && !optOutRows[0].Contains( retainedIncoming ) && optOutRows.Contains( "Modules.GarageIncomingOptIn True -> False" ),
    "duration restriction supplies retention once when reverting to default allow" );
data.Maps[mapPath] = """{"Modules":{"GarageTenMinutePasses":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "garage" ).Contains(
        "New guest driver grants limited to session or 2-minute passes. Modules.GarageTenMinutePasses is disabled." ),
    "ten-minute opt-out leaves session and short passes available" );
data.Maps[mapPath] = """{"Modules":{"GarageTenMinutePasses":false,"GarageSessionPasses":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "garage" ).Contains(
        "New guest driver grants limited to 2-minute passes. Modules.GarageSessionPasses and Modules.GarageTenMinutePasses are disabled." ),
    "both duration restrictions leave the short pass available" );
data.Maps[mapPath] = """{"Modules":{"GarageGuestGrants":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "garage" ).Contains(
        "New guest driver grants unavailable. Enable Modules.GarageGuestGrants to use this feature." )
    && ActiveDoctor( host, "garage" ).Contains( "MaxParkedVehicles = 32 per owner. A lower active vehicle limit also caps parking." ),
    "guest grant opt-out leaves parking available" );
data.Maps[mapPath] = """{"MaxParkedVehicles":4,"MaxGarageGrantsPerAdmission":2}""";
var reducedGarage = Preview( inventoryBase ).Split( '\n' );
Check( reducedGarage[0].Contains( "The lower MaxParkedVehicles limit applies only to new parking. " + parkingNotice )
    && reducedGarage[0].Contains( grantNotice ) && reducedGarage.Contains( "MaxGarageGrantsPerAdmission 5 -> 2" )
    && reducedGarage.Contains( "MaxParkedVehicles 32 -> 4" ) && RpConfig.SelectMap( "drn.old-town" ),
    "map parking and grant reductions compare against applied limits" );
var sameGarage = Preview( inventoryBase );
data.Maps[mapPath] = "{}";
var expandedGarage = Preview( inventoryBase );
Check( !sameGarage.Contains( parkingNotice ) && !sameGarage.Contains( grantNotice )
    && !expandedGarage.Contains( parkingNotice ) && !expandedGarage.Contains( grantNotice ), "no warning on same or increased garage caps" );
data.Maps[mapPath] = """{"MaxParkedVehicles":0,"MaxPersonalInventoryLocks":1}""";
var zeroParking = Preview( inventoryBase );
Check( zeroParking.Contains( "MaxParkedVehicles = 0 blocks new parking. " + parkingNotice )
    && zeroParking.Contains( "MaxParkedVehicles 4 -> 0" ) && !zeroParking.Contains( grantNotice )
    && zeroParking.Contains( "Lower personal inventory lock limit applies to additions only." ),
    "zero parking and reduced locks warn independently of expanded grant cap" );
foreach ( var gate in new[] { "Characters", "Inventory" } )
{
    data.Maps[mapPath] = JsonSerializer.Serialize( new { Modules = new Dictionary<string,bool> { [gate] = false } } );
    Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "inventory" ).Contains(
        $"Deliberate discard, inventory reads and protection controls unavailable. Enable Modules.{gate} for inventory access." ),
        "whole inventory restriction " + gate );
}
data.Content = """{"MaxPersonalInventoryLocks":8}""";
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.MaxPersonalInventoryLocks == 8,
    "empty map inherits the server's eight personal locks" );
data.Maps[mapPath] = """{"MaxPersonalInventoryLocks":1}""";
Check( Preview( data.Content ).Contains( "Lower personal inventory lock limit applies to additions only. Existing locks and removals are preserved." )
    && RpConfig.SelectMap( "drn.old-town" ) && Status().Contains( "MaxPersonalInventoryLocks = 1\n" ),
    "preview explains preserved locks before applying the map minimum" );
var lockSnapshot = RpConfig.Current;
foreach ( var invalidLocks in new[] { """{"MaxPersonalInventoryLocks":0}""", """{"MaxPersonalInventoryLocks":65}""",
    """{"MaxPersonalInventoryLocks":1.5}""", """{"MaxPersonalInventoryLocks":1,"MaxPersonalInventoryLocks":2}""" } )
{
    data.Maps[mapPath] = invalidLocks;
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( lockSnapshot, RpConfig.Current ), "invalid map replacement retains the personal lock policy" );
}
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && RpConfig.Current.MaxPersonalInventoryLocks == 8,
    "removing the map limit restores the base policy" );
data.Content = perStackCap;
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && Status().Contains( "MaxUnitsPerStack = 1000000\n" ),
    "effective per-stack maximum is numeric" );
var perStackSnapshot = RpConfig.Current;
foreach ( var badPerStack in new[] { """{"maxUnitsPerStack":1}""", """{"MaxUnitsPerStack":1,"MaxUnitsPerStack":2}""",
    """{"MaxUnitsPerStack":1.0}""", """{"MaxUnitsPerStack":1e3}""", """{"MaxUnitsPerStack":-1}""",
    """{"MaxUnitsPerStack":1000001}""", """{"MaxUnitsPerStack":"1"}""" } )
{
    data.Maps[mapPath] = badPerStack;
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( perStackSnapshot, RpConfig.Current ), "invalid stack size retains all three effective caps" );
}
data.Content = stackCap;
data.Maps[mapPath] = """{"MaxInventoryStacks":1}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && Status().Contains( "MaxInventoryStacks = 1\n" ),
    "finite stack limit is shown separately from units" );
var stackSnapshot = RpConfig.Current;
foreach ( var invalidStacks in new[] { """{"maxInventoryStacks":0}""", """{"MaxInventoryStacks":1,"MaxInventoryStacks":0}""",
    """{"MaxInventoryStacks":1.5}""", """{"MaxInventoryStacks":1025}""" } )
{
    data.Maps[mapPath] = invalidStacks;
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( stackSnapshot, RpConfig.Current ), "invalid stack edit retains effective settings" );
}
data.Content = """{"MaxInventoryUnits":10}""";
data.Maps[mapPath] = "{}";
Check( RpConfig.SelectMap( "drn.old-town" ) && Status().Contains( "MaxInventoryUnits = 10\n" ),
    "finite inventory limit stays numeric in active status" );
data.Maps[mapPath] = """{"MaxInventoryUnits":0}""";
RpConfig.ReloadCommand( host );
var unlimitedStatus = Status();
Check( unlimitedStatus.Contains( "MaxInventoryUnits = 0 (unlimited)\n" ), "explicit map zero lifts the base limit" );
data.Maps[mapPath] = """{"MaxInventoryUnits":-1}""";
RpConfig.ReloadCommand( host );
Check( Status() == unlimitedStatus, "failed reload preserves the unlimited active status" );
data.Content = "{}";
const string assistanceWarning = " This also blocks staff assistance requests.";
const string bothReportsOff = """{"Modules":{"Characters":false,"Moderation":false}}""";
data.Maps[mapPath] = """{"Modules":{"Characters":true,"Moderation":true}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !Preview( bothReportsOff ).Contains( assistanceWarning ),
    "map restores both report prerequisites before evaluating a disabled base" );
data.Content = "{}";
foreach ( var missingModule in new[] { "Characters", "Moderation", "Custody" } )
{
    data.Maps[mapPath] = JsonSerializer.Serialize( new { Modules = new Dictionary<string,bool> { [missingModule] = false } } );
    var reportLine = missingModule == "Custody" ? moderationReady
        : $"Reports and staff messages unavailable. Enable Modules.{missingModule} to use this feature.";
    var singleLoss = Preview( "{}" ).Split( '\n' )[0];
    Check( missingModule == "Custody" ? !singleLoss.Contains( assistanceWarning )
        : singleLoss.Contains( reportLine + assistanceWarning ) && singleLoss.Split( assistanceWarning ).Length == 2,
        "only a newly lost report prerequisite warns about staff assistance " + missingModule );
    var expectedModeration = ModerationSummary( reportLine,
        $"Manual custody actions unavailable. Enable Modules.{missingModule} to use this feature." );
    Check( RpConfig.SelectMap( "drn.old-town" ) && ActiveDoctor( host, "moderation" ) == expectedModeration,
        $"active moderation dependencies when {missingModule} is off" );
    var appliedModeration = RpConfig.Current;
    data.Maps[mapPath] = bothReportsOff;
    var combinedLoss = Preview( "{}" ).Split( '\n' )[0];
    Check( missingModule == "Custody"
        ? combinedLoss.Contains( "Reports and staff messages unavailable. Enable Modules.Characters and Modules.Moderation to use this feature." + assistanceWarning )
            && combinedLoss.Split( assistanceWarning ).Length == 2
        : !combinedLoss.Contains( assistanceWarning ), "both missing warn once only from an enabled state" );
    data.Maps[mapPath] = """{"Modules":{"Moderation":"true"}}""";
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( appliedModeration, RpConfig.Current ) && ActiveDoctor( host, "moderation" ) == expectedModeration,
        "a rejected edit cannot change the active moderation diagnosis" );
    data.Maps[mapPath] = "{}";
    Check( RpConfig.SelectMap( "drn.old-town" ), "restore active report prerequisites before the next independent preview" );
}
data.Content = commerceOff;
data.Maps[mapPath] = """{"Modules":{"GarageSessionPasses":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !RpConfig.Current.Enabled( "GarageSessionPasses" ),
    "map restricts new grants to timed passes" );
Check( ActiveDoctor( host, "garage" ).Contains( "New guest driver grants unavailable. Enable Modules.Commerce to use this feature." )
    && ActiveDoctor( host, "garage" ).Contains( "Parking and retrieval unavailable. Enable Modules.Commerce to use this feature." ),
    "missing prerequisites take precedence over timed-only guidance" );
var timedPassSettings = RpConfig.Current;
data.Maps[mapPath] = """{"Modules":{"GarageSessionPasses":"true"}}""";
RpConfig.ReloadCommand( host );
Check( ReferenceEquals( timedPassSettings, RpConfig.Current ), "invalid map flag retains timed-only policy" );
data.Maps[mapPath] = """{"Modules":{"InventoryDiscard":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !RpConfig.Current.Enabled( "InventoryDiscard" )
    && RpConfig.Current.Enabled( "Inventory" ), "map can disable discard independently of inventory reads" );
var noDiscardSettings = RpConfig.Current;
const string discardOffNote = "Deliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available.";
var discardStatus = Status();
Check( discardStatus.Contains( discardOffNote ), "active settings explain the independent discard switch" );
data.Maps[mapPath] = """{"Modules":{"InventoryDiscard":"false"}}""";
RpConfig.ReloadCommand( host );
Check( ReferenceEquals( noDiscardSettings, RpConfig.Current ) && Status().Contains( discardOffNote ),
    "invalid discard flag retains the disabled policy and guidance" );
data.Maps[mapPath] = "{}";
const string discardBase = """{"Modules":{"Commerce":false,"InventoryDiscard":false}}""";
Check( Preview( discardBase ).StartsWith( "Valid settings. No effective changes. | Candidate — " + discardOffNote ),
    "equivalent base restriction explains the action without a diff" );
data.Maps[mapPath] = """{"Modules":{"InventoryDiscard":true}}""";
var restoreDiscard = Preview( discardBase ).Split( '\n' );
Check( restoreDiscard[0].Contains( "Candidate — Deliberate discard, inventory reads and protection controls enabled by settings." )
    && restoreDiscard.Skip( 1 ).Single() == "Modules.InventoryDiscard False -> True"
    && Status().Contains( discardOffNote ), "map restoration is pending and leaves the single ordered diff intact" );
foreach ( var (flags, missingDiscardParents) in new[] {
    ( "\"Inventory\":false", "Modules.Inventory" ),
    ( "\"Characters\":false", "Modules.Characters" ),
    ( "\"Characters\":false,\"Inventory\":false", "Modules.Characters and Modules.Inventory" )
} )
{
    data.Maps[mapPath] = "{\"Modules\":{" + flags + "}}";
    var warning = Preview( discardBase ).Split( '\n' )[0];
    Check( warning.Contains( $"Candidate — Deliberate discard, inventory reads and protection controls unavailable. Enable {missingDiscardParents} for inventory access." )
        && !warning.Contains( discardOffNote ), "parent restrictions override discard-only advice " + missingDiscardParents );
}
data.Content = commerceOff;
data.Maps[mapPath] = """{"Modules":{"ExtendedTints":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !RpConfig.Current.Enabled( "ExtendedTints" )
    && RpConfig.Current.Enabled( "FullStrengthTints" ) && RpConfig.Current.Enabled( "Appearance" )
    && RpConfig.Current.Enabled( "InventoryDiscard" ),
    "map restricts palette independently of strength" );
var basePaletteSettings = RpConfig.Current;
foreach ( var invalidPalette in new[] { "1", "null", "\"true\"" } )
{
    data.Maps[mapPath] = "{\"Modules\":{\"ExtendedTints\":" + invalidPalette + "}}";
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( basePaletteSettings, RpConfig.Current ), "invalid palette retains map settings" );
}
data.Maps[mapPath] = """{"Modules":{"FullStrengthTints":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !RpConfig.Current.Enabled( "FullStrengthTints" )
    && RpConfig.Current.Enabled( "ExtendedTints" )
    && RpConfig.Current.Enabled( "Appearance" ) && RpConfig.Current.Enabled( "Characters" ),
    "map limits tint strength independently of appearance and character access" );
var lightOnlySettings = RpConfig.Current;
foreach ( var invalidTint in new[] { "0", "null", "\"false\"" } )
{
    data.Maps[mapPath] = "{\"Modules\":{\"FullStrengthTints\":" + invalidTint + "}}";
    RpConfig.ReloadCommand( host );
    Check( ReferenceEquals( lightOnlySettings, RpConfig.Current ), "nonboolean strength retains light-only snapshot" );
}
data.Maps[mapPath] = """{"Modules":{"Appearance":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && !RpConfig.Current.Enabled( "Appearance" )
    && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "FullStrengthTints" ),
    "omitting strength inherits full strength even when appearance itself is disabled" );
var tintOff = RpConfig.Current;
data.Maps[mapPath] = """{"Modules":{"Appearance":"true"}}""";
RpConfig.ReloadCommand( host );
Check( ReferenceEquals( RpConfig.Current, tintOff ), "invalid appearance override retains the disabled map snapshot" );
data.Maps[mapPath] = """{"Modules":{"Commerce":true,"Inventory":false}}""";
Check( RpConfig.SelectMap( "drn.old-town" ) && Switches( true, false ), "map replaces commerce and disables inventory" );
Check( RpConfig.Current.Enabled( "Appearance" ), "removing the map override inherits the enabled appearance default" );
Check( ShopClosed(), "map inventory gate blocks shop" );

data.Maps[mapPath] = """{"Modules":{"Inventory":null}}""";
RpConfig.ReloadCommand( host );
Check( Switches( true, false ), "invalid map reload retains both switches" );
data.Maps[mapPath] = inventoryOff;
Check( Preview( commerceOff ).Contains( "Modules.Commerce True -> False" ), "removed map key inherits operator" );
RpConfig.ReloadCommand( host );
Check( Switches( false, false ), "map and operator disables combine" );
Check( RpConfig.SelectMap( "drn.no_override" ) && Switches( false, true ), "map disable cannot leak" );
data.Content = legacy;
RpConfig.ReloadCommand( host );
Check( Switches( true, true ), "legacy reload restores both" );
Check( data.Writes == writesBeforeSwitches && rows.All( pair => data.Files[pair.Key] == pair.Value )
	&& !data.ProbedPaths.Any( p => p.StartsWith( "drn_profiles/" ) ), "settings preserve inventory journal" );
Check( ShopOpen() && new InventoryJournalDouble().Load( 42 ).Inventory[notebook] == 2,
	"restoring modules recovers browsing without altering holdings" );
foreach ( var dependency in new[] { "Characters", "Economy" } )
{
	data.Content = new JsonObject { ["Modules"] = new JsonObject { [dependency] = false } }.ToJsonString();
	RpConfig.ReloadCommand( host );
	Check( ShopClosed(), $"shop depends on {dependency}" );
}
data.Content = legacy;
RpConfig.ReloadCommand( host );
Check( ShopOpen(), "restore shop dependencies" );

Check(existing.Enabled("Property") && existing.MaxProperties == 3, "legacy property defaults");
var propertyMap = RpSettings.ForMap("""{"MaxProperties":100}""", """{"MaxProperties":0,"Modules":{"Property":false}}""");
Check(propertyMap.MaxProperties == 0 && !propertyMap.Enabled("Property"), "zero property cap and map switch");
ShopIntegration.Run( Check );

// CFG-24/25. A failed transition must not carry a price into another map.
{
    var priceBook = new PropertyPrices();
    const string aMap = "drn.old-town", bMap = "4100000001", groupId = "clocklane.loft";
    const string pathA = "darkrp/property-prices/drn.old-town.json";
    const string pathB = "darkrp/property-prices/4100000001.json";
    var trusted = new[] { (aMap, groupId), (aMap, "clocklane.studio"), (bMap, "port.office") };
    var priorWrites = data.Writes;
    data.Files[pathA] = File.ReadAllText(Path.Combine("Docs", "Configuration", "property-prices.example.json"));
    Check(priceBook.TryReload(aMap, trusted, out _) && priceBook.TryGetPrice(aMap, groupId, out var examplePrice)
        && examplePrice == 12500 && !priceBook.TryGetPrice(aMap, "clocklane.studio", out _), "Clock Lane example");
    data.FailPath = pathA;
    Check(!priceBook.TryReload(aMap, trusted, out _) && priceBook.TryGetPrice(aMap, groupId, out var retained)
        && retained == 12500, "property read failure retains approved price");
    data.FailPath = null;
    Check(!priceBook.TryReload(aMap, trusted.Take(1), out _), "blocked group still requires trusted binding");
    data.Files[pathA] = "{}";
    Check(priceBook.TryReload(aMap, trusted, out _) && !priceBook.TryGetPrice(aMap, groupId, out _), "clear offers");
    data.Files[pathA] = """{"clocklane.loft":{"Price":2147483647},"clocklane.studio":{"Purchasable":false}}""";
    bool PriceA() => priceBook.TryGetPrice(aMap, groupId, out var found) && found == int.MaxValue;
    Check(priceBook.TryReload("Drn.Old-Town", trusted, out _) && PriceA(), "normalized property map and maximum price");
    Check(!priceBook.TryGetPrice(aMap, "clocklane.studio", out var blocked) && blocked == 0
        && !priceBook.TryGetPrice(bMap, groupId, out _), "blocked and wrong-map prices denied");
    foreach (var invalidRule in new[] {
        """{"Price":0}""", """{"Price":-1}""", """{"Price":2147483648}""", """{"Price":1.5}""",
        """{"Price":"1"}""", """{"Purchasable":true}""", """{"Price":1,"Purchasable":false}""",
        """{"Price":1,"Price":2}""", """{"Price":1},"clocklane.loft":{"Price":2}""" })
    {
        data.Files[pathA] = "{\"clocklane.loft\":" + invalidRule + "}";
        Check(!priceBook.TryReload(aMap, trusted, out var why) && !string.IsNullOrWhiteSpace(why)
            && PriceA(), "reject property rule without losing prior price " + invalidRule);
    }
    data.Files[pathA] = """{"clocklane.loft":{"Price":1}}""";
    Check(!priceBook.TryReload(aMap, trusted.Concat(trusted), out _) && PriceA(), "duplicate property catalog rejected");
    data.Files[pathB] = """{"clocklane.loft":{"Purchasable":false}}""";
    Check(!priceBook.TryReload(bMap, trusted, out _) && !PriceA()
        && !priceBook.TryGetPrice(bMap, groupId, out _), "wrong-map block invalidates transition");
    data.Files[pathB] = """{"port.office":{"Price":1}}""";
    Check(priceBook.TryReload(bMap, trusted, out _) && priceBook.TryGetPrice(bMap, "port.office", out var minimum)
        && minimum == 1 && !PriceA(), "numeric property map recovered");
    Check(!priceBook.TryReload("../wrong", trusted, out _) && !priceBook.TryGetPrice(bMap, "port.office", out _)
        && data.Writes == priorWrites, "invalid map clears property prices without writes");
}

{
	const string path = CustodyConfig.Path;
	var store = new CustodyConfig();
	int priorWrites = data.Writes;
	Check( store.TryReload( out _ ) && store.Current.DurationSeconds == 120, "absent custody policy uses cold default" );
	var definition = JsonNode.Parse( File.ReadAllText( "Docs/Configuration/custody-policy.schema.json" ) );
	var duration = definition["properties"]["DurationSeconds"];
	Check( !definition["additionalProperties"].GetValue<bool>() && duration["type"].GetValue<string>() == "integer"
		&& duration["minimum"].GetValue<int>() == 1 && duration["maximum"].GetValue<int>() == 900
		&& duration["default"].GetValue<int>() == CustodyPolicy.Parse(
			File.ReadAllText( "Docs/Configuration/custody-policy.example.json" ) ).DurationSeconds,
		"custody schema and example match parser" );
	foreach ( int seconds in new[] { 1, 120, 900 } )
	{
		data.Files[path] = JsonSerializer.Serialize( new { DurationSeconds = seconds } );
		Check( store.TryReload( out _ ) && store.Current.DurationSeconds == seconds, "valid custody duration" );
	}
	var valid = store.Current;
	foreach ( string bad in new[] { "[]", "null", "{", """{"DurationSeconds":0}""", """{"DurationSeconds":901}""",
		"""{"DurationSeconds":"60"}""", """{"DurationSeconds":1.5}""", """{"DurationSeconds":true}""",
		"""{"durationSeconds":5}""", """{"DurationSeconds":5,"DurationSeconds":7}""",
		"""{"DurationSeconds":5,"Durati\u006fnSeconds":7}""", """{"qa_private":1}""" } )
	{
		data.Files[path] = bad;
		Check( !store.TryReload( out var error ) && store.Current == valid && !error.Contains( "qa_private" ),
			"malformed custody duration retains previous value" );
	}
	data.Files[path] = "{}";
	data.FailPath = path;
	Check( !store.TryReload( out _ ) && store.Current == valid, "custody read failure preserves last good" );
	data.FailPath = null;
	data.Files.Remove( path );
	Check( !store.TryReload( out _ ) && store.Current == valid, "custody deletion is not reset" );
	data.Files[path] = "{}";
	Check( store.TryReload( out _ ) && store.Current.DurationSeconds == 120 && data.Writes == priorWrites,
		"explicit custody reset and no storage writes" );
	data.Files.Remove( path );
}

{
	const string path = BuiltinJobConfig.Path;
	var store = new BuiltinJobConfig();
	int priorWrites = data.Writes;
	Check( store.TryReload( out _ ) && store.Current is { CourierEnabled: true, CitizenTint: null, CourierTint: null, AllowOperatorDemotion: false },
		"cold Courier default and no suggested uniforms" );
	data.Files[path] = """{"CitizenTint":12,"CourierTint":3}""";
	Check( store.TryReload( out _ ) && store.Current is { CitizenTint: 12, CourierTint: 3 }, "independent built-in tints" );
	var uniforms = store.Current;
	Check( ReferenceEquals( BuiltinJobConfig.DoctorPolicy, uniforms ), "doctor observes accepted built-in suggestions" );
	foreach ( var malformed in new[] { """{"CitizenTint":4}""", """{"CourierTint":11}""", """{"CitizenTint":0}""",
		"""{"CourierTint":15}""", """{"CitizenTint":"2"}""", """{"CourierTint":null}""", """{"CitizenTint":1,"CitizenTint":2}""" } )
	{
		data.Files[path] = malformed;
		Check( !store.TryReload( out _ ) && store.Current == uniforms, "invalid tint retains both previous suggestions" );
	}
	Check( ReferenceEquals( BuiltinJobConfig.DoctorPolicy, uniforms ), "doctor ignores rejected job edits" );
	data.Files[path] = """{"CourierTint":14}""";
	Check( store.TryReload( out _ ) && store.Current is { CitizenTint: null, CourierTint: 14 }, "omission clears only Citizen suggestion" );
	data.Files[path] = """{"drn.courier":false}""";
	Check( store.TryReload( out _ ) && !store.Current.CourierEnabled, "canonical Courier disable" );
	var saved = store.Current;
	foreach ( var bad in new[] { "null", "{", "[]", """{"drn.citizen":false}""", """{"drn.citizen":true}""",
		"""{"Drn.Courier":true}""", """{"qa.private":true}""", """{"drn.courier":1}""",
		"""{"drn.courier":"true"}""", """{"drn.courier":null}""", """{"drn.courier":true,"drn.citizen":true}""",
		"""{"drn.courier":false,"drn.courier":true}""", """{"drn.courier":true,"drn.couri\u0065r":true}""" } )
	{
		data.Files[path] = bad;
		Check( !store.TryReload( out var error ) && store.Current == saved && !error.Contains( "qa.private" ),
			"invalid built-in override retains disabled Courier" );
	}
	data.Files[path] = """{"drn.courier":true}""";
	data.FailPath = path;
	Check( !store.TryReload( out _ ) && store.Current == saved, "read failure retains Courier override" );
	data.FailPath = null;
	Check( store.TryReload( out _ ) && store.Current.CourierEnabled, "explicit Courier enable" );
	data.Files[path] = """{"drn.courier":false}""";
	Check( store.TryReload( out _ ) && !store.Current.CourierEnabled, "Courier disabled again" );
	data.Files.Remove( path );
	Check( !store.TryReload( out _ ) && !store.Current.CourierEnabled, "deletion cannot silently enable Courier" );
	Check( store.Current.DemotionRejoinSeconds == 0, "operator rejoin delay defaults to zero" );
	data.Files[path] = """{"DemotionRejoinSeconds":3600}""";
	Check( store.TryReload( out _ ) && store.Current.DemotionRejoinSeconds == 3600 && !store.Current.AllowOperatorDemotion,
		"maximum delay alone never enables operator returns" );
	foreach ( var token in new[] { "-1", "3601", "1.5", "true", "null", "\"10\"", "1,\"DemotionRejoinSeconds\":2" } )
	{
		data.Files[path] = "{\"DemotionRejoinSeconds\":" + token + "}";
		Check( !store.TryReload( out _ ) && store.Current.DemotionRejoinSeconds == 3600, "invalid rejoin delay keeps accepted limit" );
	}
	data.Files[path] = """{"AllowOperatorDemotion":true,"DemotionRejoinSeconds":0}""";
	Check( store.TryReload( out _ ) && store.Current.AllowOperatorDemotion, "explicit operator demotion opt-in" );
	var optedIn = store.Current;
	foreach ( var invalid in new[] { """{"AllowOperatorDemotion":false,"AllowOperatorDemotion":true}""",
		"""{"AllowOperatorDemotion":"true"}""", """{"AllowOperatorDemotion":null}""", """{"AllowOperatorDemotion":1}""",
		"""{"allowOperatorDemotion":true}""", null } )
	{
		if ( invalid == null ) data.Files.Remove( path );
		else data.Files[path] = invalid;
		Check( !store.TryReload( out var retained ) && ReferenceEquals( optedIn, store.Current )
			&& retained.Contains( "AllowOperatorDemotion remains True." ), "invalid or missing policy retains operator permission" );
	}
	data.Files[path] = "{}";
	Check( store.TryReload( out _ ) && store.Current.CourierEnabled && !store.Current.AllowOperatorDemotion && data.Writes == priorWrites,
		"explicit built-in reset without writes" );
	data.Files.Remove( path );
}

{
	const string path = SalaryConfig.Path;
	string[] jobs = ["drn.citizen", "drn.courier", "harbor.dock_clerk"];
	if ( mapReports != null )
	{
		var previews = mapReports["Salary"].AsArray();
		Check( previews.Count == 13, "operator salary preview fixtures" );
		foreach ( var sample in previews )
		{
			var job = sample["Id"].GetValue<string>();
			var supplied = sample["Active"]?.Deserialize<string[]>();
			var idsForPreview = supplied ?? jobs;
			SalaryPolicy policy;
			try { policy = SalaryPolicy.Parse( sample["Policy"].GetValue<string>(), idsForPreview ); }
			catch ( Exception e ) when ( supplied != null && e is JsonException or InvalidOperationException )
			{
				Check( sample["Rejected"].GetValue<bool>() && sample["Preview"] == null,
					"operator rejects invalid or stale active set before quoting " + job );
				continue;
			}
			var tax = SalaryTaxPolicy.Parse( sample["Tax"].GetValue<string>() );
			var listed = policy.TryGetAmount( job, new HashSet<string>( idsForPreview ), out var gross );
			var row = sample["Preview"];
			Check( row != null && (supplied == null ? !row.AsObject().ContainsKey( "JobActive" )
				: !sample["Rejected"].GetValue<bool>() && row["JobActive"].GetValue<bool>() == supplied.Contains( job )),
				"operator activity column only with explicit jobs " + job );
			Check( row["JobId"].GetValue<string>() == job && row["HasAmount"].GetValue<bool>() == listed
				&& row["IntervalSeconds"].GetValue<int>() == policy.IntervalSeconds
				&& row["RateBasisPoints"].GetValue<int>() == tax.RateBasisPoints
				&& (listed ? tax.TryCalculate( gross, out var quote )
					&& row["Gross"].GetValue<int>() == quote.Gross && row["Tax"].GetValue<int>() == quote.Tax
					&& row["Net"].GetValue<int>() == quote.Net
					: row["Gross"] == null && row["Tax"] == null && row["Net"] == null),
				$"operator salary matches server for {job}, gross {gross}, rate {tax.RateBasisPoints}" );
		}
	}
	var store = new SalaryConfig();
	int priorWrites = data.Writes;
	var flag = JsonNode.Parse( File.ReadAllText( "Docs/Configuration/salaries.schema.json" ) )["properties"]["PayAutomatically"];
	Check( flag["type"].GetValue<string>() == "boolean" && !flag["default"].GetValue<bool>()
		&& store.TryReload( jobs, out _ ) && !store.Current.PayAutomatically, "salary default stays preview-only" );
	data.Files[path] = File.ReadAllText( "Docs/Configuration/salaries.opt-in.json" );
	Check( store.TryReload( jobs, out _ ) && store.Current.PayAutomatically
		&& store.Current.TryGetAmount( "drn.citizen", new HashSet<string>( jobs ), out var amount ) && amount == 25,
		"explicit salary opt-in" );
	var prior = store.Current;
	foreach ( var raw in new[] { "null", "0", "1", "\"true\"", "[]", "{}", "true,\"PayAutomatically\":false",
		"false,\"PayAutomatical\\u006cy\":true" } )
	{
		data.Files[path] = "{\"PayAutomatically\":" + raw + "}";
		Check( !store.TryReload( jobs, out _ ) && store.Current == prior, "reject nonboolean or duplicate salary flag " + raw );
	}
	data.Files[path] = """{"payAutomatically":true}""";
	Check( !store.TryReload( jobs, out _ ) && store.Current == prior, "salary flag case sensitive" );
	data.Files.Remove( path );
	Check( !store.TryReload( jobs, out _ ) && store.Current == prior, "deletion retains salary policy" );
	data.Files[path] = """{"PayAutomatically":false}""";
	data.FailPath = path;
	Check( !store.TryReload( jobs, out _ ) && store.Current == prior, "salary read failure retains opt-in" );
	data.FailPath = null;
	Check( store.TryReload( jobs, out _ ) && !store.Current.PayAutomatically, "explicit salary opt-out" );
	foreach ( var example in new[] { "salaries.example.json", "salaries.harbor.json" } )
	{
		data.Files[path] = File.ReadAllText( "Docs/Configuration/" + example );
		Check( store.TryReload( jobs, out _ ) && !store.Current.PayAutomatically, "preview-only " + example );
	}
	data.Files[path] = "{}";
	Check( store.TryReload( jobs, out _ ) && !store.Current.PayAutomatically && store.Current.IntervalSeconds == 300
		&& !store.Current.TryGetAmount( "drn.citizen", new HashSet<string>( jobs ), out _ ) && data.Writes == priorWrites,
		"salary reset restores interval and clears rates without writes" );
	data.Files.Remove( path );
}

{
	const string path = EmoteMenuConfig.Path;
	var emotes = new EmoteMenuConfig();
	Check( emotes.TryReload( out _ ) && !emotes.Enabled && emotes.Get( "city.wave" ) == null, "missing emote menu disabled" );
	const string menu = """
		{"Enabled":true,"Choices":{
			"city.wave":{"Label":"Wave","Action":"waves","FrenchLabel":"Saluer","FrenchAction":"salue"},
			"city.bow":{"Label":"Bow","Action":"bows"}}}
		""";
	data.Files[path] = menu;
	Check( emotes.TryReload( out _ ) && emotes.Choices.Select( x => x.Id ).SequenceEqual( ["city.wave", "city.bow"] )
		&& emotes.Get( "city.wave" ).GetLabel( true ) == "Saluer" && emotes.Get( "city.wave" ).GetAction( true ) == "salue"
		&& emotes.Get( "city.bow" ).GetAction( true ) == "bows" && emotes.Get( "city.Wave" ) == null, "exact ordered emote choices and fallback" );
	var accepted = emotes.Choices;
	foreach ( var invalid in new[] { """{"Enabled":true,"Choices":{}}""", menu.Replace( "city.bow", @"city.\u0077ave" ),
		menu.Replace( "bows", "/command" ), menu.Replace( "FrenchAction", "Unknown" ),
		menu.Replace( "Bow", new string( 'b', 33 ) ), menu.Replace( "bows", new string( 'b', 81 ) ),
		menu.Replace( "true", "false" ).Replace( "bows", @"two\nlines" ) } )
	{
		data.Files[path] = invalid;
		Check( !emotes.TryReload( out var error ) && !string.IsNullOrEmpty( error ) && emotes.Choices == accepted,
			"malformed emote menu preserves entire accepted list" );
	}
	data.Files[path] = menu.Replace( "true", "false" );
	Check( emotes.TryReload( out _ ) && !emotes.Enabled && emotes.Choices.Count == 0 && emotes.Get( "city.wave" ) == null,
		"disabled emote menu withdraws prior choices" );
	data.Files.Remove( path );
}

{
	const string path = "darkrp/city-event.json";
	var cityEvent = new CityEventConfig();
	Check( CityEventConfig.Path == path && cityEvent.TryReload( out _ ) && !cityEvent.Enabled
		&& !cityEvent.AllowVolunteerDraw && cityEvent.MinimumVolunteers == 1 && cityEvent.MaxAttendees == 0
		&& cityEvent.WaitlistCapacity == 0 && cityEvent.DurationSeconds == 600 && cityEvent.GetMessage( true ) == "", "missing event defaults inactive" );
	var eventText = new string( 'A', 160 );
	data.Files[path] = $$"""{"Enabled":true,"Message":"{{eventText}}","FrenchMessage":"Marché","DurationSeconds":7200,"AllowVolunteerDraw":true,"MinimumVolunteers":64,"WaitlistCapacity":64,"MaxAttendees":64,"FrenchVenue":"Port","Venue":"Harbor"}""";
	Check( cityEvent.TryReload( out _ ) && cityEvent.Enabled && cityEvent.DurationSeconds == 7200
		&& cityEvent.AllowVolunteerDraw && cityEvent.MinimumVolunteers == 64 && cityEvent.GetVenue( false ) == "Harbor" && cityEvent.GetVenue( true ) == "Port"
		&& cityEvent.MaxAttendees == 64 && cityEvent.WaitlistCapacity == 64 && cityEvent.GetMessage( false ) == eventText && cityEvent.GetMessage( true ) == "Marché", "maximum bilingual city event" );
	foreach ( var invalid in new[] { """{"Enabled":true,"FrenchMessage":"Seul"}""", """{"Message":"a","FrenchMessage":""}""",
		"""{"FrenchVenue":"Port"}""", """{"Venue":null}""", """{"Venue":"A","FrenchVenue":""}""",
		"""{"Venue":"A","\u0056enue":"B"}""", """{"Venue":"bad\nline"}""",
		$$"""{"Venue":"{{new string( 'V', 81 )}}"}""", """{"AllowVolunteerDraw":true}""",
		"""{"MaxAttendees":2,"MinimumVolunteers":1}""", """{"MaxAttendees":2,"AllowVolunteerDraw":true,"MinimumVolunteers":3}""",
		"""{"MaxAttendees":2,"AllowVolunteerDraw":true,"MinimumVolunteers":0}""", """{"MaxAttendees":1,"AllowVolunteerDraw":1}""",
		"""{"WaitlistCapacity":1}""", """{"MaxAttendees":0,"WaitlistCapacity":1}""",
		"""{"MaxAttendees":1,"WaitlistCapacity":65}""", """{"MaxAttendees":1,"WaitlistCapacity":-1}""",
		"""{"MaxAttendees":1,"WaitlistCapacity":null}""", """{"MaxAttendees":1,"WaitlistCapacity":1.5}""",
		"""{"WaitlistCapacity":0,"WaitlistCapacity":0}""", """{"MaxAttendees":-1}""", """{"MaxAttendees":65}""", """{"MaxAttendees":null}""",
		"""{"MaxAttendees":1.5}""", """{"MaxAttendees":0,"MaxAttendees":1}""", """{"DurationSeconds":29}""", """{"DurationSeconds":7201}""", """{"Message":"a\nb"}""",
		"""{"Message":"first","\u004dessage":"second"}""", $$"""{"Message":"{{eventText}}B"}""" } )
	{
		data.Files[path] = invalid;
		Check( !cityEvent.TryReload( out _ ) && cityEvent.Enabled && cityEvent.DurationSeconds == 7200
			&& cityEvent.AllowVolunteerDraw && cityEvent.MinimumVolunteers == 64 && cityEvent.Venue == "Harbor" && cityEvent.FrenchVenue == "Port"
			&& cityEvent.MaxAttendees == 64 && cityEvent.WaitlistCapacity == 64 && cityEvent.Message == eventText && cityEvent.FrenchMessage == "Marché", "invalid event edit retains bilingual snapshot" );
	}
	data.Files[path] = """{"Enabled":true,"DurationSeconds":30,"Message":"A"}""";
	Check( cityEvent.TryReload( out _ ) && !cityEvent.AllowVolunteerDraw && cityEvent.MaxAttendees == 0 && cityEvent.WaitlistCapacity == 0 && cityEvent.DurationSeconds == 30 && cityEvent.GetMessage( true ) == "A",
		"shortest event and omitted translation replace old wording" );
	Check( cityEvent.GetVenue( true ) == null && cityEvent.GetVenue( false ) == null, "omitted venue clears both languages" );
	var venue = new string( 'V', 80 );
	data.Files[path] = $$"""{"Venue":"{{venue}}"}""";
	Check( cityEvent.TryReload( out _ ) && cityEvent.GetVenue( true ) == venue, "maximum venue fallback" );
	data.Files.Remove( path );
}

{
	const string path = JobSwitchConfig.Path;
	var watchConfig = new JobSwitchConfig();
	Check( watchConfig.TryReload( out _ ) && watchConfig.Current is { WatchSeconds:300, MaxWatchSeconds:300, CooldownSeconds:0 },
		"job watch default leaves voluntary switches unrestricted" );
	data.Files[path] = File.ReadAllText( "Docs/Configuration/job-switch.example.json" );
	Check( watchConfig.TryReload( out _ ) && watchConfig.Current is { WatchSeconds:0, CooldownSeconds:30 },
		"operator job watch example" );
	data.Files[path] = """{"WatchSeconds":3600,"CooldownSeconds":15}""";
	Check( watchConfig.TryReload( out _ ) && watchConfig.Current is { WatchSeconds:3600, MaxWatchSeconds:3600 }, "maximum job watch interval" );
	data.Files[path] = """{"MaxWatchSeconds":900,"WatchSeconds":300}""";
	Check( watchConfig.TryReload( out _ ) && watchConfig.Current is { WatchSeconds:300, MaxWatchSeconds:900 },
		"custom watch limit independent from default interval" );
	var disabledIds = Enumerable.Range( 1, 64 ).Select( i => $"city.job{i}" ).ToArray();
	data.Files[path] = JsonSerializer.Serialize( new { DisabledWatchJobs = disabledIds } );
	Check( watchConfig.TryReload( out _ ) && disabledIds.All( id => !watchConfig.Current.IsWatchAllowed( id ) )
		&& watchConfig.Current.IsWatchAllowed( "city.job65" ) && watchConfig.Current.CanSwitch( "city.job1", null ),
		"64 alert exclusions keep other watches and admission independent" );
	var priorPolicy = watchConfig.Current;
	foreach ( var ids in new[] { disabledIds.Append( "city.job65" ).ToArray(), new[] { "city.job1", "city.job1" },
		new[] { "drn.citizen" }, new[] { "drn.courier" }, new[] { "City.job1" } } )
	{
		data.Files[path] = JsonSerializer.Serialize( new { DisabledWatchJobs = ids } );
		Check( !watchConfig.TryReload( out _ ) && watchConfig.Current == priorPolicy, "invalid alert exclusions preserve prior policy" );
	}
	foreach ( var bad in new[] { "-1", "3601", "true", "\"5\"", "2.5", "0,\"WatchSeconds\":1" } )
	{
		data.Files[path] = "{\"WatchSeconds\":" + bad + "}";
		Check( !watchConfig.TryReload( out _ ) && watchConfig.Current == priorPolicy, "invalid watch retains policy " + bad );
		data.Files[path] = data.Files[path].Replace( "WatchSeconds", "MaxWatchSeconds" );
		Check( !watchConfig.TryReload( out _ ) && watchConfig.Current == priorPolicy, "invalid custom limit retains policy " + bad );
	}
	data.Files[path] = """{"WatchSeconds":0,"MaxWatchSeconds":900}""";
	Check( watchConfig.TryReload( out _ ) && watchConfig.Current is { WatchSeconds:0, MaxWatchSeconds:0, CooldownSeconds:0 },
		"zero watch duration disables alerts independently" );
	data.Files.Remove( path );
}

{
	const string path = CourierChallengeConfig.Path;
	var policy = new CourierChallengeConfig();
	Check( policy.TryReload( out _ ) && policy is { Enabled: false, DurationSeconds: 300, TargetDeliveries: 3, MinimumSecondsBetweenStarts: 0, ShowChallengeProgress: false },
		"personal courier challenge defaults off" );
	data.Files[path] = """{"Enabled":true,"DurationSeconds":30,"TargetDeliveries":20,"MinimumSecondsBetweenStarts":3600}""";
	Check( policy.TryReload( out _ ) && policy.Enabled && policy.ShowChallengeProgress, "enabled challenge defaults to showing progress" );
	foreach ( var bad in new[] { """{"Enabled":1}""", """{"TargetDeliveries":0}""", """{"TargetDeliveries":21}""",
		"""{"DurationSeconds":29}""", """{"DurationSeconds":3601}""", """{"DurationSeconds":30.5}""", """{"Bonus":75}""",
		"""{"ShowChallengeProgress":1}""", """{"ShowChallengeProgress":false,"ShowChallengeProgress":true}""",
		"""{"MinimumSecondsBetweenStarts":-1}""", """{"MinimumSecondsBetweenStarts":3601}""",
		"""{"MinimumSecondsBetweenStarts":"30"}""", """{"MinimumSecondsBetweenStarts":0,"MinimumSecondsBetweenStarts":1}""" } )
	{
		data.Files[path] = bad;
		Check( !policy.TryReload( out _ ) && policy is { Enabled: true, DurationSeconds: 30, TargetDeliveries: 20, MinimumSecondsBetweenStarts: 3600, ShowChallengeProgress: true },
			"invalid courier challenge retains accepted policy" );
	}
	data.Files[path] = """{"DurationSeconds":3600,"TargetDeliveries":1,"MinimumSecondsBetweenStarts":0}""";
	Check( policy.TryReload( out _ ) && policy is { Enabled: false, DurationSeconds: 3600, TargetDeliveries: 1, MinimumSecondsBetweenStarts: 0 },
		"omitted opt-in disables challenge at opposite bounds" );
	Check( !policy.CanFitDeliveries( 3 ), "disabled challenge cannot fit even a short trip" );
	data.Files[path] = """{"Enabled":true,"ShowChallengeProgress":false}""";
	Check( policy.TryReload( out _ ) && policy.Enabled && !policy.ShowChallengeProgress, "progress opt-out keeps challenge enabled" );
	data.Files[path] = """{"Enabled":true,"DurationSeconds":30,"TargetDeliveries":3}""";
	Check( policy.TryReload( out _ ) && !policy.CanFitDeliveries( 2 ) && policy.CanFitDeliveries( 9 )
		&& !policy.CanFitDeliveries( 10 ) && !policy.CanFitDeliveries( 11 ), "minimum travel must finish strictly before deadline" );
	data.Files.Remove( path );
}

{
	const string path = CollectionGoalsConfig.Path;
	var goals = new CollectionGoalsConfig();
	Check( goals.TryReload( out _ ) && !goals.Enabled, "missing goals default off" );
	data.Files[path] = """
		{"Enabled":true,"Goals":{"city.z":{"Title":"Z","Targets":{"archive.item":999}},
		 "city.a":{"Title":"A","FrenchTitle":"Un","Targets":{"archive.item":1}}}}
		""";
	Check( goals.TryReload( out _ ) && goals.Goals.Select( g => g.Id ).SequenceEqual( ["city.a", "city.z"] )
		&& goals.Goals[0].GetTitle( true ) == "Un" && goals.Goals[1].GetTitle( true ) == "Z", "ordered goals and title fallback" );
	Check( goals.Goals[0].GetCompletionNote( true ) == null, "legacy goal has no completion note" );
	var note = new string( 'n', 60 );
	var originalGoals = data.Files[path];
	string WithNotes( string fields ) => originalGoals.Replace( "\"Title\":\"A\"", fields + ",\"Title\":\"A\"" );
	data.Files[path] = WithNotes( "\"CompletionNote\":\"" + note + "\"" );
	Check( goals.TryRefresh( out _ ) && goals.Goals[0].GetCompletionNote( true ) == note, "maximum completion note falls back to base" );
	data.Files[path] = WithNotes( "\"FrenchCompletionNote\":\"Bravo\",\"CompletionNote\":\"Well done\"" );
	Check( goals.TryRefresh( out _ ) && goals.Goals[0].GetCompletionNote( true ) == "Bravo"
		&& goals.Goals[0].GetCompletionNote( false ) == "Well done", "completion note may follow translation" );
	var prior = goals.Goals;
	foreach ( var fields in new[] { "\"FrenchCompletionNote\":\"Seul\"", "\"CompletionNote\":\"\"",
		"\"CompletionNote\":\"" + note + "x\"", "\"CompletionNote\":\"A\",\"CompletionNote\":\"B\"" } )
	{
		data.Files[path] = WithNotes( fields );
		Check( !goals.TryRefresh( out _ ) && ReferenceEquals( prior, goals.Goals ), "invalid completion note retains prior goals" );
	}
	foreach ( var targets in new[] { "{}", """{"archive.item":0}""", """{"archive.item":1000}""",
		"""{"archive.item":1,"archive.\u0069tem":2}""", """{"archive.item":1.5}""" } )
	{
		data.Files[path] = $$$$"""{"Enabled":true,"Goals":{"city.a":{"Title":"A","Targets":{{{{targets}}}}}}}""";
		Check( !goals.TryReload( out _ ) && ReferenceEquals( prior, goals.Goals ), "bad targets retain complete goals" );
	}
	data.Files[path] = "{}";
	Check( goals.TryReload( out _ ) && !goals.Enabled && goals.Goals.Count == 0, "valid omission clears goals" );
	data.Files.Remove( path );
}

{
	const string path = InventoryLabelsConfig.Path;
	var labels = new InventoryLabelsConfig();
	Check( labels.TryReload( out _ ) && labels.Get( "archive.item", true ) == null, "missing inventory labels start empty" );
	var maximumLabel = new string( 'a', 32 );
	data.Files[path] = $$$"""{"archive.item":{"French":"Carnet","English":"Notebook","Tags":["book","paper-1"]},"archive.other":{"English":"{{{maximumLabel}}}"}}""";
	Check( labels.TryReload( out _ ) && labels.Get( "archive.item", true ) == "Carnet" && labels.Get( "archive.item", false ) == "Notebook"
		&& labels.Get( "Archive.item", true ) == null && labels.Get( "archive.other", true ) == maximumLabel,
		"unmounted inventory IDs support exact labels and French fallback" );
	Check( labels.GetTags( "archive.other" ).Count == 0 && labels.GetTags( "archive.missing" ).Count == 0, "tags are optional" );
	foreach ( var tags in new[] { new[] { "dup", "dup" }, new[] { "Upper" }, new[] { new string( 'a', 25 ) },
		Enumerable.Range( 1, 9 ).Select( i => "tag" + i ).ToArray() } )
	{
		data.Files[path] = JsonSerializer.Serialize( new Dictionary<string,object> { ["archive.item"] = new { English = "Changed", Tags = tags } } );
		Check( !labels.TryReload( out _ ) && labels.GetTags( "archive.item" ).SequenceEqual( ["book", "paper-1"] )
			&& labels.Get( "archive.item", true ) == "Carnet" && labels.Get( "archive.other", false ) == maximumLabel,
			"invalid tags preserve prior labels and tags together" );
	}
	foreach ( var bad in new[] { """{"archive.item":{"French":"Seul"}}""", """{"archive.item":{"English":"A","\u0045nglish":"B"}}""",
		"""{"archive.item":{"English":"A"},"archive.\u0069tem":{"English":"B"}}""", """{"archive.item":{"English":"A","French":"a\nb"}}""",
		"""{"archive.bad-id":{"English":"A"}}""", $$$"""{"archive.item":{"English":"{{{maximumLabel}}}b"}}""" } )
	{
		data.Files[path] = bad;
		Check( !labels.TryReload( out _ ) && labels.Get( "archive.item", true ) == "Carnet"
			&& labels.Get( "archive.other", false ) == maximumLabel, "invalid inventory label keeps prior dictionary" );
	}
	data.Files.Remove( path );
}

{
	const string path = "darkrp/job-briefs.json", id = "harbor.dock_clerk";
	var briefs = new JobBriefConfig();
	var approved = new HashSet<string>( StringComparer.OrdinalIgnoreCase ) { id, "drn.courier" };
	Check( JobBriefConfig.Path == path && briefs.TryReload( approved, out _ ) && briefs.Get( id ) == null,
		"missing public descriptions start empty" );
	var text = new string( 'a', 160 );
	data.Files[path] = $$"""{"harbor.dock_clerk":"{{text}}"}""";
	Check( briefs.TryReload( approved, out _ ) && briefs.Get( id ) == text && briefs.Get( id, true ) == text
		&& briefs.GetSuggestedTint( id ) == null && briefs.GetPickerLabel( id, true ) == null,
		"legacy maximum public description falls back to English without a tint or picker label" );
	data.Files[path] = """{"harbor.dock_clerk":{"English":"Meet crews."}}""";
	Check( briefs.TryReload( approved, out _ ) && briefs.Get( id, true ) == "Meet crews.", "English-only job brief fallback" );
	Check( briefs.GetSuggestedTint( id ) == null, "English-only object omits tint" );
	Check( briefs.GetPickerLabel( id, false ) == null, "English description alone never supplies a picker label" );
	data.Files[path] = """{"harbor.dock_clerk":{"English":"Dock","PickerLabel":"A"}}""";
	Check( briefs.TryReload( approved, out _ ) && briefs.GetPickerLabel( id, true ) == "A",
		"one-character base label supplies French fallback" );
	var maxPicker = new string( 'x', 32 );
	data.Files[path] = $$"""{"harbor.dock_clerk":{"English":"Dock","FrenchPickerLabel":"Quai","PickerLabel":"{{maxPicker}}"} }""";
	Check( briefs.TryReload( approved, out _ ) && briefs.GetPickerLabel( id, false ) == maxPicker
		&& briefs.GetPickerLabel( id, true ) == "Quai" && briefs.Get( id, true ) == "Dock"
		&& briefs.GetPickerLabel( "Harbor.dock_clerk", true ) == null, "labels resolve independently by exact ID" );
	foreach ( var invalidLabel in new[] { """{"FrenchPickerLabel":"Seul"}""", """{"PickerLabel":""}""",
		"""{"PickerLabel":"Bad\nline"}""", """{"PickerLabel":"Base","FrenchPickerLabel":false}""",
		"""{"PickerLabel":"One","Picker\u004cabel":"Two"}""", $$"""{"PickerLabel":"{{maxPicker}}x"}""",
		$$"""{"PickerLabel":"Base","FrenchPickerLabel":"{{maxPicker}}x"}""" } )
	{
		data.Files[path] = "{\"harbor.dock_clerk\":{\"English\":\"Changed\"," + invalidLabel[1..] + "}";
		Check( !briefs.TryReload( approved, out _ ) && briefs.GetPickerLabel( id, false ) == maxPicker
			&& briefs.GetPickerLabel( id, true ) == "Quai" && briefs.Get( id ) == "Dock", "invalid label retains both names and description" );
	}
	foreach ( var tint in new[] { 1, 2, 3, 5, 6, 7, 8, 9, 10, 12, 13, 14 } )
	{
		data.Files[path] = $$"""{"harbor.dock_clerk":{"SuggestedTint":{{tint}},"English":"Dock","French":"Quai"} }""";
		Check( briefs.TryReload( approved, out _ ) && briefs.GetSuggestedTint( id ) == tint
			&& briefs.GetPickerLabel( id, true ) == null && briefs.Get( id ) == "Dock" && briefs.Get( id, true ) == "Quai", "approved job tint " + tint );
	}
	foreach ( var badTint in new[] { "-1", "0", "4", "11", "15", "1.5", "null", "true", "\"2\"", "2,\"SuggestedTint\":3" } )
	{
		data.Files[path] = "{\"harbor.dock_clerk\":{\"English\":\"Changed\",\"SuggestedTint\":" + badTint + "}}";
		Check( !briefs.TryReload( approved, out _ ) && briefs.GetSuggestedTint( id ) == 14
			&& briefs.Get( id, true ) == "Quai", "invalid tint retains the last accepted brief and tint" );
	}
	Check( briefs.GetSuggestedTint( null ) == null && briefs.GetSuggestedTint( "Harbor.dock_clerk" ) == null
		&& briefs.GetSuggestedTint( "drn.courier" ) == null, "only exact approved addon IDs suggest clothing" );
	const string translated = "Accueillir les équipes.";
	data.Files[path] = $$"""{"harbor.dock_clerk":{"French":"{{translated}}","English":"{{text}}"} }""";
	Check( briefs.TryReload( approved, out _ ) && briefs.Get( id ) == text && briefs.Get( id, false ) == text
		&& briefs.Get( id, true ) == translated && briefs.GetSuggestedTint( id ) == null, "bilingual replacement clears omitted tint" );
	foreach ( var invalid in new[] { """{"harbor.dock_clerk":"New","unknown.role":"Other"}""",
		"""{"harbor.dock_clerk":"New","harbor.dock_\u0063lerk":"Duplicate"}""",
		"""{"harbor.dock_clerk":{"French":"Seul"}}""", """{"harbor.dock_clerk":{"English":"New","French":""}}""",
		"""{"harbor.dock_clerk":{"English":"New","French":"A","Fr\u0065nch":"B"}}""",
		$$"""{"harbor.dock_clerk":{"English":"New","French":"{{text}}x"} }""",
		"""{"Harbor.dock_clerk":"Case"}""", """{"drn.courier":"Built-in"}""",
		"""{"drn.courier":{"English":"Courier","SuggestedTint":1}}""",
		"""{"unknown.role":{"English":"Unknown","SuggestedTint":2}}""",
		"""{"harbor.dock_clerk":"Two\nlines"}""", $$"""{"harbor.dock_clerk":"{{text}}a"}""" } )
	{
		data.Files[path] = invalid;
		Check( !briefs.TryReload( approved, out _ ) && briefs.Get( id ) == text && briefs.Get( id, true ) == translated,
			"invalid public brief retains prior snapshot" );
	}
	data.Files[path] = "{}";
	Check( briefs.TryReload( approved, out _ ) && briefs.Get( id ) == null, "empty public brief reset" );
	data.Files.Remove( path );
}

{
	const string path = "darkrp/needs.json";
	var store = new NeedsConfig();
	var before = (data.Writes, data.Content, RpConfig.Current);
	var exampleJson = File.ReadAllText( "Docs/Configuration/needs.example.json" );
	var needsExample = NeedsPolicy.Parse( exampleJson );
	Check( JsonNode.DeepEquals( JsonNode.Parse( exampleJson ), new JsonObject {
		["Enabled"] = NeedsPolicy.Defaults.Enabled, ["AllowV4FoodDebits"] = NeedsPolicy.Defaults.AllowV4FoodDebits,
		["ShowFoodInfo"] = NeedsPolicy.Defaults.ShowFoodInfo, ["ShowFoodPicker"] = NeedsPolicy.Defaults.ShowFoodPicker, ["SecondsPerPoint"] = NeedsPolicy.Defaults.SecondsPerPoint } )
		&& needsExample is { Enabled:true, AllowV4FoodDebits:false, ShowFoodPicker:true, ShowFoodInfo:true, SecondsPerPoint:120 }, "needs example documents on-by-default survival and picker preference" );
	var needsSchema = JsonNode.Parse( File.ReadAllText( "Docs/Configuration/needs.schema.json" ) ).AsObject();
	needsSchema.Remove( "title" );
	var needsProperties = needsSchema["properties"].AsObject();
	needsSchema.Remove( "properties" );
	// Every key the parser accepts is in the schema with the parser's type, bounds and default, and nothing else is.
	const System.Reflection.BindingFlags needsMember = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
	var needsKeys = typeof( NeedsPolicy ).GetProperties( needsMember ).Where( p => p.SetMethod is not null )
		.Select( p => p.Name ).Order( StringComparer.Ordinal ).ToArray();
	Check( needsKeys.Length == 31 && needsProperties.Select( p => p.Key ).Order( StringComparer.Ordinal ).SequenceEqual( needsKeys ),
		"needs schema lists exactly the parser's keys" );
	foreach ( var (needsKey, needsNode) in needsProperties )
	{
		var needsSpec = needsNode.AsObject();
		var property = typeof( NeedsPolicy ).GetProperty( needsKey, needsMember );
		var baseline = property.GetValue( NeedsPolicy.Defaults );
		object NeedsRead( string value )
		{
			// Empty may not be above Low (a cross-key rule the schema states in words), so each is read beside a partner that allows any value.
			var partner = needsKey switch { "LowMoveSpeedPercent" => ",\"EmptyMoveSpeedPercent\":25", "EmptyMoveSpeedPercent" => ",\"LowMoveSpeedPercent\":100", _ => "" };
			try { return property.GetValue( NeedsPolicy.Parse( "{\"" + needsKey + "\":" + value + partner + "}" ) ); }
			catch ( JsonException ) { return "rejected"; }
		}
		if ( (string)needsSpec["type"] == "boolean" )
		{
			Check( Equals( baseline, needsSpec["default"]?.GetValue<bool>() ) && Equals( NeedsRead( baseline.ToString().ToLowerInvariant() ), baseline )
				&& Equals( NeedsRead( "1" ), "rejected" ) && Equals( NeedsRead( "\"true\"" ), "rejected" ) && Equals( NeedsRead( "null" ), "rejected" ),
				"needs schema boolean matches parser default and type " + needsKey );
			continue;
		}
		var needsMin = needsSpec["minimum"].GetValue<int>();
		var needsMax = needsSpec["maximum"].GetValue<int>();
		Check( (string)needsSpec["type"] == "integer" && Equals( baseline, needsSpec["default"]?.GetValue<int>() )
			&& Equals( NeedsRead( needsMin.ToString() ), needsMin ) && Equals( NeedsRead( needsMax.ToString() ), needsMax )
			&& Equals( NeedsRead( (needsMin - 1).ToString() ), "rejected" ) && Equals( NeedsRead( (needsMax + 1).ToString() ), "rejected" )
			&& Equals( NeedsRead( "1.5" ), "rejected" ) && Equals( NeedsRead( "\"" + needsMin + "\"" ), "rejected" ),
			"needs schema integer matches parser bounds and default " + needsKey );
	}
	Check( JsonNode.DeepEquals( needsSchema, JsonNode.Parse( """
		{
			"$schema":"https://json-schema.org/draft/2020-12/schema",
			"type":"object","additionalProperties":false,
			"if":{"required":["AllowLowFullnessReminder"],"properties":{"AllowLowFullnessReminder":{"const":true}}},
			"then":{"required":["LowFullnessHint"]},
			"allOf":[{
				"if":{"required":["ShowFoodCapacity"],"properties":{"ShowFoodCapacity":{"const":true}}},
				"then":{"properties":{"ShowFoodInfo":{"const":true}}}
			},{
				"if":{"required":["ShowLowFullnessDistance"],"properties":{"ShowLowFullnessDistance":{"const":true}}},
				"then":{"required":["LowFullnessHint"]}
			},{
				"if":{"required":["AvoidFoodWaste"],"properties":{"AvoidFoodWaste":{"const":true}}},
				"then":{"required":["ShowFoodSuggestion"],"properties":{"ShowFoodSuggestion":{"const":true}}}
			}],
			"not":{"required":["ShowFoodSuggestion","ShowFoodPicker"],
				"properties":{"ShowFoodSuggestion":{"const":true},"ShowFoodPicker":{"const":false}}}
		}
		""" ) ), "needs schema mirrors optional fields, parser types, bounds and defaults" );
	var needsReads = data.Reads;
	Check( NeedsConfig.Path == path && store.TryReload( out var needsMissing ) && needsMissing == null
		&& store.Current == NeedsPolicy.Defaults && store.Current is { Enabled:true, SecondsPerPoint:120 }
		&& data.Reads == needsReads, "needs absent file keeps on-by-default survival without a read" );
	data.Files[path] = """{"SecondsPerPoint":1}""";
	Check( store.TryReload( out _ ) && store.Current is { Enabled:true, SecondsPerPoint:1 }, "needs minimum interval" );
	data.Files[path] = """{"Enabled":true}""";
	Check( store.TryReload( out _ ) && store.Current is { Enabled:true, SecondsPerPoint:120 }, "needs omitted interval resets" );
	data.Files[path] = """{"Enabled":true,"SecondsPerPoint":3600}""";
	Check( store.TryReload( out var error ) && error == null && store.Current is { Enabled:true, SecondsPerPoint:3600 },
		"needs maximum interval" );
	var retained = store.Current;
	foreach ( var candidate in new[] {
		"{", "null", "[]", """{"Enabled":false,"qa_private_field":1}""", """{"enabled":false}""",
		"""{"Enabled":"true"}""", """{"Enabled":1}""", """{"Enabled":null}""",
		"""{"Enabled":false,"Enabled":true}""", """{"SecondsPerPoint":1,"SecondsPerPoint":2}""",
		"""{"Enabled":false,"SecondsPerPoint":0}""", """{"SecondsPerPoint":3601}""",
		"""{"SecondsPerPoint":"60"}""", """{"SecondsPerPoint":1.5}""", """{"SecondsPerPoint":false}""" } )
	{
		data.Files[path] = candidate;
		Check( !store.TryReload( out error ) && error?.Contains( path ) == true && !error.Contains( "qa_private_field" )
			&& store.Current == retained && retained is { Enabled:true, SecondsPerPoint:3600 },
			"needs invalid candidate retains complete prior policy " + candidate );
	}
	data.Files[path] = "{}";
	data.FailPath = path;
	Check( !store.TryReload( out error ) && error?.Contains( path ) == true && store.Current == retained,
		"needs read failure retains policy" );
	data.FailPath = null;
	data.Files.Remove( path );
	Check( !store.TryReload( out error ) && error?.Contains( path ) == true && store.Current == retained,
		"needs disappearance after load requires explicit reset" );
	data.Files[path] = "{}";
	Check( store.TryReload( out error ) && error == null && store.Current is { Enabled:true, SecondsPerPoint:120 } && store.Current != retained
		&& (data.Writes, data.Content, RpConfig.Current) == before, "needs explicit reset restores on-by-default survival without central settings or writes" );
	data.Files.Remove( path );
}

{
	var needs = new NeedsController();
	const string path = NeedsConfig.Path;
	const string enabledJson = """{"Enabled":true,"SecondsPerPoint":60}""";
	const string disabledJson = """{"Enabled":false}""";
	var initialWrites = data.Writes;
	bool ReloadNeeds( string json )
	{
		data.Files[path] = json;
		return needs.TryReload( out var error ) && error == null;
	}

	Check( needs.TryReload( out _ ) && needs.Enabled && needs.Policy == NeedsPolicy.Defaults && needs.Fullness == 100
		&& needs.Water == 100 && needs.Stamina.Value == StaminaMeter.Max, "absent policy runs survival by default" );
	Check( ReloadNeeds( disabledJson ) && !needs.Enabled && !needs.Advance( 100, true ) && needs.Fullness == 100,
		"Enabled false leaves controller dormant" );
	Check( ReloadNeeds( enabledJson ) && needs.Advance( 500, true ) && needs.Advance( 559.75, true )
		&& needs.Fullness == 100, "enable starts with a fresh sample" );
	Check( !ReloadNeeds( "{" ) && needs.Enabled && needs.Advance( 560, true ) && needs.Fullness == 99,
		"failed reload preserves active clock and partial point" );
	Check( ReloadNeeds( enabledJson ) && needs.Advance( 620, true ) && needs.Fullness == 98,
		"equivalent reload keeps clock" );
	Check( needs.Advance( 650, true ) && ReloadNeeds( disabledJson ) && !needs.Enabled && ReloadNeeds( enabledJson )
		&& needs.Advance( 9000, true ) && needs.Fullness == 98 && needs.Advance( 9030, true ) && needs.Fullness == 97,
		"off and on between samples excludes gap and retains progress" );
	Check( !needs.Advance( 9500, false ) && needs.Advance( 10000, true ) && needs.Fullness == 97
		&& needs.Advance( 10030, true ), "inactive player skips elapsed gap" );
	Check( ReloadNeeds( """{"Enabled":true,"SecondsPerPoint":1}""" ) && needs.Advance( 20000, true )
		&& needs.Advance( 20000.25, true ) && needs.Fullness == 97
		&& needs.Advance( 20000.5, true ) && needs.Fullness == 96, "faster rate carries half a point without debt" );
	Check( needs.Advance( 20000.75, true ) && ReloadNeeds( enabledJson ) && needs.Advance( 30000, true )
		&& needs.Advance( 30044.75, true ) && needs.Fullness == 96 && needs.Advance( 30045, true )
		&& needs.Fullness == 95, "slower rate carries one quarter point" );
	Check( needs.Advance( 30075, true ) && needs.Restore( -1 ) == 0 && needs.Restore( 0 ) == 0
		&& needs.Restore( 2 ) == 2 && needs.Fullness == 97 && needs.Advance( 30105, true )
		&& needs.Fullness == 96, "active restore returns actual gain without losing partial progress" );
	Check( !needs.Advance( 30104, true ) && needs.Restore( 1 ) == 0 && needs.Advance( 30106, true )
		&& needs.Restore( 1 ) == 1, "clock rollback blocks restore until a valid sample" );
	Check( !needs.Advance( double.NaN, true ) && needs.Restore( 1 ) == 0 && needs.Advance( 31000, true )
		&& !needs.Advance( 31001, false ) && needs.Restore( 1 ) == 0 && needs.Fullness == 97,
		"invalid clock and inactive player revoke restore" );
	Check( needs.Advance( 32000, true ) && ReloadNeeds( disabledJson ) && needs.Restore( 1 ) == 0
		&& !needs.Advance( 32001, true ) && ReloadNeeds( enabledJson ) && needs.Restore( 1 ) == 0
		&& needs.Fullness == 97, "disabled and re-enabled controller requires fresh sample for restore" );
	Check( needs.Advance( 33000, true ) && !ReloadNeeds( "{" ) && needs.Restore( 1 ) == 1
		&& ReloadNeeds( """{"Enabled":true,"SecondsPerPoint":15}""" ) && needs.Restore( 1 ) == 0
		&& needs.Advance( 35000, true ) && needs.Restore( int.MaxValue ) == 2 && needs.Fullness == 100,
		"failed policy edit keeps eligibility, changed rate revokes it until sampled, gain capped" );
	Check( ReloadNeeds( enabledJson ) && needs.Advance( 36000, true ) && needs.Advance( 36060, true )
		&& needs.Fullness == 99, "fresh active session before reset" );
	var tickReads = data.Reads;
	needs.Reset();
	Check( needs.Enabled && needs.Advance( 40000, true ) && needs.Fullness == 100
		&& needs.Advance( 40060, true ) && needs.Fullness == 99 && data.Reads == tickReads
		&& data.Writes == initialWrites, "session reset retains policy without tick storage access" );
	data.Files.Remove( path );
}

{
	const string path = "darkrp/character-names.json";
	var names = new CharacterNameConfig();
	var writes = data.Writes;
	var nameReads = data.Reads;
	Check( CharacterNameConfig.Path == path && names.TryReload( out var error ) && error == null
		&& !names.Enabled && !names.RequireMultipleWords && !names.HideFromIdentifyByDefault && names.CooldownSeconds == 60 && names.IdentifyRange == 160 && data.Reads == nameReads, "missing character names policy defaults off" );
	Check( !names.IsReserved( "Éloïse Marot" ) && !names.AllowOperatorReset, "no reservations or operator reset by default" );
	void NameExample( string example, string expected )
	{
		var index = Log.Messages.Count;
		var reads = data.Reads;
		RpConfig.DoctorCommand( new Connection( false ), "names", example );
		Check( Log.Messages.Count == index && data.Reads == reads, "only the host can inspect candidate name policy" );
		RpConfig.DoctorCommand( host, "names", example );
		Check( Log.Messages.Skip( index ).Single() == $"Character name dry run — {expected}. No player lookup or reservation."
			&& data.Writes == writes && !names.Enabled && !names.IsReserved( "Ana Roy" ),
			"quoted name diagnosis without echo or applying candidate " + expected );
	}
	data.Files[path] = """{"Enabled":true,"RequireMultipleWords":true,"ReservedNames":["Ana Roy"]}""";
	NameExample( "Ana  Roy", "invalid label" );
	NameExample( "ANA ROY", "reserved" );
	NameExample( "Anne-Marie", "needs multiple words" );
	NameExample( "Éloïse Roy", "allowed by file only" );
	data.Files[path] = """{"AllowOperatorReset":true}""";
	NameExample( "Éloïse Roy", "naming disabled" );
	Check( names.TryReload( out _ ) && !names.AllowOperatorReset, "disabled naming blocks operator reset" );
	data.Files[path] = """{"Enabled":true,"AllowOperatorReset":true}""";
	Check( names.TryReload( out _ ) && names.AllowOperatorReset, "explicit operator reset requires enabled naming" );
	data.Files[path] = """{"AllowOperatorReset":1}""";
	Check( !names.TryReload( out _ ) && names.AllowOperatorReset, "nonboolean reset edit retains enabled policy" );
	var labels = Enumerable.Range( 0, 128 ).Select( i => $"Roy {(char)('A' + i / 26)}{(char)('a' + i % 26)}" ).ToArray();
	labels[0] = "Éloïse Marot";
	string Reserved( IEnumerable<string> entries ) => System.Text.Json.JsonSerializer.Serialize( new { Enabled = true, ReservedNames = entries } );
	data.Files[path] = Reserved( labels );
	Check( names.TryReload( out _ ) && names.IsReserved( "ÉLOÏSE MAROT" ) && names.IsReserved( labels[^1] ),
		"128 distinct reserved names match case-insensitively" );
	foreach ( var rejected in new[] { Reserved( labels.Append( "Extra Roy" ) ), Reserved( ["Ana Roy","aNA rOY"] ),
		Reserved( ["Ana Roy","Bad  Name"] ), Reserved( ["E\u0301loïse Marot"] ), """{"ReservedNames":null}""",
		"""{"ReservedNames":[],"ReservedNames":[]}""" } )
	{
		data.Files[path] = rejected;
		Check( !names.TryReload( out error ) && error != null && !error.Contains( "Ana Roy" )
			&& names.Enabled && names.IsReserved( "éloïse marot" ) && names.IsReserved( labels[^1] ) && !names.IsReserved( "Ana Roy" ),
			"invalid reservation replacement retains the entire previous policy" );
	}
	data.Files.Remove( path );
	Check( !names.TryReload( out _ ) && names.IsReserved( labels[^1] ), "missing replacement retains reservations" );
	data.Files[path] = """{"ReservedNames":[]}""";
	Check( names.TryReload( out _ ) && !names.IsReserved( labels[0] ) && !names.IsReserved( labels[^1] ), "explicit empty list releases reservations" );
	var titles = Enumerable.Range( 0, 128 ).Select( i => $"Title{(char)('A' + i / 26)}{(char)('a' + i % 26)}" ).ToArray();
	titles[0] = "Mayor";
	titles[1] = "Dr";
	string TitlePolicy( IEnumerable<string> entries ) => JsonSerializer.Serialize(
		new { Enabled = true, ReservedNames = new[] { "Ana Roy" }, ReservedTitles = entries } );
	data.Files[path] = TitlePolicy( titles );
	var titlePreview = CharacterNameConfig.Preview();
	Check( titlePreview.EndsWith( "ReservedTitles = 128" ) && !titlePreview.Contains( "Mayor" )
		&& !titlePreview.Contains( "Ana Roy" ) && !names.IsReserved( "Mayor" ), "title preview only reports counts" );
	Check( names.TryReload( out _ ) && names.IsReserved( "Mayor" ) && names.IsReserved( "MAYOR Lee" )
		&& names.IsReserved( "Dr Lee" ) && names.IsReserved( titles[^1] + " Lee" ) && names.IsReserved( "Ana Roy" )
		&& !names.IsReserved( "Lee Mayor" ) && !names.IsReserved( "Mayoral" ) && !names.IsReserved( "Mayor-Lee" )
		&& !names.IsReserved( "Ana Roy Lee" ), "only the first complete word matches a title and exact names stay exact" );
	foreach ( var badTitles in new[] { TitlePolicy( titles.Append( "Captain" ) ), TitlePolicy( ["Dr","DR"] ),
		TitlePolicy( ["Chief","City Clerk"] ), TitlePolicy( ["Chief","Bad-"] ), """{"ReservedTitles":null}""" } )
	{
		data.Files[path] = badTitles;
		Check( !names.TryReload( out _ ) && names.IsReserved( "Mayor Lee" ) && names.IsReserved( "Ana Roy" )
			&& !names.IsReserved( "Chief Lee" ), "invalid title replacement retains both reservation sets" );
	}
	data.Files[path] = TitlePolicy( [] );
	Check( names.TryReload( out _ ) && !names.IsReserved( "Mayor Lee" ) && names.IsReserved( "Ana Roy" ),
		"empty titles do not remove separately reserved names" );
	data.Files[path] = """{"RequireMultipleWords":true}""";
	Check( names.TryReload( out _ ) && !names.RequireMultipleWords, "disabled naming ignores stricter policy" );
	data.Files[path] = """{"Enabled":true}""";
	Check( names.TryReload( out _ ) && !names.RequireMultipleWords, "legacy enabled policy permits a single word" );
	Check( !CharacterNameConfig.HasMultipleWords( "Anne-Marie" ) && !CharacterNameConfig.HasMultipleWords( "O'Neil" )
		&& CharacterNameConfig.HasMultipleWords( "Anne-Marie Roy" ) && CharacterNameConfig.HasMultipleWords( "Éloïse Marot" )
		&& CharacterNameConfig.HasMultipleWords( "Ana De Roy" ), "spaces between letters separate name words" );
	data.Files[path] = """{"Enabled":true,"CooldownSeconds":0,"IdentifyRange":0,"HideFromIdentifyByDefault":true,"RequireMultipleWords":true}""";
	Check( names.TryReload( out _ ) && names.Enabled && names.RequireMultipleWords && names.HideFromIdentifyByDefault && names.CooldownSeconds == 0 && names.IdentifyRange == 0, "explicit instant rename with identification off" );
	foreach ( var invalid in new[] { """{"Enabled":false,"CooldownSeconds":3601}""", """{"IdentifyRange":321}""",
		"""{"RequireMultipleWords":"true"}""", """{"RequireMultipleWords":true,"RequireMultipleWords":false}""",
		"""{"RequireMultipleWords":false,"IdentifyRange":321}""", """{"HideFromIdentifyByDefault":"false"}""", """{"HideFromIdentifyByDefault":false,"HideFromIdentifyByDefault":true}""",
		"""{"Enabled":"false"}""", """{"Enabled":false,"\u0045nabled":true}""" } )
	{
		data.Files[path] = invalid;
		Check( !names.TryReload( out error ) && error?.Contains( path ) == true && names.Enabled
			&& names.RequireMultipleWords && names.HideFromIdentifyByDefault && names.CooldownSeconds == 0 && names.IdentifyRange == 0, "invalid name policy retains all accepted fields" );
	}
	data.Files.Remove( path );
	Check( !names.TryReload( out _ ) && names.Enabled && names.CooldownSeconds == 0,
		"deleting an accepted name policy cannot reset it" );
	data.Files[path] = "{}";
	Check( names.TryReload( out _ ) && !names.Enabled && !names.RequireMultipleWords && !names.HideFromIdentifyByDefault && names.CooldownSeconds == 60 && data.Writes == writes,
		"explicit name policy reset without storage writes" );
	data.Files.Remove( path );
}

{
	const string path = "darkrp/gestures.json";
	var gestures = new GestureConfig();
	var gestureIo = (data.Reads, data.Writes);
	Check( GestureConfig.Path == path && gestures.TryReload( out var error ) && error == null
		&& !gestures.Enabled && !gestures.AllowDice && gestures.CooldownSeconds == 5 && gestureIo == (data.Reads, data.Writes),
		"legacy installation without gesture policy defaults off" );
	data.Files[path] = """{"AllowDice":true}""";
	Check( gestures.TryReload( out _ ) && !gestures.AllowDice, "dice require enabled gestures" );
	data.Files[path] = """{"Enabled":true,"AllowDice":true,"CooldownSeconds":23}""";
	Check( gestures.TryReload( out _ ) && gestures.AllowDice, "dice require explicit opt-in" );
	foreach ( var invalid in new[] { """{"AllowDice":"true"}""", """{"AllowDice":1}""",
		"""{"AllowDice":null}""", """{"AllowDice":false,"AllowDice":true}""" } )
	{
		data.Files[path] = invalid;
		Check( !gestures.TryReload( out error ) && error?.Contains( path ) == true
			&& gestures.AllowDice && gestures.CooldownSeconds == 23, "invalid dice edit retains full policy " + invalid );
	}
	data.Files[path] = """{"Enabled":true,"CooldownSeconds":17}""";
	Check( gestures.TryReload( out _ ) && gestures.Enabled && !gestures.AllowDice && gestures.CooldownSeconds == 17,
		"opted-in gestures use operator cooldown" );
	data.Files[path] = """{"Enabled":true,"CooldownSeconds":17,"DisabledGestures":["shrug"]}""";
	Check( gestures.TryReload( out _ ) && !gestures.IsAllowed( "shrug" ) && gestures.IsAllowed( "bow" )
		&& gestures.IsAllowed( "clap" ) && !gestures.IsAllowed( "custom" ), "gesture opt-out applies only to exact IDs" );
	foreach ( var list in new[] { """["wave","wave"]""", """["Bow"]""", """["custom"]""", """[1]""", "false" } )
	{
		data.Files[path] = "{\"DisabledGestures\":" + list + "}";
		Check( !gestures.TryReload( out _ ) && !gestures.IsAllowed( "shrug" ) && gestures.IsAllowed( "wave" )
			&& gestures.CooldownSeconds == 17, "invalid disabled gesture list retains prior policy " + list );
	}
	foreach ( var invalid in new[] { """{"Enabled":false,"CooldownSeconds":0}""", """{"CooldownSeconds":61}""",
		"""{"Enabled":false,"AnimationPath":"custom"}""" } )
	{
		data.Files[path] = invalid;
		Check( !gestures.TryReload( out error ) && error?.Contains( path ) == true
			&& gestures.Enabled && gestures.CooldownSeconds == 17, "invalid gesture policy retains the pair" );
	}
	data.Files[path] = "{}";
	Check( gestures.TryReload( out _ ) && !gestures.Enabled && gestures.CooldownSeconds == 5
		&& gestureIo.Writes == data.Writes, "gesture reset restores disabled defaults without writes" );
	data.Files.Remove( path );
}

{
	const string path = "darkrp/activity.json";
	var rest = new RestConfig();
	Check( rest.TryReload( out _ ) && !rest.Enabled && rest.RestBenefitSeconds == 0, "missing rest benefit defaults off" );
	data.Files[RestConfig.Path] = """{"Enabled":true,"RestBenefitSeconds":300}""";
	Check( rest.TryReload( out _ ) && rest.Enabled && rest.RestBenefitSeconds == 300, "maximum rest benefit" );
	foreach ( var invalid in new[] { "-1", "301", "true", "1.5", "\"20\"", "1,\"RestBenefitSeconds\":2" } )
	{
		data.Files[RestConfig.Path] = "{\"RestBenefitSeconds\":" + invalid + "}";
		Check( !rest.TryReload( out _ ) && rest.Enabled && rest.RestBenefitSeconds == 300,
			"malformed rest duration retains active pair " + invalid );
	}
	data.Files[RestConfig.Path] = """{"Enabled":true}""";
	Check( rest.TryReload( out _ ) && rest.Enabled && rest.RestBenefitSeconds == 0, "omitted benefit resets to zero" );
	data.Files.Remove( RestConfig.Path );
	var activity = new ActivityConfig();
	var writes = data.Writes;
	Check( ActivityConfig.Path == path && activity.TryReload( out _ ) && !activity.Enabled
		&& activity.ReminderSeconds == 300, "absent activity policy never opts in" );
	data.Files[path] = """{"Enabled":true,"ReminderSeconds":59}""";
	Check( !activity.TryReload( out _ ) && !activity.Enabled && activity.ReminderSeconds == 300
		&& data.Writes == writes, "invalid reminder interval stays off without writing defaults" );
	data.Files.Remove( path );
}

{
	var tips = new TipConfig();
	Check( tips.TryReload( out _ ) && !tips.Enabled && tips.SuggestedAmount == 5 && tips.Range == 160,
		"missing tips policy defaults off" );
	foreach ( var amount in new[] { 1, 100, 0, 101 } )
	{
		data.Files[TipConfig.Path] = $$"""{"Enabled":true,"SuggestedAmount":{{amount}}}""";
		Check( tips.TryReload( out _ ) == (amount is 1 or 100) && tips.Enabled
			&& tips.SuggestedAmount == (amount == 1 ? 1 : 100), $"tip amount boundary and retention {amount}" );
	}
	data.Files.Remove( TipConfig.Path );
}

NeedsChecks.Run( Check );
CharacterRosterChecks.Run( Check );
if ( mapReports != null ) NeedsChecks.Compare( mapReports["Needs"].AsArray(), Check );
SandboxUiChecks.Run( Check );
PhysicsSafetyChecks.Run( Check );
BankConfigChecks.Run( Check );
JobLoadoutChecks.Run( Check );
ChangesNoticeChecks.Run( Check );
ChangesDeliveryChecks.Run( Check );
AddonReplacementChecks.Run( Check );
AddonSettingsChecks.Run( Check );
JobDoorChecks.Run( Check );
RecipeConfigChecks.Run( Check );

Console.WriteLine( $"PASS {checks} checks" );
}
