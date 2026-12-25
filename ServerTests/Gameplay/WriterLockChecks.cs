using System.Reflection;
using DarkRPNext;

internal sealed partial class SamplerStorage
{
	internal int Writes;
	public void WriteAllText( string path, string text )
	{
		Writes++;
		Rows[path] = text;
	}
}

// One writer per installation (Server a67121c0, H1-08): the real DrnWriterLock against the suite's data folder stand-in.
internal static class WriterLockChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		var type = typeof(DrnWriterLock);
		var flags = BindingFlags.Static | BindingFlags.NonPublic;
		var self = (Guid)type.GetField( "instance", flags ).GetValue( null );
		void Reset()
		{
			foreach ( var name in new[] { "held", "refused" } ) type.GetField( name, flags ).SetValue( null, false );
			type.GetField( "blocked", flags ).SetValue( null, null );
			type.GetField( "nextBeat", flags ).SetValue( null, 0d );
			type.GetField( "nextRetry", flags ).SetValue( null, 0d );
			data.Rows.Remove( DrnWriterLock.Path );
			data.Writes = 0;
			data.Fail = false;
			data.OnRead = null;
			Log.Errors.Clear();
			Application.IsDedicatedServer = true;
			RealTime.NowDouble = 1000;
		}
		long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		string Claim( Guid owner, long at ) => $"{owner:N}|{at}";
		bool Mine() => data.Rows.TryGetValue( DrnWriterLock.Path, out var row ) && row.StartsWith( self.ToString( "N" ) + "|" );
		var other = Guid.NewGuid();
		var wasDedicated = Application.IsDedicatedServer;
		var wasNow = RealTime.NowDouble;
		try
		{
			Reset();
			Application.IsDedicatedServer = false;
			check( DrnWriterLock.TryHold( out var refusal ) && refusal == null && data.Writes == 0 && !data.Rows.ContainsKey( DrnWriterLock.Path ),
				"writer lock: off a dedicated host it always holds and writes nothing" );
			DrnWriterLock.Advance();
			check( data.Writes == 0, "writer lock: off a dedicated host Advance writes nothing" );

			Reset();
			check( DrnWriterLock.TryHold( out refusal ) && refusal == null && Mine() && data.Writes == 1 && !DrnWriterLock.Refused,
				"writer lock: a free data folder is claimed with this server's id and the time" );
			check( DrnWriterLock.TryHold( out _ ) && data.Writes == 1, "writer lock: a held claim is not rewritten by TryHold" );
			RealTime.NowDouble += DrnWriterLock.BeatSeconds - 0.5;
			DrnWriterLock.Advance();
			check( data.Writes == 1, "writer lock: no heartbeat before BeatSeconds" );
			RealTime.NowDouble += 1;
			DrnWriterLock.Advance();
			check( data.Writes == 2 && Mine(), "writer lock: heartbeat renews the claim every BeatSeconds" );
			data.Rows[DrnWriterLock.Path] = Claim( other, Now() );
			RealTime.NowDouble += DrnWriterLock.BeatSeconds;
			DrnWriterLock.Advance();
			check( DrnWriterLock.Refused && !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal && data.Writes == 2
				&& data.Rows[DrnWriterLock.Path] == Claim( other, long.Parse( data.Rows[DrnWriterLock.Path].Split( '|' )[1] ) ) && Log.Errors.Count == 1,
				"writer lock: a foreign id seen at the next beat stops this server's writes and keeps the other claim" );
			RealTime.NowDouble += 100;
			DrnWriterLock.Advance();
			check( DrnWriterLock.Refused && data.Writes == 2, "writer lock: Advance never reclaims while refused (only TryHold looks again)" );

			Reset();
			var fresh = Claim( other, Now() - 1000 );
			data.Rows[DrnWriterLock.Path] = fresh;
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal && DrnWriterLock.Refused
				&& data.Rows[DrnWriterLock.Path] == fresh && data.Writes == 0 && Log.Errors.Count == 1 && Log.Errors[0].Contains( other.ToString( "N" ) ),
				"writer lock: another server's fresh claim refuses every write, untouched, with one logged error" );
			var create = typeof(LocalStore).GetMethod( "Create", BindingFlags.Instance | BindingFlags.NonPublic );
			string thrown = null;
			try { create.Invoke( new LocalStore(), new object[] { "drn_profiles/1/1.json", new byte[] { 123, 125 } } ); }
			catch ( TargetInvocationException e ) { thrown = e.InnerException is InvalidOperationException ? e.InnerException.Message : "wrong " + e.InnerException; }
			check( thrown == DrnWriterLock.Refusal, "writer lock: LocalStore refuses a journal row before opening the file while refused" );

			// bd868bad: a refused server looks again at most once a second and takes over once the other claim is stale (a quick restart).
			var reads = data.Reads;
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal && data.Reads == reads,
				"writer lock: within a second of the last look a refused server does not read the claim again" );
			RealTime.NowDouble += 1;
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal && data.Rows[DrnWriterLock.Path] == fresh && data.Writes == 0,
				"writer lock: a second later the other claim is still fresh, so writes stay refused" );
			data.Rows[DrnWriterLock.Path] = Claim( other, Now() - (long)(DrnWriterLock.StaleSeconds * 1000) - 1000 );
			check( !DrnWriterLock.TryHold( out _ ), "writer lock: a stale claim is not taken within the same second" );
			RealTime.NowDouble += 1;
			check( DrnWriterLock.TryHold( out refusal ) && refusal == null && Mine() && !DrnWriterLock.Refused && Log.Infos.Any( i => i.Contains( "Writes resume." ) ),
				"writer lock: once the other claim is stale, the refused server takes over and writes resume" );

			Reset();
			data.Rows[DrnWriterLock.Path] = Claim( other, Now() - (long)(DrnWriterLock.StaleSeconds * 1000) - 1000 );
			check( DrnWriterLock.TryHold( out _ ) && Mine() && !DrnWriterLock.Refused, "writer lock: a stale claim (crashed server) is taken over" );

			Reset();
			data.Rows[DrnWriterLock.Path] = Claim( other, Now() + 60_000 );
			check( DrnWriterLock.TryHold( out _ ) && Mine(), "writer lock: a claim dated in the future is not fresh" );

			foreach ( var junk in new[] { "", "not a claim", $"{other:N}", $"{other:N}|soon", "x|1" } )
			{
				Reset();
				data.Rows[DrnWriterLock.Path] = junk;
				check( DrnWriterLock.TryHold( out _ ) && Mine(), "writer lock: an unreadable claim is taken over: " + (junk == "" ? "empty" : junk) );
			}

			Reset();
			data.Rows[DrnWriterLock.Path] = Claim( self, Now() );
			check( DrnWriterLock.TryHold( out _ ) && Mine(), "writer lock: this server's own fresh claim holds" );

			Reset();
			data.Rows[DrnWriterLock.Path] = Claim( other, Now() );
			data.Fail = true;
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal && DrnWriterLock.Refused,
				"writer lock: a claim that cannot be read back after writing refuses (fails closed)" );
			data.Fail = false;
			check( !DrnWriterLock.TryHold( out _ ), "writer lock: after a read fault it does not look again within the same second" );
			RealTime.NowDouble += 1;
			check( DrnWriterLock.TryHold( out refusal ) && refusal == null && Mine() && !DrnWriterLock.Refused,
				"writer lock: a read fault is not permanent: once its own claim reads back, writes resume (bd868bad)" );

			// A server that stops cleanly gives its claim up, so a quick restart is not refused.
			Reset();
			DrnWriterLock.TryHold( out _ );
			DrnWriterLock.Release();
			check( DrnWriterLock.Tenure == 0 && data.Rows[DrnWriterLock.Path] == Claim( self, 0 ),
				"writer lock: a clean stop leaves a claim any server can take at once" );
			check( DrnWriterLock.TryHold( out _ ) && Mine() && data.Rows[DrnWriterLock.Path] != Claim( self, 0 ),
				"writer lock: a write after the release claims the folder again" );
			fresh = Claim( other, Now() );
			data.Rows[DrnWriterLock.Path] = fresh;
			DrnWriterLock.Release();
			check( data.Rows[DrnWriterLock.Path] == fresh, "writer lock: a release never touches another server's claim" );

			// H1-09 (Server 6de4af61): a failed save-format check blocks every later write, before any other test, even off a dedicated host.
			Reset();
			DrnWriterLock.TryHold( out _ );
			DrnWriterLock.Block( "format refused" );
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == "format refused" && Log.Errors.Count == 1 && Log.Errors[0].Contains( "format refused" ),
				"writer lock: Block refuses a server that held the claim, with the given reason, logged" );
			Application.IsDedicatedServer = false;
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == "format refused", "writer lock: Block applies before the dedicated-host check" );
			Application.IsDedicatedServer = true;
			DrnWriterLock.Block( null );
			check( !DrnWriterLock.TryHold( out refusal ) && refusal == DrnWriterLock.Refusal, "writer lock: Block with no reason uses the standard refusal" );
			string blockedRow = null;
			try { create.Invoke( new LocalStore(), new object[] { "drn_profiles/1/1.json", new byte[] { 123, 125 } } ); }
			catch ( TargetInvocationException e ) { blockedRow = e.InnerException?.Message; }
			check( blockedRow == DrnWriterLock.Refusal, "writer lock: LocalStore refuses rows while blocked" );
		}
		finally
		{
			Reset();
			Application.IsDedicatedServer = wasDedicated;
			RealTime.NowDouble = wasNow;
		}
	}
}
