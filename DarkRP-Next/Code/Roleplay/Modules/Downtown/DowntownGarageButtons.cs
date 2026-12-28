#if SANDBOX
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownOverlay
{
	// Same world frame as DowntownSlides. The stock collider extends from local X=0 to X=8.
	// Each sits on the wall 20 units beside its opening, 48 over the floor, measured from the map's collision.
	[SkipHotload]
	private static readonly (string Id, Vector3 Anchor, Vector3 Inward)[] GarageSites =
	{
		("downtown.roller001", new( -2240, 432, 80 ), new( 0, -1, 0 )),
		("downtown.roller002", new( -5432, 2862, 48 ), new( 1, 0, 0 )),
		("downtown.roller003", new( -5432, 3282, 48 ), new( 1, 0, 0 )),
		("downtown.roller008", new( 1226, -1503.9f, 16 ), new( 0, -1, 0 )),
		("downtown.roller009", new( 1270, -1503.9f, 16 ), new( 0, -1, 0 )),
		("downtown.roller010", new( -4690, 6056, 48 ), new( 0, 1, 0 )),
		("downtown.roller011", new( -6920, 4900, 48 ), new( -1, 0, 0 )),
		("downtown.roller012", new( -3664, 5928, 48 ), new( 0, 1, 0 )),
		("downtown.roller013", new( -3184, 5928, 48 ), new( 0, 1, 0 ))
	};

	private readonly List<GameObject> garageRoots = new();
	private readonly Dictionary<DowntownDoor, (int Slot, ButtonEntity Button, DowntownGarageSignals Receiver, Vector3 Anchor, Vector3 Inward)> garageBindings = new();
	private MapInstance garageMap;

	private static DowntownGarageSignals GarageReceiver( GameObject root )
	{
		if ( !root.IsValid() || root.IsDestroyed || !root.Active ) return null;
		var receiver = root.GetComponent<DowntownGarageSignals>( true );
		return receiver.IsValid() && receiver.Active && !receiver.IsProxy && receiver.GameObject == root ? receiver : null;
	}

	partial void InstallGarageButtons( MapInstance map )
	{
		bool Current() => ReferenceEquals( bound, map ) && ReferenceEquals( CurrentMap(), map );
		if ( map is null || ReferenceEquals( garageMap, map ) || garageRoots.Count != 0 ||
			roots.Count != activeOpenings.Count || !Current() ) return;
		garageMap = map;
		try
		{
			foreach ( var site in GarageSites )
			{
				var slot = 0;
				while ( slot < activeOpenings.Count && activeOpenings[slot].Id != site.Id ) ++slot;
				if ( !verifiedLeaves.TryGetValue( slot, out var leaf ) || !leaf.Door.IsValid() ||
					!leaf.Door.Active || leaf.Door.IsProxy || leaf.Root != roots[slot] || leaf.Door.GameObject != leaf.Root )
					continue;

				var receiver = GarageReceiver( leaf.Root );
				if ( receiver is null ) break;
				var root = GameObject.Clone( "prefabs/drn/garage_button.prefab", new CloneConfig { StartEnabled = false } );
				if ( !root.IsValid() ) break;
				garageRoots.Add( root );
				if ( !Current() || root.Scene != Scene || root.GetComponent<ButtonEntity>( true ) is not { } button ||
					root.GetComponent<Rigidbody>( true ) is not { } body || !root.GetComponent<BoxCollider>( true ).IsValid() ) break;
				root.Name = $"{site.Id} inside button";
				root.Flags |= GameObjectFlags.NotSaved;
				root.WorldTransform = new Transform( site.Anchor, Rotation.LookAt( site.Inward, Vector3.Up ) );
				body.MotionEnabled = false;
				button.Mode = ButtonMode.Hold;
				button.Pressed = new SignalOutput { Connections = { new SignalConnection { Target = receiver, Input = "GarageButton" } } };
				if ( !root.NetworkSpawn( true, null ) || !Current() || !root.IsValid() || !button.IsValid() || !button.Active ||
					!ReferenceEquals( GarageReceiver( leaf.Root ), receiver ) ) break;
				root.Network.SetOwnerTransfer( OwnerTransfer.Fixed );
				garageBindings.Add( leaf.Door, (slot, button, receiver, site.Anchor, site.Inward) );
			}
			if ( garageBindings.Count == GarageSites.Length && Current() ) return;
		}
		catch ( Exception ex )
		{
			Log.Warning( $"Downtown garage button installation failed: {ex.Message}" );
		}

		// A bad prefab or interrupted spawn must not roll back the openings or retry every frame.
		RemoveGarageButtons();
		if ( Current() )
		{
			garageMap = map;
			WarnOnce( "Downtown garage buttons unavailable. Check the nine vertical rollers and garage button prefab." );
		}
	}

	internal bool TryGetGarageButton( DowntownDoor door, out ButtonEntity button, out Vector3 inward )
	{
		button = null;
		inward = default;
		if ( disposed || updating || removing || !garageMap.IsValid() || !ReferenceEquals( garageMap, bound ) ||
			!ReferenceEquals( garageMap, CurrentMap() ) || !ReferenceEquals( Scene.Get<DowntownOverlay>(), this ) ||
			!door.IsValid() || !door.Active || door.IsProxy || !garageBindings.TryGetValue( door, out var binding ) ||
			!verifiedLeaves.TryGetValue( binding.Slot, out var leaf ) || !ReferenceEquals( leaf.Door, door ) ||
			leaf.Root != door.GameObject || roots[binding.Slot] != leaf.Root ||
			binding.Receiver is null || !ReferenceEquals( GarageReceiver( leaf.Root ), binding.Receiver ) ) return false;

		var source = binding.Button;
		if ( !source.IsValid() || !source.Active || source.IsProxy || source.Scene != Scene ||
			source.Mode != ButtonMode.Hold || source.Pressed?.Connections is not { Count: 1 } wires ||
			wires[0] is not { Input: "GarageButton" } wire || !ReferenceEquals( wire.Target, binding.Receiver ) ) return false;
		var root = source.GameObject;
		if ( !garageRoots.Contains( root ) || root.IsDestroyed || root.Root != root ||
			!(root.WorldPosition.Distance( binding.Anchor ) < 0.1f) ||
			!(root.WorldRotation.Forward.Dot( binding.Inward ) > 0.999f) ) return false;
		button = source;
		inward = binding.Inward;
		return true;
	}

	partial void RemoveGarageButtons()
	{
		garageMap = null;
		garageBindings.Clear();
		for ( var i = garageRoots.Count - 1; i >= 0; --i )
		{
			try
			{
				var root = garageRoots[i];
				if ( root.IsValid() && !root.IsDestroyed ) root.Destroy();
				garageRoots.RemoveAt( i );
			}
			catch ( Exception )
			{
				WarnOnce( "Downtown garage button cleanup incomplete. Check the map before reuse." );
			}
		}
	}
}
#endif
