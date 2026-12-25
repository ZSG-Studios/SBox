using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox;

namespace DarkRPNext;

// What Sandbox does without telling the city's code: noclip and god mode are plain synced flags, seats are taken on
// the client, and cleanups are announced only to ICleanupEvents. Nothing here may change or stop any of it.
internal sealed partial class DrnAdminLog : ICleanupEvents
{
	private readonly Dictionary<long, (bool Noclip, bool God)> modes = new();
	private readonly Dictionary<long, (Guid Car, bool Driving, string Name, long Owner)> rides = new();

	/// <summary>Compare each player with what was last seen (twice a second).</summary>
	private void WatchWorld()
	{
		foreach ( var player in Scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || player.Network.Owner is not { } who ) continue;
			var id = IdOf( who );
			WatchModes( who, id, player );
			WatchRide( who, id, player );
		}
		// Someone who left is forgotten; a player between two bodies is not.
		var here = Connection.All.Select( IdOf ).ToHashSet();
		foreach ( var id in modes.Keys.Where( k => !here.Contains( k ) ).ToArray() ) modes.Remove( id );
		foreach ( var id in rides.Keys.Where( k => !here.Contains( k ) ).ToArray() ) rides.Remove( id );
	}

	private void WatchModes( Connection who, long id, Player player )
	{
		var now = (Noclip: player.IsNoclipping, God: player.PlayerData?.IsGodMode == true);
		var before = modes.GetValueOrDefault( id );
		modes[id] = now;
		if ( now.Noclip != before.Noclip )
			Write( DrnLogCategory.Command, now.Noclip ? "noclip on" : "noclip off", who, "", at: player.WorldPosition );
		if ( now.God != before.God )
			Write( DrnLogCategory.Command, now.God ? "god mode on" : "god mode off", who, "", at: player.WorldPosition );
	}

	private void WatchRide( Connection who, long id, Player player )
	{
		var car = player.GetComponentInParent<FourWheelVehicle>();
		var now = default( (Guid Car, bool Driving, string Name, long Owner) );
		if ( car.IsValid() )
		{
			var root = car.GameObject.Root;
			now = (root.Id, car.Seat.IsValid() && car.Seat.GetOccupant()?.GetComponent<Player>() == player, root.Name,
				GameManager.Current?.LoggedCarOwner( root ) ?? 0);
		}
		var before = rides.GetValueOrDefault( id );
		rides[id] = now;
		if ( now.Car == before.Car && now.Driving == before.Driving ) return;
		var seen = now.Car == Guid.Empty ? before : now;
		var action = now.Car == Guid.Empty ? "vehicle left" : now.Driving ? "driving vehicle" : "vehicle entered";
		Account( DrnLogCategory.Building, action, id, seen.Owner == id ? 0 : seen.Owner, seen.Name, player.WorldPosition );
	}

	void ICleanupEvents.OnCleaningUp( CleanupEvent e )
	{
		var actor = Rpc.Caller is { IsHost: false } caller ? caller : null;
		Write( DrnLogCategory.Building, "cleanup", actor,
			$"{(e.Client is null ? "whole map" : "one player's objects")}, {e.Objects?.Count ?? 0} objects", e.Client );
	}
}

internal sealed partial class DrnAdminLog
{
	private static readonly DrnLogForward forward = new();
	private RealTimeSince sinceForwardFault = 60;

	/// <summary>Job, health, armour and held weapon as the entry is made; null for someone without a body.</summary>
	private static string State( Connection who )
	{
		var player = who is null ? null : Player.FindForConnection( who );
		if ( !player.IsValid() ) return null;
		var weapon = player.GetComponent<PlayerInventory>()?.ActiveWeapon;
		// The server's own record: the copy on the player is for showing, not for trusting.
		var job = GameManager.Current?.LoggedJob( who );
		return $"{(string.IsNullOrEmpty( job ) ? "no job" : job)} · {player.Health:0} hp · {player.Armour:0} armor"
			+ (weapon.IsValid() ? $" · {weapon.GameObject.Name}" : "");
	}

	private void SendForwards()
	{
		while ( forward.Next( RealTime.NowDouble, out var url, out var content ) ) _ = Post( url, content );
	}

	private async Task Post( string url, string content )
	{
		try
		{
			// No mentions: names are in these posts, and a player must not be able to ping the whole Discord.
			var body = Http.CreateJsonContent( new { content, allowed_mentions = new { parse = Array.Empty<string>() } } );
			using var reply = await Http.RequestAsync( url, "POST", body );
			// A refused post (too many, or a deleted webhook) throws nothing.
			if ( !reply.IsSuccessStatusCode ) ForwardFault( $"status {(int)reply.StatusCode}" );
		}
		catch ( Exception e )
		{
			// The message of a failed request can hold the address, which is a secret.
			ForwardFault( e.GetType().Name );
		}
	}

	private void ForwardFault( string what )
	{
		if ( sinceForwardFault < 60 ) return;
		sinceForwardFault = 0;
		Log.Warning( $"[drn.logs] A Discord post was lost ({what})." );
	}
}
