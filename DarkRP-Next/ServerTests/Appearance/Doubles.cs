// The engine's cookie store, local connection, clock and panels; nothing here decides anything.
using Sandbox;

namespace Sandbox
{
	static class Game { public static readonly Cookies Cookies = new(); }
	sealed class Cookies
	{
		public readonly Dictionary<string, string> Store = new();
		public T Get<T>( string key, T fallback ) => Store.TryGetValue( key, out var value ) ? (T)(object)value : fallback;
		public void Set<T>( string key, T value ) => Store[key] = (string)(object)value;
	}
	sealed class Connection { public static Connection Local; public SteamIdValue SteamId; }
	struct SteamIdValue { public long Value; }
	static class Log { public static void Warning( string text ) { } }
	static class RealTime { public static double NowDouble; }
}

namespace Sandbox.Utility
{
	static class Steam { public static SteamIdValue SteamId = default; }
}

namespace Sandbox.UI
{
	public sealed class StyleSheet
	{
		public string Css, Key;
		public static StyleSheet FromInline( string css, string key ) => new() { Css = css, Key = key };
	}
	public sealed class StyleSheets
	{
		public readonly List<StyleSheet> All = new();
		public void Add( StyleSheet s ) => All.Add( s );
		public void Remove( StyleSheet s ) => All.Remove( s );
	}
	public class Panel
	{
		public readonly HashSet<string> Classes = new();
		public readonly StyleSheets StyleSheet = new();
		public bool IsValid() => true;
		public void SetClass( string name, bool on ) { if ( on ) Classes.Add( name ); else Classes.Remove( name ); }
	}
}

namespace DarkRPNext.Client
{
	static class DrnItemTints
	{
		public static string Css( DrnTheme.Palette p, bool highContrast ) => "";
		public static string Alpha( string hex, string alpha ) => hex + alpha;
	}
	static class Appearance
	{
		public const int Original = 1;
		public static bool Valid( int preset ) => preset is > 0 and < 10;
	}
}
