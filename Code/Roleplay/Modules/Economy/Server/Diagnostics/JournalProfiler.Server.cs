using System.Diagnostics;

namespace DarkRPNext;

// Only an explicit host harness creates a probe. Never attach this reader to live sessions.
internal sealed partial class JournalProfiler
{
	internal enum Outcome { Idle, Loaded, Missing, Failed }

	private sealed class Reader : ProfileJournal
	{
		internal long Reads { get; private set; }
		internal void ResetCount() => Reads = 0;

		protected override IEnumerable<string> Files( string directory ) =>
			FileSystem.Data.FindFile( directory, "*.json", false );

		protected override string Read( string path )
		{
			Reads++;
			return FileSystem.Data.ReadAllText( path );
		}

		protected override void Create( string path, byte[] contents ) =>
			throw new InvalidOperationException( "Journal profiling is read-only." );
	}

	private Reader reader = new();
	private readonly Stopwatch clock = Stopwatch.StartNew();
	private JournalProfiler() { }

	private static bool OnHost => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu;

	internal static JournalProfiler Start() => OnHost ? new JournalProfiler() : null;

	private Outcome Measure( long account, out long reads, out double elapsedMs )
	{
		reader.ResetCount();
		var start = clock.Elapsed;
		Outcome result;
		try
		{
			result = reader.Load( account ) is null ? Outcome.Missing : Outcome.Loaded;
		}
		catch ( Exception )
		{
			// Never forward storage exception text or reuse a partially replayed index.
			result = Outcome.Failed;
		}
		elapsedMs = (clock.Elapsed - start).TotalMilliseconds;
		reads = reader.Reads;
		if ( result == Outcome.Failed ) reader = new();
		return result;
	}
}
