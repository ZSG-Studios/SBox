using DarkRPNext.Api;
using Sandbox.UI;

internal static class AddonUiChecks
{
	private delegate bool Register( string pack, string id, Func<Panel> factory, out IDisposable token, out string error );

	internal static void Run( Action<bool, string> check )
	{
		CheckRegistry( check, "tabs", Rp.Ui.MaxTabs,
			() => Rp.Ui.Tabs.Select( tab => (tab.Key, tab.Create) ).ToArray(),
			( string pack, string id, Func<Panel> factory, out IDisposable token, out string error ) =>
				Rp.Ui.TryRegisterTab( pack, id, "Fixture", "info", factory, out token, out error ) );
		CheckRegistry( check, "HUD elements", Rp.Ui.MaxHudElements,
			() => Rp.Ui.HudElements.Select( element => (element.Key, element.Create) ).ToArray(),
			( string pack, string id, Func<Panel> factory, out IDisposable token, out string error ) =>
				Rp.Ui.TryRegisterHudElement( pack, id, HudAnchor.Left, factory, out token, out error ) );
	}

	private static void CheckRegistry( Action<bool, string> check, string label, int limit,
		Func<(string Key, Func<Panel> Create)[]> snapshot, Register register )
	{
		const string pack = "fixture_ui";
		var originalKeys = snapshot().Select( entry => entry.Key ).ToArray();
		var tokens = new List<IDisposable>();
		var changes = 0;
		var attempts = 0;
		var panel = new Panel();
		void Changed() => changes++;
		Panel Factory() => ++attempts == 1 ? throw new InvalidOperationException( "fixture failure" ) : panel;
		IDisposable Add( string id, Func<Panel> factory )
		{
			var accepted = register( pack, id, factory, out var token, out var error );
			if ( token is not null ) tokens.Add( token );
			check( accepted && token is not null && error is null, $"{label} accept {id}" );
			return token;
		}
		void Reject( string candidatePack, string id )
		{
			var before = changes;
			var keys = snapshot().Select( entry => entry.Key ).ToArray();
			var accepted = register( candidatePack, id, () => panel, out var token, out var error );
			if ( token is not null ) tokens.Add( token );
			check( !accepted && token is null && !string.IsNullOrEmpty( error ) && changes == before
				&& snapshot().Select( entry => entry.Key ).SequenceEqual( keys ), $"{label} reject {candidatePack}.{id} without a change" );
		}

		void BrokenListener() => throw new InvalidOperationException( nameof( BrokenListener ) );
		Rp.Ui.Changed += BrokenListener;
		Rp.Ui.Changed += Changed;
		try
		{
			var first = Add( "z_first", Factory );
			Add( "a_second", () => panel );
			check( changes == 2, $"{label} notify later subscribers when an earlier listener throws" );
			Rp.Ui.Changed -= BrokenListener;
			var entries = snapshot();
			check( changes == 2 && attempts == 0
				&& entries.Select( entry => entry.Key ).SequenceEqual( originalKeys.Concat( [$"{pack}.z_first", $"{pack}.a_second"] ) ),
				$"{label} keep registration order and defer factory calls" );

			foreach ( var (candidatePack, id) in new[] { ("drn", "valid"), ("darkrp", "valid"), ("sandbox", "valid"),
				("Bad", "valid"), (pack, "1invalid"), (pack, "bad.id"), (pack, new string( 'a', 33 )), (pack, "z_first") } )
				Reject( candidatePack, id );

			var entry = entries.Single( item => item.Key == $"{pack}.z_first" );
			check( AddonUiRegistry.TryCreate( entry.Key, entry.Create ) is null && attempts == 1 && changes == 2
				&& snapshot().Any( item => item.Key == entry.Key ), $"{label} keep the registration after a factory failure" );
			check( ReferenceEquals( AddonUiRegistry.TryCreate( entry.Key, entry.Create ), panel ) && attempts == 2 && changes == 2,
				$"{label} can retry the same factory" );

			var capacity = limit - originalKeys.Length;
			for ( var index = 2; index < capacity; index++ ) Add( $"slot_{index}", () => panel );
			check( snapshot().Length == limit && changes == capacity, $"{label} fill the full capacity" );
			Reject( pack, "overflow" );

			first.Dispose();
			first.Dispose();
			check( changes == capacity + 1 && snapshot().Length == limit - 1
				&& snapshot().All( item => item.Key != entry.Key ), $"{label} disposal frees one slot exactly once" );
			Add( "z_first", () => panel );
			first.Dispose();
			check( changes == capacity + 2 && snapshot().Length == limit && snapshot()[^1].Key == entry.Key,
				$"{label} re-registration goes last and survives disposal of the old token" );
		}
		finally
		{
			Rp.Ui.Changed -= BrokenListener;
			Rp.Ui.Changed -= Changed;
			foreach ( var token in tokens ) token.Dispose();
		}
		check( snapshot().Select( item => item.Key ).SequenceEqual( originalKeys ), $"{label} restore the original registry" );
	}
}
