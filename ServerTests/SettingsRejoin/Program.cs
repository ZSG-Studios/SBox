using Sandbox;
using DarkRPNext.Client;

// The editor run could not press Undo, Reset, a refused colour or rejoin on the Appearance page: the same steps on the
// draft behind those buttons, over a stand-in for the engine's cookie store.
var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }
var store = Game.Cookies.Store;
void Join( long id ) => Connection.Local = new Connection { SteamId = new SteamIdValue { Value = id } };
// Joining another account first makes the record be read from storage again.
void Rejoin() { Join( 76561198000000002 ); _ = DrnPlayerSettings.Saved; Join( 76561198000000001 ); }
string Saved( string id ) => DrnPlayerSettings.Saved.Get( id );
Join( 76561198000000001 );

var draft = DrnPlayerSettings.Begin( () => true );
Check( draft.Set( "appearance.compact", "on" ) && DrnPlayerSettings.Effective( "appearance.compact" ) == "on", "a change previews at once" );
DrnPlayerSettings.Cancel( draft );
Check( DrnPlayerSettings.Effective( "appearance.compact" ) == "off" && !store.Any(), "Discard leaves nothing behind" );

draft = DrnPlayerSettings.Begin( () => true );
draft.Set( "appearance.scale", "115" );
draft.Set( "appearance.highContrast", "on" );
Check( draft.Undo() && draft.Value( "appearance.highContrast" ) == "off" && draft.Value( "appearance.scale" ) == "115", "Undo takes back one step" );
Check( draft.Undo() && !draft.Dirty && !draft.CanUndo && !draft.Undo(), "Undo to the start leaves nothing to apply" );
Check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Unchanged && !store.Any(), "nothing is written for it" );

Check( !draft.Set( "crosshair.color", "brown" ) && !draft.Set( "appearance.scale", "999" ) && !draft.Dirty, "a colour or scale that is not offered is refused" );

draft.Set( "appearance.scale", "130" );
draft.Set( "crosshair.style", "weapon" );
draft.Set( "crosshair.color", "green" );
draft.Set( "crosshair.size", "150" );
draft.Set( "crosshair.opacity", "50" );
Check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved, "Apply saves" );
DrnPlayerSettings.Cancel( draft );
Rejoin();
Check( Saved( "appearance.scale" ) == "130" && Saved( "crosshair.style" ) == "weapon" && Saved( "crosshair.color" ) == "green"
	&& Saved( "crosshair.size" ) == "150" && Saved( "crosshair.opacity" ) == "50", "scale and crosshair come back after joining again" );

draft = DrnPlayerSettings.Begin( () => true );
draft.Reset( DrnSettingGroup.Appearance );
Check( draft.Value( "appearance.scale" ) == "100" && draft.Value( "crosshair.color" ) == "green", "Reset of one group leaves the others" );
Check( draft.Undo() && draft.Value( "appearance.scale" ) == "130" && !draft.Dirty, "Reset can be undone" );
draft.Reset( DrnSettingGroup.Appearance );
Check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved, "the reset applies" );
DrnPlayerSettings.Cancel( draft );
Rejoin();
Check( Saved( "appearance.scale" ) == "100" && Saved( "crosshair.color" ) == "green", "the reset is kept after joining again" );

Console.WriteLine( failures == 0 ? "SettingsRejoin passed" : $"SettingsRejoin: {failures} failed" );
return failures;

namespace Sandbox
{
	static class Game { public static readonly Cookies Cookies = new(); public static Scene ActiveScene = null; }
	sealed class Scene { }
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
