using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DarkRPNext;

static partial class JournalBenchmark
{
	// Keep the on-disk schema but remove OS caching and device latency from this comparison.
	private sealed class Storage : ProfileJournal
	{
		internal readonly Dictionary<string, Dictionary<string, string>> Data = new();
		internal Storage() { }
		internal Storage( Storage disk ) => Data = disk.Data;
		internal int Reads;
		internal Action<int> OnRead { get; set; }
		internal HashSet<string> ReadPaths;
		internal Func<IEnumerable<string>> Roster;
		internal int Listings;
		internal Action<int> OnList { get; set; }
		protected override IEnumerable<string> PropertyAccountDirectories() => Roster?.Invoke();
		protected override IEnumerable<string> Files( string directory )
		{
			Listings++;
			OnList?.Invoke( Listings );
			return Data.TryGetValue( directory, out var rows ) ? rows.Keys : [];
		}
		protected override string Read( string path )
		{
			Reads++;
			OnRead?.Invoke( Reads );
			ReadPaths?.Add( path );
			var split = path.LastIndexOf( '/' );
			return Data[path[..split]][path[(split + 1)..]];
		}
		protected override void Create( string path, byte[] contents )
		{
			var split = path.LastIndexOf( '/' );
			Data[path[..split]].Add( path[(split + 1)..], Encoding.UTF8.GetString( contents ) );
		}

		internal AccountPosition Credit( long account, int sequence, int balance, int credit )
		{
			var receipt = sequence == 0 ? Guid.Empty : Guid.NewGuid();
			var directory = $"drn_profiles/{account}";
			if ( !Data.ContainsKey( directory ) ) Data.Add( directory, new() );
			Data[directory].Add( $"{sequence}.json", JsonSerializer.Serialize( new
			{
				Version = 1, Account = account, Sequence = sequence, Receipt = receipt, Balance = balance, Credit = credit
			} ) );
			return new( account, sequence, balance, receipt );
		}

		internal void Seed( int size )
		{
			var a = Credit( 1, 0, 500, 500 );
			var b = Credit( 2, 0, 500, 500 );
			Data.Add( "drn_transfers", new() );
			for ( var i = 0; i < size; i++ )
			{
				a = Credit( 1, a.Sequence + 1, a.Balance + 2, 2 );
				b = Credit( 2, b.Sequence + 1, b.Balance + 2, 2 );
				var pair = Transfer.Plan( a, b, 1, Guid.NewGuid() );
				Data["drn_transfers"].Add( $"{i}.json", JsonSerializer.Serialize( new { Version = 1, Index = i, Pair = pair } ) );
				a = pair.Debit.After;
				b = pair.Credit.After;
			}
		}
	}

	internal static void Run()
	{
		Console.WriteLine( "N operation median_ms median_KiB reads decoded" );
		foreach ( var size in new[] { 8, 0, 32, 256, 1024 } )
		{
			var samples = new Dictionary<string, List<(double Time, double KiB, int Reads, int Decoded)>>();
			for ( var i = 0; i < 9; i++ )
			{
				var storage = new Storage();
				storage.Seed( size );
				var a = Guid.NewGuid();
				var b = Guid.NewGuid();
				var sessions = new Profiles( storage );
				void Measure( string name, Func<bool> operation )
				{
					var reads = storage.Reads;
					var decoded = storage.DecodedRows;
					var allocated = GC.GetAllocatedBytesForCurrentThread();
					var start = Stopwatch.GetTimestamp();
					if ( !operation() ) throw new Exception( name );
					var time = Stopwatch.GetElapsedTime( start ).TotalMilliseconds;
					var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
					if ( !samples.ContainsKey( name ) ) samples.Add( name, new() );
					samples[name].Add( (time, bytes / 1024d, storage.Reads - reads, storage.DecodedRows - decoded) );
				}
				Measure( "restart", () => sessions.Open( 1, a, 0 ) && sessions.Get( a ).Balance == 500 + size );
				Measure( "login", () => sessions.Open( 2, b, 0 ) && sessions.Get( b ).Balance == 500 + 3 * size );
				var receipt = Guid.NewGuid();
				Measure( "append", () => sessions.TryTransfer( a, b, 1, receipt ) );
				Measure( "repeat", () => sessions.TryTransfer( b, a, 1, Guid.NewGuid() ) );
				Measure( "retry", () => !sessions.TryTransfer( a, b, 1, receipt ) );
				if ( sessions.Get( a ).Balance != 500 + size || sessions.Get( b ).Balance != 500 + 3 * size )
					throw new Exception( "unbalanced benchmark" );
			}
			if ( size == 8 ) continue; // JIT warmup
			foreach ( var (name, sample) in samples )
				Console.WriteLine( $"{size} {name} {sample.OrderBy( s => s.Time ).ElementAt( 4 ).Time:F3} {sample.OrderBy( s => s.KiB ).ElementAt( 4 ).KiB:F1} {sample[4].Reads} {sample[4].Decoded}" );
		}
	}
}
