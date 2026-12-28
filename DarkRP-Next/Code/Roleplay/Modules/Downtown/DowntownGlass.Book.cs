using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DarkRPNext;

internal enum WindowUpgrade { None, Mesh, Bulletproof }

/// <summary>Why the host refused a window upgrade. The client only ever receives this code.</summary>
internal enum WindowRefusal : byte { None, HasMesh, HasBulletproof, Changed, NotNow, OutOfReach, Blocked, Unavailable }

internal static class DowntownGlassRules
{
	/// <summary>Why <paramref name="kind"/> cannot be fitted to a pane that already has <paramref name="current"/>.</summary>
	internal static WindowRefusal Fitted( WindowUpgrade current, WindowUpgrade kind ) => (current, kind) switch
	{
		(WindowUpgrade.None, WindowUpgrade.Mesh or WindowUpgrade.Bulletproof) => WindowRefusal.None,
		(WindowUpgrade.Mesh, WindowUpgrade.Bulletproof) => WindowRefusal.None,
		(WindowUpgrade.Mesh, WindowUpgrade.Mesh) => WindowRefusal.HasMesh,
		(WindowUpgrade.Bulletproof, _) => WindowRefusal.HasBulletproof,
		_ => WindowRefusal.Unavailable
	};

	/// <summary>Short English text, or null for no refusal and for a code this build does not know.</summary>
	internal static string Text( WindowRefusal reason ) => reason switch
	{
		WindowRefusal.HasMesh => "This window already has wire mesh.",
		WindowRefusal.HasBulletproof => "This window is already bulletproof.",
		WindowRefusal.Changed => "The window just changed. Try again.",
		WindowRefusal.NotNow => "You can't fit a window right now.",
		WindowRefusal.OutOfReach => "Stand closer and look at the window.",
		WindowRefusal.Blocked => "Something is in the window opening.",
		WindowRefusal.Unavailable => "This window can't be upgraded.",
		_ => null
	};
}

/// <summary>
/// One map's fitted windows: {"KeepUpgrades": true, "Windows": {"downtown.window020": "Mesh"}}. Only the upgrade is kept;
/// a broken pane comes back whole. "KeepUpgrades": false restores and saves nothing. A file that cannot be read is left
/// untouched for the server owner to fix.
/// </summary>
internal sealed class DowntownGlassBook( Func<string> read, Action<string> write, Action<string> warn )
{
	private JsonObject root;
	private bool loaded;

	// Windows were once saved as downtown.dxglassNNN. Pane name (without "downtown.") to the old numbers whose pane
	// stood where it is now. Names only. Read on load; the file keeps its old entries, so an earlier build still finds them.
	private static readonly Dictionary<string, string> Former = new( StringComparer.Ordinal )
	{
		["recess215"] = "012", ["recess216"] = "013", ["recess217"] = "014", ["recess218"] = "015",
		["recess225"] = "028", ["recess230"] = "033", ["recess231"] = "034", ["recess232"] = "035",
		["recess233"] = "036", ["recess264"] = "077", ["recess265"] = "078", ["recess269"] = "082",
		["recess270"] = "083", ["recess271"] = "084", ["recess276"] = "096", ["recess277"] = "097",
		["recess280"] = "100", ["recess281"] = "101", ["recess282"] = "102", ["recess286"] = "106",
		["recess294"] = "114", ["recess295"] = "115", ["recess296"] = "116", ["recess297"] = "117",
		["recess298"] = "118", ["recess299"] = "119", ["recess300"] = "120", ["recess301"] = "121",
		["recess308"] = "128", ["recess309"] = "129", ["recess310"] = "130", ["recess311"] = "131",
		["recess326"] = "154", ["recess327"] = "155", ["recess328"] = "156", ["recess329"] = "157",
		["recess330"] = "159", ["recess331"] = "160", ["recess332"] = "161", ["recess336"] = "166",
		["recess337"] = "167", ["recess338"] = "168", ["recess341"] = "174", ["recess352"] = "016",
		["recess353"] = "022", ["recess354"] = "023", ["recess357"] = "148", ["recess358"] = "165",
		["recess359"] = "208", ["recess360"] = "209 210 211", ["recess361"] = "212 213 214", ["window007"] = "026",
		["window008"] = "025", ["window009"] = "024", ["window019"] = "169", ["window020"] = "170 171",
		["window026"] = "175", ["window031"] = "218", ["window032"] = "217", ["window033"] = "144",
		["window034"] = "145", ["window035"] = "146", ["window036"] = "147", ["window037"] = "090",
		["window038"] = "090", ["window039"] = "090", ["window040"] = "087", ["window041"] = "086",
		["window042"] = "085", ["window043"] = "085", ["window044"] = "085", ["window045"] = "091",
		["window046"] = "091", ["window047"] = "092", ["window048"] = "092", ["window054"] = "091",
		["window055"] = "092", ["window125"] = "169", ["window126"] = "169", ["window131"] = "203",
		["window132"] = "206", ["window133"] = "207", ["window134"] = "202", ["window135"] = "201",
		["window136"] = "188", ["window137"] = "197", ["window138"] = "198", ["window139"] = "199",
		["window140"] = "200", ["window141"] = "191", ["window142"] = "192", ["window143"] = "196",
		["window144"] = "195", ["window145"] = "095", ["window147"] = "042", ["window148"] = "043",
		["window149"] = "046", ["window150"] = "045", ["window151"] = "044", ["window152"] = "041",
		["window153"] = "040", ["window154"] = "065 073", ["window158"] = "153", ["window159"] = "176",
		["window160"] = "179", ["window165"] = "158", ["window166"] = "182", ["window167"] = "185",
		["window171"] = "103", ["window172"] = "205", ["window173"] = "204", ["window174"] = "203",
		["window175"] = "206", ["window176"] = "207", ["window177"] = "202", ["window178"] = "201",
		["window179"] = "188", ["window180"] = "197", ["window181"] = "198", ["window182"] = "189",
		["window183"] = "190", ["window184"] = "199", ["window185"] = "200", ["window186"] = "191",
		["window187"] = "192", ["window196"] = "205", ["window197"] = "204", ["window200"] = "196",
		["window201"] = "195", ["window202"] = "193", ["window203"] = "194", ["window204"] = "001",
		["window205"] = "002", ["window206"] = "003", ["window207"] = "004", ["window208"] = "005",
		["window209"] = "006", ["window210"] = "007", ["window211"] = "008", ["window212"] = "009",
		["window213"] = "010", ["window214"] = "011", ["window219"] = "017", ["window220"] = "018",
		["window221"] = "019", ["window222"] = "020", ["window223"] = "021", ["window224"] = "027",
		["window226"] = "029", ["window227"] = "030", ["window228"] = "031", ["window229"] = "032",
		["window234"] = "037", ["window235"] = "038", ["window236"] = "039", ["window238"] = "049",
		["window239"] = "050", ["window240"] = "051", ["window241"] = "052", ["window242"] = "053",
		["window243"] = "054", ["window244"] = "055", ["window245"] = "056", ["window246"] = "057",
		["window247"] = "058", ["window248"] = "059", ["window249"] = "060", ["window250"] = "061",
		["window251"] = "062", ["window252"] = "063", ["window253"] = "064", ["window254"] = "066",
		["window255"] = "067", ["window256"] = "068", ["window257"] = "069", ["window258"] = "070",
		["window259"] = "071", ["window260"] = "072", ["window261"] = "074", ["window262"] = "075",
		["window263"] = "076", ["window266"] = "079", ["window267"] = "080", ["window268"] = "081",
		["window272"] = "088", ["window273"] = "089", ["window274"] = "093", ["window275"] = "094",
		["window284"] = "104", ["window285"] = "105", ["window287"] = "107", ["window288"] = "108",
		["window289"] = "109", ["window290"] = "110", ["window291"] = "111", ["window292"] = "112",
		["window293"] = "113", ["window302"] = "122", ["window303"] = "123", ["window304"] = "124",
		["window305"] = "125", ["window306"] = "126", ["window307"] = "127", ["window312"] = "132",
		["window313"] = "133", ["window314"] = "136", ["window315"] = "137", ["window316"] = "138",
		["window317"] = "139", ["window318"] = "140", ["window319"] = "141", ["window320"] = "142",
		["window321"] = "143", ["window323"] = "150", ["window324"] = "151", ["window325"] = "152",
		["window333"] = "162", ["window334"] = "163", ["window335"] = "164", ["window339"] = "172",
		["window340"] = "173", ["window342"] = "177", ["window343"] = "178", ["window344"] = "180",
		["window345"] = "181", ["window346"] = "183", ["window347"] = "184", ["window348"] = "186",
		["window349"] = "187", ["window350"] = "215", ["window351"] = "216", ["window363"] = "047",
		["window364"] = "048", ["window365"] = "134", ["window366"] = "135", ["window367"] = "098",
		["window368"] = "098", ["window369"] = "099", ["window370"] = "099", ["window371"] = "149",
		["window372"] = "149", ["window373"] = "149", ["window374"] = "149", ["window375"] = "149",
		["window376"] = "149", ["window377"] = "149", ["window378"] = "149", ["window379"] = "149",
	};

	internal WindowUpgrade Get( string id )
	{
		if ( string.IsNullOrEmpty( id ) || !Load() || root["Windows"] is not JsonObject windows ) return WindowUpgrade.None;
		var best = Saved( windows, id );
		if ( !id.StartsWith( "downtown.", StringComparison.Ordinal ) || !Former.TryGetValue( id["downtown.".Length..], out var numbers ) ) return best;
		foreach ( var number in numbers.Split( ' ' ) )
			if ( Saved( windows, "downtown.dxglass" + number ) is var old && old > best ) best = old;
		return best;
	}

	private static WindowUpgrade Saved( JsonObject windows, string id ) =>
		windows[id] is JsonValue value && value.TryGetValue( out string name ) ? name switch
		{
			"Mesh" => WindowUpgrade.Mesh,
			"Bulletproof" => WindowUpgrade.Bulletproof,
			_ => WindowUpgrade.None
		} : WindowUpgrade.None;

	/// <summary>True when the upgrade is on disk.</summary>
	internal bool Set( string id, WindowUpgrade kind )
	{
		if ( string.IsNullOrEmpty( id ) || kind is not (WindowUpgrade.Mesh or WindowUpgrade.Bulletproof) || !Load() ) return false;
		if ( root["Windows"] is not JsonObject windows ) root["Windows"] = windows = new JsonObject();
		windows[id] = kind.ToString();
		try
		{
			write( root.ToJsonString( new JsonSerializerOptions { WriteIndented = true } ) );
			return true;
		}
		catch ( Exception e )
		{
			warn( $"Window upgrade not saved: {e.Message}" );
			return false;
		}
	}

	// Read once. A null read means there is no file yet.
	private bool Load()
	{
		if ( loaded ) return root is not null;
		loaded = true;
		try
		{
			var text = read();
			var parsed = text is null ? new JsonObject { ["KeepUpgrades"] = true } : JsonNode.Parse( text ) as JsonObject;
			if ( parsed is null || parsed["Windows"] is { } windows && windows is not JsonObject )
				throw new FormatException( "expected an object with a \"Windows\" object" );
			if ( parsed["KeepUpgrades"] is JsonValue keep && keep.TryGetValue( out bool kept ) && !kept ) return false;
			root = parsed;
		}
		catch ( Exception e )
		{
			warn( $"Saved window upgrades not used and not changed: {e.Message}" );
		}
		return root is not null;
	}
}
