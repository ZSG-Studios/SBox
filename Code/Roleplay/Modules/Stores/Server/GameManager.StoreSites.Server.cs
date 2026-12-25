using DarkRPNext;

// Staff site editing on the dedicated host (rp_store_add / rp_store_remove / rp_store_list / rp_store_reload).
// Admins only; every change rewrites darkrp/stores/<map>.json and respawns the map's stores.
public sealed partial class GameManager
{
	private bool StoreStaff( Connection caller, out Player pawn )
	{
		pawn = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !OwnsActiveScene()
			|| !Permissions.Has( caller, Permissions.Admin ) )
		{
			if ( caller is not null ) Reply( caller, DrnStoreRules.Reason( DrnStoreRefusal.NoPermission ) );
			return false;
		}
		pawn = FindLivePlayer( caller );
		if ( storeMap is null || storeConfig is null )
		{
			Reply( caller, "Stores are not loaded on this map yet." );
			return false;
		}
		return true;
	}

	private void StoreAddOnHost( Connection caller, string kindText, string id, string title )
	{
		if ( !StoreStaff( caller, out var pawn ) ) return;
		if ( !StoreSites.TryKind( kindText, out var kind ) || !StoreSites.ValidSiteId( id ) )
		{
			Reply( caller, "Use rp_store_add <general|gun|hardware|armour|car> <area.name> [\"Title\"] while looking at the floor where the counter goes." );
			return;
		}
		title = (title ?? "").Trim();
		if ( title.Length > 0 && !AddonMetadata.Plain( title, 48 ) ) { Reply( caller, "The title is up to 48 plain characters." ); return; }
		if ( storeConfig.Sites.Any( x => x.Id == id ) ) { Reply( caller, $"A store {id} already exists. Remove it first." ); return; }
		if ( storeConfig.Sites.Count >= StoreSites.MaxSites ) { Reply( caller, $"This map already has {StoreSites.MaxSites} stores." ); return; }
		if ( !pawn.IsValid() || pawn.Health <= 0 ) { Reply( caller, DrnStoreRules.Reason( DrnStoreRefusal.NotAlive ) ); return; }
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 300f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.7f ) { Reply( caller, "Look at the floor within 3 m where the counter should stand." ); return; }
		// The counter faces the staff member placing it: that side is where customers stand.
		var toward = (pawn.WorldPosition - hit.HitPosition).WithZ( 0 );
		var yaw = toward.Length > 1f ? Rotation.LookAt( toward.Normal ).Yaw() : eye.Rotation.Yaw() + 180f;
		var spec = new StoreSiteSpec( id, kind, title, hit.HitPosition, yaw, "", Array.Empty<string>() );
		SaveStoreSites( caller, storeConfig.Sites.Append( spec ).ToArray(), $"Added {DrnStoreRules.KindName( kind ).ToLowerInvariant()} {id}." );
	}

	private void StoreRemoveOnHost( Connection caller, string id )
	{
		if ( !StoreStaff( caller, out _ ) ) return;
		if ( !storeConfig.Sites.Any( x => x.Id == id ) ) { Reply( caller, $"No store {id} on this map. See rp_store_list." ); return; }
		SaveStoreSites( caller, storeConfig.Sites.Where( x => x.Id != id ).ToArray(), $"Removed store {id}." );
	}

	private void StoreListOnHost( Connection caller )
	{
		if ( !StoreStaff( caller, out _ ) ) return;
		if ( storeConfig.Sites.Count == 0 ) { Reply( caller, $"No stores on {storeMap}. Add one with rp_store_add." ); return; }
		var lines = storeSpawns.Where( x => x.Site.IsValid() ).Select( x =>
			$"{x.Spec.Id} · {DrnStoreRules.KindName( x.Spec.Kind )} · {x.Site.Mode} +{x.Site.Markup}% · ({x.Spec.Position.x:0}, {x.Spec.Position.y:0}, {x.Spec.Position.z:0})" );
		Reply( caller, string.Join( "\n", lines.DefaultIfEmpty( $"{storeConfig.Sites.Count} stores configured; none placed yet." ) ) );
	}

	private void StoreReloadOnHost( Connection caller )
	{
		if ( !StoreStaff( caller, out _ ) ) return;
		storeReload = true;
		LogStoreEdit( caller, "reload", "" );
		Reply( caller, $"Reloading {StoreSites.PathFor( storeMap )}." );
	}

	// Activity log (Docs/Logging.md): only past the staff check.
	partial void LogStoreEdit( Connection caller, string action, string detail );
	private bool TrySaveStoreSites( StoreSiteSpec[] sites, out string error )
	{
		// Once moved, shelves live in the shelf book (drn_store_shelves), not in the server owner's store file.
		var moved = FileSystem.Data.FileExists( StoreShelfBook.PathFor( storeMap ) );
		var next = storeConfig with { Sites = moved ? sites.Select( s => s with { Shelves = null } ).ToArray() : sites };
		if ( !StoreSites.Save( storeMap, next, out error ) ) return false;
		// The next edit builds on this one even before the tick reloads. The sites keep their shelves here; only the file drops them.
		storeConfig = storeConfig with { Sites = sites };
		storeReload = true;
		return true;
	}

	private void SaveStoreSites( Connection caller, StoreSiteSpec[] sites, string done )
	{
		if ( !TrySaveStoreSites( sites, out var error ) ) { Reply( caller, $"Could not save {StoreSites.PathFor( storeMap )}: {error}" ); return; }
		LogStoreEdit( caller, "edit", done );
		Log.Info( $"[drn.stores] {caller.SteamId.Value}: {done}" );
		Reply( caller, $"{done} Saved to {StoreSites.PathFor( storeMap )}." );
	}
}
