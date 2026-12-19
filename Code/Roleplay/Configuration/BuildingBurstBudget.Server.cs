using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Hold through cleanup with using. Commit once with the verified account and actual root count.</summary>
internal interface IBuildingBurstReservation : IDisposable
{
	bool Commit( long account, int actualRoots, double now );
}

/// <summary>One dedicated scene's game-thread budget. Never grants permission or creates objects.</summary>
internal sealed class BuildingBurstBudget
{
	private readonly BuildingBurstConfig config;
	private readonly Dictionary<long, List<Claim>> accounts = new();
	private double lastTime;
	private double nextSweep;

	internal BuildingBurstBudget( BuildingBurstConfig config )
	{
		this.config = config ?? throw new ArgumentNullException( nameof( config ) );
	}

	/// <summary>Use authenticated account, server-counted roots and monotonic seconds. Null denies the entire operation.</summary>
	internal IBuildingBurstReservation Reserve( long account, int roots, double now )
	{
		var policy = config.Current;
		if ( !policy.Fits( account, 0, roots ) || !Advance( now ) ) return null;

		if ( !accounts.TryGetValue( account, out var claims ) )
			accounts.Add( account, claims = new List<Claim>() );

		int used = 0;
		for ( int i = claims.Count - 1; i >= 0; i-- )
		{
			if ( claims[i].Expires <= now ) claims.RemoveAt( i );
			else used += claims[i].Roots;
		}
		if ( !policy.Fits( account, used, roots ) ) return null;

		var claim = new Claim( this, account, roots, policy );
		claims.Add( claim );
		return claim;
	}

	private bool Advance( double now )
	{
		if ( !double.IsFinite( now ) || now < lastTime || now + 1 <= now ) return false;
		lastTime = now;
		// Reclaim inactive accounts without dropping their recent charges on disconnect.
		if ( now >= nextSweep )
		{
			var empty = new List<long>();
			foreach ( var pair in accounts )
			{
				pair.Value.RemoveAll( claim => claim.Expires <= now );
				if ( pair.Value.Count == 0 ) empty.Add( pair.Key );
			}
			foreach ( var id in empty ) accounts.Remove( id );
			nextSweep = now + 60;
		}
		return true;
	}

	private sealed class Claim : IBuildingBurstReservation
	{
		private readonly BuildingBurstBudget owner;
		private readonly long account;
		private readonly BuildingBurstPolicy policy;

		internal Claim( BuildingBurstBudget owner, long account, int roots, BuildingBurstPolicy policy )
		{
			this.owner = owner;
			this.account = account;
			Roots = roots;
			this.policy = policy;
		}

		internal int Roots { get; }
		// A pending operation stays charged through callbacks and rollback, regardless of elapsed time.
		internal double Expires { get; private set; } = double.PositiveInfinity;
		private bool attempted;
		private bool disposed;

		public bool Commit( long currentAccount, int actualRoots, double now )
		{
			if ( disposed || attempted ) return false;
			attempted = true;
			if ( currentAccount != account || actualRoots != Roots || owner.config.Current != policy
				|| !owner.Advance( now ) ) return false;

			Expires = now + policy.WindowSeconds;
			return true;
		}

		public void Dispose()
		{
			if ( disposed ) return;
			disposed = true;
			if ( double.IsFinite( Expires ) ) return;
			var claims = owner.accounts[account];
			claims.Remove( this );
			if ( claims.Count == 0 ) owner.accounts.Remove( account );
		}
	}
}
