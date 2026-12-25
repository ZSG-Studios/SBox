#if SANDBOX
using System;
using Sandbox;

namespace DarkRPNext
{
	internal sealed class DowntownGarageSignals : Component
	{
		private ButtonEntity held;
		// Who the current hold belongs to. The stock button passes a hold to its latest presser without a new edge.
		private Player holder;
#if SERVER
		// The stock button accepts a presser object. Require independent caller proof
		// for the same pawn, button and revision, in either network arrival order.
		// Confirmations are kept per pawn so two people pressing together cannot cancel each other.
		private readonly System.Collections.Generic.Dictionary<Player, double> confirmed = new();
		private Player pressed;
		private double pressedUntil;
		private ButtonEntity source;
		private int revision;
#endif

		[SignalInput.Bool( Id = nameof( GarageButton ) )]
		public void GarageButton( SignalEvent value )
		{
			// A held button repeats every tick. Look again only when somebody else has taken over the hold,
			// including from a player who left or died without releasing it.
			var takeover = !value.Pressed && value.Down && held is not null && !ReferenceEquals( holder, value.Instigator );
			if ( (!value.Pressed && !value.Released && !takeover) || !Bound( out var door, out var button, out var inward ) ) return;
			var wire = button.Pressed.Connections[0];
			if ( !button.IsPressed && !wire.DeliveredDown && value.Released )
			{
				held = null;
				holder = null;
#if SERVER
				pressed = null;
#endif
				return;
			}
			if ( !button.IsPressed || !wire.DeliveredDown || !value.Down ||
				value.Released || value.Analog != 1f || !ReferenceEquals( ControlContext.Player, value.Instigator ) ) return;
			held = button;
			var pawn = holder = value.Instigator;
			if ( !pawn.IsValid() ) return;
#if SERVER
			Pair( door, button, inward, pawn, pawn.Network.Owner, true );
#else
			if ( DrnDevSession.Active && ReferenceEquals( Player.FindLocalPlayer(), pawn ) &&
				Inside( pawn, button, inward ) && DowntownDoorUse.LocalPawnAims( button.GameObject ) )
				door.UseGarage( Connection.Local, this, pawn, button );
#endif
		}

		private bool Bound( out DowntownDoor door, out ButtonEntity button, out Vector3 inward )
		{
			door = null;
			button = null;
			inward = default;
			if ( !Networking.IsHost || !DowntownHost.Active || !Active || IsProxy || Scene != Game.ActiveScene ||
				Scene.IsEditor || Scene.Get<DowntownOverlay>() is not { } overlay ) return false;
			door = GameObject.GetComponent<DowntownDoor>();
			return door.IsValid() && door.JobDoorKey is ("downtown-roller001" or "downtown-roller002" or
				"downtown-roller003" or "downtown-roller008" or "downtown-roller009" or "downtown-roller010" or "downtown-roller011" or "downtown-roller012" or "downtown-roller013") &&
				overlay.TryGetGarageButton( door, out button, out inward ) &&
				ReferenceEquals( button.Pressed.Connections[0].Target, this ) &&
				button.Pressed.Connections[0].MidPips is { Count: 0 };
		}

		private static bool Inside( Player pawn, ButtonEntity button, Vector3 inward ) =>
			pawn.IsValid() && pawn.Active && pawn.Health > 0 && pawn.Scene == button.Scene &&
			pawn.Controller.IsValid() && pawn.Controller.Active && pawn.Controller.EnablePressing &&
			(pawn.WorldPosition - button.WorldPosition).Dot( inward ) > 0 &&
			(pawn.EyeTransform.Position - button.WorldPosition).Dot( inward ) > 0;

		internal bool Current( Connection caller, Player pawn, DowntownDoor expected, ButtonEntity sourceButton )
		{
			if ( !ReferenceEquals( held, sourceButton ) || !Bound( out var door, out var button, out var inward ) || !ReferenceEquals( expected, door ) ||
				!ReferenceEquals( sourceButton, button ) || !button.IsPressed || !button.Pressed.Connections[0].DeliveredDown ||
				!Inside( pawn, button, inward ) ) return false;
#if SERVER
			return GameManager.Current is { } manager && manager.Scene == Scene && manager.IsGaragePlayer( caller, pawn ) &&
				manager.AimsAtDowntownDoor( caller, button.GameObject );
#else
			return DrnDevSession.Active && ReferenceEquals( caller, Connection.Local ) &&
				ReferenceEquals( pawn, Player.FindLocalPlayer() ) && DowntownDoorUse.LocalPawnAims( button.GameObject );
#endif
		}

		[Rpc.Host]
		private void ConfirmGarageUse( Guid buttonId, int expectedRevision )
		{
#if SERVER
			var caller = Rpc.Caller;
			if ( caller is null || !Bound( out var door, out var button, out var inward ) ||
				button.GameObject.Id != buttonId || expectedRevision != door.Revision ||
				GameManager.Current is not { } manager || manager.Scene != Scene ||
				manager.GaragePlayer( caller ) is not { } pawn ) return;
			Pair( door, button, inward, pawn, caller, false );
#endif
		}

#if SERVER
		private void Pair( DowntownDoor door, ButtonEntity button, Vector3 inward, Player pawn, Connection caller, bool edge )
		{
			if ( !Inside( pawn, button, inward ) || GameManager.Current is not { } manager || manager.Scene != Scene ||
				!manager.IsGaragePlayer( caller, pawn ) || !manager.AimsAtDowntownDoor( caller, button.GameObject ) ) return;
			var now = RealTime.NowDouble;
			if ( revision != door.Revision || !ReferenceEquals( source, button ) )
			{
				source = button;
				revision = door.Revision;
				pressed = null;
				confirmed.Clear();
			}
			if ( edge )
			{
				if ( !confirmed.Remove( pawn, out var until ) || now > until )
				{
					pressed = pawn;
					pressedUntil = now + 0.35;
					return;
				}
			}
			else if ( !ReferenceEquals( pressed, pawn ) || now > pressedUntil )
			{
				confirmed[pawn] = now + 0.35;
				return;
			}
			pressed = null;
			door.UseGarage( caller, this, pawn, button );
		}
#else
		internal static void ConfirmLocalPress( Scene scene )
		{
			if ( Networking.IsHost || scene != Game.ActiveScene || !Input.Pressed( "Use" ) ) return;
			var pawn = Player.FindLocalPlayer();
			if ( !pawn.IsValid() || pawn.Scene != scene ) return;
			var eye = pawn.EyeTransform;
			var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110f )
				.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
			if ( !hit.Hit || hit.StartedSolid || !hit.GameObject.IsValid() ||
				hit.GameObject.GetComponent<ButtonEntity>()?.Pressed?.Connections is not { Count: 1 } wires ||
				wires[0] is not { Input: "GarageButton", Target: DowntownGarageSignals receiver } ||
				!receiver.IsValid() || receiver.GameObject.GetComponent<DowntownDoor>() is not { } door ) return;
			receiver.ConfirmGarageUse( hit.GameObject.Id, door.Revision );
		}
#endif
	}

#if !SERVER
	internal sealed class DowntownGarageInput : GameObjectSystem<DowntownGarageInput>
	{
		public DowntownGarageInput( Scene scene ) : base( scene )
		{
			if ( !scene.IsEditor )
				Listen( Stage.StartUpdate, -80, () => DowntownGarageSignals.ConfirmLocalPress( Scene ), "Downtown garage use" );
		}
	}
#endif

	internal sealed partial class DowntownDoor
	{
		internal void UseGarage( Connection caller, DowntownGarageSignals receiver, Player pawn, ButtonEntity button )
		{
			var revision = Revision;
			// A fitted Circuit device works beside the inside button. The lock still applies to both.
			if ( Scene.Get<DowntownOverlay>() is not { } overlay || !overlay.TryUseDoor( this, revision, target =>
				target == GameObject && Revision == revision && !IsMoving && !sealedShut && !cityDoor &&
				receiver.Current( caller, pawn, this, button ) ) ) return;
			// A verified press that a lock or job list stops gets the same reason and sound as a door handle.
			DrnDoorRefusal? refusal = !DrnJobDoors.Allows( Scene, caller, GameObject, out _ ) ? DrnDoorRefusal.JobOnly
				: !IsOpen && IsLocked && !Unlocked( caller ) ? DrnDoorRefusal.Locked
				: null;
			if ( refusal is { } reason )
			{
				Revision++;
				GameManager.SendDoorRefusal( caller, GameObject, reason );
				Feedback( 3 );
				return;
			}
			Move( caller );
		}
	}
}

#if SERVER
public sealed partial class GameManager
{
	internal Player GaragePlayer( Connection caller ) =>
		caller != null && caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller ) &&
		ProfileReady( caller ) ? FindLivePlayer( caller ) : null;

	internal bool IsGaragePlayer( Connection caller, Player pawn ) =>
		pawn.IsValid() && ReferenceEquals( pawn.Network.Owner, caller ) && ReferenceEquals( GaragePlayer( caller ), pawn );
}
#endif
#endif
