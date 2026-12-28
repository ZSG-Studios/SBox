using System.Text.Json;

namespace DarkRPNext;

public enum OwnedVehicleKind : byte
{
	/// <summary>The account now owns this car (a dealer sale or an admin grant).</summary>
	Grant = 1,
	/// <summary>The account no longer owns this car.</summary>
	Revoke = 2,
}

/// <summary>One create-only row: <c>drn_vehicles/&lt;account&gt;/&lt;seq&gt;.json</c>. Rows are never rewritten.</summary>
public sealed record OwnedVehicleRow( int Version, long Seq, OwnedVehicleKind Kind, Guid Car, string Model, Guid Receipt,
	long Actor, long Unix )
{
	internal const int CurrentVersion = 1;
}

internal enum OwnedVehicleResult { Applied, Repeated, Refused, Full, Failed }

/// <summary>
/// The cars one account owns, replayed from its journal. Each change is one create-only row keyed by a receipt, so
/// a retried grant never adds a second car. Whether a car is out or stored is not saved: after a restart every owned
/// car is in the garage. Host and game thread only.
/// </summary>
internal sealed class OwnedVehicleBook
{
	internal const string Root = "drn_vehicles";
	private static readonly JsonSerializerOptions options = new() { WriteIndented = false };

	private readonly long account;
	private readonly Dictionary<Guid, string> cars = new();
	private readonly HashSet<Guid> receipts = new();
	private long seq;

	internal bool Ready { get; private set; }

	internal OwnedVehicleBook( long account ) => this.account = account;

	private string Folder => $"{Root}/{account}";
	private string PathFor( long n ) => $"{Folder}/{n:D10}.json";

	/// <summary>Owned cars by id, oldest first.</summary>
	internal IReadOnlyDictionary<Guid, string> Cars => cars;

	private bool Apply( OwnedVehicleRow row )
	{
		if ( row is null || row.Version != OwnedVehicleRow.CurrentVersion || row.Receipt == Guid.Empty || row.Car == Guid.Empty
			|| receipts.Contains( row.Receipt ) ) return false;
		switch ( row.Kind )
		{
			case OwnedVehicleKind.Grant when !cars.ContainsKey( row.Car ) && AddonMetadata.ValidId( row.Model ):
				cars[row.Car] = row.Model;
				break;
			case OwnedVehicleKind.Revoke when cars.ContainsKey( row.Car ):
				cars.Remove( row.Car );
				break;
			default:
				return false;
		}
		receipts.Add( row.Receipt );
		seq = Math.Max( seq, row.Seq );
		return true;
	}

	/// <summary>Replay the journal. A malformed or conflicting row leaves the book not Ready rather than guessing.</summary>
	internal bool Load( out string error )
	{
		error = null;
		cars.Clear();
		receipts.Clear();
		seq = 0;
		Ready = false;
		try
		{
			if ( FileSystem.Data.DirectoryExists( Folder ) )
			{
				foreach ( var file in FileSystem.Data.FindFile( Folder, "*.json" ).OrderBy( x => x, StringComparer.Ordinal ).ToArray() )
				{
					var row = JsonSerializer.Deserialize<OwnedVehicleRow>( FileSystem.Data.ReadAllText( $"{Folder}/{file}" ) ?? "", options );
					if ( row is null || $"{row.Seq:D10}.json" != file || !Apply( row ) )
					{
						error = $"{Folder}/{file} is malformed or conflicts with earlier rows";
						return false;
					}
				}
			}
			Ready = true;
			return true;
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return false;
		}
	}

	/// <summary>Write one create-only row, then apply it. A storage error leaves the book not Ready until it reloads.</summary>
	internal OwnedVehicleResult Append( OwnedVehicleKind kind, Guid car, string model, Guid receipt, long actor, int limit )
	{
		if ( !Ready ) return OwnedVehicleResult.Failed;
		if ( receipts.Contains( receipt ) ) return OwnedVehicleResult.Repeated;
		var valid = receipt != Guid.Empty && car != Guid.Empty && kind switch
		{
			OwnedVehicleKind.Grant => !cars.ContainsKey( car ) && AddonMetadata.ValidId( model ),
			OwnedVehicleKind.Revoke => cars.ContainsKey( car ),
			_ => false,
		};
		if ( !valid ) return OwnedVehicleResult.Refused;
		if ( kind == OwnedVehicleKind.Grant && cars.Count >= limit ) return OwnedVehicleResult.Full;
		var row = new OwnedVehicleRow( OwnedVehicleRow.CurrentVersion, seq + 1, kind, car, model ?? "", receipt, actor,
			DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		try
		{
			FileSystem.Data.CreateDirectory( Folder );
			var path = PathFor( row.Seq );
			if ( FileSystem.Data.FileExists( path ) ) { Ready = false; return OwnedVehicleResult.Failed; }
			FileSystem.Data.WriteAllText( path, JsonSerializer.Serialize( row, options ) );
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.garage] owned vehicle row for {account} not written: {error.Message}" );
			Ready = false;
			return OwnedVehicleResult.Failed;
		}
		Apply( row );
		return OwnedVehicleResult.Applied;
	}
}
