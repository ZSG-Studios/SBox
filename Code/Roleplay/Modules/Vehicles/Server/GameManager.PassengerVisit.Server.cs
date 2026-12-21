#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using Sandbox.Movement;

namespace DarkRPNext
{
	internal sealed partial class GarageBindings
	{
		// The startup snapshot records the chair component and its exact GameObject, even for
		// unassigned scene cars. A shared hierarchy alone never proves passenger membership.
		internal bool AuthoredPassenger( FourWheelVehicle car, BaseChair seat, GameObject root, GameObject part )
		{
			if ( !CanReadGarageRoom || !ReferenceEquals( Get( Scene ), this ) ||
				!root.IsValid() || root.IsDestroyed || !ReferenceEquals( root.Root, root ) ||
				!part.IsValid() || part.IsDestroyed || !ReferenceEquals( part.Root, root ) ||
				!ReferenceEquals( Scene.Directory.FindByGuid( root.Id ), root ) ||
				!ReferenceEquals( Scene.Directory.FindByGuid( part.Id ), part ) ||
				!car.IsValid() || !car.Active || car.Scene != Scene || !ReferenceEquals( car.GameObject, root ) ||
				!ReferenceEquals( authored.GetValueOrDefault( root.Id ), car ) ||
				!authoredSeats.TryGetValue( root.Id, out var original ) ||
				!seat.IsValid() || !seat.Active || seat.Scene != Scene || !ReferenceEquals( seat.GameObject, part ) ||
				!car.Seat.IsValid() || !car.Seat.Active || ReferenceEquals( car.Seat, seat ) ||
				!ReferenceEquals( car.Seat.GameObject.Root, root ) ) return false;

			if ( assigned.TryGetValue( car, out var entry ) && (!ReferenceEquals( entry.DriverSeat, car.Seat ) ||
				!entry.Members.Any( member => ReferenceEquals( member, part ) )) ) return false;
			return original.Count( item => ReferenceEquals( item.Part, part ) ) == 1 &&
				original.Any( item => item.Active && !item.Driver && ReferenceEquals( item.Seat, seat ) &&
					ReferenceEquals( item.Part, part ) ) &&
				original.Any( item => item.Active && item.Driver && ReferenceEquals( item.Seat, car.Seat ) &&
					ReferenceEquals( item.Part, car.Seat.GameObject ) ) &&
				part.GetComponents<BaseChair>( true ).Count() == 1 &&
				root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1;
		}
	}
}

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Guid LastPassengerProbe;
		internal double NextPassengerProbe;
		internal readonly Queue<(Guid Request, double Until)> PassengerProbes = new();
	}

	private void SendPassengerVisit( Connection caller, Guid request, Guid pawn, Guid rootId, Guid seatPart )
	{
		var start = RealTime.NowDouble;
		if ( request == Guid.Empty || pawn == Guid.Empty || rootId == Guid.Empty || seatPart == Guid.Empty ||
			!double.IsFinite( start ) || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu ||
			caller is not { IsActive: true } || !ProfileReady( caller ) || caller.Id == Guid.Empty ||
			caller.SteamId.Value <= 0 || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ||
			!Connection.All.Contains( caller ) ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var session = sessions[recipient];
		if ( start < session.NextPassengerProbe || request == session.LastPassengerProbe ) return;
		// At most four live tokens at two probes per second. Reject interleaved replays too.
		while ( session.PassengerProbes.Count > 0 && session.PassengerProbes.Peek().Until <= start )
			session.PassengerProbes.Dequeue();
		if ( session.PassengerProbes.Any( item => item.Request == request ) ) return;
		session.PassengerProbes.Enqueue( (request, start + PassengerVisitLifetime) );
		session.NextPassengerProbe = start + 0.5;
		session.LastPassengerProbe = request;
		var settings = RpConfig.Current;
		var player = FindLivePlayer( caller );
		var bindings = GarageBindings.Get( Scene );
		if ( !player.IsValid() || player.GameObject.Id != pawn || !player.IsSeated ||
			player.GetComponentInParent<ISitTarget>( false ) is not BaseChair seat || !seat.IsValid() ) return;
		var part = seat.GameObject;
		var root = part.Root;
		if ( part.Id != seatPart || !root.IsValid() || root.Id != rootId ) return;
		var car = root.GetComponent<FourWheelVehicle>( true );
		bool CurrentVisit() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu &&
			caller.IsActive && caller.Id == recipient && caller.SteamId.Value == account &&
			ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller ) &&
			ProfileReady( caller ) && ReferenceEquals( sessions[recipient], session ) && session.LastPassengerProbe == request &&
			player.IsValid() && player.Active && player.Health > 0 && player.Scene == Scene && player.IsSeated &&
			player.Controller.IsValid() && player.Controller.Active && !player.GameObject.IsDestroyed &&
			ReferenceEquals( FindLivePlayer( caller ), player ) && player.GameObject.Id == pawn &&
			ReferenceEquals( player.Network.Owner, caller ) && IsCurrentPlayerData( player.PlayerData, caller ) &&
			seat.IsValid() && seat.Active && seat.IsOccupied && ReferenceEquals( seat.GameObject, part ) &&
			ReferenceEquals( player.GetComponentInParent<ISitTarget>( false ), seat ) &&
			ReferenceEquals( seat.GetOccupant()?.GetComponent<Player>(), player ) &&
			part.IsValid() && part.Id == seatPart && root.IsValid() && root.Id == rootId && ReferenceEquals( part.Root, root );
		bool Approved() => settings != null && ReferenceEquals( settings, RpConfig.Current ) &&
			settings.Enabled( "Characters" ) && settings.Enabled( "Vehicles" ) &&
			bindings != null && bindings.AuthoredPassenger( car, seat, root, part );

		if ( !CurrentVisit() ) return;
		var approved = Approved();
		using ( Rpc.FilterInclude( caller ) )
		{
			var elapsed = RealTime.NowDouble - start;
			if ( !(elapsed >= 0 && elapsed < PassengerVisitLifetime) || !CurrentVisit() ) return;
			ReceivePassengerVisit( recipient, request, pawn, rootId, seatPart, approved && Approved() );
		}
	}
}
#endif
