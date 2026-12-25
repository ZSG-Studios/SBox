using DarkRPNext;
using System.Text.Json;

/// <summary>
/// Processing (P-11): a player near a <see cref="DrnProcessingStation"/> asks the host to run a recipe. The host checks the
/// recipe, station, range, job and free units, takes the inputs once (journal version 9), and gives the output when the time
/// is up. Leaving the station, dying or cancelling refunds the inputs; a restart or disconnect refunds them on the next join.
/// The host answers the caller only, with <c>ProcessUpdate</c>.
/// </summary>
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>
	/// Processing news for the local player: request (the one that started it), stage, reason (None unless refused or
	/// interrupted), recipe id, output product, output units and seconds left (Started only).
	/// </summary>
	internal static event Action<Guid, DrnProcessStage, DrnProcessRefusal, string, string, int, float> ProcessUpdate;

	/// <summary>
	/// Answer to <see cref="RequestProcessStation"/> (Use on a station): request, station object id, reason (None when opened;
	/// Disabled, WrongStation when out of reach or not alive, Busy, Unavailable), station kind, every recipe that kind offers
	/// (job-gated ones included: <see cref="DrnRecipe.Jobs"/> says who may start them), and the player's running process if any
	/// (recipe id, "" when none, and seconds left).
	/// </summary>
	internal static event Action<Guid, Guid, DrnProcessRefusal, string, IReadOnlyList<DrnRecipe>, string, float> ProcessStationOpened;
#endif

	/// <summary>Start <paramref name="recipeId"/> at the station object <paramref name="station"/>. False when nothing was sent.</summary>
	public static bool RequestProcessStart( Guid request, string recipeId, Guid station )
	{
		if ( request == Guid.Empty || station == Guid.Empty || recipeId is not { Length: > 0 and <= 64 } || Current is not { } manager ) return false;
		manager.ProcessStartRequest( request, recipeId, station );
		return true;
	}

	/// <summary>Cancel the running process; its inputs come back. False when nothing was sent.</summary>
	public static bool RequestProcessCancel( Guid request )
	{
		if ( request == Guid.Empty || Current is not { } manager ) return false;
		manager.ProcessCancelRequest( request );
		return true;
	}

	/// <summary>Open the station object <paramref name="station"/> (Use on a <see cref="DrnProcessingStation"/> sends this).
	/// False when nothing was sent.</summary>
	public static bool RequestProcessStation( Guid request, Guid station )
	{
		if ( request == Guid.Empty || station == Guid.Empty || Current is not { } manager ) return false;
		manager.ProcessStationRequest( request, station );
		return true;
	}

	/// <summary>Most recipes one listing carries.</summary>
	internal const int ProcessRecipeListMax = 64;

	// Recipes on the wire: JSON of the records, capped.
	internal static string EncodeRecipes( IEnumerable<DrnRecipe> recipes ) =>
		JsonSerializer.Serialize( (recipes ?? []).Take( ProcessRecipeListMax ).ToList() );

	internal static IReadOnlyList<DrnRecipe> DecodeRecipes( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > 65536 ) return [];
		try
		{
			var list = JsonSerializer.Deserialize<List<DrnRecipe>>( json );
			return list is null ? [] : list.Where( x => x?.Id is not null && x.Inputs is not null ).Take( ProcessRecipeListMax ).ToList();
		}
		catch ( JsonException ) { return []; }
	}

	[Rpc.Host]
	private void ProcessStationRequest( Guid request, Guid station )
	{
#if SERVER
		HandleProcessStation( Rpc.Caller, request, station );
#else
		DevProcessStation( Rpc.Caller, request, station );
#endif
	}

	[Rpc.Host]
	private void ProcessStartRequest( Guid request, string recipeId, Guid station )
	{
#if SERVER
		HandleProcessStart( Rpc.Caller, request, recipeId, station );
#else
		DevProcessStart( Rpc.Caller, request, recipeId, station );
#endif
	}

	[Rpc.Host]
	private void ProcessCancelRequest( Guid request )
	{
#if SERVER
		HandleProcessCancel( Rpc.Caller, request );
#else
		DevProcessCancel( Rpc.Caller, request );
#endif
	}

#if !SERVER
	partial void DevProcessStart( Connection caller, Guid request, string recipeId, Guid stationId );
	partial void DevProcessCancel( Connection caller, Guid request );
	partial void DevProcessStation( Connection caller, Guid request, Guid station );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveProcessStation( Guid recipient, Guid request, Guid station, int code, string kind, string recipes,
		string running, float secondsLeft )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this )
			|| !Enum.IsDefined( (DrnProcessRefusal)code ) || !(secondsLeft >= 0) ) return;
		ProcessStationOpened?.Invoke( request, station, (DrnProcessRefusal)code, kind ?? "", DecodeRecipes( recipes ), running ?? "", secondsLeft );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveProcessUpdate( Guid recipient, Guid request, int stage, int code, string recipeId, string output, int quantity, float seconds )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) || !Enum.IsDefined( (DrnProcessStage)stage )
			|| !Enum.IsDefined( (DrnProcessRefusal)code ) || quantity is < 0 or > 64 || !(seconds >= 0) ) return;
		ProcessUpdate?.Invoke( request, (DrnProcessStage)stage, (DrnProcessRefusal)code, recipeId ?? "", output ?? "", quantity, seconds );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>What happened to a process. Values are sent; never renumber.</summary>
	public enum DrnProcessStage
	{
		/// <summary>The start or cancel was refused; nothing changed. The reason says why.</summary>
		Refused = 0,
		/// <summary>Inputs taken; the output comes in the given seconds if the player stays near the station.</summary>
		Started = 1,
		/// <summary>Done: the output is in the inventory.</summary>
		Finished = 2,
		/// <summary>Stopped (cancelled, left the station, died, station gone, or the server restarted): inputs given back.</summary>
		Refunded = 3,
	}

	/// <summary>Why the host refused or stopped a process. Values are sent; never renumber.</summary>
	public enum DrnProcessRefusal
	{
		None = 0,
		/// <summary>Processing (or inventory) is off on this server.</summary>
		Disabled = 1,
		/// <summary>No such recipe on this server.</summary>
		UnknownRecipe = 2,
		/// <summary>Not near a station of the kind this recipe needs.</summary>
		WrongStation = 3,
		/// <summary>This recipe is for other jobs.</summary>
		WrongJob = 4,
		/// <summary>Not enough free (unequipped) units of an input.</summary>
		MissingInputs = 5,
		/// <summary>A process is already running for this player, or the request came too fast.</summary>
		Busy = 6,
		/// <summary>Cancel asked with nothing running.</summary>
		NotRunning = 7,
		/// <summary>The player left the station, died or the station is gone (Refunded).</summary>
		Interrupted = 8,
		/// <summary>Cancelled by the player (Refunded).</summary>
		Cancelled = 9,
		/// <summary>Refunded on join: the server restarted or the player left while it ran.</summary>
		Recovered = 10,
		/// <summary>Not done for another reason (profile not ready, storage refused).</summary>
		Unavailable = 11,
		/// <summary>The output would pass the server's inventory limits.</summary>
		InventoryFull = 12,
	}
}
