using System.Text.Json;

namespace DarkRPNext;

// Rooms and leases for one map, in two slot files written in turn: a save cut short leaves the other slot whole.
internal sealed class TenancyStore
{
	private sealed record Slot( int Version, long Sequence, DrnTenancyState State );

	private const string Root = "drn_tenancy";
	private readonly string map;
	private long sequence;

	internal TenancyStore( string map ) => this.map = map;

	private string PathFor( long slot ) => $"{Root}/{map}.{(slot % 2 == 0 ? "a" : "b")}.json";

	/// <summary>The newest readable state; a new one when nothing was ever saved; null when saved data cannot be read.</summary>
	internal DrnTenancyState Load()
	{
		Slot best = null;
		var found = false;
		for ( var i = 0; i < 2; i++ )
		{
			if ( !FileSystem.Data.FileExists( PathFor( i ) ) ) continue;
			found = true;
			try
			{
				var slot = JsonSerializer.Deserialize<Slot>( FileSystem.Data.ReadAllText( PathFor( i ) ) );
				if ( slot is { Version: 1, State: not null } && (best is null || slot.Sequence > best.Sequence) ) best = slot;
			}
			catch ( Exception error ) { Log.Warning( $"Tenancy file {PathFor( i )} unreadable. {error.Message}" ); }
		}
		// The very first save is slot b. Cut short, it is the only file, and nothing was ever stored.
		if ( best is null && !FileSystem.Data.FileExists( PathFor( 0 ) ) ) found = false;
		sequence = best?.Sequence ?? 0;
		return best?.State ?? (found ? null : new DrnTenancyState());
	}

	/// <summary>Put unreadable files aside as .bad, so rooms start empty. Titles and money are elsewhere and unchanged.</summary>
	internal void SetAside()
	{
		for ( var i = 0; i < 2; i++ )
		{
			if ( !FileSystem.Data.FileExists( PathFor( i ) ) ) continue;
			FileSystem.Data.WriteAllText( PathFor( i ) + ".bad", FileSystem.Data.ReadAllText( PathFor( i ) ) );
			FileSystem.Data.DeleteFile( PathFor( i ) );
		}
		sequence = 0;
	}

	internal bool Save( DrnTenancyState state )
	{
		try
		{
			if ( !DrnWriterLock.TryHold( out var refusal ) ) throw new InvalidOperationException( refusal );
			FileSystem.Data.CreateDirectory( Root );
			var next = sequence + 1;
			var text = JsonSerializer.Serialize( new Slot( 1, next, state ) );
			FileSystem.Data.WriteAllText( PathFor( next ), text );
			if ( FileSystem.Data.ReadAllText( PathFor( next ) ) != text ) throw new InvalidOperationException( "the file read back differently" );
			sequence = next;
			return true;
		}
		catch ( Exception error )
		{
			Log.Warning( $"Tenancy save failed. {error.Message}" );
			return false;
		}
	}
}
