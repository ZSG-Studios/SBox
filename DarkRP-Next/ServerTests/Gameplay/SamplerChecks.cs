using DarkRPNext;
using State = DarkRPNext.JournalSampler.State;

internal static class Application { internal static bool IsDedicatedServer = true; }
internal static class Game { internal static bool IsOnMenu; }
namespace Sandbox { }
internal static class FileSystem
{
	internal static SamplerStorage Data { get; } = new();
}

// Hand the real reader a snapshot seeded by the existing journal writer.
internal sealed partial class SamplerStorage
{
	internal readonly Dictionary<string,string> Rows = new();
	internal int Reads, Scans;
	internal bool Fail;
	internal Action OnRead;

	public IEnumerable<string> FindFile( string directory, string pattern, bool recursive )
	{
		if ( pattern != "*.json" || recursive ) throw new Exception( "unexpected journal scan" );
		Scans++;
		return Rows.Keys.Where( path => path.StartsWith( directory + "/" ) ).Select( path => path[(directory.Length + 1)..] );
	}
	public bool FileExists( string path ) => Rows.ContainsKey( path );
	public string ReadAllText( string path )
	{
		Reads++;
		OnRead?.Invoke();
		return Fail ? throw new IOException( "private-storage-sentinel" ) : Rows[path];
	}
}

internal static class SamplerChecks
{
	internal static void Run( Action<bool,string> check )
	{
		const long account = 88001122;
		var storage = FileSystem.Data;
		var journal = new TestJournal();
		check( new Profiles( journal ).Open( account, Guid.NewGuid(), 500 ) && journal.Data.Count == 1, "one-row sampler fixture" );
		foreach ( var pair in journal.Data ) storage.Rows.Add( pair.Key, pair.Value );
		JournalSampler Start( int pairs = 1 ) => JournalSampler.Start( account, pairs );
		void Closed( JournalSampler run, State expected )
		{
			var before = (storage.Reads, storage.Scans);
			run.Cancel();
			check( run.Tick( 1000 ) == expected && run.Summarize().Status == expected &&
				before == (storage.Reads, storage.Scans), "terminal sampler stays inert " + expected );
		}
		check( Start( 0 ) == null && Start( 65 ) == null && JournalSampler.Start( 0, 1 ) == null, "pair and account bounds" );
		Application.IsDedicatedServer = false;
		check( Start() == null, "no sampler outside dedicated host" );
		Application.IsDedicatedServer = true;
		Game.IsOnMenu = true;
		check( Start() == null, "menu sampler denied" );
		Game.IsOnMenu = false;
		var lost = Start();
		lost.Tick( 10 );
		Networking.IsHost = false;
		check( Start() == null && lost.Tick( 11 ) == State.Cancelled, "host loss cancels pending interval" );
		Networking.IsHost = true;
		Closed( lost, State.Cancelled );
		foreach ( var frames in new long[][] { [-1], [long.MaxValue], [5,5], [5,7], [5,6,8] } )
		{
			var skipped = Start();
			foreach ( var frame in frames ) skipped.Tick( frame );
			check( skipped.Summarize() is { Skipped: 1, Paired: 0, First: null, Repeats: null }, "skipped frame excludes unmatched idle" );
			Closed( skipped, State.Skipped );
		}
		check( storage.Reads == 0 && storage.Scans == 0, "invalid and idle-only trials perform no storage access" );
		var late = Start( 2 );
		for ( int i = 0; i < 7; i++ ) late.Tick( i );
		check( late.Tick( 8 ) == State.Skipped && late.Summarize() is { Skipped: 1, Paired: 1, Repeats: null },
			"missed read finish excludes in-flight sample and retains first pair" );
		Closed( late, State.Skipped );
		var cancelled = Start( 2 );
		for ( int i = 0; i < 5; i++ ) cancelled.Tick( i );
		cancelled.Cancel();
		check( cancelled.Summarize() is { Cancelled: 1, Paired: 1, First.TotalReads: 1, Repeats: null }, "cancel preserves finished pair only" );
		Closed( cancelled, State.Cancelled );
		var reentrant = Start();
		reentrant.Tick( 0 );
		reentrant.Tick( 1 );
		storage.OnRead = () => { reentrant.Tick( 3 ); reentrant.Cancel(); };
		check( reentrant.Tick( 2 ) == State.Cancelled && reentrant.Summarize().Paired == 0, "cancel during storage callback discards pending load" );
		storage.OnRead = null;
		Closed( reentrant, State.Cancelled );
		foreach ( var fail in new[] { false, true } )
		{
			storage.Fail = fail;
			var run = JournalSampler.Start( fail ? account : account + 1, 2 );
			for ( int i = 0; i < 4; i++ ) run.Tick( i );
			var summary = run.Summarize();
			check( summary.Paired == 0 && summary.First == null && summary.Repeats == null &&
				summary.Failed == (fail ? 1 : 0) && summary.Missing == (fail ? 0 : 1) &&
				!summary.ToString().Contains( "private-storage-sentinel" ), "failed and missing loads separate" );
			Closed( run, fail ? State.Failed : State.Missing );
		}
		storage.Fail = false;
		int start = storage.Reads;
		var full = Start( 64 );
		for ( int i = 0; i < 256; i++ )
		{
			var status = full.Tick( i );
			if ( storage.Reads - start != (i >= 2 ? 1 : 0) || (i < 255 && (status != State.Running || full.Summarize() != null)) )
				throw new Exception( "unexpected sampler work at tick " + i );
		}
		check( full.Summarize() is { Status: State.Completed, Paired: 64, First.TotalReads: 1,
			Repeats: { Pairs: 63, TotalReads: 0 }, Skipped: 0, Failed: 0, Missing: 0, Cancelled: 0 },
			"256 consecutive ticks: one cold first read, then 63 warm repeats that trust rows verified this session (D-78, 4c48a3c: the rolling verifier re-reads them instead)" );
		check( !full.Summarize().ToString().Contains( account.ToString() ), "aggregate excludes fixture account" );
		Closed( full, State.Completed );
		check( storage.Rows.SequenceEqual( journal.Data ), "all trials leave storage byte-for-byte unchanged" );
	}
}
