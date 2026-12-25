// The real DrnPlayerSettings (client build) over a stand-in for the engine's cookie store and local connection:
// bindings are saved per account and come back after leaving and joining again (D-30, D-31, D-01, D-64).
using Sandbox;
using DarkRPNext.Client;

namespace Sandbox
{
	static class Game { public static readonly Cookies Cookies = new(); public static Scene ActiveScene; public static bool IsMainMenuVisible = false; }
	sealed class Cookies
	{
		public readonly Dictionary<string, string> Store = new();
		public T Get<T>( string key, T fallback ) => Store.TryGetValue( key, out var value ) ? (T)(object)value : fallback;
		public void Set<T>( string key, T value ) => Store[key] = (string)(object)value;
	}
	sealed class Connection { public static Connection Local; public SteamIdValue SteamId; }
	struct SteamIdValue { public long Value; }
	static class Log { public static void Warning( string text ) { } }
}

namespace Sandbox.Utility
{
	static class Steam { public static SteamIdValue SteamId = default; }
}

namespace DarkRPNext.Client
{
	static class Appearance
	{
		public const int Original = 1;
		public static bool Valid( int preset ) => preset is > 0 and < 10;
	}
}

static class SavedChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var store = Game.Cookies.Store;
		void Join( long id ) => Connection.Local = id == 0 ? null : new Connection { SteamId = new SteamIdValue { Value = id } };
		const long first = 76561198000000001, second = 76561198000000002;

		Join( first );
		check( DrnPlayerSettings.Chord( DrnControl.City ).Encode() == "M" && DrnPlayerSettings.Chord( DrnControl.PartyMenu ).IsOff
			&& DrnPlayerSettings.Chord( DrnControl.Inventory ).IsOff, "a new player: menu on M, the Party and Inventory keys off" );

		var draft = DrnPlayerSettings.Begin( () => true );
		check( draft.SetChord( DrnControl.City, new DrnChord( "K", false ) ) && draft.SetChord( DrnControl.PartyMenu, new DrnChord( "L", false ) )
			&& draft.SetChord( DrnControl.HotbarSlot1, new DrnChord( "Q", false ) ) && draft.SetChord( DrnControl.SpawnMenu, DrnChord.Off ), "rebinding, including slot 1 and Off" );
		check( DrnPlayerSettings.Chord( DrnControl.City ).Key == "K" && !store.Any(), "an open draft previews without writing" );
		check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved && store.ContainsKey( DrnPlayerSettings.Key( first ) ), "Apply writes the account's record" );
		DrnPlayerSettings.Cancel( draft );

		Join( second );
		check( DrnPlayerSettings.Chord( DrnControl.City ).Key == "M" && DrnPlayerSettings.Chord( DrnControl.PartyMenu ).IsOff, "another account keeps its own keys" );
		Join( 0 );
		check( DrnPlayerSettings.Saved == null && DrnPlayerSettings.Begin( () => true ) == null, "nobody joined: nothing to read or edit" );
		Join( first );
		check( DrnPlayerSettings.Chord( DrnControl.City ).Key == "K" && DrnPlayerSettings.Chord( DrnControl.PartyMenu ).Key == "L"
			&& DrnPlayerSettings.Chord( DrnControl.HotbarSlot1 ).Key == "Q" && DrnPlayerSettings.Chord( DrnControl.SpawnMenu ).IsOff, "joining again restores every binding" );

		draft = DrnPlayerSettings.Begin( () => true );
		draft.SetChord( DrnControl.PrivateReplies, new DrnChord( "K", false ) );
		var before = store[DrnPlayerSettings.Key( first )];
		check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Conflict && store[DrnPlayerSettings.Key( first )] == before, "two shortcuts on one key are refused and nothing is written" );
		draft.Reset( DrnSettingGroup.Controls );
		check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved && DrnPlayerSettings.Chord( DrnControl.City ).Key == "M"
			&& DrnPlayerSettings.Chord( DrnControl.HotbarSlot1 ).Key == "1", "reset all returns every key to its default" );
		DrnPlayerSettings.Cancel( draft );

		Join( second );
		store[DrnPlayerSettings.Key( second )] = "garbage";
		check( DrnPlayerSettings.NeedsRepair && DrnPlayerSettings.Chord( DrnControl.City ).Key == "M" && store[DrnPlayerSettings.Key( second )] == "garbage",
			"an unreadable record falls back to defaults and is left alone" );
		// Every shortcut, one at a time (C-09 Messages, D-12 Drop, U1-32): rebind to a free key, leave, join, read back.
		var stuck = new List<DrnControl>();
		var rebound = 0;
		foreach ( var control in Enum.GetValues<DrnControl>() )
		{
			if ( DrnControlCatalog.Find( control ) is not { } definition || DrnSettingsCatalog.Find( definition.SettingId ) is not { Editable: true } ) continue;
			store.Remove( DrnPlayerSettings.Key( first ) );
			Join( second ); // another account in between, so the record is read again
			Join( first );
			var edit = DrnPlayerSettings.Begin( () => true );
			var old = DrnPlayerSettings.Chord( control ).Encode();
			var chosen = DrnControlCatalog.Keys.SelectMany( key => new[] { new DrnChord( key, false ), new DrnChord( key, true ) } ).Select( c => c.Encode() )
				.FirstOrDefault( code => code != old && DrnChord.TryParse( code, out var chord ) && edit.SetChord( control, chord )
				&& DrnPlayerSettings.Chord( control ).Encode() == code
				&& DrnPlayerSettings.Apply( edit ) == DrnApplyResult.Saved );
			DrnPlayerSettings.Cancel( edit );
			Join( second );
			Join( first );
			if ( chosen != null && DrnPlayerSettings.Chord( control ).Encode() == chosen ) rebound++;
			else stuck.Add( control );
		}
		check( stuck.Count == 0 && rebound > 20, $"every shortcut can be rebound and is restored on join ({rebound}; not: {string.Join( ", ", stuck )})" );

		// U1-31: interface settings come back too.
		store.Remove( DrnPlayerSettings.Key( first ) );
		Join( second );
		_ = DrnPlayerSettings.Saved; // read the other account, so the next join reads again
		Join( first );
		var look = DrnPlayerSettings.Begin( () => true );
		var set = look.Set( "appearance.scale", "130" ) && look.Set( "appearance.highContrast", "on" ) && look.Set( "appearance.compact", "on" );
		var applied = DrnPlayerSettings.Apply( look );
		check( set && applied == DrnApplyResult.Saved, $"scale, contrast and compact apply (set {set}, {applied}, {string.Join( " ", look.Conflicts( null ).Select( c => c.Message ) )})" );
		DrnPlayerSettings.Cancel( look );
		Join( second );
		_ = DrnPlayerSettings.Saved;
		Join( first );
		check( DrnPlayerSettings.Saved.Get( "appearance.scale" ) == "130" && DrnPlayerSettings.Saved.Get( "appearance.highContrast" ) == "on"
			&& DrnPlayerSettings.Saved.Get( "appearance.compact" ) == "on", "joining again restores the interface settings" );

		var f4 = new Dictionary<DrnControl, DrnChord> { [DrnControl.City] = new DrnChord( "F4", false ) };
		check( DrnControlCatalog.FindConflicts( f4, null ) is [{ Kind: DrnConflictKind.ConsoleOnly, Blocking: false } hint] && hint.Message.Contains( "bind f4 rp_help" ),
			"F4 is never a game key: choosing it explains bind f4 rp_help" );
		Join( 0 );
	}
}
