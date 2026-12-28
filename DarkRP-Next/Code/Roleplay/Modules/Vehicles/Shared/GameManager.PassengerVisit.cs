using System;
using Sandbox.Movement;

public sealed partial class GameManager
{
	// Display only. The HUD binds each fresh token to one uninterrupted local seat visit.
	internal const double PassengerVisitLifetime = 2;

#if !SERVER
	private sealed record PassengerProbe( Guid Request, Guid Pawn, Guid Root, Guid Part, Connection Viewer,
		Guid Recipient, long Account, Player Player, BaseChair Seat, GameObject VehicleRoot, double Sent );
	private PassengerProbe passengerProbe;

	/// <summary>Request, pawn, vehicle root, chair object, approved. Expire from send time, never receipt time.</summary>
	internal static event Action<Guid, Guid, Guid, Guid, bool> PassengerVisitReply;

	internal static void RequestPassengerVisit( Guid request, Guid pawn, Guid root, Guid seatPart )
	{
		var manager = Current;
		var now = RealTime.NowDouble;
		if ( manager is null || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ||
			!double.IsFinite( now ) || request == Guid.Empty || pawn == Guid.Empty || root == Guid.Empty ||
			seatPart == Guid.Empty || manager.passengerProbe?.Request == request ) return;
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() || !player.IsSeated || player.GameObject.Id != pawn ||
			!ReferenceEquals( player.Network.Owner, local ) ||
			player.GetComponentInParent<ISitTarget>( false ) is not BaseChair seat || !seat.IsValid() ||
			seat.GameObject.Id != seatPart || seat.GameObject.Root.Id != root ) return;
		manager.passengerProbe = new( request, pawn, root, seatPart, local, local.Id, local.SteamId.Value,
			player, seat, seat.GameObject.Root, now );
		manager.FetchPassengerVisit( request, pawn, root, seatPart );
	}
#endif

	[Rpc.Host]
	private void FetchPassengerVisit( Guid request, Guid pawn, Guid root, Guid seatPart )
	{
#if SERVER
		SendPassengerVisit( Rpc.Caller, request, pawn, root, seatPart );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePassengerVisit( Guid recipient, Guid request, Guid pawn, Guid root, Guid seatPart, bool approved )
	{
#if !SERVER
		if ( passengerProbe is not { } probe || request != probe.Request || recipient != probe.Recipient ||
			pawn != probe.Pawn || root != probe.Root || seatPart != probe.Part ) return;
		passengerProbe = null;
		var elapsed = RealTime.NowDouble - probe.Sent;
		if ( !(elapsed >= 0 && elapsed < PassengerVisitLifetime) || !HasLocalRecipient( recipient ) ||
			!ReferenceEquals( Connection.Local, probe.Viewer ) || probe.Viewer.SteamId.Value != probe.Account ||
			!probe.Player.IsValid() || !ReferenceEquals( Player.FindLocalPlayer(), probe.Player ) ||
			!ReferenceEquals( probe.Player.Network.Owner, probe.Viewer ) || probe.Player.GameObject.Id != pawn ||
			!probe.Player.IsSeated || !probe.Seat.IsValid() || !probe.Seat.Active || !probe.Seat.IsOccupied ||
			!ReferenceEquals( probe.Player.GetComponentInParent<ISitTarget>( false ), probe.Seat ) ||
			!ReferenceEquals( probe.Seat.GetOccupant()?.GetComponent<Player>(), probe.Player ) ||
			probe.Seat.GameObject.Id != seatPart || !probe.VehicleRoot.IsValid() || probe.VehicleRoot.Id != root ||
			!ReferenceEquals( probe.Seat.GameObject.Root, probe.VehicleRoot ) ) return;
		PassengerVisitReply?.Invoke( request, pawn, root, seatPart, approved );
#endif
	}
}
