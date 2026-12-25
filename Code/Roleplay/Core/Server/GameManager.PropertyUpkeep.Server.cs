#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

// Property upkeep on the dedicated host, every few seconds from the door status publisher:
// 1. A bound, priced group with no title row has never been sold: open it as a vacant title so it can be bought.
//    Only while the market is verified against the host checkpoint, so a rolled-back or cut-short title history
//    (which the checkpoint check catches) never reads as a first sale.
// 2. A business whose premises is a bound group follows that group's title owner (Businesses.SetOwner), so buying,
//    releasing or recovering a premises title changes the business owner. Polling covers every path that changes a title.
public sealed partial class GameManager
{
	private double nextPropertyUpkeep;
	private readonly Dictionary<string, long> premisesAttempts = new( StringComparer.Ordinal );

	internal void TickPropertyUpkeep()
	{
		var now = RealTime.NowDouble;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !OwnsActiveScene()
			|| !(now >= nextPropertyUpkeep) ) return;
		nextPropertyUpkeep = now + 5;
		if ( PropertyTitleLookup.Get( Scene ) is not { } lookup || PropertyBindings.Get( Scene ) is not { } bindings ) return;
		var groups = bindings.BoundGroups();
		if ( groups.Count == 0 ) return;
		ProvisionPropertyVacancies( lookup, groups );
		SyncBusinessPremises( lookup, groups );
		MoveInWaiting( lookup, groups );
	}

	private void ProvisionPropertyVacancies( PropertyTitleLookup lookup, IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> groups )
	{
		if ( !marketVerified || !marketRepaired || marketMismatch || startingProperty || PropertyMarketDisabled() is not null ) return;
		var journal = lookup.RecoveryJournal;
		if ( journal is null || !ReferenceEquals( journal, marketJournal ) ) return;
		var written = 0;
		foreach ( var (key, target, price) in groups )
		{
			if ( PropertyJournal.IsRetiredHatch( key ) || price is not > 0 || journal.Find( key ) is not null ) continue;
			// Fresh evidence per title: each append moves the tip and the checkpoint with it.
			if ( propertyCheckpoint.Latest() is not { } checkpoint || journal.Tip is not { } tip
				|| tip.Sequence != checkpoint.Sequence ) return;
			var match = lookup.CompareContinuity( checkpoint.Sequence, checkpoint.Tip, checkpoint.Sequence == 0 );
			if ( PropertyTitleLookup.VacancyProvision.Observe( lookup, target, key, match ) is not { } provision ) continue;
			try
			{
				if ( provision.Commit( lookup, target ) )
				{
					Log.Info( $"Property {key.GroupId} on {key.MapId} is for sale (new vacant title)." );
					// A large fitted map must not append every new title in one host update.
					if ( ++written >= 8 ) return;
				}
			}
			catch ( Exception error )
			{
				Log.Warning( $"Property {key.GroupId}: vacant title write unconfirmed; titles replay before the next try. {error.Message}" );
				return;
			}
		}
	}

	// A founded business whose old unit became part of a building. A store moves when its counter is placed.
	private void MoveInWaiting( PropertyTitleLookup lookup, IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> groups )
	{
		foreach ( var (key, _, _) in groups )
			if ( !PropertyJournal.IsRetiredHatch( key ) && lookup.TryGetOwner( key.MapId, key.GroupId, out var owner ) )
				businessBook?.MoveInWaiting( owner, key.GroupId );
	}

	private void SyncBusinessPremises( PropertyTitleLookup lookup, IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> groups )
	{
		if ( !DarkRPNext.Businesses.Available ) return;
		foreach ( var (key, _, _) in groups )
		{
			if ( PropertyJournal.IsRetiredHatch( key ) ) continue;
			if ( DarkRPNext.Businesses.ForPremises( key.GroupId ) is not { } id || DarkRPNext.Businesses.Get( id ) is not { } record
				|| !lookup.TryGetOwner( key.MapId, key.GroupId, out var owner ) || record.Owner == owner ) continue;
			var name = owner == 0 ? "" : Connection.All.FirstOrDefault( c => (long)c.SteamId == owner )?.DisplayName ?? "Owner";
			var result = DarkRPNext.Businesses.SetOwner( id, owner, name );
			// Log each change once; a refusal retries quietly on later ticks.
			if ( premisesAttempts.GetValueOrDefault( id, -1 ) != owner )
				Log.Info( $"Business {id}: premises {key.GroupId} owner is now {owner} ({result})." );
			premisesAttempts[id] = owner;
		}
	}
}
#endif
