using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>One set of server-owned openings per loaded Downtown launch map.</summary>
internal sealed partial class DowntownOverlay : GameObjectSystem
{
	private readonly List<GameObject> roots = new();
	private readonly Dictionary<int, (GameObject Root, DowntownDoor Door, BoxCollider Collider)> verifiedLeaves = new();
	private IReadOnlyList<DowntownOpening> activeOpenings = DowntownOpenings.Surveyed;
	private MapInstance bound;
	private Action unload;
	private bool disposed;
	private bool updating;
	private bool warned;
	private bool removing;

	public DowntownOverlay( Scene scene ) : base( scene )
	{
		if ( DowntownHost.MayRun && !scene.IsEditor && DowntownOpenings.Surveyed.Count > 0 )
			Listen( Stage.StartUpdate, 0, Reconcile, "Downtown openings" );
	}

	private MapInstance CurrentMap()
	{
		if ( disposed || !DowntownHost.Active || !Networking.IsHost || Game.IsOnMenu ||
			!Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Scene != Game.ActiveScene || Scene.IsLoading )
			return null;

		MapInstance result = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || map.Scene != Scene || !map.Active || !map.UseMapFromLaunch ) continue;
			if ( result is not null || !map.IsLoaded || !string.Equals( map.MapName, DowntownOpenings.MapId, StringComparison.Ordinal ) )
				return null;
			result = map;
		}
		return result;
	}

	private void WarnOnce( string message )
	{
		if ( warned ) return;
		warned = true;
		Log.Warning( message );
	}

	partial void InstallLadders( MapInstance map );
	partial void RemoveLadders();
	partial void InstallGarageButtons( MapInstance map );
	partial void RemoveGarageButtons();
	partial void GiveKeysToSpawned( MapInstance map );

	private void Reconcile()
	{
		if ( updating || disposed || removing ) return;
		updating = true;
		try
		{
			var map = CurrentMap();
			if ( ReferenceEquals( bound, map ) )
			{
				// A hotload can add ladder support to an already bound map.
				if ( map != null )
				{
					InstallLadders( map );
					InstallGarageButtons( map );
				}
				return;
			}
			Detach();
			if ( map is null || !ReferenceEquals( map, CurrentMap() ) ) return;

			// Latch a rejected batch until the map changes. Never retry creation every frame.
			bound = map;
			warned = false;
			Action onUnload = null;
			onUnload = () =>
			{
				if ( ReferenceEquals( unload, onUnload ) ) Detach();
			};
			unload = onUnload;
			map.OnMapUnloaded += onUnload;
			// A player can spawn before the map is ready, and their spawn event then gives nothing.
			GiveKeysToSpawned( map );
			if ( roots.Count != 0 )
			{
				WarnOnce( "Downtown openings paused. Previous objects could not be removed." );
				return;
			}
			var openings = DowntownFit.SceneRows( Scene, out var frames );
			openings.AddRange( DowntownFittingGlass.Rows );
			if ( !ReferenceEquals( unload, onUnload ) || !ReferenceEquals( CurrentMap(), map ) )
			{
				Detach();
				return;
			}
			activeOpenings = openings;
			if ( !DowntownFit.TryValidate( openings, out var error ) )
			{
				WarnOnce( $"Downtown openings rejected: {error}" );
				return;
			}
			if ( !DowntownFit.TryIndexPairs( openings, out var pairs, frames ) )
			{
				WarnOnce( "Downtown openings rejected: pair index failed." );
				return;
			}

			var skipped = new HashSet<int>();
			var rejectedFrames = new List<string>();
			for ( var index = 0; index < openings.Count; ++index )
			{
				var paired = pairs.TryGetValue( index, out var pair );
				if ( paired || DowntownOpenings.IsExtraSingle( openings[index] ) )
				{
					var clear = DowntownFit.SwingClear( openings, index, skipped ) &&
						( paired
							? DowntownFit.SwingClear( openings, index + 1, skipped ) &&
								DowntownFit.PairClear( Scene, pair, openings[index], openings[index + 1] )
							: DowntownFit.SingleClear( Scene, openings[index] ) );
					if ( !ReferenceEquals( unload, onUnload ) || !ReferenceEquals( CurrentMap(), map ) )
					{
						Detach();
						return;
					}
					if ( !clear )
					{
						// Preserve source indices for host use even when a frame is absent.
						rejectedFrames.Add( paired ? pair.Id : openings[index].Id );
						skipped.Add( index );
						roots.Add( null );
						if ( paired )
						{
							skipped.Add( ++index );
							roots.Add( null );
						}
						continue;
					}
				}
				if ( !Create( openings[index] ) )
				{
					RollBack();
					return;
				}
				// A network spawn may synchronously unload the map or dispose this system.
				if ( !ReferenceEquals( unload, onUnload ) || !ReferenceEquals( CurrentMap(), map ) )
				{
					Detach();
					return;
				}
			}

			// Recheck live components after all spawns. IDs may have gaps, so use source order.
			var doors = 0;
			var windows = 0;
			// Count only factory-blocked roots. Unconfirmed survey rows have no roots.
			var blocked = 0;
			var missing = 0;
			for ( var i = 0; i < openings.Count; ++i )
			{
				if ( skipped.Contains( i ) ) continue;
				var root = roots[i];
				if ( openings[i].Kind == DowntownOpeningKind.Window )
				{
					if ( VisiblePane( root ) ) windows++;
					else
					{
						// A pane without working glass must never leave a collision surface behind.
						if ( root is not null && root.IsValid() && !root.IsDestroyed ) root.Destroy();
						if ( !ReferenceEquals( unload, onUnload ) ) return;
						roots[i] = null;
						missing++;
					}
					continue;
				}

				if ( !root.IsValid() || root.IsDestroyed || !root.Active || root.Scene != Scene )
				{
					RollBack();
					return;
				}
				// A blocked swing returns a tracked inert root, never a usable door.
				var leaf = root.GetComponent<DowntownDoor>( true );
				var collider = root.GetComponent<BoxCollider>( true );
				if ( leaf is null && collider is null && !verifiedLeaves.ContainsKey( i ) )
				{
					// A changed sweep must never leave half a pair live. Use stays
					// disabled by updating until this final verification succeeds.
					if ( pairs.ContainsKey( i ) || pairs.ContainsKey( i - 1 ) )
					{
						RollBack();
						return;
					}
					blocked++;
				}
				else if ( leaf.IsValid() && leaf.Active && collider.IsValid() && collider.Active &&
					verifiedLeaves.TryGetValue( i, out var installed ) && ReferenceEquals( installed.Root, root ) &&
					ReferenceEquals( installed.Door, leaf ) && ReferenceEquals( installed.Collider, collider ) ) doors++;
				else
				{
					RollBack();
					return;
				}
			}

			if ( !ReferenceEquals( CurrentMap(), map ) )
			{
				Detach();
				return;
			}
			if ( rejectedFrames.Count > 0 )
				Log.Info( $"Downtown survey excluded {skipped.Count} leaves on clearance checks: {string.Join( ", ", rejectedFrames )}." );
			if ( missing > 0 ) Log.Warning( $"Downtown glass unavailable. Skipped {missing} window(s)." );
			Log.Info( $"Downtown openings installed. Doors {doors}, windows {windows}, blocked {blocked}." );
			// Bind the building doors' markers to their property groups now that every door exists.
			DrnPropertyDoors.RequestRefresh( Scene );
			// Custody points in the courthouse cells and on its front pavement (Government).
			DowntownCustody.Install( map );
			InstallGarageButtons( map );
			InstallLadders( map );
		}
		catch ( Exception )
		{
			RollBack();
		}
		finally
		{
			updating = false;
		}
	}

	private bool VisiblePane( GameObject root )
	{
		if ( root is null || !root.IsValid() || root.IsDestroyed || !root.Active || root.Scene != Scene ) return false;
		var renderer = root.GetComponent<ModelRenderer>( true );
		var collider = root.GetComponent<BoxCollider>( true );
		return renderer.IsValid() && renderer.Active && renderer.Model is { IsError: false } &&
			renderer.MaterialOverride is { IsError: false } && collider.IsValid() && collider.Active;
	}

	private bool Create( DowntownOpening opening )
	{
		var owner = Scene;
		GameObject instance = null;
		var tracked = false;
		var created = false;
		try
		{
			created = opening.Kind switch
			{
				DowntownOpeningKind.Door => DowntownDoors.TryCreate( owner, opening, out instance ),
				DowntownOpeningKind.Window => DowntownWindows.TryCreate( owner, opening, out instance ),
				_ => false
			};
		}
		catch ( Exception ) when ( opening.Kind == DowntownOpeningKind.Window )
		{
			// The window factory owns unreturned objects. Account for this missing pane below.
			created = false;
		}
		finally
		{
			// Keep exact ownership even when a factory assigns its out value before throwing.
			if ( instance.IsValid() && !instance.IsDestroyed && instance.Scene == owner && !roots.Contains( instance ) )
			{
				roots.Add( instance );
				tracked = true;
			}
		}
		if ( created )
		{
			// Bind each leaf before later network spawns can replace its components.
			if ( tracked && opening.Kind == DowntownOpeningKind.Door &&
				instance.GetComponent<DowntownDoor>( true ) is { } leaf &&
				instance.GetComponent<BoxCollider>( true ) is { } collider )
				verifiedLeaves.Add( roots.Count - 1, (instance, leaf, collider) );
			return tracked;
		}
		if ( opening.Kind != DowntownOpeningKind.Window ) return false;

		// Missing glass is local to the pane. Keep its slot without creating a placeholder object.
		if ( tracked )
		{
			instance.Destroy();
			if ( roots.Count > 0 && ReferenceEquals( roots[^1], instance ) ) roots[^1] = null;
		}
		else if ( instance.IsValid() && !instance.IsDestroyed ) return false;
		else roots.Add( null );
		return true;
	}

	private void RollBack()
	{
		RemoveRoots();
		WarnOnce( roots.Count == 0
			? "Downtown openings could not be installed. The batch was removed."
			: "Downtown openings failed. Some objects could not be removed." );
	}

	private void RemoveRoots()
	{
		if ( removing ) return;
		removing = true;
		verifiedLeaves.Clear();
		activeOpenings = DowntownOpenings.Surveyed;
		usedDoors.Clear();
		var removed = roots.Count > 0;
		try
		{
			RemoveGarageButtons();
			RemoveLadders();
			for ( var i = roots.Count - 1; i >= 0; --i )
			{
				try
				{
					var root = roots[i];
					if ( root is not null && root.IsValid() && !root.IsDestroyed ) root.Destroy();
					roots.RemoveAt( i );
				}
				catch ( Exception )
				{
					// Retain only failed references for the next lifecycle cleanup, never a frame retry.
					WarnOnce( "Downtown opening cleanup was incomplete. Check the map before reuse." );
				}
			}
		}
		finally
		{
			removing = false;
			DowntownDoors.Forget( Scene );
			// Property drops the bindings of the removed doors (DrnPropertyDoors no-ops when nothing applies).
			if ( removed ) DrnPropertyDoors.RequestRefresh( Scene );
		}
	}

	private void Detach()
	{
		var previous = bound;
		var callback = unload;
		bound = null;
		unload = null;
		try
		{
			if ( previous.IsValid() ) previous.OnMapUnloaded -= callback;
		}
		catch ( Exception )
		{
			WarnOnce( "Downtown openings could not detach the map unload handler." );
		}
		finally
		{
			RemoveRoots();
		}
	}

	public override void Dispose()
	{
		if ( disposed ) return;
		disposed = true;
		try { Detach(); }
		finally { base.Dispose(); }
	}
}

// The slot check shared by the dedicated host (DowntownDoorUse.Server.cs) and the editor dev session
// (DowntownDoorUse.DevSession.cs). Each caller supplies its own actor check: the dedicated host validates
// the caller's profile, session and live pawn; the dev session accepts only the editor's own pawn.
internal sealed partial class DowntownOverlay
{
	// One entry per authored slot, independent of player count and reconnects.
	private readonly Dictionary<int, (GameObject Root, Component Door, int Revision)> usedDoors = new();

	internal bool TryUseDoor( Component door, int revision, Func<GameObject, bool> actorAims )
	{
		if ( actorAims is null || !DowntownHost.Active || !Networking.IsHost ) return false;
		var map = bound;
		var target = door.GameObject;
		var index = roots.IndexOf( target );
		var openings = activeOpenings;
		if ( revision < 1 || revision == int.MaxValue || index < 0 || index >= openings.Count || openings[index].Kind != DowntownOpeningKind.Door ) return false;

		bool CurrentDoor()
		{
			if ( updating || disposed || !map.IsValid() || !ReferenceEquals( bound, map ) ||
				!ReferenceEquals( CurrentMap(), map ) || !ReferenceEquals( Scene.Get<DowntownOverlay>(), this ) ||
				roots.Count != openings.Count || !ReferenceEquals( roots[index], target ) ||
				!target.IsValid() || target.IsDestroyed || !target.Active || target.Scene != Scene ||
				!door.IsValid() || !door.Active || door.IsProxy || !ReferenceEquals( door.GameObject, target ) ) return false;

			foreach ( var other in target.Components.GetAll() )
			{
				if ( other is not Component.IPressable || ReferenceEquals( other, door ) ) continue;
#if SANDBOX
				if ( door is DowntownDoor && ReferenceEquals( other, DrnCircuitPreview.Hardware( target ) ) ) continue;
#endif
				return false;
			}

			return !usedDoors.TryGetValue( index, out var last ) || !ReferenceEquals( last.Root, target ) ||
				(ReferenceEquals( last.Door, door ) && revision > last.Revision);
		}

		if ( !CurrentDoor() || !actorAims( target ) || !CurrentDoor() ) return false;
		usedDoors[index] = (target, door, revision);
		return true;
	}
}

/// <summary>
/// Where the Downtown openings run: the dedicated host, or the editor-only dev session
/// (<c>DrnDevSession.Active</c>: editor, host, <c>rp_dev_session 1</c>). In a build compiled with
/// SERVER it equals <c>Application.IsDedicatedServer</c>, and a client joined to a server never passes it.
/// Every caller still checks <c>Networking.IsHost</c> and the current scene.
/// </summary>
internal static class DowntownHost
{
#if SERVER
	internal static bool Active => Application.IsDedicatedServer;
#else
	internal static bool Active => Application.IsDedicatedServer || DrnDevSession.Active;
#endif

	/// <summary>
	/// Whether the per-scene systems should listen at all. Decided when the scene is built, before the dev
	/// session's network session exists, so it only needs the switch; <see cref="Active"/> decides each frame.
	/// </summary>
#if SERVER
	internal static bool MayRun => Application.IsDedicatedServer;
#else
	internal static bool MayRun => Application.IsDedicatedServer || (DrnDevSession.Enabled && Application.IsEditor);
#endif
}
