using System.Globalization;
using System.Text.Json;
using DarkRPNext;

/// <summary>
/// Host: the server owner's limits for the Buildkit tools Stack, Blueprint and Safeguard. They are kept in our own data
/// (<c>drn_addon_limits</c>) and saved at once when staff change one. The tools are scripts, which compiled code can't
/// name, so <c>Assets/drn/Server/DrnAddonLimitWriter.server.csx</c> asks here and writes the values into their policies.
/// A limit nobody set is never written: the add-on's own value stands.
/// </summary>
public static partial class DrnAddonLimits
{
	private enum Kind { Whole, Number, Switch }

	/// <summary><c>Rule</c> is Safeguard's own name for it, null for the other tools.</summary>
	private sealed record Limit( string Id, Kind Kind, double Min, double Max, string Rule = null );

	private sealed class Saved
	{
		public int Version { get; set; } = 1;
		public Dictionary<string, string> Limits { get; set; } = new();
	}

	// One row for the whole server. The store is keyed by account, and no Steam account is 1.
	private const long Row = 1;
	private const double Most = 1_000_000_000;
	private const int MaxText = 256;
	private const string ThrowCap = "safeguard.maxthrowspeed", FreezeAbove = "safeguard.freezethrowabove", Sharing = "safeguard.limit";

	private static readonly DrnRevisionStore store = new( "drn_addon_limits", "DRAL1", ".limits" );
	private static readonly Dictionary<string, Limit> catalog = Catalog();

	private static Dictionary<string, double> saved = new();
	// The add-on's own value, as it was before ours was written over it.
	private static readonly Dictionary<string, double> found = new();
	// Stack and Blueprint limits that hold our value now; Safeguard rules with the value they were given.
	private static readonly HashSet<string> written = new();
	private static readonly Dictionary<string, double> rules = new();
	private static readonly HashSet<string> logged = new();
	private static long revision;
	private static bool ready;
	private static double nextTry;
	private static int version = 1, appliedVersion;
	private static object appliedLedger, appliedSettings;

	private static Dictionary<string, Limit> Catalog()
	{
		var all = new List<Limit>
		{
			new( "stack.max_per_stack", Kind.Whole, 0, Most ),
			new( "stack.max_total_per_player", Kind.Whole, 0, Most ),
			new( "stack.max_total_server", Kind.Whole, 0, Most ),
			new( "stack.stacks_per_minute", Kind.Whole, 0, Most ),
			new( "blueprint.max_objects", Kind.Whole, 0, Most ),
			new( "blueprint.max_total_objects", Kind.Whole, 0, Most ),
			new( "blueprint.max_chars", Kind.Whole, 0, Most ),
			new( "blueprint.max_area_size", Kind.Number, 0, Most ),
			new( "blueprint.max_paste_distance", Kind.Number, 0, Most ),
			new( "blueprint.paste_cooldown", Kind.Number, 0, Most ),
			new( "blueprint.copy_cooldown", Kind.Number, 0, Most ),
			new( "blueprint.max_running_pastes", Kind.Whole, 0, Most ),
			new( "blueprint.max_packages", Kind.Whole, 0, Most ),
			new( "blueprint.original_position", Kind.Switch, 0, 1 ),
			new( "safeguard.picking", Kind.Switch, 0, 1, "LockPicking" )
		};
		all.AddRange( DrnSafeguardCatalog.Rules.Where( r => r.Key != "LockPicking" )
			.Select( r => new Limit( "safeguard." + r.Key.ToLowerInvariant(), r.IsSwitch ? Kind.Switch : Kind.Whole, r.Min, r.Max, r.Key ) ) );
		return all.ToDictionary( l => l.Id );
	}

	// ---- staff: the caller has checked the permission and records the change ----

	/// <summary>A limit staff may change: one we know that the running add-on has.</summary>
	internal static bool Offered( string id ) => id is not null && catalog.ContainsKey( id ) && found.ContainsKey( id );

	internal static DrnStaffAddonSettings View() => new( found.OrderBy( f => f.Key, StringComparer.Ordinal )
		.Select( f => new DrnStaffAddonSetting( f.Key, SavedText( f.Key ), Text( catalog[f.Key], f.Value ) ) ).ToArray() );

	/// <summary>Save one limit, or the add-on's default for an empty text. Nothing changes unless it is on disk.</summary>
	internal static bool TrySet( string id, string text, out string before, out string after, out string error )
	{
		before = after = error = null;
		if ( !Offered( id ) ) { error = "That setting can't be changed."; return false; }
		var limit = catalog[id];
		before = SavedText( id );
		var next = new Dictionary<string, double>( saved );
		text = text?.Trim() ?? "";
		if ( text.Length == 0 ) next.Remove( id );
		else if ( TryParse( limit, text, out var value ) ) next[id] = value;
		else { error = Range( limit ); return false; }

		double Then( string key ) => next.TryGetValue( key, out var v ) ? v : found.GetValueOrDefault( key );
		if ( id is ThrowCap or FreezeAbove && Then( FreezeAbove ) > 0 && Then( ThrowCap ) > Then( FreezeAbove ) )
		{
			error = "The freeze speed must be 0 or at least the speed cap.";
			return false;
		}

		if ( !ready ) { nextTry = 0; Load(); }
		if ( !ready || !Commit( next ) ) { error = "That couldn't be saved."; return false; }
		saved = next;
		version++;
		after = SavedText( id );
		return true;
	}

	// ---- the store ----

	/// <summary>Every frame, before the limits are read. Loads them once, and tries again while that fails.</summary>
	public static void Begin() => Load();

	private static void Load()
	{
		if ( ready || !Application.IsDedicatedServer || RealTime.NowDouble < nextTry ) return;
		nextTry = RealTime.NowDouble + 5;
		if ( !store.TryRead( Row, out var at, out var payload ) || (at > 0 && !TryDecode( payload, out _ )) )
		{
			LogOnce( "The saved add-on limits can't be read, so the add-ons keep their defaults. Nothing is overwritten." );
			return;
		}

		revision = at;
		Dictionary<string, string> texts;
		// Our own file, once there is one, always wins over the Extender's old value: staff may have changed a limit since.
		if ( at > 0 ) TryDecode( payload, out texts );
		else texts = OldValues();
		var usable = Usable( texts );
		if ( !Same( usable, saved ) ) { saved = usable; version++; }
		// Without an old value nothing is written, so an old value that turns up later can still be taken over.
		if ( at > 0 || texts.Count == 0 ) { ready = true; return; }
		// Another server may hold the data folder for some seconds after a quick restart. The values already count.
		if ( !Commit( saved ) ) { LogOnce( "The add-on limits from the old settings are in use but not saved yet; trying again." ); return; }
		ready = true;
		Log.Info( $"Add-on limits: took over {saved.Count} from the old settings, which stay as they were." );
	}

	private static bool Commit( Dictionary<string, double> limits )
	{
		var file = new Saved { Limits = limits.OrderBy( l => l.Key, StringComparer.Ordinal ).ToDictionary( l => l.Key, l => Text( catalog[l.Key], l.Value ) ) };
		if ( store.TryCommit( Row, revision, JsonSerializer.Serialize( file ), out var next ) ) { revision = next; return true; }
		// The write may or may not have reached the disk: read it again before the next one.
		ready = false;
		nextTry = 0;
		return false;
	}

	private static bool TryDecode( string payload, out Dictionary<string, string> texts )
	{
		texts = null;
		try
		{
			if ( JsonSerializer.Deserialize<Saved>( payload ) is { Version: 1, Limits: { } limits } ) texts = limits;
		}
		catch ( JsonException ) { }
		return texts is not null;
	}

	private static Dictionary<string, double> Usable( Dictionary<string, string> texts )
	{
		var usable = new Dictionary<string, double>();
		foreach ( var (id, text) in texts )
		{
			if ( !catalog.TryGetValue( id, out var limit ) ) continue;
			if ( TryParse( limit, text, out var value ) ) usable[id] = value;
			else LogOnce( $"Add-on limit {id}: '{(text?.Length > 40 ? text[..40] : text)}' can't be used, so the add-on's default stays. {Range( limit )}" );
		}
		return usable;
	}

	private static bool Same( Dictionary<string, double> a, Dictionary<string, double> b ) =>
		a.Count == b.Count && a.All( x => b.TryGetValue( x.Key, out var v ) && v == x.Value );

	// ---- values ----

	private static bool TryParse( Limit limit, string text, out double value )
	{
		value = 0;
		text = text?.Trim() ?? "";
		if ( text.Length is 0 or > MaxText ) return false;
		if ( limit.Kind == Kind.Switch )
		{
			switch ( text.ToLowerInvariant() )
			{
				case "1" or "true" or "on" or "yes": value = 1; return true;
				case "0" or "false" or "off" or "no": return true;
				default: return false;
			}
		}
		if ( !double.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) || !double.IsFinite( number )
			|| number < limit.Min || number > limit.Max ) return false;
		if ( limit.Kind == Kind.Whole && number != Math.Floor( number ) ) return false;
		// Exactly what the file will hold, so the value is the same after a restart.
		value = double.Parse( Text( limit, number ), CultureInfo.InvariantCulture );
		return true;
	}

	private static string Text( Limit limit, double value ) => limit.Kind == Kind.Number
		? value.ToString( "0.######", CultureInfo.InvariantCulture ) : ((long)value).ToString( CultureInfo.InvariantCulture );

	private static string SavedText( string id ) => saved.TryGetValue( id, out var value ) ? Text( catalog[id], value ) : null;

	private static string Range( Limit limit ) => limit.Kind == Kind.Switch ? "Use 1 for on or 0 for off."
		: $"Use a {(limit.Kind == Kind.Whole ? "whole number" : "number")} from {Text( limit, limit.Min )} to {Text( limit, limit.Max )}.";

	private static void LogOnce( string line )
	{
		if ( logged.Add( line ) ) Log.Warning( line );
	}

	// ---- Stack and Blueprint: asked every frame, because a script reload puts their own limits back ----

	/// <summary>What this limit should be now, given what the add-on has.</summary>
	public static int Next( string id, int current ) => (int)Pick( id, current );
	public static float Next( string id, float current ) => (float)Pick( id, current );
	public static bool Next( string id, bool current ) => Pick( id, current ? 1 : 0 ) != 0;

	private static double Pick( string id, double current )
	{
		if ( !catalog.ContainsKey( id ) ) return current;
		found.TryAdd( id, current );
		if ( saved.TryGetValue( id, out var value ) ) { written.Add( id ); return value; }
		return written.Remove( id ) ? found[id] : current;
	}

	// ---- Safeguard: written once per change, because staff may also change a rule until the next restart ----

	/// <summary>True once for each new ledger, reload of the server's settings (which puts its own rules back) and saved change.</summary>
	internal static bool Due( object ledger, object settings )
	{
		if ( !ReferenceEquals( ledger, appliedLedger ) )
		{
			rules.Clear();
			foreach ( var limit in catalog.Values ) if ( limit.Rule is not null ) found.Remove( limit.Id );
		}
		else if ( !ReferenceEquals( settings, appliedSettings ) ) rules.Clear();
		else if ( version == appliedVersion ) return false;
		(appliedLedger, appliedSettings, appliedVersion) = (ledger, settings, version);
		return true;
	}

	/// <summary>The rules to set, from Safeguard's current ones as key=value lines.</summary>
	public static List<KeyValuePair<string, int>> Rules( List<string> lines )
	{
		var now = new Dictionary<string, int>();
		foreach ( var line in lines )
		{
			var at = line.IndexOf( '=' );
			if ( at > 0 && int.TryParse( line[(at + 1)..], out var value ) ) now[line[..at]] = value;
		}
		var set = new List<KeyValuePair<string, int>>();
		foreach ( var limit in catalog.Values )
		{
			if ( limit.Rule is null || !now.TryGetValue( limit.Rule, out var current ) ) continue;
			found.TryAdd( limit.Id, current );
			var ours = rules.TryGetValue( limit.Id, out var given );
			if ( !saved.TryGetValue( limit.Id, out var value ) )
			{
				if ( ours ) set.Add( new( limit.Rule, (int)found[limit.Id] ) );
			}
			// 0 before ours was written: the server's settings turned sharing off, and that wins.
			else if ( limit.Id == Sharing && !ours && current == 0 && value > 0 )
				LogOnce( $"Add-on limit {limit.Id} is not used while prop sharing is off in the server settings." );
			else if ( !ours || given != value ) set.Add( new( limit.Rule, (int)value ) );
		}
		return set;
	}

	/// <summary>Safeguard took this rule.</summary>
	public static void Written( KeyValuePair<string, int> rule )
	{
		var id = catalog.Values.First( l => l.Rule == rule.Key ).Id;
		if ( saved.ContainsKey( id ) ) rules[id] = rule.Value;
		else rules.Remove( id );
	}

	/// <summary>Safeguard refused these in every order, so its own values stay.</summary>
	public static void Refused( List<KeyValuePair<string, int>> refused )
	{
		foreach ( var (rule, value) in refused ) LogOnce( $"Safeguard refused the saved limit {rule} = {value}, so its own value stays." );
	}
}
