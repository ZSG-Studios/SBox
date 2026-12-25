#if SANDBOX && SERVER
using System;
using Sandbox;
using DarkRPNext;

public static class DrnCircuitHost
{
	private static DowntownDoor Leaf( GameObject root ) =>
		DowntownHost.Active && Networking.IsHost && DrnCircuitPreview.Supported( root ) &&
		root.GetComponent<DowntownDoor>( true ) is { Active: true, IsProxy: false } door ? door : null;

	public static bool Open( GameObject root ) => Leaf( root )?.CircuitOpen ?? false;
	public static bool Locked( GameObject root ) => Leaf( root )?.IsLocked ?? true;
	public static bool Request( GameObject root, Connection caller, string action, bool commit, Action<Component> forget ) =>
		Leaf( root )?.CircuitRequest( caller, action, commit, forget ) == true;

	/// <summary>Handle one press on a property door's fitting. Circuit lets only the prop owner set a PIN, and the city holds
	/// that record, so it stands aside for this call. Circuit then asks <see cref="Request"/>, which goes by the title.</summary>
	public static void Press( GameObject root, Action handle )
	{
		var owner = Leaf( root ) is not null && DrnCityLock.IsCity( root ) ? root.GetComponent<Ownable>( true ) : null;
		var city = owner?.Owner;
		if ( city is null )
		{
			handle();
			return;
		}
		owner.Owner = null;
		try { handle(); }
		finally { if ( owner.IsValid() && owner.OwnedBy( Guid.Empty ) ) owner.Owner = city; }
	}

	/// <summary>Fit hardware to a property door. Circuit reads NotSaved as "being removed", but city doors carry it so that
	/// saves skip them. Lift it for this call only.</summary>
	public static void Fit( GameObject root, Action handle )
	{
		if ( Leaf( root ) is null || !root.Flags.Contains( GameObjectFlags.NotSaved ) )
		{
			handle();
			return;
		}
		root.Flags &= ~GameObjectFlags.NotSaved;
		try { handle(); }
		finally { if ( root.IsValid() ) root.Flags |= GameObjectFlags.NotSaved; }
	}
}

namespace DarkRPNext
{
	internal sealed partial class DowntownDoor
	{
		partial void LogKeypad( Connection caller, string action );
		private PropertySnapshot circuitTitle;
		private double nextCircuitCheck;
		internal bool CircuitOpen => IsOpen || IsMoving;

		// Retire only our exact attached component, never its host leaf. Circuit clears the PIN on disable.
		private bool CheckCircuitTitle( bool immediate = false )
		{
			if ( circuitTitle is null || !DowntownHost.Active || !Networking.IsHost || IsProxy ) return true;
			if ( !immediate && RealTime.NowDouble < nextCircuitCheck ) return true;
			nextCircuitCheck = RealTime.NowDouble + 0.5;
			var device = DrnCircuitPreview.Hardware( GameObject );
			// A retiring script can hide an attached device. Keep its tenure until we can verify it.
			if ( device is null && DrnCircuitPreview.HasHardware( GameObject ) ) return false;
			if ( !immediate && device is null )
			{
				circuitTitle = null;
				return true;
			}
			if (
				Scene != Game.ActiveScene || PropertyTitleLookup.Get( Scene ) is not { } lookup ||
				lookup.Lookup( GameObject, out var title ) != PropertyLookupStatus.Found ||
				title.Title is null || title.Door.DoorKey != JobDoorKey || title.Door.Group.GroupId != groupId ||
				ReferenceEquals( circuitTitle, title.Title ) ) return true;
			if ( SameTenure( title.Title, circuitTitle ) )
			{
				circuitTitle = title.Title;
				return true;
			}
			if ( !CurrentHardware( GameObject, device ) ) return false;
			circuitTitle = null;
			if ( device is not null ) RetireCircuit( device );
			return true;
		}

		// Several grants can change between two checks. A sale and buy-back takes at least two revisions and
		// starts again with no grants, so fewer revisions than that prove the owner never changed.
		private static bool SameTenure( PropertySnapshot next, PropertySnapshot last ) =>
			next.Key == last.Key && next.Owner == last.Owner && (next.Follows( last ) ||
				(next.Revision > last.Revision && next.Revision - last.Revision < 2 + next.Grants.Count));

		private void RetireCircuit( Component device )
		{
			device.Enabled = false;
			device.Destroy();
			if ( GameObject.Network.Active ) GameObject.Network.Refresh();
		}

		partial void RoomRights( Connection caller, ref bool canUse, ref bool canLock );

		// What the title allows, after room rentals: a let room answers to its tenant. Pass true to ask only "not let, or mine".
		// Room rights can turn false into true, so an owner-only check asks the title first and lets the room only take away.
		private bool RoomAllowsLock( Connection caller, bool allowed )
		{
			bool use = allowed, secure = allowed;
			RoomRights( caller, ref use, ref secure );
			return secure;
		}

		/// <summary>Only the live title owner. Co-owners, parties and staff do not own the fitting.</summary>
		internal bool CircuitOwner( Connection caller ) =>
			DowntownHost.Active && Networking.IsHost && !IsProxy && caller is { IsActive: true } &&
			ReferenceEquals( Connection.Find( caller.Id ), caller ) &&
			PropertyTitleLookup.Get( Scene ) is { } lookup &&
			lookup.Lookup( GameObject, out var title ) == PropertyLookupStatus.Found &&
			title.Title?.Owner is > 0 && title.Door.DoorKey == JobDoorKey && title.Door.Group.GroupId == groupId &&
			lookup.Check( caller, GameObject, title, PropertyAction.Lock ) == PropertyDecision.Owner && RoomAllowsLock( caller, true );

		/// <summary>Take the exact fitting off this leaf. The door keeps its own lock and position.</summary>
		internal bool RemoveCircuit( Connection caller )
		{
			if ( IsMoving || !CircuitOwner( caller ) || GameManager.Current is not { } manager || manager.Scene != Scene ||
				!manager.AimsAtDowntownDoor( caller, GameObject ) ||
				DrnCircuitPreview.Hardware( GameObject ) is not { } device ) return false;
			circuitTitle = null;
			RetireCircuit( device );
			return true;
		}

		private static bool CurrentHardware( GameObject target, Component expected ) =>
			expected is null ? !DrnCircuitPreview.HasHardware( target ) :
				ReferenceEquals( expected, DrnCircuitPreview.Hardware( target ) );

		internal bool CircuitRequest( Connection caller, string action, bool commit, Action<Component> forget )
		{
			if ( caller is null || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ||
				IsPublicHatch || !DrnCircuitPreview.Supported( GameObject ) || sealedShut || cityDoor || groupId is null || IsMoving || Revision is < 1 or int.MaxValue ||
				GameManager.Current is not { } manager || manager.Scene != Scene ||
				Scene.Get<DowntownOverlay>() is not { } overlay ||
				PropertyTitleLookup.Get( Scene ) is not { } lookup ||
				lookup.Lookup( GameObject, out var title ) != PropertyLookupStatus.Found ||
				title.Title?.Owner is not > 0 || title.Door.DoorKey != JobDoorKey ||
				title.Door.Group.GroupId != groupId || !DrnJobDoors.Allows( Scene, caller, GameObject, out _ ) )
				return false;

			if ( !CheckCircuitTitle( true ) ) return false;
			var part = DrnCircuitPreview.Hardware( GameObject );
			if ( part is null && DrnCircuitPreview.HasHardware( GameObject ) ) return false;
			var revision = Revision;
			// Validate the install before forgetting a PIN or adopting a new title.
			if ( !ReferenceEquals( circuitTitle, title.Title ) )
			{
				if ( action != "install" || !Current( GameObject ) ) return false;
				if ( part is not null )
				{
					if ( forget is null ) return false;
					forget( part );
				}
				circuitTitle = title.Title;
				return true;
			}

			bool Current( GameObject target )
			{
				if ( target != GameObject || revision != Revision || IsMoving ||
					!CurrentHardware( target, part ) ||
					!manager.AimsAtDowntownDoor( caller, target ) ) return false;
				if ( action == "install" )
					return !commit && !IsOpen && !IsLocked &&
						lookup.Check( caller, target, title, PropertyAction.Lock ) == PropertyDecision.Owner && RoomAllowsLock( caller, true ) &&
						CurrentHardware( target, part );
				if ( part is null ) return false;
				if ( action is "lock" or "unlock" )
					return !IsOpen && IsLocked == (action == "unlock") &&
						RoomAllowsLock( caller, lookup.Check( caller, target, title, PropertyAction.Lock ) is PropertyDecision.Owner or PropertyDecision.CoOwner );
				// Only the Buildkit binding sends this, after Circuit accepted a typed PIN from this caller.
				if ( action == "pin" ) return !IsOpen && IsLocked && RoomAllowsLock( caller, true );
				// Unlocked, it is like any other door: anyone may open or close it. Only the lock needs rights or the PIN.
				if ( IsLocked ) return false;
				return action == "use" ? !commit : IsOpen ? action == "close" : action is "push" or "pull" or "open";
			}
			if ( !commit ) return Current( GameObject );
			if ( !overlay.TryUseDoor( this, revision, Current ) ) return false;
			if ( action is "lock" or "unlock" or "pin" )
			{
				Revision++;
				IsLocked = action == "lock";
				LogKeypad( caller, action );
				Feedback( IsLocked ? 4 : 6 );
			}
			else Move( caller, pull: action == "pull" );
			return true;
		}
	}
}
#endif
