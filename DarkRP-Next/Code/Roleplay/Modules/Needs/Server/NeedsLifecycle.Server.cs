using System;
using System.Collections.Generic;

namespace DarkRPNext;

internal readonly record struct NeedsStatus( int Fullness, bool Enabled );

/// <summary>Explicit host lifecycle inputs only. Keep the join handle with its originating session.</summary>
internal sealed class NeedsLifecycle
{
	private readonly NeedsRoster roster = new();
	private readonly NeedsConfig config = new();
	private bool consuming;

	/// <summary>Read once per explicit reload. Only a successful snapshot reaches current and future joins.</summary>
	internal bool TryReload( out string error )
	{
		if ( !config.TryReload( out error ) ) return false;

		// A missing file is valid only before a policy has been supplied by either path.
		if ( config.Current == NeedsPolicy.Defaults && roster.Policy != NeedsPolicy.Defaults )
		{
			error = $"Missing {NeedsConfig.Path}. Use {{}} to restore defaults.";
			return false;
		}
		return ApplyPolicy( config.Current );
	}

	internal bool ApplyPolicy( NeedsPolicy snapshot ) => roster.ApplyPolicy( snapshot );

	/// <summary>Join once when ready. The first active sample establishes the time origin.</summary>
	internal bool TryJoin( Guid session, bool ready, out NeedsController handle )
	{
		handle = null;
		return ready && roster.TryJoin( session, out handle );
	}

	/// <summary>
	/// Sample on readiness and life-state changes as well as during play. A false result includes
	/// a pause, which keeps partial progress but excludes the gap before the next active sample.
	/// </summary>
	internal bool Sample( Guid session, NeedsController handle, double now, bool ready, bool alive, bool active ) =>
		roster.Advance( session, handle, now, ready && alive && active );

	/// <summary>
	/// A current handle retains its fullness while paused or disabled. Enabled reflects policy.
	/// Disconnected, replaced, cleared or mismatched handles return false and a default value.
	/// </summary>
	internal bool TryGetStatus( Guid session, NeedsController handle, out NeedsStatus status )
	{
		status = default;
		if ( !roster.IsCurrent( session, handle ) ) return false;

		status = new NeedsStatus( handle.Fullness, handle.Enabled );
		return true;
	}

	/// <summary>Explicit read only. Never advances time or hints from a paused sample.</summary>
	internal bool TryGetStatus( Guid session, NeedsController handle, out NeedsStatus status, out bool lowFullness )
	{
		var current = TryGetStatus( session, handle, out status );
		lowFullness = current && handle.ShouldHintLowFullness;
		return current;
	}

	/// <summary>
	/// Preview one held unit against current host approvals and definitions. Returns zero for
	/// stale handles, paused or disabled players, or until the first valid active sample.
	/// </summary>
	internal int PreviewFood( Guid session, NeedsController handle, FoodApprovals approvals,
		ProductCatalog current, string productId, int heldCount ) =>
		TryPreviewFood( session, handle, approvals, current, productId, heldCount, out var result ) ? result.Gain : 0;

	/// <summary>Return a detached preview only for a current session with positive gain.</summary>
	internal bool TryPreviewFood( Guid session, NeedsController handle, FoodApprovals approvals,
		ProductCatalog current, string productId, int heldCount, out FoodPreviewResult result )
	{
		result = default;
		return roster.IsCurrent( session, handle )
			&& FoodPreview.TryPreview( handle, approvals, current, productId, heldCount, out result );
	}

	/// <summary>Choose one held item for an explicit request. Compare actual gain after the cap.</summary>
	internal bool TrySuggestFood( Guid session, NeedsController handle, FoodApprovals approvals,
		ProductCatalog current, IReadOnlyDictionary<string, int> inventory, out FoodPreviewResult result,
		bool avoidFoodWaste = false )
	{
		result = default;
		if ( inventory is null || !roster.IsCurrent( session, handle ) ) return false;

		foreach ( var item in inventory )
		{
			if ( !TryPreviewFood( session, handle, approvals, current, item.Key, item.Value, out var candidate ) )
				continue;

			if ( avoidFoodWaste && candidate.Gain != candidate.OfferedGain ) continue;
			if ( candidate.Gain > result.Gain || (candidate.Gain == result.Gain
				&& string.CompareOrdinal( candidate.ProductId, result.ProductId ) < 0) )
				result = candidate;
		}
		return result.Gain > 0;
	}

	/// <summary>
	/// The trusted writer returns the new positive account sequence only for a fresh one-item
	/// debit of this product and receipt, or zero on rejection or replay. Storage exceptions
	/// propagate for reconciliation. True means committed even if the session retired mid-write.
	/// </summary>
	internal bool TryConsumeFood( Guid session, NeedsController handle, FoodApprovals approvals,
		ProductCatalog current, string productId, int heldCount, Guid receipt,
		Func<string, Guid, int> commitDebit, out int gained )
	{
		gained = 0;
		if ( consuming || commitDebit is null || receipt == Guid.Empty
			|| !TryPreviewFood( session, handle, approvals, current, productId, heldCount, out var preview )
			|| handle.LastFoodReceipt == receipt ) return false;

		consuming = true;
		try
		{
			var sequence = commitDebit( preview.ProductId, receipt );
			if ( sequence <= 0 ) return false;
			if ( !roster.IsCurrent( session, handle ) ) return true;

			return handle.TryApplyFoodDebit( sequence, receipt, preview.Gain, out gained );
		}
		finally
		{
			consuming = false;
		}
	}

	internal bool Disconnect( Guid session, NeedsController handle )
	{
		// Remember food and water by account before the handle is retired, so a reconnect continues. A player who
		// left while dead would have respawned at the floor, so they come back at least at RespawnLevel.
		if ( roster.IsCurrent( session, handle ) && handle.Account > 0 && roster.Policy.RememberMinutes > 0 )
		{
			var floor = handle.AwaitingRespawn ? roster.Policy.RespawnLevel : 0;
			Remember( handle.Account, Math.Max( handle.Fullness, floor ), Math.Max( handle.Water, floor ), Clock() );
		}
		return roster.Leave( session, handle );
	}

	private readonly Dictionary<long, (int Food, int Water, double At)> remembered = new();
	private const int MaxRemembered = 4096;

	private static double Clock() => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

	internal void Remember( long account, int food, int water, double now )
	{
		if ( account <= 0 || !double.IsFinite( now ) ) return;
		Prune( now );
		if ( remembered.Count >= MaxRemembered && !remembered.ContainsKey( account ) ) return;
		remembered[account] = (Math.Clamp( food, 0, 100 ), Math.Clamp( water, 0, 100 ), now);
	}

	/// <summary>Take the remembered values once. False when unknown or older than RememberMinutes.</summary>
	internal bool TryRecall( long account, out int food, out int water ) => TryRecall( account, Clock(), out food, out water );

	internal bool TryRecall( long account, double now, out int food, out int water )
	{
		food = water = 0;
		Prune( now );
		if ( !remembered.Remove( account, out var entry ) ) return false;
		(food, water) = (entry.Food, entry.Water);
		return true;
	}

	private void Prune( double now )
	{
		var limit = roster.Policy.RememberMinutes * 60.0;
		List<long> expired = null;
		foreach ( var (account, entry) in remembered )
			if ( !(now - entry.At <= limit) ) (expired ??= new()).Add( account );
		if ( expired is null ) return;
		foreach ( var account in expired ) remembered.Remove( account );
	}

	internal NeedsPolicy Policy => roster.Policy;

	internal void Clear() => roster.Clear();
}
