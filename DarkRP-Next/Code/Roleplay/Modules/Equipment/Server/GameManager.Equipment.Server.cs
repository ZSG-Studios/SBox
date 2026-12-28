#if SERVER
using DarkRPNext;
using DarkRPNext.Api;
using System;
using System.Collections.Generic;
using System.Linq;

// Server-authoritative equipment and inventory browsing. The profile stack remains the only ownership record;
// equipment only marks owned units (DrnEquipmentState) and applies their effects to the live pawn.
public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double EquipmentNext, BrowseNext, EquipmentRetry, EquipmentPawnCheck, WearSaveAt;
		internal Guid EquipmentRequestId, BrowseRequestId;
		/// <summary>Null until read from storage, and after an ambiguous save.</summary>
		internal DrnEquipmentState Equipment;
		internal long EquipmentRevision = -1;
		/// <summary>Stored revision of the last change to slot occupancy. Clients send this as expected.</summary>
		internal long ShapeRevision = -1;
		internal long ReconciledSequence = -1;
		internal int ReconciledGeneration = -1;
		internal string ReconciledJob;
		internal Player EquipmentPawn;
		internal bool ArmorApplied, WearPending;
		internal Guid SuspendedArmor;
		internal float AppliedArmour, WearCarry;
		/// <summary>Lowest known condition per unit. Survives a reload so a failed save never restores armor.</summary>
		internal Dictionary<Guid, (string Product, int Condition)> WearFloor;
		internal Dictionary<string, BaseCombatWeapon> GrantedWeapons;
	}

	private const double WearSaveInterval = 2.0;

	private static bool EquipmentEnabled() => RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" )
		&& RpConfig.Current.Enabled( "Inventory" );

	private bool IsApprovedMeal( Session session, Profile profile, string product ) =>
		session.Needs != null && profile.Inventory.TryGetValue( product, out var n ) && n > 0
		&& (needsSetup.Food.TryGetPoints( product, out _ ) || IsConsumable( product ))
		&& ShopStartup.Get( Scene )?.ApprovalIdentity( product ) != null;

	private DrnItemDefinition ItemFor( Session session, Profile profile, string product ) =>
		DrnItems.Resolve( product, IsApprovedMeal( session, profile, product ) );

	private static int FullCondition( string product ) => DrnItems.Resolve( product, false ).ArmorPoints;

	private static bool ItemRestricted( Connection owner, Session session, Profile profile, DrnItemDefinition item )
	{
		if ( item.Jobs.Count > 0 && !item.Jobs.Contains( SessionJobId( profile, session ), StringComparer.Ordinal ) ) return true;
		return item.Capability.Length > 0 && !Rp.Server.HasStaffCapability( owner, item.Capability );
	}

	private string ItemName( string id, ProductCatalog products ) =>
		inventoryLabels.Get( id, false ) ?? products?.Resolve( id ).Definition?.DisplayName ?? "";

	/// <summary>Equipped units of a product for this connection. Unknown equipment blocks equippable products.</summary>
	private int EquippedUnits( Connection owner, string product )
	{
		if ( owner is null || !sessions.TryGetValue( owner.Id, out var session ) ) return 0;
		if ( session.Equipment is { } state ) return state.EquippedUnits( product );
		return DrnItems.Resolve( product, false ).CanEquip ? int.MaxValue : 0;
	}

	private int ReservedFor( long account, string product )
	{
		foreach ( var session in sessions.Values )
			if ( session.Owner?.SteamId.Value == account ) return EquippedUnits( session.Owner, product );
		return 0;
	}

	// Manager lifetime only. Never cache an owner, pawn, slot edit or storage revision.
	private sealed class PendingWear
	{
		internal Dictionary<Guid, (string Product, int Condition)> Floor;
		internal LinkedListNode<long> Retry;
	}
	private readonly Dictionary<long, PendingWear> disconnectedWear = new();
	private readonly LinkedList<long> wearRetries = new();
	private double nextWearRetry;

	private void RetainWear( long account, Session departing )
	{
		if ( wearRetries.Count == 0 ) nextWearRetry = RealTime.NowDouble + WearSaveInterval;
		disconnectedWear.Add( account, new PendingWear { Floor = departing.WearFloor, Retry = wearRetries.AddLast( account ) } );
		departing.WearFloor = null;
	}

	// One account per interval, even on an empty server, so failing storage costs one read and write per interval.
	// Nothing is given up: dropping a loss here would hand the armor back after a restart.
	private void RetryDisconnectedWear( double now )
	{
		if ( wearRetries.First is not { } node || now < nextWearRetry || !double.IsFinite( now ) ) return;
		nextWearRetry = now + WearSaveInterval;
		var account = node.Value;
		var pending = disconnectedWear[account];
		wearRetries.RemoveFirst();
		// An active session takes over on its first successful read. Never write around a live revision.
		if ( sessions.Values.Any( active => active.Owner?.SteamId.Value == account ) )
		{
			wearRetries.AddLast( node );
			return;
		}
		if ( TryStoreWear( account, pending.Floor ) ) disconnectedWear.Remove( account );
		else wearRetries.AddLast( node );
	}

	private static bool TryStoreWear( long account, Dictionary<Guid, (string Product, int Condition)> floor )
	{
		if ( !DrnEquipmentStore.TryRead( account, out var revision, out var raw ) || DrnEquipmentState.Decode( raw ) is not { } stored )
			return false;
		var merged = MergeWear( stored, floor );
		return ReferenceEquals( merged, stored ) || DrnEquipmentStore.TryCommit( account, revision, merged.Encode(), out _ );
	}

	/// <summary>Last write when the scene goes away (map change or server stop): connected players' unsaved wear and every
	/// loss still waiting. Only lower conditions are written, so it can never undo a newer save.</summary>
	internal void SaveWearOnShutdown()
	{
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( session.Owner is not { } owner ) continue;
			if ( session.EquipmentPawn.IsValid() ) SampleWear( session, session.EquipmentPawn, true );
			if ( session.WearFloor is { Count: > 0 } floor && !TryStoreWear( owner.SteamId.Value, floor ) )
				Log.Warning( $"Equipment wear for {owner.SteamId.Value} could not be saved at shutdown." );
		}
		foreach ( var (account, pending) in disconnectedWear )
			if ( !TryStoreWear( account, pending.Floor ) )
				Log.Warning( $"Equipment wear for {account} could not be saved at shutdown." );
	}

	private static DrnEquipmentState MergeWear( DrnEquipmentState state, Dictionary<Guid, (string Product, int Condition)> floor )
	{
		if ( floor is null ) return state;
		foreach ( var (id, wear) in floor )
			if ( state.Find( id ) is { } unit && unit.Product == wear.Product )
				state = state.WearUnit( id, wear.Condition ) ?? state;
		return state;
	}

	// CloseProfile calls LeaveEquipment before removing the admission, even if the peer is already inactive.
	private bool CurrentEquipmentSession( Connection owner, Session session ) =>
		owner is not null && session is not null && ReferenceEquals( session.Owner, owner ) &&
		sessions.TryGetValue( owner.Id, out var current ) && ReferenceEquals( current, session );

	private bool LoadEquipment( Connection owner, Session session )
	{
		if ( !CurrentEquipmentSession( owner, session ) ) return false;
		if ( session.Equipment is not null ) return true;
		var account = owner.SteamId.Value;
		if ( !DrnEquipmentStore.TryRead( account, out var revision, out var raw ) ) return false;
		// An unreadable record stays on disk untouched; the recovery entry stays available.
		if ( DrnEquipmentState.Decode( raw ) is not { } stored || !CurrentEquipmentSession( owner, session ) ) return false;
		var state = MergeWear( stored, session.WearFloor );
		if ( disconnectedWear.Remove( account, out var retained ) )
		{
			if ( retained.Retry.List != null ) wearRetries.Remove( retained.Retry );
			state = MergeWear( state, retained.Floor );
			// Transfer just the matching losses to this admission for further ambiguous saves.
			foreach ( var unit in state.Units )
				if ( unit.Condition < stored.Find( unit.Id ).Condition ) RememberWear( session, unit );
		}
		session.Equipment = state;
		session.EquipmentRevision = revision;
		session.ShapeRevision = revision;
		session.ReconciledSequence = -1;
		session.WearPending = !ReferenceEquals( state, stored );
		return true;
	}

	private bool CommitEquipment( Connection owner, Session session, DrnEquipmentState next )
	{
		if ( next is null || !CurrentEquipmentSession( owner, session ) || session.Equipment is null ) return false;
		if ( next.Encode() == session.Equipment.Encode() && !session.WearPending ) return true;
		if ( DrnEquipmentStore.TryCommit( owner.SteamId.Value, session.EquipmentRevision, next.Encode(), out var saved ) )
		{
			if ( next.Shape != session.Equipment.Shape ) session.ShapeRevision = saved;
			session.Equipment = next;
			session.EquipmentRevision = saved;
			session.WearPending = false;
			session.WearFloor = null;
			return true;
		}
		// SampleWear already recorded whole losses. Keep any fractional remainder on its original unit.
		// Suspend effects until the actual saved revision has passed eligibility checks.
		if ( session.ArmorApplied && session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor ) is { } armor )
		{
			if ( session.WearCarry > 0 ) RememberWear( session, armor );
			session.SuspendedArmor = armor.Id;
			session.ArmorApplied = false;
			if ( session.EquipmentPawn.IsValid() && session.EquipmentPawn.Health > 0 )
				session.EquipmentPawn.Armour = 0;
		}
		session.Equipment = null;
		session.EquipmentRevision = -1;
		session.ShapeRevision = -1;
		session.EquipmentRetry = RealTime.NowDouble + 1;
		return false;
	}

	private static void RememberWear( Session session, DrnEquipmentState.Unit unit )
	{
		session.WearFloor ??= new();
		if ( !session.WearFloor.TryGetValue( unit.Id, out var known ) || known.Product != unit.Product || unit.Condition < known.Condition )
			session.WearFloor[unit.Id] = (unit.Product, unit.Condition);
	}

	private Player LivePawn( Connection owner )
	{
		var pawn = Player.FindForConnection( owner );
		return pawn.IsValid() && pawn.Scene == Scene && pawn.Health > 0 && ReferenceEquals( pawn.Network.Owner, owner ) ? pawn : null;
	}

	// Fold armor lost since the last sample into the equipped unit. Fractions carry; flush rounds them up.
	private void SampleWear( Session session, Player pawn, bool flush )
	{
		if ( session.Equipment is null ) return;
		if ( !session.ArmorApplied && (session.SuspendedArmor == Guid.Empty ||
			session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor )?.Id != session.SuspendedArmor) ) return;
		if ( session.ArmorApplied && pawn.IsValid() && ReferenceEquals( pawn, session.EquipmentPawn ) )
		{
			var current = MathF.Max( 0, pawn.Armour );
			if ( current < session.AppliedArmour ) session.WearCarry += session.AppliedArmour - current;
			session.AppliedArmour = current;
		}
		var whole = flush ? (int)MathF.Ceiling( session.WearCarry - 0.001f ) : (int)MathF.Floor( session.WearCarry );
		if ( whole <= 0 ) return;
		session.WearCarry = MathF.Max( 0, session.WearCarry - whole );
		var armor = session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor );
		if ( armor is null ) return;
		var next = session.Equipment.Wear( DrnEquipmentSlotDefinition.Armor, Math.Max( 0, armor.Condition - whole ) );
		if ( next is null || ReferenceEquals( next, session.Equipment ) ) return;
		session.Equipment = next;
		RememberWear( session, next.Find( armor.Id ) );
		if ( !session.WearPending ) session.WearSaveAt = RealTime.NowDouble + WearSaveInterval;
		session.WearPending = true;
	}

	private void ApplyArmor( Session session, Player pawn )
	{
		if ( !pawn.IsValid() || pawn.Health <= 0 || session.Equipment is null ) return;
		var armor = session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor );
		if ( armor is not null )
		{
			var points = Math.Min( armor.Condition, Math.Min( FullCondition( armor.Product ), (int)pawn.MaxArmour ) );
			var resume = armor.Id == session.SuspendedArmor;
			pawn.Armour = resume ? MathF.Min( session.AppliedArmour, Math.Max( 0, points ) ) : Math.Max( 0, points );
			if ( !resume ) session.WearCarry = 0;
			session.ArmorApplied = true;
			session.AppliedArmour = pawn.Armour;
		}
		else if ( session.ArmorApplied )
		{
			// Only remove protection this service granted. Remaining condition stays with the stored unit.
			pawn.Armour = 0;
			session.ArmorApplied = false;
			session.AppliedArmour = 0;
		}
		if ( armor is null ) session.WearCarry = 0;
		session.SuspendedArmor = Guid.Empty;
	}

	// A weapon's prefab path, or "" when it has none or the path is not a valid reference. Same rule as
	// a w: hotbar key reference, kept here so Equipment does not depend on Loadouts.
	private static string WeaponPrefab( BaseCombatWeapon item )
	{
		if ( !item.IsValid() || item.GameObject.IsDestroyed ) return "";
		var path = item.GameObject.PrefabInstanceSource;
		return ValidWeaponPrefab( path ) ? path : "";
	}

	private static bool ValidWeaponPrefab( string path ) =>
		path is { Length: >= 1 and <= 126 } && !string.IsNullOrWhiteSpace( path )
		&& path.All( c => char.IsAsciiLetterOrDigit( c ) || c is '/' or '-' or '_' or '.' ) && !path.Contains( ".." );

	// The one weapon in this bag made from the prefab; null when none or more than one.
	private static BaseCombatWeapon OwnedWeapon( PlayerInventory bag, string prefab )
	{
		if ( !bag.IsValid() ) return null;
		BaseCombatWeapon found = null;
		foreach ( var item in bag.Weapons )
		{
			if ( WeaponPrefab( item ) != prefab || !ReferenceEquals( item.Inventory, bag ) ) continue;
			if ( found != null ) return null;
			found = item;
		}
		return found;
	}

	// Weapons are carried, never equipped: each owned weapon item the player may use gives its prefab once, and
	// only weapons this service gave are taken back (when the item is no longer owned or no longer allowed).
	// GrantedWeapons is keyed by product ID.
	private void SyncWeapons( Session session, Player pawn )
	{
		if ( !pawn.IsValid() || pawn.Health <= 0 || session.Owner is not { } owner || Accounts.Get( owner.Id ) is not { } profile
			|| pawn.GetComponent<PlayerInventory>() is not { } bag || !bag.IsValid() ) return;
		session.GrantedWeapons ??= new( StringComparer.Ordinal );
		var carried = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var (product, count) in profile.Inventory )
		{
			if ( count <= 0 || !AddonMetadata.ValidId( product ) ) continue;
			var item = ItemFor( session, profile, product );
			if ( ValidWeaponPrefab( item.WeaponPrefab ) && !ItemRestricted( owner, session, profile, item ) )
				carried[product] = item.WeaponPrefab;
		}
		// In custody the items stay owned but give no weapons; they come back on release.
		if ( InCustodyHold( profile.Account ) ) carried.Clear();
		foreach ( var product in session.GrantedWeapons.Keys.Where( k => !carried.ContainsKey( k ) ).ToArray() )
		{
			var granted = session.GrantedWeapons[product];
			if ( granted.IsValid() && ReferenceEquals( granted.Inventory, bag ) ) bag.Remove( granted );
			session.GrantedWeapons.Remove( product );
		}
		foreach ( var (product, prefab) in carried )
		{
			session.GrantedWeapons.TryGetValue( product, out var granted );
			var held = granted.IsValid() && ReferenceEquals( granted.Inventory, bag ) ? granted : null;
			if ( held is not null && WeaponPrefab( held ) == prefab ) continue;
			if ( held is not null ) bag.Remove( held );
			session.GrantedWeapons.Remove( product );
			if ( OwnedWeapon( bag, prefab ).IsValid() ) continue;
			var lent = false;
			WeaponLent( owner, prefab, ref lent );
			if ( lent ) continue;
			if ( bag.Pickup( prefab, false ) && OwnedWeapon( bag, prefab ) is { } given )
				session.GrantedWeapons[product] = given;
		}
	}

	// Implemented by Turrets: this weapon is on the player's turret.
	static partial void WeaponLent( Connection owner, string prefab, ref bool lent );

	private void AttachPawn( Session session, Player pawn )
	{
		if ( ReferenceEquals( session.EquipmentPawn, pawn ) ) return;
		// Read what the previous pawn had left (alive or not) before moving to the new one.
		SampleWear( session, session.EquipmentPawn.IsValid() ? session.EquipmentPawn : null, true );
		session.EquipmentPawn = pawn;
		session.SuspendedArmor = Guid.Empty;
		session.ArmorApplied = false;
		session.AppliedArmour = 0;
		session.GrantedWeapons?.Clear();
		ApplyArmor( session, pawn );
		_ = GrantWeaponsAfterLoadout( session, pawn );
	}

	private async System.Threading.Tasks.Task GrantWeaponsAfterLoadout( Session session, Player pawn )
	{
		// Let the engine finish restoring the saved loadout first.
		await System.Threading.Tasks.Task.Yield();
		await System.Threading.Tasks.Task.Yield();
		if ( !OwnsActiveScene() || !ReferenceEquals( session.EquipmentPawn, pawn ) || session.Owner is not { } owner
			|| !ProfileReady( owner ) || !ReferenceEquals( sessions[owner.Id], session ) ) return;
		SyncWeapons( session, pawn );
		// Weapons are restored now, so the shortcut projection reflects the new life.
		PushShortcutAvailability( owner, session );
	}

	private void ReconcileEquipment( Connection owner, Session session, bool force, bool pushShortcuts = true )
	{
		var profile = Accounts.Get( owner.Id );
		if ( profile is null || session.Equipment is null ) return;
		var job = SessionJobId( profile, session );
		if ( !force && profile.Sequence == session.ReconciledSequence && DrnItems.Generation == session.ReconciledGeneration
			&& job == session.ReconciledJob ) return;
		try { ReconcileChanged( owner, session, profile, job ); }
		// Ownership, registrations or job changed: refresh shortcut availability even if equipment did not.
		finally { if ( pushShortcuts ) PushShortcutAvailability( owner, session ); }
	}

	private static bool ArmorChanged( Session session, DrnEquipmentState next ) =>
		session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor )?.Id != next.InSlot( DrnEquipmentSlotDefinition.Armor )?.Id;

	// A pristine unit can disappear during normalization. Rebuild the proposed edit if sampling changed it.
	private bool FlushOutgoingArmor( Session session )
	{
		var before = session.Equipment;
		SampleWear( session, session.EquipmentPawn, true );
		return !ReferenceEquals( before, session.Equipment );
	}

	private void ReconcileChanged( Connection owner, Session session, Profile profile, string job )
	{
		SampleWear( session, session.EquipmentPawn, false );
		DrnEquipmentState Recheck( out List<DrnEquipmentState.Unit> removedUnits ) =>
			session.Equipment.Reconcile( profile.Inventory, unit =>
			{
				var item = ItemFor( session, profile, unit.Product );
				return item.CanEquip && item.Slot == unit.Slot && DrnItems.GetSlot( unit.Slot ) is not null
					&& !ItemRestricted( owner, session, profile, item );
			}, FullCondition, out removedUnits );

		var next = Recheck( out var removed );
		if ( next is null ) return;
		var armorChanged = ArmorChanged( session, next );
		if ( armorChanged && FlushOutgoingArmor( session ) )
		{
			next = Recheck( out removed );
			if ( next is null ) return;
		}
		var catalogChanged = session.ReconciledGeneration >= 0 && session.ReconciledGeneration != DrnItems.Generation;
		session.ReconciledSequence = profile.Sequence;
		session.ReconciledGeneration = DrnItems.Generation;
		session.ReconciledJob = job;
		// Carried weapons follow ownership and job, whether or not equipment changed.
		if ( session.EquipmentPawn.IsValid() && session.EquipmentPawn.Health > 0 ) SyncWeapons( session, session.EquipmentPawn );
		// Units saved in a retired weapon slot are stored here (their slot no longer exists), so they return to the
		// inventory once: ownership stays the profile stack, so nothing is lost or copied.
		if ( !ReferenceEquals( next, session.Equipment ) && !CommitEquipment( owner, session, next ) ) return;
		if ( armorChanged || session.SuspendedArmor != Guid.Empty ) ApplyArmor( session, session.EquipmentPawn );
		if ( removed.Count > 0 ) SendEquipmentUpdate( owner, session, Guid.Empty, "Some equipment was removed" );
		else if ( catalogChanged && session.Equipment.InSlot( DrnEquipmentSlotDefinition.Armor ) is not null )
			SendEquipmentUpdate( owner, session, Guid.Empty, "" );
	}

	/// <summary>Per-frame host service: attach pawns, fold armor wear, reconcile and save.</summary>
	internal void AdvanceEquipment()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return;
		if ( sessions.Count == 0 && wearRetries.Count == 0 ) return;
		profiles.ReservedUnits ??= ReservedFor;
		if ( !EquipmentEnabled() ) return;
		var now = RealTime.NowDouble;
		RetryDisconnectedWear( now );
		foreach ( var session in sessions.Values.ToArray() )
		{
			var owner = session.Owner;
			if ( owner is null || !ProfileReady( owner ) || !ReferenceEquals( sessions[owner.Id], session ) ) continue;
			if ( session.Equipment is null )
			{
				if ( now < session.EquipmentRetry ) continue;
				session.EquipmentRetry = now + 5;
				if ( !LoadEquipment( owner, session ) ) continue;
				SendEquipmentUpdate( owner, session, Guid.Empty, "" );
			}
			if ( session.EquipmentPawn.IsValid() ) SampleWear( session, session.EquipmentPawn, false );
			ReconcileEquipment( owner, session, false );
			if ( session.Equipment is null || session.ReconciledSequence < 0 ) continue;
			var pawn = session.EquipmentPawn;
			if ( (!pawn.IsValid() || pawn.Health <= 0) && now >= session.EquipmentPawnCheck )
			{
				session.EquipmentPawnCheck = now + 0.5;
				if ( LivePawn( owner ) is { } live ) AttachPawn( session, live );
			}
			if ( session.WearPending && now >= session.WearSaveAt )
			{
				session.WearSaveAt = now + WearSaveInterval;
				CommitEquipment( owner, session, session.Equipment );
			}
		}
	}

	/// <summary>Host spawn hook: recalculate effects for the new pawn.</summary>
	internal void EquipmentSpawned( Player player )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || !player.IsValid()
			|| player.Scene != Scene || player.Network.Owner is not { } owner || !ProfileReady( owner ) || !EquipmentEnabled() ) return;
		var session = sessions[owner.Id];
		profiles.ReservedUnits ??= ReservedFor;
		if ( !LoadEquipment( owner, session ) ) return;
		// The shortcut push waits until the engine has restored this life's loadout.
		ReconcileEquipment( owner, session, true, pushShortcuts: false );
		if ( session.Equipment is null || !ReferenceEquals( LivePawn( owner ), player ) ) return;
		AttachPawn( session, player );
		SendEquipmentUpdate( owner, session, Guid.Empty, "" );
	}

	/// <summary>Host death hook: keep exactly the armor the pawn had left and save it now.</summary>
	internal void EquipmentDied( Player player )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || player is null
			|| player.Network?.Owner is not { } owner || !sessions.TryGetValue( owner.Id, out var session )
			|| !ReferenceEquals( session.EquipmentPawn, player ) || session.Equipment is null ) return;
		SampleWear( session, player, true );
		session.ArmorApplied = false;
		session.AppliedArmour = 0;
		session.GrantedWeapons?.Clear();
		session.EquipmentPawn = null;
		if ( session.WearPending ) CommitEquipment( owner, session, session.Equipment );
		if ( !ProfileReady( owner ) ) return;
		SendEquipmentUpdate( owner, session, Guid.Empty, "" );
		// Weapons died with the pawn: shortcuts stay, shown as not held until the next life.
		PushShortcutAvailability( owner, session );
	}

	/// <summary>
	/// Host pre-damage hook: environmental protection from equipped items. Uses the highest equipped value for
	/// any matching damage tag; values never stack. Applies only to the pawn this service attached, so effects
	/// end with unequip, death or a reconcile that removed the item.
	/// </summary>
	internal void EquipmentDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e is null || e.Cancelled || !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene()
			|| !e.Victim.IsValid() || !float.IsFinite( e.AcceptedDamage ) || e.AcceptedDamage <= 0 ) return;
		var pawn = e.Victim.GetComponent<Player>();
		if ( !pawn.IsValid() || pawn.Network.Owner is not { } owner || !sessions.TryGetValue( owner.Id, out var session )
			|| !ReferenceEquals( session.EquipmentPawn, pawn ) || session.Equipment is not { } state ) return;
		// Browsing can reread a failed save before the next host tick.
		if ( session.ReconciledSequence < 0 || !EquipmentEnabled() || Accounts.Get( owner.Id ) is not { } profile
			|| session.ReconciledSequence != profile.Sequence || session.ReconciledGeneration != DrnItems.Generation
			|| session.ReconciledJob != SessionJobId( profile, session ) ) return;
		var equipped = state.Units.Where( u => u.Equipped ).Select( u => DrnItems.Resolve( u.Product, false ) )
			.Where( item => !ItemRestricted( owner, session, profile, item ) ).ToArray();
		if ( equipped.Length == 0 ) return;
		var best = 0;
		foreach ( var tag in DrnItemEffects.ResistanceTags )
			if ( e.DamageInfo.Tags.Contains( tag ) ) best = Math.Max( best, DrnItemEffects.Resistance( equipped, tag ) );
		if ( best > 0 ) e.AcceptedDamage = MathF.Max( 0, e.AcceptedDamage * (100 - best) / 100f );
	}

	// Called from CloseProfile before the session is dropped.
	partial void LeaveEquipment( Connection owner, Session departing )
	{
		if ( !CurrentEquipmentSession( owner, departing ) ) return;
		// Suspension zeroed the pawn, not the unit. Round residual wear against the original
		// unit once, before merging with any newer (possibly lower) stored condition.
		if ( departing.SuspendedArmor != Guid.Empty && departing.WearFloor is { } floor
			&& floor.TryGetValue( departing.SuspendedArmor, out var known ) )
		{
			var loss = (int)MathF.Ceiling( departing.WearCarry - 0.001f );
			if ( loss > 0 ) floor[departing.SuspendedArmor] = (known.Product, Math.Max( 0, known.Condition - loss ));
			departing.WearCarry = 0;
			departing.Equipment = null;
		}
		if ( departing.Equipment is not null )
		{
			SampleWear( departing, departing.EquipmentPawn, true );
			if ( departing.WearPending ) CommitEquipment( owner, departing, departing.Equipment );
		}
		departing.EquipmentPawn = null;

		// One recovery attempt, including a failure of the final flush above. Never replay
		// a proposed slot change. LoadEquipment merges only lower conditions by unit ID.
		if ( departing.Equipment is not null || departing.WearFloor is not { Count: > 0 } ) return;
		if ( !LoadEquipment( owner, departing ) ||
			(departing.WearPending && !CommitEquipment( owner, departing, departing.Equipment )) )
		{
			RetainWear( owner.SteamId.Value, departing );
			Log.Warning( "Equipment wear could not be confirmed before disconnect." );
		}
	}

	private void SendEquipmentUpdate( Connection owner, Session session, Guid request, string status )
	{
		if ( owner is null || !owner.IsActive || !ProfileReady( owner ) || !ReferenceEquals( sessions[owner.Id], session ) ) return;
		var profile = Accounts.Get( owner.Id );
		var state = session.Equipment;
		var revision = state is null || profile is null ? -1 : session.ShapeRevision;
		var slots = "";
		var units = "";
		if ( revision >= 0 )
		{
			ProductCatalog products = null;
			try { ShopStartup.Get( Scene )?.TryGetApprovedProducts( out products ); } catch ( Exception ) { products = null; }
			var eligible = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var (id, count) in profile.Inventory )
				if ( count > 0 && AddonMetadata.ValidId( id ) && ItemFor( session, profile, id ) is { CanEquip: true } item ) eligible.Add( item.Slot );
			var views = new List<DrnEquipmentSlotView>();
			foreach ( var slot in DrnItems.Slots )
			{
				var unit = state.InSlot( slot.Id );
				var item = unit is null ? null : ItemFor( session, profile, unit.Product );
				views.Add( new DrnEquipmentSlotView( slot.Id, slot.Kind, slot.AlwaysVisible || unit is not null || eligible.Contains( slot.Id ),
					unit?.Id ?? Guid.Empty, unit?.Product ?? "", unit?.Condition ?? 0, item?.ArmorPoints ?? 0,
					unit is null ? "" : ItemName( unit.Product, products ), item is not null && ItemRestricted( owner, session, profile, item ),
					DrnItemEffects.Encode( item ) ) );
			}
			slots = DrnInventoryWire.EncodeSlots( views );
			units = DrnInventoryWire.EncodeUnits( state.Units.Where( u => !u.Equipped )
				.Select( u => new DrnTrackedUnitView( u.Id, u.Product, u.Condition, FullCondition( u.Product ) ) ) );
		}
		using ( Rpc.FilterInclude( owner ) )
			ReceiveEquipment( owner.Id, request, revision, slots, units, status ?? "" );
	}

	private void HandleEquipment( Connection owner, Guid request, long expected, string operation, string slot, string product, Guid unit )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) || request == Guid.Empty
			|| operation is not ("read" or "equip" or "unequip") || slot is not { Length: <= 24 } || product is not { Length: <= 65 } ) return;
		var session = sessions[owner.Id];
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || session.EquipmentRequestId == request || now < session.EquipmentNext ) return;
		session.EquipmentNext = now + 0.10;
		session.EquipmentRequestId = request;
		profiles.ReservedUnits ??= ReservedFor;
		void Reply( string status ) => SendEquipmentUpdate( owner, session, request, status );

		if ( !EquipmentEnabled() ) { Reply( "Equipment unavailable" ); return; }
		if ( !LoadEquipment( owner, session ) ) { Reply( "Storage unavailable" ); return; }
		ReconcileEquipment( owner, session, false );
		if ( session.Equipment is null ) { Reply( "Storage unavailable" ); return; }
		if ( operation == "read" ) { Reply( "" ); return; }
		if ( expected != session.ShapeRevision ) { Reply( "Equipment changed · Review and try again" ); return; }
		Reply( ChangeEquipment( owner, session, operation, slot, product, unit ) );
		if ( session.ShapeRevision > expected ) PushShortcutAvailability( owner, session );
	}

	/// <summary>Validate and commit one equip or unequip for the caller's own live pawn. Returns the status.</summary>
	private string ChangeEquipment( Connection owner, Session session, string operation, string slot, string product, Guid unit )
	{
		var profile = Accounts.Get( owner.Id );
		var pawn = LivePawn( owner );
		if ( profile is null || pawn is null ) return "Not available right now";
		if ( DrnEquipmentSlotDefinition.Retired( slot ) ) return DrnEquipmentSlotDefinition.WeaponsCarried;
		if ( DrnItems.GetSlot( slot ) is null ) return "Unknown equipment slot";
		if ( !ReferenceEquals( session.EquipmentPawn, pawn ) ) AttachPawn( session, pawn );
		SampleWear( session, pawn, false );

		DrnEquipmentState next;
		if ( operation == "unequip" )
		{
			next = session.Equipment.Unequip( slot, FullCondition, out var removed );
			if ( removed is null ) return "";
		}
		else
		{
			if ( !AddonMetadata.ValidId( product ) ) return "Choose an owned item";
			var held = profile.Inventory.GetValueOrDefault( product );
			if ( held <= 0 ) return "Item not owned";
			var item = ItemFor( session, profile, product );
			if ( item.WeaponPrefab.Length > 0 ) return DrnEquipmentSlotDefinition.WeaponsCarried;
			if ( !item.CanEquip || item.Slot != slot ) return "Item does not fit this slot";
			if ( ItemRestricted( owner, session, profile, item ) ) return "Restricted for your job or permissions";
			next = session.Equipment.Equip( slot, product, unit, held, FullCondition, Guid.NewGuid, out _ );
			if ( next is null ) return unit == Guid.Empty ? "No available unit" : "That unit is not available";
		}
		if ( ReferenceEquals( next, session.Equipment ) ) return "";
		var armorChanged = ArmorChanged( session, next );
		if ( armorChanged && FlushOutgoingArmor( session ) )
		{
			next = operation == "unequip"
				? session.Equipment.Unequip( slot, FullCondition, out _ )
				: session.Equipment.Equip( slot, product, unit, profile.Inventory.GetValueOrDefault( product ), FullCondition, Guid.NewGuid, out _ );
			if ( next is null ) return "That unit is not available";
		}
		if ( !CommitEquipment( owner, session, next ) ) return "Save unconfirmed · Reload before editing";
		if ( ReferenceEquals( LivePawn( owner ), pawn ) )
		{
			if ( armorChanged ) ApplyArmor( session, pawn );
			SyncWeapons( session, pawn );
		}
		return operation == "unequip" ? "Unequipped" : "Equipped";
	}

	/// <summary>Hotbar activation of a g: shortcut: toggle the item in its slot.</summary>
	private string ToggleEquipmentShortcut( Connection owner, Session session, string product )
	{
		if ( !EquipmentEnabled() || !LoadEquipment( owner, session ) ) return "Equipment unavailable";
		ReconcileEquipment( owner, session, false );
		if ( session.Equipment is null || Accounts.Get( owner.Id ) is not { } profile ) return "Equipment unavailable";
		var item = ItemFor( session, profile, product );
		if ( !item.CanEquip ) return "Shortcut unavailable";
		var equipped = session.Equipment.InSlot( item.Slot )?.Product == product;
		var status = ChangeEquipment( owner, session, equipped ? "unequip" : "equip", item.Slot, product, Guid.Empty );
		SendEquipmentUpdate( owner, session, Guid.Empty, status );
		return status is "Equipped" or "Unequipped" or "" ? "" : status;
	}

	/// <summary>Hotbar eligibility of a g: shortcut. Never grants or equips.</summary>
	private bool EquipmentShortcutEligible( Connection owner, Session session, Profile profile, string product ) =>
		AddonMetadata.ValidId( product ) && profile.Inventory.GetValueOrDefault( product ) > 0
		&& ItemFor( session, profile, product ) is { CanEquip: true } item && !ItemRestricted( owner, session, profile, item );

	private void HandleInventoryBrowse( Connection owner, Guid request, int offset, int count, string query, string category, int sort )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) || request == Guid.Empty
			|| query is not { Length: <= 64 } || category is not { Length: <= DrnInventoryFilters.MaxLength } ) return;
		var session = sessions[owner.Id];
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || session.BrowseRequestId == request || now < session.BrowseNext ) return;
		session.BrowseNext = now + 0.10;
		session.BrowseRequestId = request;
		void Reply( long revision, int start, int total, string rows, string categories, string status )
		{
			if ( !owner.IsActive || !ProfileReady( owner ) || !ReferenceEquals( sessions[owner.Id], session ) ) return;
			using ( Rpc.FilterInclude( owner ) )
				ReceiveInventoryBrowse( owner.Id, request, revision, start, total, rows, categories, status );
		}

		var profile = Accounts.Get( owner.Id );
		if ( profile is null || !EquipmentEnabled() ) { Reply( -1, 0, 0, "", "", "Inventory unavailable" ); return; }
		offset = Math.Max( 0, offset );
		count = Math.Clamp( count, 1, InventoryBrowseMax );
		var term = query.Trim();
		var settings = RpConfig.Current;
		var status = LoadEquipment( owner, session ) ? "" : "Equipment unavailable";
		inventoryLabels.TryRefresh( out _ );
		ProductCatalog products = null;
		try { ShopStartup.Get( Scene )?.TryGetApprovedProducts( out products ); } catch ( Exception ) { products = null; }
		var locks = session.ProtectedDiscards;

		var all = new List<DrnInventoryRow>();
		foreach ( var (id, quantity) in profile.Inventory )
		{
			if ( quantity <= 0 || !AddonMetadata.ValidId( id ) ) continue;
			var item = ItemFor( session, profile, id );
			var restricted = (item.Jobs.Count > 0 || item.Capability.Length > 0) && ItemRestricted( owner, session, profile, item );
			var flags = DrnItemFlags.None;
			if ( locks?.Contains( id ) == true ) flags |= DrnItemFlags.Protected;
			if ( !settings.CanDiscardProduct( id ) ) flags |= DrnItemFlags.ServerProtected;
			if ( products is not null && products.Resolve( id ).Definition is null ) flags |= DrnItemFlags.Delisted;
			if ( restricted ) flags |= DrnItemFlags.Restricted;
			flags |= FavoriteFlag( profile.Account, id );
			if ( (item.Actions & DrnItemActions.Use) != 0 && !restricted && IsApprovedMeal( session, profile, id ) ) flags |= DrnItemFlags.Usable;
			var equipped = Math.Min( quantity, session.Equipment?.EquippedUnits( id ) ?? 0 );
			all.Add( new DrnInventoryRow( id, quantity, equipped, ItemName( id, products ), item.Category, item.Actions, item.Slot,
				flags, item.MaxStack, item.Icon, DrnItemEffects.Encode( item ), item.WeaponPrefab ?? "" ) );
		}
		var present = DrnItemCategories.All.Where( c => all.Any( r => r.Category == c ) );
		var categories = string.Join( ",", present );

		IEnumerable<DrnInventoryRow> filtered = DrnInventoryFilters.Valid( category )
			? all.Where( r => DrnInventoryFilters.Matches( r, category ) ) : null;
		if ( filtered is null ) { Reply( profile.Sequence, offset, 0, "", categories, "Unknown category" ); return; }
		if ( term.Length > 0 )
			filtered = filtered.Where( r => r.Id.Contains( term, StringComparison.OrdinalIgnoreCase )
				|| r.Id.Replace( '_', ' ' ).Contains( term, StringComparison.OrdinalIgnoreCase )
				|| r.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) );
		string SortName( DrnInventoryRow r ) => r.Name.Length > 0 ? r.Name : r.Id[(r.Id.IndexOf( '.' ) + 1)..].Replace( '_', ' ' );
		var ordered = (DrnInventorySort)sort switch
		{
			DrnInventorySort.QuantityDescending => filtered.OrderByDescending( r => r.Quantity ).ThenBy( r => r.Id, StringComparer.Ordinal ),
			DrnInventorySort.Category => filtered.OrderBy( r => DrnItemCategories.All.ToList().IndexOf( r.Category ) )
				.ThenBy( SortName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Id, StringComparer.Ordinal ),
			DrnInventorySort.Id => filtered.OrderBy( r => r.Id, StringComparer.Ordinal ),
			_ => filtered.OrderBy( SortName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Id, StringComparer.Ordinal ),
		};
		var matches = ordered.ToList();
		var page = matches.Skip( offset ).Take( count );
		Reply( profile.Sequence, offset, matches.Count, DrnInventoryWire.EncodeRows( page ), categories, status );
	}
}
#endif
